import 'dart:async';

import 'package:dio/dio.dart';
import 'package:itsnearby/core/session.dart';

import 'test_app.dart';

/// A test mobile number in the fake range the web's tests use (ST-013).
const testMobile = '9999900001';

/// Answers the Identity API (API-10.1 to 10.5, 10.9) like the real one, for sign-in tests. Put a
/// path in [answers] to answer it differently: a problem, or an answer held back. Other paths get
/// an empty list, as the home's requests expect.
class FakeIdentityApi {
  FakeIdentityApi(this.now);

  /// The tests' clock; expiry times are relative to it.
  final DateTime Function() now;

  final answers = <String, FutureOr<Object?> Function(RequestOptions request)>{};
  var hasProviderAccess = false;

  /// The account the next sign-in or refresh answers with.
  var userId = 'user-1';
  var missingConsents = List.of(requiredConsents);
  var accessLifetime = const Duration(minutes: 15);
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
      '/v1/auth/otp/verify' || '/v1/auth/token/refresh' => signedIn('refresh-${++_sessions}'),
      '/v1/me/consents' when request.method == 'GET' => {
        'missing': missingConsents,
        'currentVersions': {for (final type in requiredConsents) type: '2026-11'},
      },
      '/v1/auth/logout' || '/v1/me/consents' => const FakeResponse(204),
      _ => {'items': <Object>[]},
    };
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
    'accessExpiresAt': now().add(accessLifetime).toIso8601String(),
    'refreshToken': refreshToken,
    'refreshExpiresAt': _in(seconds: 30 * 24 * 3600),
    'user': {
      'id': userId,
      'phoneMasked': '+91XXXXXX0001',
      'displayName': null,
      'preferredLocale': 'en',
      'roles': <Object>[],
      'hasProviderAccess': hasProviderAccess,
    },
    'isNewUser': false,
  };

  String _in({required int seconds}) => now().add(Duration(seconds: seconds)).toIso8601String();
}
