import 'dart:async';
// Android and iOS only (the web has its own client, ST-013): dart:io is not on a web build.
import 'dart:io' show HttpDate, HttpException;

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart' show TargetPlatform, defaultTargetPlatform;
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'api_answer.dart';
import 'api_client.dart';
import 'api_problem.dart';
import 'clock.dart';
import 'error_reporting.dart';
import 'search/last_results.dart';
import 'session_store.dart';

part 'session_sign_in.dart';

/// Who uses the app (SCR-MC-15). Unknown until the stored session has been checked at start, so a
/// returning user never sees "Sign in" flash first.
sealed class Session {
  const Session();

  /// The account behind the session, also one still missing consents; null for a guest.
  SessionUser? get account => switch (this) {
    SignedInSession(:final user) || ConsentsMissingSession(:final user) => user,
    UnknownSession() || GuestSession() => null,
  };
}

final class UnknownSession extends Session {
  const UnknownSession();
}

final class GuestSession extends Session {
  const GuestSession();
}

final class SignedInSession extends Session {
  const SignedInSession(this.user);

  final SessionUser user;
}

/// Signed in, but the account lacks a consent ID-02.0 requires (the app ended between the code and
/// the consents, or a policy version changed). The API answers it as a guest, so the app does too,
/// and its first signed-in action asks for the consents again (design ST-043 §2.1, DEC-006).
final class ConsentsMissingSession extends Session {
  const ConsentsMissingSession(this.user);

  final SessionUser user;
}

/// The signed-in user (MeDto, API-10.7): the phone only masked (ARC-02.5).
class SessionUser {
  const SessionUser({
    required this.id,
    required this.phoneMasked,
    required this.preferredLocale,
    required this.hasProviderAccess,
    this.hasProviderOnboarding = false,
    this.displayName,
  });

  factory SessionUser.fromJson(Map<String, dynamic> json) => SessionUser(
    id: json['id'] as String,
    phoneMasked: json['phoneMasked'] as String,
    displayName: json['displayName'] as String?,
    preferredLocale: json['preferredLocale'] as String,
    hasProviderAccess: json['hasProviderAccess'] as bool,
    // ST-054 backend (DEC-060 item 3); an API from before it sends none, which is false.
    hasProviderOnboarding: json['hasProviderOnboarding'] as bool? ?? false,
  );

  final String id;
  final String phoneMasked;
  final String? displayName;
  final String preferredLocale;

  /// Holds a provider role, so the app offers provider mode (ARC-07.7).
  final bool hasProviderAccess;

  /// Created a draft business or holds an open claim, so the app offers provider mode too
  /// (ARC-07.7.1, DEC-060 item 3). Which business or claim is never said here.
  final bool hasProviderOnboarding;
}

/// The consents every account needs (ID-02.0, LEG-02, LEG-04); the sign-in screen collects them.
const requiredConsents = ['TERMS', 'PRIVACY', 'AGE_18_PLUS'];

// Refresh a little before expiry, so a request never leaves with a token that dies on the way.
const _earlyRefresh = Duration(seconds: 30);

/// The longest access-token lifetime believed from the answer's `Date` (the API issues 15
/// minutes, 05 §2). A longer or non-positive one means the `Date` is wrong (architect ST-043 §9).
const _longestBelievedLifetime = Duration(hours: 1);

const _unauthorizedStatus = 401;
const _forbiddenStatus = 403;
const _consentRequiredCode = 'consent_required';

/// The access token, kept in memory only, and the time on this phone's clock when it is to be
/// treated as expired.
typedef _Access = ({String token, DateTime deadline});

/// API-10.3 and API-10.4 answer for a mobile client: the refresh token is in the body (DEC-009).
class _SignedIn {
  _SignedIn(this.access, this.refreshToken, this.user);

  final _Access access;
  final String refreshToken;
  final SessionUser user;
}

