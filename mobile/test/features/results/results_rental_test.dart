import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';

import '../../support/last_results.dart';
import '../../support/location_app.dart';
import '../../support/test_app.dart';
import 'results_test_app.dart';

// A search to rent something, as the API understood it (ST-113), and a rental's card (ST-112).

Never _offline(RequestOptions request) =>
    throw DioException.connectionError(requestOptions: request, reason: 'offline');

void main() {
  group('nothing to rent nearby (RENT-09, ST-113, DEC-090)', () {
    const home = {'rental': 'HOME'};
    const bike = {
      'rental': 'ITEM',
      'interpretedCategory': {'id': 'cat-1', 'name': 'Self-drive rentals', 'confidence': 1},
    };

    testWidgets('a home: nobody is nearby yet, and single homes are never listed', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (_) => resultsPage([], radiusKm: 50, query: home),
      );
      await app.search('house on rent');

      expect(resultsHeading('No PG or rental business nearby yet'), findsOneWidget);
      expect(find.text('We looked within 50 km.'), findsOneWidget);
      expect(find.textContaining("We don't list single houses or rooms."), findsOneWidget);
      expect(find.text('Browse categories'), findsWidgets);
      expect(find.textContaining('Check the spelling'), findsNothing);
      // Said once: the note above results is for results.
      expect(find.textContaining('Showing PGs'), findsNothing);
    });

    testWidgets('anything else: whose category has nobody nearby', (tester) async {
      final app = await ResultsApp.open(tester, answer: (_) => resultsPage([], query: bike));
      await app.search('bike on rent');

      expect(resultsHeading('No business in “Self-drive rentals” nearby yet'), findsOneWidget);
      expect(find.text('We looked within 5 km.'), findsOneWidget);
      expect(find.textContaining('single houses'), findsNothing);
      expect(find.text('Widen search to 10 km'), findsOneWidget);
    });

    testWidgets('homes found are businesses, and the list says so', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (_) => resultsPage([resultCard(1)], query: home),
      );
      await app.search('house on rent');

      expect(find.textContaining('Showing PGs, hostels and service apartments.'), findsOneWidget);
    });

    testWidgets('bikes found need no note', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (_) => resultsPage([resultCard(1)], query: bike),
      );
      await app.search('bike on rent');

      expect(find.text('Bulb 1'), findsOneWidget);
      expect(find.textContaining('Showing PGs'), findsNothing);
    });
  });

  group('a rental in the results (RENT-06, ST-112, DEC-088)', () {
    Map<String, Object?> scooter(Map<String, Object?> rental) => resultCard(
      1,
      changes: {
        'price': {'type': 'FIXED', 'amount': 400, 'unit': 'day', 'freshness': 'FRESH'},
        'rental': {
          'confirmedAt': locationNow.subtract(const Duration(days: 1)).toIso8601String(),
          ...rental,
        },
      },
    );
    final available = scooter({
      'state': 'AVAILABLE',
      'minimum': 1,
      'minimumPeriod': 'DAY',
      'papers': ['DRIVING_LICENCE', 'ID_PROOF'],
    });

    testWidgets('says its rent, whether it can be had and what to bring, to TalkBack too', (
      tester,
    ) async {
      final semantics = tester.ensureSemantics();
      final app = await ResultsApp.open(tester, answer: (_) => resultsPage([available]));
      await app.search('bike on rent');

      const asks = 'At least 1 day · Bring a driving licence and ID proof';
      expect(find.textContaining('₹400 / day'), findsOneWidget);
      expect(find.text('Available now · Confirmed 1 day ago'), findsOneWidget);
      expect(find.text(asks), findsOneWidget);
      expect(find.text('Provider confirmed'), findsNothing);
      expect(
        find.bySemanticsLabel(
          'Bulb 1, ₹400 / day, Available now · Confirmed 1 day ago, $asks, 1.5 km',
        ),
        findsOneWidget,
      );
      semantics.dispose();
    });

    testWidgets('says no time beside what is not available, and nothing that is not asked for', (
      tester,
    ) async {
      final app = await ResultsApp.open(
        tester,
        answer: (_) => resultsPage([
          scooter({'state': 'UNAVAILABLE'}),
        ]),
      );
      await app.search('bike on rent');

      expect(find.text('Not available for now'), findsOneWidget);
      expect(find.textContaining('Bring'), findsNothing);
    });

    testWidgets('kept for offline, it is never said to be available (INV-06)', (tester) async {
      var isOnline = true;
      final app = await ResultsApp.open(
        tester,
        lastResultsStore: FakeLastResultsStore(),
        answer: (request) => isOnline ? resultsPage([available]) : _offline(request),
      );
      await app.search('bike on rent');
      expect(find.textContaining('Available now'), findsOneWidget);
      await leaveResultsFor(tester, 'bike on rent');

      isOnline = false;
      await app.search('bike on rent');

      expect(find.text('Availability not recently confirmed'), findsOneWidget);
      expect(find.textContaining('Available now'), findsNothing);
      // What it asks for doesn't go out of date in a day.
      expect(find.textContaining('At least 1 day'), findsOneWidget);
    });
  });

  group("a PG's room in the results (ST-114, DEC-091)", () {
    Map<String, Object?> room(Map<String, Object?> changes) => resultCard(
      1,
      changes: {
        'title': 'Double sharing room',
        'price': {'type': 'FIXED', 'amount': 8500, 'unit': 'month', 'freshness': 'FRESH'},
        'rental': {
          'state': 'AVAILABLE',
          'stay': {
            'for': 'WOMEN',
            'included': ['FOOD', 'WIFI'],
          },
        },
        'isStay': true,
        ...changes,
      },
    );

    testWidgets('says who can stay, and to call for an address it never shows', (tester) async {
      final semantics = tester.ensureSemantics();
      final app = await ResultsApp.open(
        tester,
        answer: (_) => resultsPage([
          room({'locationType': 'SERVICE_AREA_ONLY', 'distanceKm': null, 'coversYourArea': true}),
        ]),
      );
      await app.search('pg near me');

      expect(find.text('Women only'), findsOneWidget);
      expect(find.text('Food and Wi-Fi'), findsOneWidget);
      expect(find.text('Call for the address'), findsOneWidget);
      expect(find.text('Serves your area'), findsNothing);
      expect(
        find.bySemanticsLabel(
          'Double sharing room, ₹8,500 / month, Women only, Available now, Food and Wi-Fi, '
          'Call for the address',
        ),
        findsOneWidget,
      );
      semantics.dispose();
    });

    testWidgets('a PG that shows its address says how far it is', (tester) async {
      final app = await ResultsApp.open(tester, answer: (_) => resultsPage([room({})]));
      await app.search('pg near me');

      expect(find.text('1.5 km'), findsOneWidget);
      expect(find.text('Call for the address'), findsNothing);
    });
  });
}
