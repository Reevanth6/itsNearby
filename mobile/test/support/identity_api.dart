import 'dart:async';
import 'dart:io' show HttpDate;

import 'package:dio/dio.dart';
import 'package:itsnearby/core/session.dart';

import 'test_app.dart';

/// A test mobile number in the fake range the web's tests use (ST-013).
const testMobile = '9999900001';

/// What the sign-in sheet does: a code that works, then the consents it needs (ID-02.0).
extension SignInForTests on SessionNotifier {
  Future<void> signInWithCode(String challengeId, String code) async {
    await verifyCode(challengeId, code);
    await recordRequiredConsents();
  }
}

/// Answers the Identity API (API-10.1 to 10.5, 10.9) like the real one, for sign-in tests. Put a
/// path in [answers] to answer it differently: a problem, or an answer held back. Other paths get
/// an empty list, as the home's requests expect.
class FakeIdentityApi {
  FakeIdentityApi(this.now);

  /// The tests' clock; expiry times are relative to it.
  final DateTime Function() now;

  final answers = <String, FutureOr<Object?> Function(RequestOptions request)>{};
  var hasProviderAccess = false;
  var hasProviderOnboarding = false;

  /// The account the next sign-in or refresh answers with.
  var userId = 'user-1';

  /// The consents the account lacks, when a test sets them. Otherwise as the real API answers the
  /// tests' account: every required one after a code sign-in until they are recorded (a new
  /// account), and none for a session restored from the store, which was completed before.
  List<String>? missingConsents;
  var _isAwaitingConsents = false;
  var accessLifetime = const Duration(minutes: 15);

  /// The API's own clock, when it differs from the phone's: token answers then carry its `Date`
  /// header and an expiry on its clock (design ST-043 §2.2). Null: no `Date`, the phone's time.
  DateTime Function()? serverNow;
  var _sessions = 0;
  var _challenges = 0;

  late final adapter = FakeHttpAdapter(respond: _answer);

  List<RequestOptions> get requests => adapter.requests;

  /// The requests to [path], in order.
  List<RequestOptions> requestsTo(String path) => [
    for (final request in requests)
      if (request.path == path) request,
  ];

  FutureOr<Object?> _answer(RequestOptions request) {
    final custom = answers[request.path];
    if (custom != null) return custom(request);
    return switch (request.path) {
      '/v1/auth/otp/challenges' => challenge('challenge-${++_challenges}'),
      final path when path.endsWith('/resend') => {'resendAvailableAt': _in(seconds: 30)},
      '/v1/auth/otp/verify' => _verified(),
      '/v1/auth/token/refresh' => _tokenAnswer(signedIn('refresh-${++_sessions}')),
      '/v1/me/consents' when request.method == 'GET' => {
        'missing': missingConsents ?? (_isAwaitingConsents ? requiredConsents : const <String>[]),
        'currentVersions': {for (final type in requiredConsents) type: '2026-11'},
      },
      '/v1/me/consents' => _consentsRecorded(),
      '/v1/auth/logout' => const FakeResponse(204),
      _ => {'items': <Object>[]},
    };
  }

  Object? _tokenAnswer(Map<String, Object?> body) {
    final serverTime = serverNow?.call();
    if (serverTime == null) return body;
    return FakeResponse(200, body, {
      'date': [HttpDate.format(serverTime)],
    });
  }

  Object? _verified() {
    _isAwaitingConsents = true;
    return _tokenAnswer(signedIn('refresh-${++_sessions}'));
  }

  FakeResponse _consentsRecorded() {
    _isAwaitingConsents = false;
    return const FakeResponse(204);
  }

  /// API-10.1's 202 answer: resend after 30 s, expiry after 5 min.
  Map<String, Object?> challenge(String challengeId) => {
    'challengeId': challengeId,
    'expiresAt': _in(seconds: 300),
    'resendAvailableAt': _in(seconds: 30),
    'maskedPhone': '+91XXXXXX0001',
  };

  /// API-10.3 and API-10.4's answer for a mobile client.
  Map<String, Object?> signedIn(String refreshToken) => {
    'accessToken': 'access-for-$refreshToken',
    'accessExpiresAt': (serverNow ?? now)().add(accessLifetime).toIso8601String(),
    'refreshToken': refreshToken,
    'refreshExpiresAt': _in(seconds: 30 * 24 * 3600),
    'user': {
      'id': userId,
      'phoneMasked': '+91XXXXXX0001',
      'displayName': null,
      'preferredLocale': 'en',
      'roles': <Object>[],
      'hasProviderAccess': hasProviderAccess,
      'hasProviderOnboarding': hasProviderOnboarding,
    },
    'isNewUser': false,
  };

  String _in({required int seconds}) => now().add(Duration(seconds: seconds)).toIso8601String();
}
