import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/customer/results/results_controller.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'results_test_app.dart';

// SCR-MC-05 on Android (ST-036 slice 1): loading, slow, busy, rate limited, offline, failed.

void main() {
  group('states (UX-ST-01, -03, -07)', () {
    testWidgets('6 skeletons while loading; after 8 s "slow connection" with Try again, which asks '
        'afresh', (tester) async {
      final held = Completer<Object?>();
      var asked = 0;
      final app = await ResultsApp.open(
        tester,
        answer: (_) => ++asked == 1 ? held.future : resultsPage([resultCard(1)]),
      );
      await tester.tap(find.byType(SearchBoxButton));
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextField), 'bulb');
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 400));

      expect(find.bySemanticsLabel('Searching…'), findsOneWidget);
      expect(find.text('Still loading… slow connection'), findsNothing);
      await tester.pump(slowSearchAfter);
      expect(find.text('Still loading… slow connection'), findsOneWidget);

      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(cardTitles(tester), ['Bulb 1']);
      expect(app.searches, hasLength(2));
      held.complete(resultsPage([resultCard(9)]));
      await tester.pumpAndSettle();
      expect(cardTitles(tester), ['Bulb 1'], reason: 'the first answer was cancelled');
    });

    testWidgets('a slow next page says so under the cards', (tester) async {
      final held = Completer<Object?>();
      final app = await ResultsApp.open(
        tester,
        answer: (request) => request.queryParameters['cursor'] == null
            ? resultsPage(resultCards(1, 2), next: 'page-2', radiusKm: 50)
            : held.future,
      );
      await app.search('bulb');
      await tester.pump(slowSearchAfter);

      expect(find.text('Still loading… slow connection'), findsOneWidget);
      held.complete(resultsPage([], radiusKm: 50));
      await tester.pumpAndSettle();
      expect(find.text('That is everything within 50 km.'), findsOneWidget);
    });

    testWidgets('503 is "busy", never "no results"; Try again waits for Retry-After and the search '
        'is asked only once on its own (DEC-025 item 2, S-4)', (tester) async {
      var isBusy = true;
      final app = await ResultsApp.open(
        tester,
        answer: (_) => isBusy
            ? problem(503, 'search_busy', retryAfterSeconds: 3)
            : resultsPage([resultCard(1)]),
      );
      await app.search('bulb');

      expect(find.text('Search is busy. Try again in a moment.'), findsOneWidget);
      expect(find.textContaining('No matches'), findsNothing);
      expect(
        tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Try again')).onPressed,
        isNull,
      );
      await tester.pump(const Duration(seconds: 10));
      expect(app.searches, hasLength(1));

      expect(find.text('Search was busy. You can try again now.'), findsOneWidget);
      isBusy = false;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(cardTitles(tester), ['Bulb 1']);
    });

    testWidgets('429 counts down mm:ss, then Try again works', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (_) => problem(429, 'rate_limited', retryAfterSeconds: 62),
      );
      await app.search('bulb');

      expect(find.text('Too many searches. Try again in 1:02.'), findsOneWidget);
      await tester.pump(const Duration(seconds: 3));
      expect(find.text('Too many searches. Try again in 0:59.'), findsOneWidget);
      await tester.pump(const Duration(seconds: 59));
      expect(find.text('Too many searches. You can try again now.'), findsOneWidget);
      expect(
        tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Try again')).onPressed,
        isNotNull,
      );

      await tester.tap(find.text('Try again'));
      await tester.pump(const Duration(milliseconds: 100));
      expect(app.searches, hasLength(2));
    });

    testWidgets('429 with no wait left can be tried again at once', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (_) => problem(429, 'rate_limited', retryAfterSeconds: 0),
      );
      await app.search('bulb');

      expect(find.text('Too many searches. You can try again now.'), findsOneWidget);
    });

    testWidgets('another failure shows the reference for support', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (_) => const FakeResponse(
          500,
          {'code': 'internal'},
          {
            'x-correlation-id': ['corr-9'],
          },
        ),
      );
      await app.search('bulb');
      expect(tester.takeException(), isNotNull);

      expect(find.text("We couldn't load the results."), findsOneWidget);
      expect(find.text('Reference: corr-9'), findsOneWidget);
    });

    testWidgets('no connection says offline', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (request) =>
            throw DioException.connectionError(requestOptions: request, reason: 'offline'),
      );
      await app.search('bulb');

      expect(find.text("You're offline. Check your connection and try again."), findsOneWidget);
    });
  });
}
