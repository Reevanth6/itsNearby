import 'package:flutter_test/flutter_test.dart';

import 'results_test_app.dart';

// The results of a search to rent something (ST-113), as the API understood it.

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
}
