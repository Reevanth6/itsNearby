import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/customer/search/recent_searches_section.dart';
import 'package:material_ui/material_ui.dart';

import '../support/identity_api.dart';
import '../support/recent_searches.dart';
import '../support/test_app.dart';

// The recent searches on the home (SCR-MC-03, ENG-02, API-30.7).

const _title = 'Your recent searches';
const _clear = 'Clear';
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
    // High enough for both, as the home builds only what is near the screen.
    tester.view.physicalSize = const Size(800, 1600);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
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

  testWidgets('"Clear" stands beside the title, and is read out in full (ST-097)', (tester) async {
    await _home(tester, ['plumber']);

    final title = tester.getRect(find.text(_title));
    final clear = tester.getRect(find.widgetWithText(TextButton, _clear));
    expect(clear.left, greaterThanOrEqualTo(title.right));
    expect(clear.top, lessThan(title.bottom));
    expect(find.bySemanticsLabel('Clear recent searches'), findsOneWidget);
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

    await leaveResultsFor(tester, 'electrician');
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

  testWidgets('the × beside one removes it alone (SCR-MC-03)', (tester) async {
    final store = await _home(tester, ['plumber', 'electrician']);
    final cross = find.byTooltip('Remove plumber from your recent searches');
    // NFR-11.1: 48 dp touch targets.
    final button = find.ancestor(of: cross, matching: find.byType(IconButton));
    expect(tester.getSize(button).shortestSide, greaterThanOrEqualTo(48));

    await tester.tap(cross);
    await tester.pumpAndSettle();

    expect(_listed(tester), ['electrician']);
    expect(store.texts, ['electrician']);
  });

  testWidgets('one of the account\'s that can\'t be removed stays, and it says so (API-30.7)', (
    tester,
  ) async {
    DateTime now() => tester.binding.clock.now();
    final api = FakeIdentityApi(now);
    api.answers[_historyPath] = (_) => {
      'items': [
        {'id': 'h-1', 'queryText': 'plumber', 'searchedAt': '2026-12-08T09:00:00Z'},
      ],
    };
    api.answers['$_historyPath/h-1'] = (_) => problem(503, 'unavailable');
    final container = testContainer(
      api.adapter,
      store: FakeSessionStore(refreshToken: 'refresh-0'),
      clock: now,
    );
    addTearDown(container.dispose);
    await pumpApp(tester, container);

    await tester.tap(find.byTooltip('Remove plumber from your recent searches'));
    await tester.pumpAndSettle();

    expect(find.text("We couldn't remove that search. Try again."), findsOneWidget);
    expect(_listed(tester), ['plumber']);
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
          {'id': 'h-1', 'queryText': 'plumber near me', 'searchedAt': '2026-12-08T09:00:00Z'},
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
