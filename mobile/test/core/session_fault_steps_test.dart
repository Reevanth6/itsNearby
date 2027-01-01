import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/faults/fault_reporter.dart';
import 'package:itsnearby/core/faults/fault_steps.dart';
import 'package:itsnearby/core/session.dart';

import '../support/faults.dart';
import '../support/identity_api.dart';
import '../support/test_app.dart';

// ST-088 security M-5: a fault report never holds what the account before did, nor leads to its
// calls.

void main() {
  late FakeIdentityApi api;
  late ReporterHarness harness;
  late ProviderContainer container;

  setUp(() async {
    final now = DateTime.utc(2026, 12, 20, 6, 30);
    api = FakeIdentityApi(() => now);
    harness = ReporterHarness();
    container = testContainer(
      api.adapter,
      clock: () => now,
      overrides: [faultReporterProvider.overrideWithValue(harness.reporter)],
    );
    addTearDown(container.dispose);
    await container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456');
    final steps = harness.reporter.steps;
    steps.called(
      '/v1/me/consents',
      status: 500,
      session: steps.session,
      correlationId: correlationId,
    );
  });

  SessionNotifier session() => container.read(sessionProvider.notifier);

  test('a sign-out clears the steps and the failed call', () async {
    await session().signOut();

    expect(harness.reporter.steps.toJson(), isEmpty);
    expect(harness.reporter.steps.recentFailedCall, isNull);
  });

  test("so does another user's sign-in", () async {
    api.userId = 'user-2';
    await session().signInWithCode('challenge-2', '123456');

    expect(harness.reporter.steps.toJson(), isEmpty);
    expect(harness.reporter.steps.recentFailedCall, isNull);
  });

  test('a call sent just before a sign-out adds nothing after it (M-15)', () async {
    final steps = harness.reporter.steps;
    // The sign-out falls between the call's sending and Dio's turn for the reporter.
    container.read(dioProvider).interceptors.addAll([
      InterceptorsWrapper(
        onRequest: (options, handler) {
          steps.forget();
          handler.next(options);
        },
      ),
      FaultCallInterceptor(steps),
    ]);
    api.answers['/v1/me/consents'] = (_) => const FakeResponse(500, null, {
      'X-Correlation-Id': [correlationId],
    });

    await expectLater(session().sendSignedIn('GET', '/v1/me/consents'), throwsA(isA<ApiProblem>()));

    expect(steps.toJson(), isEmpty);
    expect(steps.recentFailedCall, isNull);
  });

  test("the same user's refresh keeps them", () async {
    await session().refresh();

    expect(harness.reporter.steps.recentFailedCall, correlationId);
  });
}
