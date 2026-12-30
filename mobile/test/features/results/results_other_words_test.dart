import 'package:flutter_test/flutter_test.dart';

import 'results_test_app.dart';

// A search that found nothing under the typed words, answered with others (DEC-110, BUG-007).

void main() {
  testWidgets('other words than the typed ones are said above what they found, shops first when a '
      'shop is asked for (DEC-110, BUG-007, BUG-011)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage(
        [resultCard(1, kind: 'PROVIDER'), resultCard(2)],
        query: {'raw': 'carpentar shop', 'searchedFor': 'carpenter shop'},
      ),
    );

    await app.search('carpentar shop');

    final said = find.text(
      'Nothing found for “carpentar shop”. Showing results for “carpenter shop”.',
    );
    double topOf(Finder finder) => tester.getTopLeft(finder).dy;
    expect(topOf(said), lessThan(topOf(resultsHeading('Businesses and services'))));
    expect(
      topOf(resultsHeading('Businesses and services')),
      lessThan(topOf(resultsHeading('Confirmed by providers'))),
    );
  });

  testWidgets('a list with nothing left to show is not "showing results" for other words', (
    tester,
  ) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([], query: {'raw': 'carpentar', 'searchedFor': 'carpenter'}),
    );

    await app.search('carpentar');

    expect(find.textContaining('Showing results for'), findsNothing);
  });
}
