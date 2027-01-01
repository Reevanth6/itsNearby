import 'dart:io' show HttpDate;

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:itsnearby/core/provider/provider_api.dart';
import 'package:itsnearby/core/session.dart';

import '../support/identity_api.dart';
import '../support/test_app.dart';

void main() {
  final phoneNow = DateTime.utc(2026, 12, 20, 6, 30);

  test('an answer says the API was reached, when, and how far the server clock is', () {
    final container = testContainer(FakeHttpAdapter(), clock: () => phoneNow);
    addTearDown(container.dispose);
    final reach = container.read(apiReachProvider.notifier);

    reach.unreachable();
    expect(container.read(apiReachProvider).isOffline, isTrue);

    reach.answered(HttpDate.format(phoneNow.add(const Duration(minutes: 5))));
    final state = container.read(apiReachProvider);
    expect(state.isOffline, isFalse);
    expect(state.answeredCount, 1);
    expect(state.lastAnsweredAt, phoneNow);
    expect(state.serverOffset, const Duration(minutes: 5));
    expect(container.read(serverClockProvider)(), phoneNow.add(const Duration(minutes: 5)));

    reach.unreachable();
    expect(container.read(apiReachProvider).serverOffset, const Duration(minutes: 5));
    expect(container.read(apiReachProvider).lastAnsweredAt, phoneNow);
    expect(container.read(apiReachProvider).answeredCount, 1);
  });

  test('a missing or broken Date keeps the last offset', () {
    final container = testContainer(FakeHttpAdapter(), clock: () => phoneNow);
    addTearDown(container.dispose);
    container.read(apiReachProvider.notifier)
      ..answered(HttpDate.format(phoneNow.subtract(const Duration(minutes: 2))))
      ..answered(null)
      ..answered('not a date');

    expect(container.read(apiReachProvider).serverOffset, const Duration(minutes: -2));
    expect(container.read(apiReachProvider).answeredCount, 3);
  });

  group('the session tells it about every call', () {
    late FakeIdentityApi api;

    setUp(() {
      api = FakeIdentityApi(() => phoneNow)
        ..serverNow = () => phoneNow.add(const Duration(minutes: 3));
    });

    test('an answer, a refusal and a call that reached nothing', () async {
      final container = testContainer(api.adapter, clock: () => phoneNow);
      addTearDown(container.dispose);
      await container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456');
      expect(container.read(apiReachProvider).serverOffset, const Duration(minutes: 3));
      final answered = container.read(apiReachProvider).answeredCount;

      api.answers['/v1/provider/businesses'] = (_) => problem(404, 'not_found');
      await expectLater(container.read(providerApiProvider).myBusinesses(), throwsException);
      expect(container.read(apiReachProvider).answeredCount, answered + 1);
      expect(container.read(apiReachProvider).isOffline, isFalse);

      api.answers['/v1/provider/businesses'] = (request) =>
          throw DioException.connectionError(requestOptions: request, reason: 'offline');
      await expectLater(container.read(providerApiProvider).myBusinesses(), throwsException);
      expect(container.read(apiReachProvider).isOffline, isTrue);

      api.answers['/v1/provider/businesses'] = (request) =>
          throw DioException(requestOptions: request, type: DioExceptionType.cancel);
      await expectLater(container.read(providerApiProvider).myBusinesses(), throwsException);
      expect(
        container.read(apiReachProvider).isOffline,
        isTrue,
        reason: 'a cancelled call says nothing of the connection',
      );
    });
  });
}
