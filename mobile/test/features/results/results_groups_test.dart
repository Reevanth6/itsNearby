import 'package:flutter_test/flutter_test.dart';

import 'results_test_app.dart';

void main() {
  testWidgets("a grocer's tap fitting is related, under one heading with the rest (DEC-117)", (
    tester,
  ) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(1, kind: 'PROVIDER'),
        resultCard(2, changes: {'group': 'RELATED'}),
        resultCard(3, kind: 'PROVIDER', changes: {'group': 'RELATED'}),
      ]),
    );

    await app.search('plumber');

    expect(cardTitles(tester), ['Shop 1', 'Bulb 2', 'Shop 3']);
    expect(resultsHeading('Confirmed by providers'), findsNothing);
    expect(resultsHeading('Businesses and services'), findsOneWidget);
    expect(resultsHeading('Related results'), findsOneWidget);
    double topOf(Finder finder) => tester.getTopLeft(finder).dy;
    expect(topOf(resultsHeading('Related results')), greaterThan(topOf(find.text('Shop 1'))));
    expect(topOf(resultsHeading('Related results')), lessThan(topOf(find.text('Bulb 2'))));
  });
}
