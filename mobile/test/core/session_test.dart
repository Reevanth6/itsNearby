import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/session.dart';

import '../support/identity_api.dart';
import '../support/test_app.dart';

void main() {
  late DateTime now;
  late FakeIdentityApi api;
  late FakeSessionStore store;
  late ProviderContainer container;

  setUp(() {
    now = DateTime.utc(2026, 12, 6, 10);
    api = FakeIdentityApi(() => now);
    store = FakeSessionStore();
    container = testContainer(api.adapter, store: store, clock: () => now);
    addTearDown(container.dispose);
  });

  SessionNotifier session() => container.read(sessionProvider.notifier);
  Session state() => container.read(sessionProvider);
  List<String> paths() => [for (final request in api.requests) request.path];

  /// Holds [path]'s answer until the returned completer completes.
  Completer<void> holdAnswer(String path, Object? answer) {
    final gate = Completer<void>();
    api.answers[path] = (_) async {
      await gate.future;
      return answer;
    };
    return gate;
  }

  group('at app start (ID-02)', () {
    test('without a stored session the app is a guest, without calling the API', () async {
      expect(state(), isA<UnknownSession>());

      await session().restore();

      expect(state(), isA<GuestSession>());
      expect(api.requests, isEmpty);
    });

    test('a stored session comes back, and the rotated token replaces the old one', () async {
      store.refreshToken = 'refresh-0';

      await session().restore();

      final signedIn = state() as SignedInSession;
      expect(signedIn.user.phoneMasked, '+91XXXXXX0001');
      expect(api.requestsTo('/v1/auth/token/refresh').single.data, {'refreshToken': 'refresh-0'});
      expect(store.refreshToken, 'refresh-1');
    });

    test('restore runs once however often it is asked', () async {
      store.refreshToken = 'refresh-0';

      await Future.wait([session().restore(), session().restore()]);
      await session().restore();

      expect(api.requestsTo('/v1/auth/token/refresh'), hasLength(1));
    });

    test('a dead stored session (401) is forgotten', () async {
      store.refreshToken = 'refresh-0';
      api.answers['/v1/auth/token/refresh'] = (_) => problem(401, 'unauthenticated');

      await session().restore();

      expect(state(), isA<GuestSession>());
      expect(store.refreshToken, isNull);
    });

    test(
      'an unreachable API shows the guest view and keeps the token for the next start',
      () async {
        final reported = collectReportedErrors();
        store.refreshToken = 'refresh-0';
        api.answers['/v1/auth/token/refresh'] = (_) => problem(503, 'dependency_unavailable');

        await session().restore();

        expect(state(), isA<GuestSession>());
        expect(store.refreshToken, 'refresh-0');
        expect(reported, isEmpty, reason: 'the API has its own telemetry');
      },
    );

    test('a storage failure also ends in the guest view rather than waiting for good', () async {
      final reported = collectReportedErrors();
      store.failure = PlatformException(code: 'keystore');

      await session().restore();

      expect(state(), isA<GuestSession>());
      expect(reported.single.exception, isA<PlatformException>(), reason: 'it fails every start');
    });

    test('a sign-in that finishes while the start-up check fails keeps the new session', () async {
      store.refreshToken = 'refresh-0';
      final gate = holdAnswer('/v1/auth/token/refresh', problem(503, 'dependency_unavailable'));
      final restoring = session().restore();

      final verifying = session().signInWithCode('challenge-1', '123456');
      gate.complete();
      await Future.wait([restoring, verifying]);

      expect(state(), isA<SignedInSession>());
    });
  });

  group('sign-in requests (API-10.1 to 10.3)', () {
    test(
      'a code is asked for +91 and the number, in the screen language, from this device',
      () async {
        final challenge = await session().startChallenge(testMobile, 'kn');

        final request = api.requestsTo('/v1/auth/otp/challenges').single;
        expect(request.data, {'phone': '+919999900001', 'purpose': 'LOGIN', 'locale': 'kn'});
        expect(request.headers['X-Device-Id'], 'device-1');
        expect(challenge.challengeId, 'challenge-1');
        expect(challenge.maskedPhone, '+91XXXXXX0001');
        expect(challenge.resendAvailableAt, now.add(const Duration(seconds: 30)));
      },
    );

    test('a resend asks for the message language and gives the next resend time', () async {
      final nextResend = await session().resendChallenge('challenge/1', 'kn');

      final request = api.requests.single;
      expect(request.path, '/v1/auth/otp/challenges/challenge%2F1/resend');
      expect(request.headers['Accept-Language'], 'kn');
      expect(nextResend, now.add(const Duration(seconds: 30)));
    });

    test('a code that works signs in as an Android client and stores the refresh token', () async {
      await session().verifyCode('challenge-1', '123456');

      final request = api.requestsTo('/v1/auth/otp/verify').single;
      expect(request.data, {
        'challengeId': 'challenge-1',
        'code': '123456',
        'deviceId': 'device-1',
        'clientType': 'ANDROID',
      });
      expect(request.headers['X-Device-Id'], 'device-1');
      expect(state(), isA<ConsentsMissingSession>(), reason: 'until they are recorded (ID-02.0)');
      expect(store.refreshToken, 'refresh-1');
    });

    test('on iOS the client type is IOS', () async {
      debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
      addTearDown(() => debugDefaultTargetPlatformOverride = null);

      await session().verifyCode('challenge-1', '123456');

      expect((api.requests.single.data as Map<String, Object?>)['clientType'], 'IOS');
    });

    test('a wrong code is an API problem and leaves the app a guest', () async {
      await session().restore();
      api.answers['/v1/auth/otp/verify'] = (_) => problem(401, 'otp_invalid');

      await expectLater(
        session().verifyCode('challenge-1', '000000'),
        throwsA(isA<ApiProblem>().having((problem) => problem.code, 'code', 'otp_invalid')),
      );
      expect(state(), isA<GuestSession>());
    });
  });

  group('an answer of another shape is an API problem, never a crash (CS-17)', () {
    const page = FakeResponse.page(200, '<html><body>Please wait</body></html>');
    final isUnexpected = isA<ApiProblem>()
        .having((problem) => problem.status, 'status', 200)
        .having((problem) => problem.code, 'code', 'unknown');
    late List<FlutterErrorDetails> reported;

    setUp(() => reported = collectReportedErrors());

    test('a web page instead of the refresh answer leaves the guest view at start', () async {
      store.refreshToken = 'refresh-0';
      api.answers['/v1/auth/token/refresh'] = (_) => page;

      await session().restore();

      expect(state(), isA<GuestSession>());
      expect(store.refreshToken, 'refresh-0', reason: 'not a 401: the next start tries again');
      expect(reported, isEmpty);
    });

    test('a web page instead of a challenge', () async {
      api.answers['/v1/auth/otp/challenges'] = (_) => page;

      await expectLater(session().startChallenge(testMobile, 'en'), throwsA(isUnexpected));
      expect(reported, isEmpty, reason: "a proxy's page is not a change in the API");
    });

    test('a field missing', () async {
      api.answers['/v1/auth/otp/verify'] = (_) => {'accessToken': 'access-1'};

      await expectLater(session().verifyCode('challenge-1', '123456'), throwsA(isUnexpected));
      expect(state(), isA<UnknownSession>());
      expect(store.refreshToken, isNull);
      expect(reported.single.exception, isA<TypeError>(), reason: 'a changed API shows up');
      expect(reported.single.context.toString(), contains('/v1/auth/otp/verify'));
      expect(reported.single.context.toString(), isNot(contains('access-1')));
    });

    test('a time that does not parse', () async {
      api.answers['/v1/auth/otp/challenges/challenge-1/resend'] = (_) => {
        'resendAvailableAt': 'soon',
      };

      await expectLater(session().resendChallenge('challenge-1', 'en'), throwsA(isUnexpected));
      expect(reported.single.exception, isA<FormatException>());
      expect('${reported.single.exception}', isNot(contains('soon')), reason: 'from the body');
    });

    test('a list instead of the consents object', () async {
      await session().verifyCode('challenge-1', '123456');
      api.answers['/v1/me/consents'] = (_) => <Object>[];

      await expectLater(session().recordRequiredConsents(), throwsA(isUnexpected));
      expect(reported, isEmpty, reason: 'not a JSON object: nothing to name');
    });
  });

  group('consents (API-10.9, ID-02.0)', () {
    test(
      'only the required consents the account is missing are recorded, at their versions',
      () async {
        await session().verifyCode('challenge-1', '123456');
        api.missingConsents = ['PRIVACY', 'MARKETING'];

        await session().recordRequiredConsents();

        final saved = api.requestsTo('/v1/me/consents').last;
        expect(saved.method, 'PUT');
        expect(saved.headers['Authorization'], 'Bearer access-for-refresh-1');
        expect(saved.data, {
          'consents': [
            {'type': 'PRIVACY', 'granted': true, 'policyVersion': '2026-11'},
          ],
        });
      },
    );

    test('a returning user on the current versions records nothing', () async {
      await session().verifyCode('challenge-1', '123456');
      api.missingConsents = [];

      await session().recordRequiredConsents();

      expect(api.requestsTo('/v1/me/consents').single.method, 'GET');
      expect(state(), isA<SignedInSession>());
    });

    test('without a session they can\'t be recorded', () async {
      await expectLater(
        session().recordRequiredConsents(),
        throwsA(isA<ApiProblem>().having((problem) => problem.status, 'status', 401)),
      );
    });
  });

  group('the access token (DEC-009)', () {
    test('a fresh token is used without calling the API', () async {
      await session().verifyCode('challenge-1', '123456');

      expect(await session().accessToken(), 'access-for-refresh-1');
      expect(paths(), ['/v1/auth/otp/verify']);
    });

    test('a token about to expire is refreshed first, 30 s early', () async {
      await session().verifyCode('challenge-1', '123456');

      now = now.add(const Duration(minutes: 14, seconds: 29));
      expect(await session().accessToken(), 'access-for-refresh-1');

      now = now.add(const Duration(seconds: 1));
      expect(await session().accessToken(), 'access-for-refresh-2');
      expect(store.refreshToken, 'refresh-2');
    });

    test(
      'callers that ask at the same time share one refresh (reuse would revoke the family)',
      () async {
        store.refreshToken = 'refresh-0';

        final tokens = await Future.wait([
          session().accessToken(),
          session().accessToken(),
          session().refresh(),
        ]);

        expect(tokens, everyElement('access-for-refresh-1'));
        expect(api.requestsTo('/v1/auth/token/refresh'), hasLength(1));
      },
    );

    test('a refresh that fails for another reason keeps the session to try again', () async {
      await session().signInWithCode('challenge-1', '123456');
      now = now.add(const Duration(minutes: 15));
      api.answers['/v1/auth/token/refresh'] = (_) => problem(500, 'internal');

      await expectLater(session().accessToken(), throwsA(isA<ApiProblem>()));
      expect(state(), isA<SignedInSession>());
      expect(store.refreshToken, 'refresh-1');
    });
  });

  group('sign-out (API-10.5)', () {
    test('ends the session on the API, then here', () async {
      await session().verifyCode('challenge-1', '123456');

      await session().signOut();

      final logout = api.requestsTo('/v1/auth/logout').single;
      expect(logout.headers['Authorization'], 'Bearer access-for-refresh-1');
      expect(logout.data, isNull);
      expect(state(), isA<GuestSession>());
      expect(store.refreshToken, isNull);
    });

    test('still signs out here when the API can\'t be reached', () async {
      await session().verifyCode('challenge-1', '123456');
      api.answers['/v1/auth/logout'] = (request) =>
          throw DioException.connectionError(requestOptions: request, reason: 'refused');

      await session().signOut();

      expect(state(), isA<GuestSession>());
      expect(store.refreshToken, isNull);
    });

    test('with an expired token, refreshes first so the API can end the session', () async {
      await session().verifyCode('challenge-1', '123456');
      now = now.add(const Duration(hours: 1));

      await session().signOut();

      expect(paths(), ['/v1/auth/otp/verify', '/v1/auth/token/refresh', '/v1/auth/logout']);
      expect(
        api.requestsTo('/v1/auth/logout').single.headers['Authorization'],
        'Bearer access-for-refresh-2',
      );
    });

    test('with a dead session, only forgets it here', () async {
      store.refreshToken = 'refresh-0';
      api.answers['/v1/auth/token/refresh'] = (_) => problem(401, 'unauthenticated');

      await session().signOut();

      expect(paths(), ['/v1/auth/token/refresh']);
      expect(state(), isA<GuestSession>());
    });

    test("a token the Keystore can't delete leaves the session shown, to sign out again", () async {
      await session().signInWithCode('challenge-1', '123456');
      store.failure = PlatformException(code: 'keystore');

      await expectLater(session().signOut(), throwsA(isA<PlatformException>()));
      expect(state(), isA<SignedInSession>(), reason: 'a guest view would hide a stored session');

      store.failure = null;
      await session().signOut();
      expect(state(), isA<GuestSession>());
      expect(store.refreshToken, isNull);
    });

    test('is not undone by a refresh that finishes after it', () async {
      await session().verifyCode('challenge-1', '123456');
      now = now.add(const Duration(hours: 1));
      final gate = holdAnswer('/v1/auth/token/refresh', api.signedIn('refresh-late'));
      final refreshing = session().refresh();

      final signingOut = session().signOut();
      gate.complete();
      await Future.wait([refreshing, signingOut]);

      expect(state(), isA<GuestSession>());
      expect(store.refreshToken, isNull);
    });
  });
}
