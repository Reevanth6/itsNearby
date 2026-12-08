import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/customer/search/recent_searches_section.dart';
import 'package:material_ui/material_ui.dart';

import '../support/identity_api.dart';
import '../support/recent_searches.dart';
import '../support/test_app.dart';

// The recent searches on the home (SCR-MC-03, ENG-02, API-30.7).

const _title = 'Your recent searches';
const _clear = 'Clear recent searches';
const _comingSoon = 'Search results are coming soon.';
const _clearFailed = "We couldn't clear your recent searches. Try again.";
const _historyPath = '/v1/me/search-history';

/// The recent searches the home lists, top to bottom.
List<String> _listed(WidgetTester tester) => [
  for (final tile in tester.widgetList<ListTile>(
    find.descendant(of: find.byType(RecentSearchesSection), matching: find.byType(ListTile)),
  ))
    (tile.title! as Text).data!,
];

Future<FakeRecentSearchStore> _home(WidgetTester tester, List<String> recents) async {
  final store = FakeRecentSearchStore.holding(recents);
  final container = testContainer(FakeHttpAdapter(), recentSearchStore: store);
  addTearDown(container.dispose);
  await pumpApp(tester, container);
  return store;
}

void main() {
  testWidgets('a guest\'s newest 5 show under the location chip, before the shortcuts', (
    tester,
  ) async {
    await _home(tester, ['one', 'two', 'three', 'four', 'five', 'six']);

    expect(find.text(_title), findsOneWidget);
    expect(_listed(tester), ['one', 'two', 'three', 'four', 'five']);
    expect(
      tester.getTopLeft(find.text(_title)).dy,
      lessThan(tester.getTopLeft(find.text('Browse categories')).dy),
    );
    // NFR-11.1: 48 dp touch targets.
    expect(tester.getSize(find.widgetWithText(ListTile, 'one')).height, greaterThanOrEqualTo(48));
    expect(
      tester.getSize(find.widgetWithText(TextButton, _clear)).height,
      greaterThanOrEqualTo(48),
    );
  });

  testWidgets('nothing shows while there are none', (tester) async {
    await _home(tester, []);

    expect(find.text(_title), findsNothing);
    expect(find.text(_clear), findsNothing);
  });

  testWidgets('choosing one searches it again, moving it to the top (ENG-02)', (tester) async {
    final store = await _home(tester, ['plumber', 'electrician']);

    await tester.tap(find.text('electrician'));
    await tester.pumpAndSettle();

    expect(find.text(_comingSoon), findsOneWidget);
    expect(store.texts, ['electrician', 'plumber']);
    expect(_listed(tester), ['electrician', 'plumber']);
  });

  testWidgets('clearing removes a guest\'s from this phone', (tester) async {
    final store = await _home(tester, ['plumber']);

    await tester.tap(find.text(_clear));
    await tester.pumpAndSettle();

    expect(find.text(_title), findsNothing);
    expect(store.texts, isEmpty);
  });

  testWidgets('Kannada searches show in a Kannada font (NFR-11)', (tester) async {
    await _home(tester, ['ನಲ್ಲಿ ರಿಪೇರಿ', 'plumber']);

    expect(tester.widget<Text>(find.text('ನಲ್ಲಿ ರಿಪೇರಿ')).locale, const Locale('kn'));
    expect(tester.widget<Text>(find.text('plumber')).locale, const Locale('en'));
  });

  testWidgets('a signed-in user\'s are the account\'s; a failed clear says so and keeps them, and '
      'trying again clears them (API-30.7)', (tester) async {
    DateTime now() => tester.binding.clock.now();
    final api = FakeIdentityApi(now);
    var isServerFailing = true;
    api.answers[_historyPath] = (request) => switch (request.method) {
      'DELETE' when isServerFailing => problem(503, 'unavailable'),
      'DELETE' => const FakeResponse(204),
      _ => {
        'items': [
          {'queryText': 'plumber near me', 'searchedAt': '2026-12-08T09:00:00Z'},
        ],
      },
    };
    final container = testContainer(
      api.adapter,
      store: FakeSessionStore(refreshToken: 'refresh-0'),
      clock: now,
    );
    addTearDown(container.dispose);
    await pumpApp(tester, container);
    expect(_listed(tester), ['plumber near me']);

    await tester.tap(find.text(_clear));
    await tester.pumpAndSettle();

    expect(find.text(_clearFailed), findsOneWidget);
    expect(_listed(tester), ['plumber near me']);

    isServerFailing = false;
    await tester.tap(find.text(_clear));
    await tester.pumpAndSettle();

    expect(find.text(_title), findsNothing);
    expect(
      [for (final request in api.requestsTo(_historyPath)) request.method],
      ['GET', 'DELETE', 'DELETE'],
    );
  });
}
