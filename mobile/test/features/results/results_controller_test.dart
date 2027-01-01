import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/search/last_results.dart';
import 'package:itsnearby/core/search/results_query.dart';
import 'package:itsnearby/core/search/search_page.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/customer/results/results_controller.dart';

import '../../support/identity_api.dart';
import '../../support/last_results.dart';
import '../../support/test_app.dart';
import 'results_test_app.dart';

// The list's guards that a screen can't reach by its buttons (ST-036 design §4): one request at a
// time, no retry while waiting, one start.

const _key = SearchKey(
  query: ResultsQuery(text: 'bulb', origin: GeoPoint(12.935, 77.624)),
  languageCode: 'en',
  userId: null,
);

({ProviderContainer container, ResultsController controller, FakeHttpAdapter adapter}) _list(
  FutureOr<Object?> Function(dynamic request) answer,
) {
  final adapter = FakeHttpAdapter()..searchAnswer = answer;
  final container = testContainer(adapter);
  addTearDown(container.dispose);
  // Kept alive as the screen keeps it.
  container.listen(resultsProvider(_key), (_, _) {});
  return (
    container: container,
    controller: container.read(resultsProvider(_key).notifier),
    adapter: adapter,
  );
}

final _keptAt = DateTime.utc(2026, 12, 12, 10);

ResultsState _state(ProviderContainer container) => container.read(resultsProvider(_key));

void main() {
  test('starts once, however often it is asked', () async {
    final list = _list((_) => resultsPage([resultCard(1)]));

    list.controller
      ..start()
      ..start();
    await pumpEventQueue();

    expect(list.adapter.requests, hasLength(1));
    expect(_state(list.container).cards, hasLength(1));
  });

  test('asks no next page while the first loads, or when there is none', () async {
    final held = Completer<Object?>();
    final list = _list((_) => held.future);

    list.controller.start();
    list.controller.loadMore();
    await pumpEventQueue();
    expect(list.adapter.requests, hasLength(1));

    held.complete(resultsPage([resultCard(1)]));
    await pumpEventQueue();
    list.controller.loadMore();
    await pumpEventQueue();
    expect(list.adapter.requests, hasLength(1));
  });

  test(
    'Try again does nothing while a request runs that is not slow, or while a wait runs',
    () async {
      final held = Completer<Object?>();
      var asked = 0;
      final list = _list(
        (_) => ++asked == 1 ? held.future : problem(503, 'busy', retryAfterSeconds: 60),
      );

      list.controller.start();
      list.controller.retry();
      await pumpEventQueue();
      expect(list.adapter.requests, hasLength(1));

      held.complete(problem(503, 'busy', retryAfterSeconds: 60));
      await pumpEventQueue();
      expect(_state(list.container).status, ResultsStatus.busy);
      list.controller.retry();
      await pumpEventQueue();
      expect(list.adapter.requests, hasLength(1));
    },
  );

  test("a hand-over shows the guest's cards and asks for the next page at once", () async {
    final list = _list((_) => resultsPage([resultCard(3)], radiusKm: 50));
    final guestList = ResultsState(
      status: ResultsStatus.signInRequired,
      cards: searchPageOf(resultsPage(resultCards(1, 2)))!.cards,
      nextCursor: 'page-2',
    );

    list.controller.start(handOver: guestList);
    expect(_state(list.container).status, ResultsStatus.loadingMore);
    await pumpEventQueue();

    expect(list.adapter.requests.single.queryParameters['cursor'], 'page-2');
    expect(_state(list.container).cards.map((card) => card.title), ['Bulb 1', 'Bulb 2', 'Bulb 3']);
  });

  test("a signed-in list whose session has gone fails, and never searches as a guest", () async {
    const signedInKey = SearchKey(
      query: ResultsQuery(text: 'bulb', origin: GeoPoint(12.935, 77.624)),
      languageCode: 'en',
      userId: 'user-1',
    );
    final adapter = FakeHttpAdapter()..searchAnswer = (_) => resultsPage([resultCard(1)]);
    final container = testContainer(adapter);
    addTearDown(container.dispose);
    container.listen(resultsProvider(signedInKey), (_, _) {});

    container.read(resultsProvider(signedInKey).notifier).start();
    await pumpEventQueue();

    expect(adapter.requests.where((request) => request.path == '/v1/search'), isEmpty);
    expect(container.read(resultsProvider(signedInKey)).status, ResultsStatus.failed);
  });

  test('the wait after a 503 gets a random part of up to 2 seconds (design §6)', () {
    final container = ProviderContainer();
    addTearDown(container.dispose);
    final jitter = container.read(busyJitterProvider);

    final waits = [for (var draw = 0; draw < 50; draw++) jitter()];

    expect(
      waits,
      everyElement(
        isA<Duration>().having(
          (wait) => wait.inMilliseconds,
          'milliseconds',
          inInclusiveRange(0, busyJitterMaxMilliseconds),
        ),
      ),
    );
    expect(waits.toSet().length, greaterThan(1));
  });

  test('the state keeps what a change leaves out', () {
    final state = ResultsState(
      status: ResultsStatus.failed,
      nextCursor: 'c',
      secondsUntilRetry: 3,
      correlationId: 'corr',
      keptAt: _keptAt,
    );

    final changed = state.copyWith(isSlow: true);

    expect(changed.keptAt, _keptAt);
    expect(state.copyWith(keptAt: null).keptAt, isNull);
    expect(changed.nextCursor, 'c');
    expect(changed.secondsUntilRetry, 3);
    expect(changed.correlationId, 'corr');
    expect(changed.isComplete, isFalse);
    expect(state.copyWith(nextCursor: null).nextCursor, isNull);
  });

  test('a list is complete once its first page has answered without a next one', () async {
    final list = _list((_) => resultsPage([resultCard(1)]));

    list.controller.start();
    await pumpEventQueue();

    expect(_state(list.container).isComplete, isTrue);
  });

  test(
    "a signed-in answer that comes after sign-out is not kept for the next user (S-4)",
    () async {
      const signedInKey = SearchKey(
        query: ResultsQuery(text: 'bulb', origin: GeoPoint(12.935, 77.624)),
        languageCode: 'en',
        userId: 'user-1',
      );
      final held = Completer<Object?>();
      final identity = FakeIdentityApi(() => _keptAt);
      final adapter = identity.adapter..searchAnswer = (_) => held.future;
      final kept = FakeLastResultsStore();
      final container = testContainer(
        adapter,
        store: FakeSessionStore(refreshToken: 'refresh-0'),
        lastResultsStore: kept,
        clock: () => _keptAt,
      );
      addTearDown(container.dispose);
      final session = container.read(sessionProvider.notifier);
      await session.restore();
      // Still open, as a screen is until the frame after the sign-out.
      final shown = Completer<void>();
      container.listen(resultsProvider(signedInKey), (_, list) {
        if (list.status == ResultsStatus.shown) shown.complete();
      });
      container.read(resultsProvider(signedInKey).notifier).start();
      await pumpEventQueue();

      await session.signOut();
      held.complete(resultsPage([resultCard(1)]));
      await shown.future;
      identity.userId = 'user-2';
      await session.signInWithCode('challenge-1', '123456');

      expect(container.read(resultsProvider(signedInKey)).cards, hasLength(1));
      final userTwo = SearchKey(query: signedInKey.query, languageCode: 'en', userId: 'user-2');
      expect(await container.read(lastResultsProvider).keptFor(userTwo), isNull);
      expect(kept.searches, isEmpty);
    },
  );
}
