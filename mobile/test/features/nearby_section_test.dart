import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/features/customer/nearby_section.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../support/branch_profile.dart';
import '../support/location.dart';
import '../support/location_app.dart';
import '../support/tap_reach.dart';
import '../support/test_app.dart';
import '../support/url_launcher.dart';
import 'results/results_test_app.dart';

// "Nearby" on the home (ENG-01, SCR-MC-03, DEC-104): verified businesses around where searches
// start from.

const _path = '/v1/discovery/home';

Map<String, Object?> _shop(int number, [Map<String, Object?> changes = const {}]) => resultCard(
  number,
  kind: 'PROVIDER',
  changes: {'isVerifiedProvider': true, 'localityName': 'Koramangala', ...changes},
);

/// The home of a guest who chose [lastUsed] earlier, with [answer] to "Nearby".
Future<FakeHttpAdapter> _home(
  WidgetTester tester, {
  Choice? lastUsed,
  FutureOr<Object?> Function(RequestOptions request)? answer,
  Object? approximate = const {'locality': null, 'attribution': null},
}) async {
  final adapter = FakeHttpAdapter(
    respond: (request) => request.path.startsWith('/v1/branches/') ? branchAnswer() : null,
  )..approximateAreaAnswer = approximate;
  if (answer != null) adapter.nearbyAnswer = answer;
  final container = testContainer(
    adapter,
    locationStore: FakeLocationStore(kept: keptLocation(lastUsed: lastUsed)),
    clock: () => locationNow,
  );
  addTearDown(container.dispose);
  await pumpApp(tester, container);
  return adapter;
}

List<RequestOptions> _asks(FakeHttpAdapter adapter) => [
  for (final request in adapter.requests)
    if (request.path == _path) request,
];

/// What the section shows, top to bottom.
List<String> _shown(WidgetTester tester) => [
  for (final text in tester.widgetList<Text>(
    find.descendant(of: find.byType(NearbySection), matching: find.byType(Text)),
  ))
    text.data!.replaceAll(RegExp('[\u2068\u2069]'), ''),
];

