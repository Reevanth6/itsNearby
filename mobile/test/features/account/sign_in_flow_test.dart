import 'dart:async';

import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/account/sign_in_flow.dart';
import 'package:itsnearby/features/account/sign_in_notice.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';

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

  SignInFlow newFlow() => SignInFlow(container.read(sessionProvider.notifier), () => now)
    ..setAcceptsLegal(true)
    ..setIsAdult(true);

  /// A flow on the code step, closed after the test.
  Future<SignInFlow> onCodeStep() async {
    final flow = newFlow();
    addTearDown(flow.dispose);
    await flow.send(testMobile, 'en');
    return flow;
  }

  group('which request may go (03 §4.3)', () {
    test('Send code, until a 429 asks it to wait', () async {
      final flow = newFlow();
      addTearDown(flow.dispose);
      expect(flow.canSend, isTrue);
      api.answers['/v1/auth/otp/challenges'] = (_) =>
          problem(429, 'rate_limited', retryAfterSeconds: 20);

      await flow.send(testMobile, 'en');

      expect(flow.canSend, isFalse);
      now = now.add(const Duration(seconds: 20));
      expect(flow.canSend, isTrue);
    });

    test('Resend code after the wait the challenge gave, counted down', () async {
      final flow = await onCodeStep();

      expect((flow.resendWaitSeconds, flow.canResend), (30, false));
      now = now.add(const Duration(seconds: 29, milliseconds: 500));
      expect((flow.resendWaitSeconds, flow.canResend), (1, false));
      now = now.add(const Duration(milliseconds: 500));
      expect((flow.resendWaitSeconds, flow.canResend), (0, true));
    });

    test('Verify, until a 429 asks it to wait', () async {
      final flow = await onCodeStep();
      expect(flow.canVerify, isTrue);
      api.answers['/v1/auth/otp/verify'] = (_) =>
          problem(429, 'rate_limited', retryAfterSeconds: 15);

      await flow.verify('123456');

      expect(flow.canVerify, isFalse);
      now = now.add(const Duration(seconds: 15));
      expect(flow.canVerify, isTrue);
    });

    test('nothing while a request runs', () async {
      final flow = await onCodeStep();
      now = now.add(const Duration(seconds: 30));
      final gate = Completer<void>();
      api.answers['/v1/auth/otp/challenges/challenge-1/resend'] = (_) async {
        await gate.future;
        return {'resendAvailableAt': now.add(const Duration(seconds: 30)).toIso8601String()};
      };
      expect((flow.canSend, flow.canVerify, flow.canResend), (true, true, true));

      final resending = flow.resend('en');

      expect((flow.canSend, flow.canVerify, flow.canResend), (false, false, false));
      gate.complete();
      await resending;
      expect((flow.canVerify, flow.resendWaitSeconds), (true, 30));
    });

    test("a spent code can't be checked; a new code waits on the send limits instead", () async {
      final flow = await onCodeStep();
      api.answers['/v1/auth/otp/verify'] = (_) => problem(410, 'otp_expired');

      await flow.verify('123456');

      expect(flow.isSpent, isTrue);
      expect(flow.canVerify, isFalse);
      expect((flow.resendWaitSeconds, flow.canResend), (0, true), reason: 'not the 30 s resend');
    });

    test("after a code that worked, a spent challenge doesn't stop the consents retry", () async {
      final flow = newFlow();
      addTearDown(() async {
        flow.dispose();
        await pumpEventQueue();
      });
      await flow.send(testMobile, 'en');
      api.answers['/v1/me/consents'] = (_) => problem(404, 'not_found');

      await flow.verify('123456');

      expect((flow.isVerified, flow.isSpent, flow.canVerify), (true, true, true));
    });
  });

  test('a web page instead of an answer shows the generic error, not a crash (CS-17)', () async {
    final reported = collectReportedErrors();
    api.answers['/v1/auth/otp/challenges'] = (_) => const FakeResponse.page(200, '<html></html>');
    final flow = newFlow();
    addTearDown(flow.dispose);

    await flow.send(testMobile, 'en');

    expect(flow.notice?.message, NoticeMessage.generic);
    expect(flow.isBusy, isFalse);
    expect(flow.challenge, isNull);
    expect(reported, isEmpty, reason: 'an API problem, not a broken phone');
  });

  test('a flow closed while its request is in flight ends quietly (CS-41)', () async {
    final gate = Completer<void>();
    api.answers['/v1/auth/otp/challenges'] = (_) async {
      await gate.future;
      return api.challenge('challenge-1');
    };
    final flow = newFlow();
    final sending = flow.send(testMobile, 'en');

    flow.dispose();
    gate.complete();

    await expectLater(sending, completes);
  });

  test('a storage failure while signing in shows the generic error, and is reported', () async {
    final reported = collectReportedErrors();
    final flow = newFlow();
    addTearDown(flow.dispose);
    await flow.send(testMobile, 'en');
    store.failure = PlatformException(code: 'keystore');

    await flow.verify('123456');

    expect(flow.notice?.message, NoticeMessage.generic);
    expect(flow.isSignedIn, isFalse);
    expect(reported.single.exception, isA<PlatformException>());
    expect(reported.single.context.toString(), contains('verify'));
  });

  test('a refused sign-out on Change number keeps the session, and says where it failed', () async {
    final reported = collectReportedErrors();
    final flow = newFlow();
    addTearDown(() async {
      store.failure = null;
      flow.dispose();
      await pumpEventQueue();
    });
    await flow.send(testMobile, 'en');
    api.answers['/v1/me/consents'] = (_) => problem(503, 'dependency_unavailable');
    await flow.verify('123456');
    store.failure = PlatformException(code: 'keystore');

    await flow.changeNumber();

    expect(flow.notice?.message, NoticeMessage.generic);
    expect((flow.isVerified, flow.challenge?.challengeId), (true, 'challenge-1'));
    expect(reported.single.context.toString(), 'while changing the number');
  });

  test('a sign-out that fails after leaving is reported, and the session stays shown', () async {
    final reported = collectReportedErrors();
    final flow = newFlow();
    await flow.send(testMobile, 'en');
    api.answers['/v1/me/consents'] = (_) => problem(503, 'dependency_unavailable');
    await flow.verify('123456');
    store.failure = PlatformException(code: 'keystore');

    flow.dispose();
    await pumpEventQueue();

    expect(api.requestsTo('/v1/auth/logout'), hasLength(1));
    expect(reported.single.exception, isA<PlatformException>());
    expect(container.read(sessionProvider), isA<ConsentsMissingSession>());
  });

  test('leaving before a code worked signs nobody out', () async {
    final flow = newFlow();
    await flow.send(testMobile, 'en');

    flow.dispose();
    await pumpEventQueue();

    expect(api.requestsTo('/v1/auth/logout'), isEmpty);
  });
}
