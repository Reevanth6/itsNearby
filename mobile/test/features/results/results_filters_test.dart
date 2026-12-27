import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/features/customer/results/filter_sheet.dart';
import 'package:material_ui/material_ui.dart';

import 'results_test_app.dart';

// SCR-MC-05 on Android (ST-036 slice 2, design §11): the filters, the sort, and the choices about
// the place the words name.

const _all = {
  'sort': 'DISTANCE',
  'priceType': 'FIXED,HOURLY',
  'minPrice': '100',
  'maxPrice': '2500',
  'minRating': '4',
  'verifiedOnly': 'true',
};

Future<void> _openSheet(WidgetTester tester) async {
  await tester.tap(find.widgetWithText(ActionChip, 'Filters'));
  await tester.pumpAndSettle();
}

Future<void> _apply(WidgetTester tester, ResultsApp app) async {
  await tester.ensureVisible(find.text('Apply filters'));
  await tester.tap(find.text('Apply filters'));
  await app.settle();
}

Future<void> _enterPrices(WidgetTester tester, {required String from, required String to}) async {
  await tester.enterText(find.widgetWithText(TextField, 'From'), from);
  await tester.enterText(find.widgetWithText(TextField, 'To'), to);
}

/// Chooses every filter in the sheet and applies them.
Future<void> _chooseAll(WidgetTester tester, ResultsApp app) async {
  await _openSheet(tester);
  await tester.tap(find.widgetWithText(ChoiceChip, 'Distance'));
  await tester.tap(find.widgetWithText(FilterChip, 'Hourly'));
  await tester.tap(find.widgetWithText(FilterChip, 'Fixed price'));
  await _enterPrices(tester, from: '100', to: '2500');
  await tester.ensureVisible(find.widgetWithText(ChoiceChip, '4 stars and up'));
  await tester.tap(find.widgetWithText(ChoiceChip, '4 stars and up'));
  await tester.ensureVisible(find.text('Verified businesses only'));
  await tester.tap(find.text('Verified businesses only'));
  await tester.pump();
  await _apply(tester, app);
}

Map<String, dynamic> _asked(ResultsApp app) => app.searches.last.queryParameters;

