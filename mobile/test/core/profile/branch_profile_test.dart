import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/profile/branch_profile.dart';
import 'package:itsnearby/core/session.dart';

import '../../support/branch_profile.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';

/// Design ST-043 §3 and architect §9 (API-21.1, API-21.0, CS-41, security S-1): the profile read as
/// a guest or with the session, read again when who reads changes, and cancelled when unused.
void main() {
  late DateTime now;
  late FakeIdentityApi api;
  late FakeSessionStore store;
  late ProviderContainer container;
  const query = (branchId: branchId, languageCode: 'kn');
  const path = '/v1/branches/$branchId';

  setUp(() {
    now = DateTime.utc(2026, 12, 15, 10);
    api = FakeIdentityApi(() => now);
    api.answers[path] = (request) => request.headers['Authorization'] == null
        ? branchAnswer()
        : branchAnswer(changes: signedInChanges);
    store = FakeSessionStore();
    container = testContainer(api.adapter, store: store, clock: () => now);
    addTearDown(container.dispose);
  });

  /// The profile as the screen would read it: kept while [read] runs.
  Future<PublicBranch> read() {
    final subscription = container.listen(branchProfileProvider(query), (_, _) {});
    addTearDown(subscription.close);
    return container.read(branchProfileProvider(query).future);
  }

  List<RequestOptions> reads() => api.requestsTo(path);

  test('a guest reads without a token, in the app language', () async {
    await container.read(sessionProvider.notifier).restore();

    final branch = await read();

    expect(branch.isContactAvailable, isFalse);
    expect(reads().single.headers['Authorization'], isNull);
    expect(reads().single.queryParameters, {'lang': 'kn'});
  });

  test('a signed-in user reads with the session and gets the contacts', () async {
    store.refreshToken = 'refresh-0';
    await container.read(sessionProvider.notifier).restore();

    final branch = await read();

    expect(branch.contacts, hasLength(2));
    expect(reads().single.headers['Authorization'], 'Bearer access-for-refresh-1');
    expect(reads().single.queryParameters, {'lang': 'kn'});
  });

  test('a session missing consents reads as a guest', () async {
    store.refreshToken = 'refresh-0';
    api.missingConsents = ['TERMS'];
    await container.read(sessionProvider.notifier).restore();

    await read();

    expect(reads().single.headers['Authorization'], isNull);
  });

  test('reads again after a sign-in and a sign-out, never on a token refresh', () async {
    await container.read(sessionProvider.notifier).restore();
    final values = <AsyncValue<PublicBranch>>[];
    final subscription = container.listen(
      branchProfileProvider(query),
      (_, next) => values.add(next),
      fireImmediately: true,
    );
    addTearDown(subscription.close);
    await container.read(branchProfileProvider(query).future);
    final session = container.read(sessionProvider.notifier);

    await session.signInWithCode('challenge-1', '123456');
    final signedIn = await container.read(branchProfileProvider(query).future);
    await session.refresh();
    await pumpEventQueue();
    await session.signOut();
    final signedOut = await container.read(branchProfileProvider(query).future);

    expect(signedIn.contacts, hasLength(2));
    expect(signedOut.contacts, isEmpty);
    expect(
      [for (final request in reads()) request.headers['Authorization'] != null],
      [false, true, false],
    );
    // While reading again the last answer is only the previous value: the screen shows loading.
    expect(values.where((value) => value.isLoading && value.hasValue), isNotEmpty);
  });

  test('a branch that is not public is a 404', () async {
    api.answers[path] = (_) => problem(404, 'not_found');

    await expectLater(
      read(),
      throwsA(isA<ApiProblem>().having((problem) => problem.status, 'status', 404)),
    );
  });

  test('an answer of another shape is a problem, reported by field', () async {
    final reported = collectReportedErrors();
    api.answers[path] = (_) => branchAnswer(changes: const {'locationType': 'MOBILE'});

    await expectLater(
      read(),
      throwsA(isA<ApiProblem>().having((problem) => problem.code, 'code', 'unknown')),
    );
    expect('${reported.single.exception}', contains('PublicBranch.locationType'));
  });

  test('no connection is a network problem', () async {
    api.answers[path] = (request) =>
        throw DioException.connectionError(requestOptions: request, reason: 'offline');

    await expectLater(read(), throwsA(ApiProblem.network));
  });

  test('a read nothing shows any more is cancelled (architect §9, CS-41)', () async {
    final held = Completer<Object?>();
    CancelToken? cancelToken;
    api.answers[path] = (request) {
      cancelToken = request.cancelToken;
      return held.future;
    };
    final subscription = container.listen(branchProfileProvider(query), (_, _) {});
    await pumpEventQueue();

    subscription.close();
    await pumpEventQueue();

    expect(cancelToken?.isCancelled, isTrue);
    held.complete(branchAnswer());
  });
}
