import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/isolated.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/core/search/search_api.dart';
import 'package:itsnearby/features/customer/all_categories_screen.dart';
import 'package:itsnearby/features/customer/location/location_picker_screen.dart';
import 'package:itsnearby/features/customer/results/results_controller.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:material_ui/material_ui.dart';

import 'results_test_app.dart';

// SCR-MC-05 on Android (ST-036 slice 1): the list, its groups and cards, the radius and no results.
// Paging, the states, the origin and who searches have their own files.

void main() {
  testWidgets('a search opens its results from the chosen area, grouped as ranked, exact offers '
      'first (SCR-MC-05, SRCH-01.1)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(1),
        resultCard(2, kind: 'PROVIDER'),
        resultCard(3, kind: 'POTENTIAL_SELLER'),
      ]),
    );

    await app.search('bulb');

    expect(find.text('Results for “bulb”'), findsOneWidget);
    expect(cardTitles(tester), ['Bulb 1', 'Shop 2', 'Shop 3']);
    expect(resultsHeading('Confirmed by providers'), findsOneWidget);
    expect(resultsHeading('Businesses and services'), findsOneWidget);
    expect(resultsHeading('Businesses that may sell this'), findsOneWidget);
    expect(find.text('No provider has confirmed this item nearby'), findsNothing);
    final asked = app.searches.single.queryParameters;
    expect(asked, {'q': 'bulb', 'lat': '12.935', 'lon': '77.624', 'lang': 'en', 'limit': '20'});
    // The list is complete within 5 km: the end offers 10.
    await scrollResultsTo(tester, find.text('Widen search to 10 km'), 300);
    expect(find.text('Widen search to 10 km'), findsOneWidget);
  });

  testWidgets('each card is read as one node: title, price, stock, distance, labels '
      '(a11y.result_card)', (tester) async {
    final semantics = tester.ensureSemantics();
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(
          1,
          changes: {
            'price': {
              'type': 'FIXED',
              'amount': 150000,
              'confirmedAt': '2026-12-05T10:00:00Z',
              'freshness': 'FRESH',
            },
            'stock': {
              'status': 'IN_STOCK',
              'confirmedAt': '2026-12-07T07:00:00Z',
              'freshness': 'FRESH',
            },
            'name': 'Sri Ganesh Electricals',
            'localityName': 'Koramangala',
            'distanceKm': 0.84,
            'isVerifiedProvider': true,
            'brand': 'Philips',
            'categories': [
              {'id': 'cat-1', 'name': 'Lighting'},
            ],
            'rating': {
              'platform': {'avg': 4.25, 'count': 12},
            },
          },
        ),
      ]),
    );

    await app.search('bulb');

    expect(
      find.bySemanticsLabel(
        'Bulb 1, ₹1,50,000, Confirmed 2 days ago, In stock · Confirmed 3 hours ago, '
        'Sri Ganesh Electricals, Koramangala, 840 m, Provider confirmed, Verified business',
      ),
      findsOneWidget,
    );
    // An offer's title says what it is; its shop has a line of its own (DEC-095).
    expect(find.text('Philips'), findsOneWidget);
    expect(
      find.text('${isolated('Sri Ganesh Electricals')} · Koramangala · 840 m', findRichText: true),
      findsOneWidget,
    );
    expect(find.text('₹1,50,000'), findsOneWidget);
    expect(find.text('Confirmed 2 days ago'), findsOneWidget);
    expect(find.text('In stock · Confirmed 3 hours ago'), findsOneWidget);
    expect(find.text('4.3 out of 5, StepNear reviews: 12'), findsOneWidget);
    semantics.dispose();
  });

  testWidgets('a business’s card says what it is by its categories, and names itself once', (
    tester,
  ) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(
          1,
          kind: 'PROVIDER',
          changes: {
            'localityName': 'Koramangala',
            'categories': [
              {'id': 'cat-1', 'name': 'Electricians'},
              {'id': 'cat-2', 'name': 'Electrical shops'},
            ],
          },
        ),
      ]),
    );

    await app.search('electrician');

    expect(find.text('Shop 1'), findsOneWidget);
    expect(find.text('Electricians · Electrical shops'), findsOneWidget);
    expect(find.text('Koramangala · 1.5 km', findRichText: true), findsOneWidget);
  });

  testWidgets('a distance to a point found from an address shows "~" and TalkBack hears "About" '
      '(ST-051 UX §12/§19)', (tester) async {
    final semantics = tester.ensureSemantics();
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(1, changes: {'distanceKm': 2.43, 'isLocationApproximate': true}),
      ]),
    );

    await app.search('bulb');

    expect(find.text('~2.4 km'), findsOneWidget);
    expect(find.bySemanticsLabel('Bulb 1, About 2.4 km'), findsOneWidget);
    semantics.dispose();
  });

  testWidgets('stale stock says so in place of its status, and an unmanaged listing says it '
      '(01 §3.3)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(
          1,
          changes: {
            'stock': {'status': 'IN_STOCK', 'freshness': 'STALE'},
            'price': {'type': 'STARTING_AT', 'amount': 99.5, 'freshness': 'STALE'},
            'managementStatus': 'UNMANAGED',
          },
        ),
      ]),
    );

    await app.search('bulb');

    expect(find.text('Stock not recently confirmed', findRichText: true), findsOneWidget);
    expect(find.text('Starting at ₹99.5'), findsOneWidget);
    expect(find.text('Not recently confirmed'), findsOneWidget);
    expect(find.text('Not managed by owner'), findsOneWidget);
    expect(find.text('Provider confirmed'), findsNothing);
  });

  testWidgets('only potential sellers: "No provider has confirmed this item nearby" comes first, '
      'and the group explains itself (J01, SRCH-05.1)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(
          1,
          kind: 'POTENTIAL_SELLER',
          changes: {'disclaimer': 'Product availability not confirmed'},
        ),
      ]),
    );

    await app.search('philips 9w bulb');

    expect(resultsHeading('No provider has confirmed this item nearby'), findsOneWidget);
    expect(
      tester.getTopLeft(find.text('No provider has confirmed this item nearby')).dy,
      lessThan(tester.getTopLeft(find.text('Businesses that may sell this')).dy),
    );
    expect(find.text('May sell – not confirmed'), findsOneWidget);
    expect(find.text('Product availability not confirmed'), findsOneWidget);
    expect(
      find.byTooltip('These shops sell this kind of product. They have not confirmed this item.'),
      findsOneWidget,
    );
  });

  testWidgets('the notices: a place from the query, a wider radius, outside Bengaluru, missing '
      'businesses, "Did you mean" (SRCH-03.1, LOC-03.1, UX-ST-10)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage(
        [
          resultCard(
            1,
            kind: 'PROVIDER',
            changes: {
              'locationType': 'SERVICE_AREA_ONLY',
              'distanceKm': null,
              'coversYourArea': true,
            },
          ),
        ],
        radiusKm: 20,
        expandedFromKm: 5,
        notices: ['OUTSIDE_COVERAGE', 'THIRD_PARTY_UNAVAILABLE'],
        query: {
          'interpretedLocation': {'name': 'Jayanagar'},
          'didYouMean': {'kind': 'CATEGORY', 'id': 'cat-1', 'name': 'Plumbing'},
        },
      ),
    );

    await app.search('plumer in jayanagar');

    for (final notice in [
      'Near Jayanagar, from your search',
      'Showing results within 20 km — few matches nearby',
      'StepNear currently covers Bengaluru.',
      'Some nearby businesses may be missing.',
      'Did you mean Plumbing?',
    ]) {
      expect(find.text(notice), findsOneWidget, reason: notice);
    }
    expect(find.text('Serves your area'), findsOneWidget);
    await scrollResultsTo(tester, find.text('Widen search to 50 km'), 300);
  });

  testWidgets('in Kannada: headings, cards and the end (D013)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      locale: const Locale('kn'),
      answer: (_) => resultsPage([
        resultCard(
          1,
          changes: {
            'price': {'type': 'HOURLY', 'amount': 300, 'freshness': 'AGING'},
          },
        ),
      ], radiusKm: 50),
    );

    await app.search('ಬಲ್ಬ್');

    expect(find.text('“ಬಲ್ಬ್” ಗಾಗಿ ಫಲಿತಾಂಶಗಳು'), findsOneWidget);
    expect(resultsHeading('ಪೂರೈಕೆದಾರರು ದೃಢೀಕರಿಸಿದವು'), findsOneWidget);
    expect(find.text('₹300/ಗಂಟೆ', findRichText: true), findsOneWidget);
    expect(find.text('1.5 ಕಿ.ಮೀ'), findsOneWidget);
    expect(find.text('50 ಕಿ.ಮೀ ಒಳಗಿನ ಎಲ್ಲವೂ ಇಷ್ಟೇ.'), findsOneWidget);
    expect(app.searches.single.queryParameters['lang'], 'kn');
  });

  testWidgets('widening, or choosing a radius, searches again from the top (LOC-03.1)', (
    tester,
  ) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('bulb');

    await scrollResultsTo(tester, find.text('Widen search to 10 km'), 300);
    await tester.tap(find.text('Widen search to 10 km'));
    await tester.pumpAndSettle();
    expect(app.searches.last.queryParameters['radiusKm'], '10');
    expect(tester.widget<ChoiceChip>(find.widgetWithText(ChoiceChip, '10 km')).selected, isTrue);

    await tester.tap(find.widgetWithText(ChoiceChip, '10 km'));
    await tester.pumpAndSettle();
    expect(app.searches, hasLength(2), reason: 'the chosen radius again changes nothing');

    await tester.tap(find.widgetWithText(ChoiceChip, 'Auto'));
    await tester.pumpAndSettle();
    expect(app.searches, hasLength(3));
    expect(app.searches.last.queryParameters.containsKey('radiusKm'), isFalse);
  });

  testWidgets('no results: within how far, what helps, wider, another area, the categories '
      '(SCR-MC-05 empty)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage(
        [],
        query: {
          'didYouMean': {'kind': 'LOCATION', 'id': 'loc-1', 'name': 'Jayanagar'},
        },
      ),
    );
    await app.search('zzz');

    expect(resultsHeading('No matches within 5 km'), findsOneWidget);
    expect(find.text('Did you mean Jayanagar?'), findsOneWidget);
    expect(find.text('Check the spelling or change the area.'), findsOneWidget);

    await tester.tap(find.text('Change area'));
    await tester.pumpAndSettle();
    expect(find.byType(LocationPickerScreen), findsOneWidget);
    await tester.pageBack();
    await tester.pumpAndSettle();

    await tester.tap(find.text('Browse categories').last);
    await tester.pumpAndSettle();
    expect(find.byType(AllCategoriesScreen), findsOneWidget);
    await tester.pageBack();
    await tester.pumpAndSettle();

    await tester.tap(find.text('Widen search to 10 km'));
    await tester.pumpAndSettle();
    expect(app.searches.last.queryParameters['radiusKm'], '10');
  });

  testWidgets('no results at 50 km offers no wider radius, and no "showing results" line', (
    tester,
  ) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([], radiusKm: 50, expandedFromKm: 5),
    );
    await app.search('zzz');

    expect(find.text('No matches within 50 km'), findsOneWidget);
    // "Showing results within 50 km" says nothing when there are none (as the web).
    expect(find.textContaining('Showing results within'), findsNothing);
    expect(find.textContaining('Widen'), findsNothing);
  });

  testWidgets('a category opens its results with its name, filtered to it (DEC-011)', (
    tester,
  ) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    app.identity.answers['/v1/category-clusters'] = (_) => {
      'items': [
        {'code': 'HOME_SERVICES', 'name': 'Home services', 'isRestricted': false},
      ],
    };
    app.identity.answers['/v1/categories'] = (_) => {
      'items': [
        {'id': 'cat-7', 'slug': 'plumbing', 'name': 'Plumbing', 'hasChildren': false},
      ],
    };
    await tester.tap(find.text('All categories'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Home services'));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Plumbing'));
    await tester.pumpAndSettle();

    expect(find.widgetWithText(PageTitle, 'Plumbing'), findsOneWidget);
    expect(app.searches.single.queryParameters, containsPair('categoryId', 'cat-7'));
    expect(app.searches.single.queryParameters.containsKey('q'), isFalse);
  });

  testWidgets('a search asked for once its screen is gone leaves nothing running (CS-41)', (
    tester,
  ) async {
    final held = Completer<Object?>();
    final app = await ResultsApp.open(tester, answer: (_) => held.future);
    await app.search('bulb');

    await tester.pageBack();
    await tester.pumpAndSettle();
    held.complete(resultsPage([resultCard(1)]));
    await tester.pump(slowSearchAfter);

    expect(find.byType(ResultsScreen), findsNothing);
    expect(app.searches, hasLength(1));
  });

  test('the page size and the slow wait are the specified ones', () {
    expect(searchPageSize, 20);
    expect(slowSearchAfter, const Duration(seconds: 8));
  });
}