void main() {
  testWidgets('shows the verified businesses near the area chosen, in the order they came', (
    tester,
  ) async {
    final adapter = await _home(
      tester,
      lastUsed: koramangala,
      answer: (_) => {
        'nearby': [
          _shop(2, {'distanceKm': 0.6}),
          // LOC-05.1: a business that comes to the customer has no distance.
          _shop(1, {
            'locationType': 'SERVICE_AREA_ONLY',
            'distanceKm': null,
            'coversYourArea': true,
          }),
        ],
      },
    );

    expect(_shown(tester), [
      'Nearby',
      'Shop 2',
      'Koramangala · 600 m',
      'Verified business',
      'Shop 1',
      'Koramangala · Serves your area',
      'Verified business',
    ]);
    final ask = _asks(adapter).single;
    expect(ask.queryParameters, {'lat': '12.935', 'lon': '77.624', 'lang': 'en'});
    // The answer is the same for everyone, so nobody is named (ARC-02.5).
    expect(ask.headers.containsKey('Authorization'), isFalse);
    // SCR-MC-03: before the categories.
    expect(
      tester.getTopLeft(find.text('Nearby')).dy,
      lessThan(tester.getTopLeft(find.text('Browse categories')).dy),
    );
  });

  testWidgets('a card is one button for TalkBack, and opens the business\'s page', (tester) async {
    final semantics = tester.ensureSemantics();
    try {
      await _home(
        tester,
        lastUsed: koramangala,
        answer: (_) => {
          'nearby': [
            _shop(1, {'distanceKm': 2.4, 'isLocationApproximate': true}),
          ],
        },
      );
      const label = 'Shop 1, Koramangala, About 2.4 km, Verified business';
      expect(
        tester.getSemantics(find.bySemanticsLabel(label)),
        isSemantics(label: label, isButton: true, hasTapAction: true),
      );

      tester.semantics.tap(find.semantics.byLabel(label));
      await tester.pumpAndSettle();

      expect(find.byType(BranchProfileScreen), findsOneWidget);
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('BUG-101: the mark on a card says what it means, without opening the business', (
    tester,
  ) async {
    final opened = mockUrlLauncher();
    await _home(
      tester,
      lastUsed: koramangala,
      answer: (_) => {
        'nearby': [_shop(1)],
      },
    );

    await tester.tap(find.text('Verified business'));
    await tester.pumpAndSettle();

    expect(opened, ['http://10.0.2.2:3000/en/legal/verified-business']);
    expect(find.byType(BranchProfileScreen), findsNothing);
  });

  testWidgets('BUG-111: the mark takes a tap on 48 dp of height, and above that the card opens', (
    tester,
  ) async {
    final opened = mockUrlLauncher();
    await _home(
      tester,
      lastUsed: koramangala,
      answer: (_) => {
        'nearby': [_shop(1)],
      },
    );
    final mark = find.text('Verified business');

    await expectWholeTapHeight(
      tester,
      mark,
      expectTapped: (taps) {
        expect(opened, hasLength(taps));
        expect(find.byType(BranchProfileScreen), findsNothing);
      },
    );

    await tester.tapAt(tester.getCenter(mark) - const Offset(0, 26));
    await tester.pumpAndSettle();
    expect(opened, hasLength(2));
    expect(find.byType(BranchProfileScreen), findsOneWidget);
  });

  testWidgets('the row scrolls sideways, its cards as high as the highest, also with letters twice '
      'the size (WCAG 1.4.4)', (tester) async {
    tester.view.physicalSize = const Size(360, 1600);
    tester.view.devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await _home(
      tester,
      lastUsed: koramangala,
      answer: (_) => {
        'nearby': [
          _shop(1),
          _shop(2, {'name': 'Ravi Hardware and Paints of Langford Road'}),
          _shop(3),
        ],
      },
    );
    final cards = find.descendant(of: find.byType(NearbySection), matching: find.byType(Card));

    expect(cards, findsNWidgets(3));
    expect({for (final card in cards.evaluate()) card.size!.height}, hasLength(1));
    expect(tester.getRect(cards.last).left, greaterThan(360));
    await tester.drag(cards.first, const Offset(-600, 0));
    await tester.pumpAndSettle();
    expect(tester.getRect(cards.last).right, lessThanOrEqualTo(360));
    expect(tester.widgetList<StateLabel>(find.byType(StateLabel)), hasLength(3));
  });

  testWidgets('with none it says so, naming the area chosen', (tester) async {
    await _home(tester, lastUsed: koramangala);

    expect(_shown(tester), [
      'Nearby',
      "We're still adding verified businesses near Koramangala. Search to see more listings.",
    ]);
  });

  testWidgets('a current location has no name to say', (tester) async {
    final adapter = await _home(tester, lastUsed: fixHoursAgo(1));

    expect(
      _shown(tester).last,
      "We're still adding verified businesses near you. Search to see more listings.",
    );
    expect(_asks(adapter).single.queryParameters, containsPair('lat', '12.97'));
  });

  testWidgets('looks near the approximate area while nothing is chosen (LOC-01.7)', (tester) async {
    final adapter = await _home(tester, approximate: richmondTownByIp);

    expect(_shown(tester).last, contains('near Richmond Town.'));
    expect(_asks(adapter).single.queryParameters, {'lat': '12.963', 'lon': '77.6', 'lang': 'en'});
  });

  testWidgets('shows nothing, and asks nothing, while no place is known (DEC-016)', (tester) async {
    final adapter = await _home(tester);

    expect(_shown(tester), isEmpty);
    expect(_asks(adapter), isEmpty);
  });

  testWidgets('says that it loads, then shows nothing when the answer fails', (tester) async {
    final held = Completer<Object?>();
    final semantics = tester.ensureSemantics();
    try {
      final adapter = FakeHttpAdapter()..nearbyAnswer = (_) => held.future;
      final container = testContainer(
        adapter,
        locationStore: FakeLocationStore(kept: keptLocation(lastUsed: koramangala)),
        clock: () => locationNow,
      );
      addTearDown(container.dispose);
      await pumpApp(tester, container);

      expect(_shown(tester), ['Nearby']);
      expect(
        tester.getSemantics(find.bySemanticsLabel('Loading businesses near you')),
        isSemantics(label: 'Loading businesses near you', isLiveRegion: true),
      );

      held.complete(problem(503, 'dependency_unavailable'));
      await tester.pumpAndSettle();

      expect(_shown(tester), isEmpty);
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('pulling the home down asks again, with the shops there until the answer', (
    tester,
  ) async {
    final second = Completer<Object?>();
    var asks = 0;
    await _home(
      tester,
      lastUsed: koramangala,
      answer: (_) => ++asks == 1
          ? {
              'nearby': [_shop(1)],
            }
          : second.future,
    );
    expect(_shown(tester), contains('Shop 1'));

    await tester.fling(find.text('Browse categories'), const Offset(0, 400), 1000);
    await tester.pumpAndSettle();
    expect(asks, 2);
    expect(_shown(tester), contains('Shop 1'));

    second.complete({
      'nearby': [_shop(2)],
    });
    await tester.pumpAndSettle();
    expect(_shown(tester), contains('Shop 2'));
  });
}