void main() {
  testWidgets('the sheet applies sort, price type, price, rating and Verified only as one new '
      'search, each shown as a chip (SRCH-08, 01 §3.5, DEC-026 items 5 and 9)', (tester) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('tap');

    await _chooseAll(tester, app);

    expect(app.searches, hasLength(2));
    expect(
      _asked(app),
      allOf([for (final entry in _all.entries) containsPair(entry.key, entry.value)]),
    );
    expect(_asked(app)['q'], 'tap');
    expect(_asked(app).containsKey('cursor'), isFalse);
    expect(find.byType(FilterSheet), findsNothing);
    for (final label in [
      'Distance',
      'Fixed price',
      'Hourly',
      '₹100 to ₹2,500',
      '4 stars and up',
      'Verified businesses only',
    ]) {
      expect(find.widgetWithText(InputChip, label), findsOneWidget, reason: label);
    }
    expect(find.bySemanticsLabel('Remove filter: Hourly'), findsOneWidget);
  });

  testWidgets('each chip removes its filter, and only that one (01 §3.5)', (tester) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('tap');
    await _chooseAll(tester, app);

    // Each chip, and what the next search asks without it.
    final expected = Map<String, String?>.of(_all);
    final removals = <(String, void Function())>[
      ('Distance', () => expected['sort'] = null),
      ('Hourly', () => expected['priceType'] = 'FIXED'),
      ('Fixed price', () => expected['priceType'] = null),
      ('₹100 to ₹2,500', () => expected['minPrice'] = expected['maxPrice'] = null),
      ('4 stars and up', () => expected['minRating'] = null),
      ('Verified businesses only', () => expected['verifiedOnly'] = null),
    ];
    final semantics = tester.ensureSemantics();
    for (final (index, (label, change)) in removals.indexed) {
      // A chip is removed by a tap, by its delete icon, or by a screen reader's double tap.
      final chip = find.widgetWithText(InputChip, label);
      switch (index % 3) {
        case 0:
          await tester.tap(chip);
        case 1:
          await tester.tap(find.descendant(of: chip, matching: find.byIcon(Icons.clear)));
        default:
          tester.semantics.tap(find.semantics.byLabel('Remove filter: $label'));
      }
      await app.settle();
      change();

      expect(find.widgetWithText(InputChip, label), findsNothing, reason: label);
      for (final MapEntry(:key, :value) in expected.entries) {
        expect(_asked(app)[key], value, reason: '$key after removing $label');
      }
    }
    expect(app.searches, hasLength(2 + removals.length));
    semantics.dispose();
  });

  testWidgets('a price range the API would refuse keeps the sheet open and searches nothing', (
    tester,
  ) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('tap');
    await _openSheet(tester);

    for (final (from, to) in [('500', '100'), ('', '99999999')]) {
      await _enterPrices(tester, from: from, to: to);
      await _apply(tester, app);

      expect(find.byType(FilterSheet), findsOneWidget);
      expect(find.text('Enter whole rupees up to 1 crore, the lower price first.'), findsOneWidget);
      expect(app.searches, hasLength(1));
    }

    await tester.enterText(find.widgetWithText(TextField, 'From'), '1');
    await tester.pump();
    expect(find.text('Enter whole rupees up to 1 crore, the lower price first.'), findsNothing);

    await _enterPrices(tester, from: '', to: '10000000');
    await _apply(tester, app);
    expect(_asked(app)['maxPrice'], '10000000');
  });

  testWidgets('closing the sheet without Apply searches nothing and forgets the draft', (
    tester,
  ) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('tap');
    await _openSheet(tester);
    await tester.tap(find.widgetWithText(ChoiceChip, 'Distance'));
    await tester.pump();

    // Android's Back.
    await tester.binding.handlePopRoute();
    await tester.pumpAndSettle();
    expect(find.byType(FilterSheet), findsNothing);
    expect(app.searches, hasLength(1));

    await _openSheet(tester);
    expect(
      tester.widget<ChoiceChip>(find.widgetWithText(ChoiceChip, 'Relevance')).selected,
      isTrue,
    );
    await _apply(tester, app);
    expect(app.searches, hasLength(1), reason: 'the same filters are the same search');
  });

  testWidgets('"Use my location instead" runs the same words without the place they name '
      '(SRCH-03.1, DEC-026 item 4)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (request) => resultsPage(
        [resultCard(1)],
        query: request.queryParameters.containsKey('queryPlace')
            ? const {}
            : const {
                'interpretedLocation': {'name': 'Whitefield'},
              },
      ),
    );
    await app.search('tap repair near Whitefield');
    expect(find.text('Near Whitefield, from your search'), findsOneWidget);

    await tester.tap(find.text('Use my location instead'));
    await app.settle();

    expect(_asked(app)['queryPlace'], 'OFF');
    expect(_asked(app)['q'], 'tap repair near Whitefield');
    expect(
      [_asked(app)['lat'], _asked(app)['lon']],
      [app.searches.first.queryParameters['lat'], app.searches.first.queryParameters['lon']],
    );
    expect(find.text('Use my location instead'), findsNothing);
  });

  testWidgets('a place "Did you mean" offers runs the same words from it; in the empty state too '
      '(SRCH-03.2)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (request) => resultsPage(
        request.queryParameters.containsKey('queryPlace') ? [resultCard(1)] : [],
        query: const {
          'didYouMean': {'kind': 'LOCATION', 'id': 'loc-9', 'name': 'Whitefield'},
        },
      ),
    );
    await app.search('tap repair whitfield');
    expect(find.text('No matches within 5 km'), findsOneWidget);

    await tester.tap(find.text('Did you mean Whitefield?'));
    await app.settle();

    expect(_asked(app)['queryPlace'], 'loc-9');
    expect(_asked(app)['q'], 'tap repair whitfield');
    expect(cardTitles(tester), ['Bulb 1']);
  });

  testWidgets("a category \"Did you mean\" offers opens its results from the same place, without "
      'the words or the filters (DEC-026 item 12)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (request) => resultsPage(
        [resultCard(1)],
        query: request.queryParameters.containsKey('categoryId')
            ? const {}
            : const {
                'didYouMean': {'kind': 'CATEGORY', 'id': 'cat-7', 'name': 'Plumbing'},
              },
      ),
    );
    await app.search('plumbr');
    await _openSheet(tester);
    await tester.ensureVisible(find.text('Verified businesses only'));
    await tester.tap(find.text('Verified businesses only'));
    await tester.pump();
    await _apply(tester, app);

    await tester.tap(find.text('Did you mean Plumbing?'));
    await app.settle();

    expect(_asked(app)['categoryId'], 'cat-7');
    expect(_asked(app).containsKey('q'), isFalse);
    expect(_asked(app).containsKey('verifiedOnly'), isFalse);
    expect(_asked(app)['lat'], app.searches.first.queryParameters['lat']);
    expect(find.widgetWithText(PageTitle, 'Plumbing'), findsOneWidget);
    expect(find.byType(InputChip), findsNothing);
  });

  testWidgets('with a filter on, the filter may be why nothing is on rent (RENT-09, ST-113)', (
    tester,
  ) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([], query: const {'rental': 'HOME'}),
    );
    await app.search('house on rent');
    expect(find.text('No PG or rental business nearby yet'), findsOneWidget);

    await _chooseAll(tester, app);

    expect(find.text('No PG or rental business nearby yet'), findsNothing);
    expect(find.text('No matches within 5 km'), findsOneWidget);
  });
}