/// Sign-in, the session and its tokens on Android and iOS (ID-02, DEC-009).
///
/// Everything that reads or replaces the stored refresh token runs one at a time
/// ([_exclusively]): two refreshes presenting the same token look like a stolen token, and the API
/// revokes the whole session family (DB-01.2); and a sign-out must not be undone by a refresh that
/// finishes after it. The app has one isolate that signs in; a background isolate that needs the
/// API (push, later) must ask this one rather than refresh on its own.
class SessionNotifier extends Notifier<Session> {
  _Access? _access;
  Future<String?>? _inFlightRefresh;
  Future<void>? _restoring;
  Future<void> _lockTail = Future<void>.value();

  @override
  Session build() => const UnknownSession();

  Dio get _api => ref.read(dioProvider);

  SessionStore get _store => ref.read(sessionStoreProvider);

  DateTime _now() => ref.read(clockProvider)();

  String? get _accountId => state.account?.id;

  /// At app start: a stored session comes back, and is checked for missing consents; without one,
  /// or when that fails, the guest view.
  Future<void> restore() => _restoring ??= _restoreOnce();

  Future<void> _restoreOnce() async {
    try {
      final token = await refresh();
      if (token != null) await _checkConsents();
    } on Exception catch (error, stack) {
      // API unreachable or failing, or the storage refused: show the guest view. The stored token
      // stays, so the next start tries again. A refused Keystore is also reported, as it would fail
      // every start; the API's failures have their own telemetry.
      if (state is UnknownSession) state = const GuestSession();
      if (error is! ApiProblem) reportError(error, stack, 'while restoring the session');
    }
  }

  /// GET [path] as the signed-in user (API-30.7 and the like), its answer read by [read] as this
  /// notifier's own calls are. An [ApiProblem] when signed out, when the call fails, or when the
  /// answer can't be read.
  Future<T> readSignedIn<T>(
    String path,
    T Function(Map<String, dynamic> json) read, {
    Map<String, String>? queryParameters,
    CancelToken? cancelToken,
  }) async => readAnswer(
    await _withToken('GET', path, queryParameters: queryParameters, cancelToken: cancelToken),
    read,
  );

  /// [method] on [path] as the signed-in user, for a call whose answer has nothing to read (a 204);
  /// an [ApiProblem] when signed out or when the call fails.
  Future<void> sendSignedIn(String method, String path) => _withToken(method, path);

  /// [method] on [path] as the signed-in user with a JSON [body] and extra [headers] (an
  /// `Idempotency-Key`, an `If-Match`), its answer read with [read]; an [ApiProblem] as for
  /// [readSignedIn]. A retry after a 401 sends the same headers, so the API sees one change.
  Future<T> writeSignedIn<T>(
    String method,
    String path,
    T Function(Map<String, dynamic> json) read, {
    required Object body,
    Map<String, String> headers = const {},
  }) async => readAnswer(await _withToken(method, path, data: body, headers: headers), read);

  /// A usable access token, refreshed first if missing or about to expire; null when signed out.
  Future<String?> accessToken() {
    final access = _access;
    if (access != null && _isFresh(access)) return Future.value(access.token);
    return refresh();
  }

  /// The access token held now, never refreshed first; null when there is none or it has expired.
  /// For work that must not wait or rotate anything, such as a click event (security ST-043 S-5).
  String? currentAccessToken() {
    final access = _access;
    return access != null && _isFresh(access) ? access.token : null;
  }

  /// API-10.4. Callers that ask while a refresh runs share its answer. Null when the session is
  /// gone: nothing stored, or the API refused the token.
  Future<String?> refresh() =>
      _inFlightRefresh ??= _exclusively(_refreshLocked).whenComplete(() => _inFlightRefresh = null);

