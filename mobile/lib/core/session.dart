import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart' show TargetPlatform, defaultTargetPlatform;
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'api_client.dart';
import 'api_problem.dart';
import 'clock.dart';
import 'error_reporting.dart';
import 'search/last_results.dart';
import 'session_store.dart';

/// Who uses the app (SCR-MC-15). Unknown until the stored session has been checked at start, so a
/// returning user never sees "Sign in" flash first.
sealed class Session {
  const Session();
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

/// The signed-in user (MeDto, API-10.7): the phone only masked (ARC-02.5).
class SessionUser {
  const SessionUser({
    required this.id,
    required this.phoneMasked,
    required this.preferredLocale,
    required this.hasProviderAccess,
    this.displayName,
  });

  factory SessionUser.fromJson(Map<String, dynamic> json) => SessionUser(
    id: json['id'] as String,
    phoneMasked: json['phoneMasked'] as String,
    displayName: json['displayName'] as String?,
    preferredLocale: json['preferredLocale'] as String,
    hasProviderAccess: json['hasProviderAccess'] as bool,
  );

  final String id;
  final String phoneMasked;
  final String? displayName;
  final String preferredLocale;

  /// Holds a provider role, so the app offers provider mode (ARC-07.7).
  final bool hasProviderAccess;
}

/// API-10.1's answer: what the code step needs.
class Challenge {
  const Challenge({
    required this.challengeId,
    required this.maskedPhone,
    required this.resendAvailableAt,
  });

  factory Challenge.fromJson(Map<String, dynamic> json) => Challenge(
    challengeId: json['challengeId'] as String,
    maskedPhone: json['maskedPhone'] as String,
    resendAvailableAt: DateTime.parse(json['resendAvailableAt'] as String),
  );

  final String challengeId;
  final String maskedPhone;

  /// When the API lets this code be sent again (its OD-05 configuration; never copied here).
  final DateTime resendAvailableAt;
}

/// The consents every account needs (ID-02.0, LEG-02, LEG-04); the sign-in screen collects them.
const requiredConsents = ['TERMS', 'PRIVACY', 'AGE_18_PLUS'];

/// API-10.1's purpose for a sign-in code (03 §4, OtpPurpose).
const _loginPurpose = 'LOGIN';

/// API-10.3's client types: both get the refresh token in the answer's body (DEC-009).
const _androidClient = 'ANDROID';
const _iosClient = 'IOS';

// Refresh a little before expiry, so a request never leaves with a token that dies on the way.
const _earlyRefresh = Duration(seconds: 30);
const _unauthorizedStatus = 401;

/// The access token, kept in memory only, and when it expires.
typedef _Access = ({String token, DateTime expiresAt});

/// API-10.3 and API-10.4 answer for a mobile client: the refresh token is in the body (DEC-009).
class _SignedIn {
  _SignedIn.fromJson(Map<String, dynamic> json)
    : access = (
        token: json['accessToken'] as String,
        expiresAt: DateTime.parse(json['accessExpiresAt'] as String),
      ),
      refreshToken = json['refreshToken'] as String,
      user = SessionUser.fromJson(json['user'] as Map<String, dynamic>);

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

  /// At app start: a stored session comes back; without one, or when that fails, the guest view.
  Future<void> restore() => _restoring ??= _restoreOnce();

  Future<void> _restoreOnce() async {
    try {
      await refresh();
    } on Exception catch (error, stack) {
      // API unreachable or failing, or the storage refused: show the guest view. The stored token
      // stays, so the next start tries again. A refused Keystore is also reported, as it would fail
      // every start; the API's failures have their own telemetry.
      if (state is UnknownSession) state = const GuestSession();
      if (error is! ApiProblem) reportError(error, stack, 'while restoring the session');
    }
  }

  /// API-10.1: send a sign-in code to +91 and the 10 digits; the SMS is in [languageCode].
  Future<Challenge> startChallenge(String mobile, String languageCode) async {
    final deviceId = await _store.deviceId();
    final answer = await _send(
      '/v1/auth/otp/challenges',
      data: {'phone': '+91$mobile', 'purpose': _loginPurpose, 'locale': languageCode},
      headers: {'X-Device-Id': deviceId},
    );
    return _read(answer, Challenge.fromJson);
  }

  /// API-10.2: the same challenge's code again; the API picks the SMS language from
  /// Accept-Language. Returns when the next resend is allowed.
  Future<DateTime> resendChallenge(String challengeId, String languageCode) async {
    final answer = await _send(
      '/v1/auth/otp/challenges/${Uri.encodeComponent(challengeId)}/resend',
      headers: {'Accept-Language': languageCode},
    );
    return _read(answer, (json) => DateTime.parse(json['resendAvailableAt'] as String));
  }

  /// API-10.3 as an Android or iOS client: the refresh token arrives in the answer and goes to the
  /// secure store; the access token stays in memory.
  Future<void> verifyCode(String challengeId, String code) async {
    final deviceId = await _store.deviceId();
    final answer = await _send(
      '/v1/auth/otp/verify',
      data: {
        'challengeId': challengeId,
        'code': code,
        'deviceId': deviceId,
        'clientType': defaultTargetPlatform == TargetPlatform.iOS ? _iosClient : _androidClient,
      },
      headers: {'X-Device-Id': deviceId},
    );
    final signedIn = _read(answer, _SignedIn.fromJson);
    await _exclusively(() => _adoptLocked(signedIn));
  }

