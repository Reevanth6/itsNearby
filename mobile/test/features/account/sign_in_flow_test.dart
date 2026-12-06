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
  late FakeIdentityApi api;
  late FakeSessionStore store;
  late ProviderContainer container;

  setUp(() {
    api = FakeIdentityApi(DateTime.now);
    store = FakeSessionStore();
    container = testContainer(api.adapter, store: store);
    addTearDown(container.dispose);
  });

  SignInFlow newFlow() => SignInFlow(container.read(sessionProvider.notifier), DateTime.now)
    ..setAcceptsLegal(true)
    ..setIsAdult(true);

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

  test('a storage failure while signing in shows the generic error', () async {
    final flow = newFlow();
    addTearDown(flow.dispose);
    await flow.send(testMobile, 'en');
    store.failure = PlatformException(code: 'keystore');

    await flow.verify('123456');

    expect(flow.notice?.message, NoticeMessage.generic);
    expect(flow.isSignedIn, isFalse);
  });

  test('leaving before a code worked signs nobody out', () async {
    final flow = newFlow();
    await flow.send(testMobile, 'en');

    flow.dispose();
    await pumpEventQueue();

    expect(api.requestsTo('/v1/auth/logout'), isEmpty);
  });
}
