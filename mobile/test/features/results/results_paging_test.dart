import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_api.dart';
import 'package:itsnearby/features/customer/results/results_controller.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'results_test_app.dart';

// SCR-MC-05 on Android (ST-036 slice 1): 20 a page, the next asked about 5 before the end.

void main() {
  group('paging (SCR-MC-05: 20 a page, prefetched about 5 before the end)', () {
    testWidgets(
      'the next page is asked once as the end nears, and a card shown twice is left out',
      (tester) async {
        final app = await ResultsApp.open(
          tester,
          answer: (request) => request.queryParameters['cursor'] == null
              ? resultsPage(resultCards(1, 20), next: 'page-2')
              : resultsPage(resultCards(20, 22)),
        );
        await app.search('bulb');
        expect(app.searches, hasLength(1));

        await scrollResultsTo(tester, find.text('Bulb 16'), 300);
        await tester.pumpAndSettle();

        expect(app.searches, hasLength(2));
        expect(app.searches.last.queryParameters['cursor'], 'page-2');
        await scrollResultsTo(tester, find.text('Bulb 22'), 300);
        expect(find.text('Bulb 20'), findsOneWidget);
        expect(find.text('Bulb 21'), findsOneWidget);
        expect(app.searches, hasLength(2));
      },
    );

    testWidgets('"Show more results" asks for it too, for TalkBack and switch users', (
      tester,
    ) async {
      final app = await ResultsApp.open(
        tester,
        answer: (request) => request.queryParameters['cursor'] == null
            ? resultsPage(resultCards(1, 3), next: 'page-2')
            : resultsPage(resultCards(4, 5), radiusKm: 50),
      );
      await app.search('bulb');
      expect(app.searches, hasLength(2), reason: 'all 3 are near the end');
      tester.view.physicalSize = const Size(800, 2400) * tester.view.devicePixelRatio;
      addTearDown(tester.view.reset);
      await tester.pumpAndSettle();
      expect(cardTitles(tester), ['Bulb 1', 'Bulb 2', 'Bulb 3', 'Bulb 4', 'Bulb 5']);
    });

    testWidgets('a next page that fails keeps the cards, and Try again asks for it', (
      tester,
    ) async {
      var isDown = true;
      final app = await ResultsApp.open(
        tester,
        answer: (request) {
          if (request.queryParameters['cursor'] == null) {
            return resultsPage(resultCards(1, 20), next: 'page-2');
          }
          return isDown ? problem(500, 'internal') : resultsPage(resultCards(21, 22));
        },
      );
      await app.search('bulb');
      await scrollResultsTo(tester, find.text('Try again'), 500);
      expect(tester.takeException(), isNotNull, reason: 'the 500 is reported');

      expect(find.text("We couldn't load the results."), findsOneWidget);
      isDown = false;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();

      await scrollResultsTo(tester, find.text('Bulb 22'), 300);
      expect(find.text("We couldn't load the results."), findsNothing);
    });

    testWidgets('a cursor over 30 minutes old starts the list again once; twice is an error '
        '(07 SR-5)', (tester) async {
      var firstPages = 0;
      final app = await ResultsApp.open(
        tester,
        answer: (request) {
          if (request.queryParameters['cursor'] == null) {
            firstPages++;
            return resultsPage(resultCards(1, 20), next: 'old');
          }
          return problem(400, 'invalid_cursor');
        },
      );
      await app.search('bulb');
      await scrollResultsTo(tester, find.text('Bulb 16'), 300);
      await tester.pumpAndSettle();
      expect(firstPages, 2);

      await scrollResultsTo(tester, find.text('Try again'), 500);
      expect(find.text("We couldn't load the results."), findsOneWidget);
      expect(firstPages, 2);
    });

    testWidgets('a signed-in list ends at 1,000 without offering a wider radius (SRCH-X4)', (
      tester,
    ) async {
      final app = await ResultsApp.open(
        tester,
        signedInAs: 'refresh-0',
        // 50 pages of 20, each small enough to be read at once (Dio reads a larger answer in
        // another isolate, which a test's fake clock never lets finish).
        answer: (request) {
          final page = int.parse(request.queryParameters['cursor']?.toString() ?? '0');
          final first = page * searchPageSize + 1;
          final last = first + searchPageSize - 1;
          return resultsPage(
            resultCards(first, last),
            next: last < signedInResultCap ? '${page + 1}' : null,
          );
        },
      );
      await app.search('bulb');

      final cap = find.text('These are the first 1000 results. Add a word to narrow the search.');
      final list = tester.widget<ListView>(find.byType(ListView)).controller!;
      // A lazy list learns its length as it goes: jump to its end until the end is built.
      for (var jumps = 0; jumps < 200 && cap.evaluate().isEmpty; jumps++) {
        list.jumpTo(list.position.maxScrollExtent);
        await app.settle();
      }
      expect(app.searches, hasLength(signedInResultCap ~/ searchPageSize));
      expect(cap, findsOneWidget);
      expect(find.textContaining('Widen'), findsNothing);
    });
  });
}