  /// API-10.5, then the session is forgotten here even if the API can't be reached. It then stays
  /// valid on the server until it expires (the web's follow-up for security-privacy, ST-013).
  /// [allDevices] ends every session of the account (DEC-060 item 6), this one too.
  Future<void> signOut({bool allDevices = false}) => _exclusively(() async {
    try {
      final token = await _accessTokenLocked();
      if (token != null) {
        await _send(
          '/v1/auth/logout',
          data: allDevices ? const {'allDevices': true} : null,
          headers: _bearer(token),
        );
      }
    } on ApiProblem {
      // Already signed out on the server, or unreachable: the local sign-out below still happens.
    } finally {
      await _forgetLocked();
    }
  });

  bool _isFresh(_Access access) => access.deadline.difference(_now()) > _earlyRefresh;

  /// [accessToken] for work that holds the lock: the public one would wait for the lock itself.
  Future<String?> _accessTokenLocked() async {
    final access = _access;
    if (access != null && _isFresh(access)) return access.token;
    return _refreshLocked();
  }

  /// After the API refused [rejected] (401): the token another call already got in its place,
  /// else one refresh. So several calls refused on one token rotate it once (architect ST-043 §9).
  Future<String?> _replacementFor(String rejected) => _exclusively(() async {
    final access = _access;
    if (access != null && access.token != rejected) return access.token;
    return _refreshLocked();
  });

  Future<String?> _refreshLocked() async {
    final refreshToken = await _store.readRefreshToken();
    if (refreshToken == null) {
      await _forgetLocked();
      return null;
    }
    try {
      final answer = await _send('/v1/auth/token/refresh', data: {'refreshToken': refreshToken});
      final signedIn = _signedInOf(answer);
      await _adoptLocked(signedIn);
      return signedIn.access.token;
    } on ApiProblem catch (problem) {
      // 401: the token is dead (expired, revoked, or replayed, which revoked its family). Other
      // failures may pass, so the token is kept.
      if (problem.status != _unauthorizedStatus) rethrow;
      await _forgetLocked();
      return null;
    }
  }

  /// Stores the rotated refresh token before using the session, so a restart never presents the
  /// one the API has already replaced. A session missing consents stays so until they are recorded.
  Future<void> _adoptLocked(_SignedIn signedIn) async {
    final previous = state.account;
    // Another user's session replaces this one: the results kept for the last one go first, so an
    // app ended in between can't show them under the new session (ST-036 S-4).
    if (previous != null && previous.id != signedIn.user.id) {
      await ref.read(lastResultsProvider).forgetAccountResults();
    }
    await _store.writeRefreshToken(signedIn.refreshToken);
    _access = signedIn.access;
    final isMissingConsents = state is ConsentsMissingSession && previous?.id == signedIn.user.id;
    state = isMissingConsents
        ? ConsentsMissingSession(signedIn.user)
        : SignedInSession(signedIn.user);
  }

  /// Marks whether [userId]'s account has its consents, but only while that account's session is
  /// still the app's: an answer that arrives after a sign-out or another sign-in changes nothing
  /// (security ST-043 S-3, architect §9).
  void _markConsentsLocked(String? userId, {required bool isComplete}) {
    final user = state.account;
    if (user == null || user.id != userId) return;
    state = isComplete ? SignedInSession(user) : ConsentsMissingSession(user);
  }

  /// The token is deleted before the guest view shows: when the Keystore refuses, the session
  /// stays visible, so the user can sign out again rather than see it come back at the next start.
  Future<void> _forgetLocked() async {
    _access = null;
    await _store.deleteRefreshToken();
    // The results kept while signed in go with the session (ST-036 design §12). Queued, not
    // awaited: a guest's start must not wait for a Keystore read, and a start without a session
    // repeats it.
    unawaited(ref.read(lastResultsProvider).forgetAccountResults());
    state = const GuestSession();
  }

  /// Runs [work] once every earlier exclusive work has ended, however it ended. [work] must not
  /// call anything that takes this lock again: it would wait for itself (CS-48).
  Future<T> _exclusively<T>(Future<T> Function() work) {
    final result = _lockTail.then((_) => work());
    // The next work waits for this one to end either way; this one's error still reaches the
    // caller through [result].
    _lockTail = result.then<void>((_) {}, onError: (Object _) {});
    return result;
  }