  /// API-10.9: record the consents the user just ticked, for the policy versions in force, but only
  /// those the account is missing (a returning user on the current versions adds no rows).
  Future<void> recordRequiredConsents() async {
    final (:missing, :versions) = _read(
      await _withToken('GET', '/v1/me/consents'),
      (json) => (
        missing: json['missing'] as List<dynamic>,
        versions: json['currentVersions'] as Map<String, dynamic>,
      ),
    );
    final toRecord = requiredConsents.where(missing.contains).toList();
    if (toRecord.isEmpty) return;
    await _withToken(
      'PUT',
      '/v1/me/consents',
      data: {
        'consents': [
          for (final type in toRecord)
            {'type': type, 'granted': true, 'policyVersion': versions[type]},
        ],
      },
    );
  }

  /// GET [path] as the signed-in user (API-30.7 and the like), its answer read by [read] as this
  /// notifier's own calls are. An [ApiProblem] when signed out, when the call fails, or when the
  /// answer can't be read.
  Future<T> readSignedIn<T>(String path, T Function(Map<String, dynamic> json) read) async =>
      _read(await _withToken('GET', path), read);

  /// [method] on [path] as the signed-in user, for a call whose answer has nothing to read (a 204);
  /// an [ApiProblem] when signed out or when the call fails.
  Future<void> sendSignedIn(String method, String path) => _withToken(method, path);

  /// A usable access token, refreshed first if missing or about to expire; null when signed out.
  Future<String?> accessToken() {
    final access = _access;
    if (access != null && _isFresh(access)) return Future.value(access.token);
    return refresh();
  }

  /// API-10.4. Callers that ask while a refresh runs share its answer. Null when the session is
  /// gone: nothing stored, or the API refused the token.
  Future<String?> refresh() =>
      _inFlightRefresh ??= _exclusively(_refreshLocked).whenComplete(() => _inFlightRefresh = null);

  /// API-10.5, then the session is forgotten here even if the API can't be reached. It then stays
  /// valid on the server until it expires (the web's follow-up for security-privacy, ST-013).
  Future<void> signOut() => _exclusively(() async {
    try {
      final token = await _accessTokenLocked();
      if (token != null) await _send('/v1/auth/logout', headers: _bearer(token));
    } on ApiProblem {
      // Already signed out on the server, or unreachable: the local sign-out below still happens.
    } finally {
      await _forgetLocked();
    }
  });

  bool _isFresh(_Access access) =>
      access.expiresAt.difference(ref.read(clockProvider)()) > _earlyRefresh;

  /// [accessToken] for work that holds the lock: the public one would wait for the lock itself.
  Future<String?> _accessTokenLocked() async {
    final access = _access;
    if (access != null && _isFresh(access)) return access.token;
    return _refreshLocked();
  }

  Future<String?> _refreshLocked() async {
    final refreshToken = await _store.readRefreshToken();
    if (refreshToken == null) {
      await _forgetLocked();
      return null;
    }
    try {
      final answer = await _send('/v1/auth/token/refresh', data: {'refreshToken': refreshToken});
      final signedIn = _read(answer, _SignedIn.fromJson);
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
  /// one the API has already replaced.
  Future<void> _adoptLocked(_SignedIn signedIn) async {
    // Another user's session replaces this one: the results kept for the last one go first, so an
    // app ended in between can't show them under the new session (ST-036 S-4).
    if (state case SignedInSession(:final user) when user.id != signedIn.user.id) {
      await ref.read(lastResultsProvider).forgetAccountResults();
    }
    await _store.writeRefreshToken(signedIn.refreshToken);
    _access = signedIn.access;
    state = SignedInSession(signedIn.user);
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

  Future<Response<Object?>> _withToken(String method, String path, {Object? data}) async {
    final token = await accessToken();
    if (token == null) throw const ApiProblem(_unauthorizedStatus, 'unauthenticated');
    return _send(path, method: method, data: data, headers: _bearer(token));
  }

  static Map<String, String> _bearer(String token) => {'Authorization': 'Bearer $token'};

  /// One API call, or an [ApiProblem].
  Future<Response<Object?>> _send(
    String path, {
    String method = 'POST',
    Object? data,
    Map<String, String>? headers,
  }) async {
    try {
      return await _api.request<Object?>(
        path,
        data: data,
        options: Options(method: method, headers: headers),
      );
    } on DioException catch (error) {
      throw ApiProblem.fromDio(error);
    }
  }

  /// [answer]'s JSON object as [read] reads it. Any other body (a web page from a proxy or CDN,
  /// an empty one, a field missing, renamed or of another type) is an [ApiProblem] too, so the
  /// callers that handle [Exception]s handle it: a [TypeError] would pass them by (CS-17).
  ///
  /// A field the app can't read is also reported, so a changed API shows up. A body that is not a
  /// JSON object at all is not: it is nearly always something in the way (a proxy's page, an empty
  /// body), and there is no field to name.
  static T _read<T>(Response<Object?> answer, T Function(Map<String, dynamic> json) read) {
    final body = answer.data;
    if (body is! Map<String, dynamic>) throw _unexpected(answer);
    try {
      return read(body);
    } on TypeError catch (error, stack) {
      _reportUnreadable(answer, error, stack);
      throw _unexpected(answer);
    } on FormatException catch (error, stack) {
      // Without its source: the text that didn't parse came from the body, which can hold tokens.
      _reportUnreadable(answer, FormatException(error.message), stack);
      throw _unexpected(answer);
    }
  }

  static void _reportUnreadable(Response<Object?> answer, Object error, StackTrace stack) =>
      reportError(error, stack, 'while reading ${answer.requestOptions.path}');

  // A response Dio hands back always has its status, so the `!` can't fail (a `??` here would be a
  // branch no test can reach).
  static ApiProblem _unexpected(Response<Object?> answer) =>
      ApiProblem(answer.statusCode!, ApiProblem.unknown.code);
}

final sessionProvider = NotifierProvider<SessionNotifier, Session>(SessionNotifier.new);
