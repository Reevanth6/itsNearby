import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/search/last_results.dart';
import 'package:itsnearby/core/search/results_query.dart';
import 'package:itsnearby/core/session.dart';

import '../features/results/results_test_app.dart';
import '../support/identity_api.dart';
import '../support/last_results.dart';
import '../support/test_app.dart';

// The results kept for offline go with the session that kept them (ST-036 design §12, security
// review S-4): sign-out, a dead token, a start without a session, another user's sign-in.

void main() {
  late DateTime now;
  late FakeIdentityApi api;
  late FakeSessionStore store;
  late FakeLastResultsStore keptResults;
  late ProviderContainer container;

  setUp(() {
    now = DateTime.utc(2026, 12, 6, 10);
    api = FakeIdentityApi(() => now);
    store = FakeSessionStore();
    keptResults = FakeLastResultsStore();
    container = testContainer(
      api.adapter,
      store: store,
      lastResultsStore: keptResults,
      clock: () => now,
    );
    addTearDown(container.dispose);
  });

  SessionNotifier session() => container.read(sessionProvider.notifier);

  group('the results kept for offline go with the session (ST-036 design §12, S-4)', () {
    SearchKey bulbFor(String? userId) => SearchKey(
      query: const ResultsQuery(text: 'bulb', origin: GeoPoint(12.935, 77.624)),
      languageCode: 'en',
      userId: userId,
    );
    Future<void> keep(String? userId) =>
        container.read(lastResultsProvider).keep(bulbFor(userId), resultsPage([resultCard(1)]));
    List<bool> whoseKept() => [for (final search in keptResults.searches) search.isAccounts];

    test("signing out removes a signed-in user's and keeps a guest's", () async {
      await keep(null);
      await session().signInWithCode('challenge-1', '123456');
      await keep('user-1');

      await session().signOut();
      await container.read(lastResultsProvider).keptFor(bulbFor(null));

      expect(whoseKept(), [false]);
    });

    test('a start without a stored session removes them', () async {
      await keep('user-1');

      await session().restore();
      await container.read(lastResultsProvider).keptFor(bulbFor(null));

      expect(keptResults.searches, isEmpty);
    });

    test("another user's sign-in removes them before the new session is stored", () async {
      await session().signInWithCode('challenge-1', '123456');
      await keep('user-1');
      api.userId = 'user-2';
      keptResults.heldWrite = Completer();

      final signingIn = session().signInWithCode('challenge-2', '123456');
      await pumpEventQueue();
      expect(store.refreshToken, 'refresh-1');
      keptResults.heldWrite!.complete();
      await signingIn;

      expect(store.refreshToken, 'refresh-2');
      expect(keptResults.searches, isEmpty);
    });

    test("the same user's refresh keeps them", () async {
      await session().signInWithCode('challenge-1', '123456');
      await keep('user-1');
      now = now.add(const Duration(hours: 1));

      await session().refresh();
      await container.read(lastResultsProvider).keptFor(bulbFor('user-1'));

      expect(whoseKept(), [true]);
    });
  });
}