  /// A call as the signed-in user. A 401 gets one more try with the token that replaces the
  /// refused one (a session revoked elsewhere, or a clock that misled [_isFresh]); a 401 is refused
  /// before the API's handler runs, so the call can't count twice. A 403 consent_required marks the
  /// session as missing consents.
  Future<Response<Object?>> _withToken(
    String method,
    String path, {
    Object? data,
    Map<String, String> headers = const {},
    Map<String, String>? queryParameters,
    CancelToken? cancelToken,
  }) async {
    Future<Response<Object?>> sendWith(String token) => _send(
      path,
      method: method,
      data: data,
      headers: {...headers, ..._bearer(token)},
      queryParameters: queryParameters,
      cancelToken: cancelToken,
    );
    final userId = _accountId;
    final token = await accessToken();
    if (token == null) throw const ApiProblem(_unauthorizedStatus, 'unauthenticated');
    try {
      try {
        return await sendWith(token);
      } on ApiProblem catch (problem) {
        if (problem.status != _unauthorizedStatus) rethrow;
        final replacement = await _replacementFor(token);
        // Another account took over while this call waited: its token must not carry this
        // account's call, a write least of all (security ST-054 m1 S-1).
        if (replacement == null || _accountId != userId) rethrow;
        return await sendWith(replacement);
      }
    } on ApiProblem catch (problem) {
      if (problem.status == _forbiddenStatus && problem.code == _consentRequiredCode) {
        await _exclusively(() async => _markConsentsLocked(userId, isComplete: false));
      }
      rethrow;
    }
  }

  static Map<String, String> _bearer(String token) => {'Authorization': 'Bearer $token'};

  /// One API call, or an [ApiProblem].
  Future<Response<Object?>> _send(
    String path, {
    String method = 'POST',
    Object? data,
    Map<String, String>? headers,
    Map<String, String>? queryParameters,
    CancelToken? cancelToken,
  }) async {
    try {
      return await _api.request<Object?>(
        path,
        data: data,
        queryParameters: queryParameters,
        options: Options(method: method, headers: headers),
        cancelToken: cancelToken,
      );
    } on DioException catch (error) {
      throw ApiProblem.fromDio(error);
    }
  }

  /// API-10.3 or API-10.4's answer, with the access token's deadline on this phone's clock: the
  /// time it arrived plus the lifetime the API gave (`accessExpiresAt` less the answer's `Date`),
  /// so a phone clock set wrong doesn't matter (design ST-043 §2.2). Without a believable `Date`,
  /// `accessExpiresAt` itself, compared with the phone's clock as before.
  _SignedIn _signedInOf(Response<Object?> answer) {
    final arrivedAt = _now();
    return readAnswer(answer, (json) {
      final expiresAt = DateTime.parse(json['accessExpiresAt'] as String);
      final lifetime = _lifetimeOf(expiresAt, answer.headers.value('date'));
      return _SignedIn(
        (
          token: json['accessToken'] as String,
          deadline: lifetime == null ? expiresAt : arrivedAt.add(lifetime),
        ),
        json['refreshToken'] as String,
        SessionUser.fromJson(json['user'] as Map<String, dynamic>),
      );
    });
  }

  /// `accessExpiresAt` less the answer's `Date`, or null when that isn't believable: no `Date`, one
  /// that doesn't parse, or a lifetime that isn't positive or is over an hour (architect ST-043
  /// §9).
  static Duration? _lifetimeOf(DateTime expiresAt, String? date) {
    if (date == null) return null;
    final DateTime sentAt;
    try {
      sentAt = HttpDate.parse(date);
    } on HttpException {
      return null;
    }
    final lifetime = expiresAt.difference(sentAt);
    if (lifetime <= Duration.zero || lifetime > _longestBelievedLifetime) return null;
    return lifetime;
  }
}

final sessionProvider = NotifierProvider<SessionNotifier, Session>(SessionNotifier.new);
