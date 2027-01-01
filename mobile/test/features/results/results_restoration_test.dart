import 'dart:math';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_api.dart';
import 'package:itsnearby/features/customer/results/results_controller.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/last_results.dart';
import '../../support/location_app.dart';
import '../../support/test_app.dart';
import 'results_test_app.dart';

// SRCH-06.1 on Android (ST-036 slice 3b, design §13): after Android ends the app in the
// background, the results come back with their cards and place for up to 30 minutes after they
// were last used. The restart keeps the ProviderContainer's stores, as the session and the area are
// on the phone anyway.

/// [total] cards, paged as the API pages them: the cursor is the number of cards already sent.
Object? Function(RequestOptions) _catalog(int total) => (request) {
  final from = int.parse(request.queryParameters['cursor'] as String? ?? '0');
  final to = min(from + int.parse(request.queryParameters['limit'] as String), total);
  return resultsPage(resultCards(from + 1, to), next: to < total ? '$to' : null);
};

/// The searches after the first [skipped], as `cursor/limit`.
List<String> _askedAfter(ResultsApp app, int skipped) => [
  for (final search in app.searches.skip(skipped))
    '${search.queryParameters['cursor']}/${search.queryParameters['limit']}',
];

ScrollPosition _listPosition(WidgetTester tester) => tester
    .state<ScrollableState>(
      find
          .byWidgetPredicate(
            (widget) => widget is Scrollable && widget.axisDirection == AxisDirection.down,
          )
          .last,
    )
    .position;

/// The user scrolls back a little and leaves the list there: where it is then.
Future<double> _scrollBackALittle(WidgetTester tester) async {
  await tester.drag(find.byType(ListView).last, const Offset(0, 300));
  await tester.pumpAndSettle();
  return _listPosition(tester).pixels;
}

void main() {
  late DateTime now;
  setUp(() => now = locationNow);

  Future<ResultsApp> searchBulb(
    WidgetTester tester,
    Object? Function(RequestOptions) answer, {
    FakeLastResultsStore? lastResultsStore,
  }) async {
    final app = await ResultsApp.open(
      tester,
      clock: () => now,
      answer: answer,
      lastResultsStore: lastResultsStore,
    );
    await app.search('bulb');
    return app;
  }

  Future<void> restart(WidgetTester tester, ResultsApp app, {required Duration after}) async {
    now = now.add(after);
    await restartFromSavedState(tester, app.container);
    await app.settle();
  }

  group('within 30 minutes of its last use (SRCH-06.1)', () {
    testWidgets('45 cards come back in one page of 50, at the same place', (tester) async {
      final app = await searchBulb(tester, _catalog(45));
      await scrollResultsTo(tester, find.text('Bulb 45'), 300);
      final offset = await _scrollBackALittle(tester);
      final asked = app.searches.length;

      await restart(tester, app, after: restoredListFor);

      expect(find.widgetWithText(SearchBoxButton, 'bulb'), findsOneWidget);
      expect(_askedAfter(app, asked), ['null/$restoredPageLimit']);
      expect(_listPosition(tester).pixels, offset);
      // Its title is at the top, above the place it came back at.
      await scrollResultsTo(tester, find.text('45 results within 5 km'), -600);
    });

    testWidgets('80 cards come back in two pages of 50; the offline store keeps 20 of the first; '
        'then pages of 20 go on', (tester) async {
      final store = FakeLastResultsStore();
      final app = await searchBulb(tester, _catalog(200), lastResultsStore: store);
      await scrollResultsTo(tester, find.text('Bulb 70'), 300);
      final offset = await _scrollBackALittle(tester);
      final asked = app.searches.length;

      await restart(tester, app, after: const Duration(minutes: 10));

      expect(_askedAfter(app, asked), ['null/50', '50/50']);
      expect(_listPosition(tester).pixels, offset);
      expect(store.searches.single.answer['results'], hasLength(searchPageSize));
      await scrollResultsTo(tester, find.text('Bulb 101'), 300);
      expect(_askedAfter(app, asked).skip(2), ['100/$searchPageSize']);
    });

    testWidgets('the app leaving the front counts as a use', (tester) async {
      final app = await searchBulb(tester, _catalog(45));
      await scrollResultsTo(tester, find.text('Bulb 45'), 300);
      final asked = app.searches.length;

      now = now.add(const Duration(minutes: 20));
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pump();
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await restart(tester, app, after: const Duration(minutes: 25));

      expect(_askedAfter(app, asked), ['null/50']);
    });

    testWidgets('a second page that fails leaves the 50 with the error under them; Try again then '
        'asks a page of 20', (tester) async {
      collectReportedErrors();
      var isFailing = true;
      final catalog = _catalog(200);
      final app = await searchBulb(
        tester,
        (request) => isFailing && request.queryParameters['cursor'] == '$restoredPageLimit'
            ? const FakeResponse(500)
            : catalog(request),
      );
      await scrollResultsTo(tester, find.text('Bulb 30'), 300);
      // Reached in pages of 20, the list holds 60 cards before the restart.
      await scrollResultsTo(tester, find.text('Bulb 55'), 300);
      final asked = app.searches.length;

      await restart(tester, app, after: const Duration(minutes: 5));

      expect(_askedAfter(app, asked), ['null/50', '50/50']);
      await scrollResultsTo(tester, find.text("We couldn't load the results."), 300);
      expect(find.text('Bulb 50'), findsOneWidget);
      expect(find.text('Bulb 51'), findsNothing);

      isFailing = false;
      await tester.tap(find.text('Try again').last);
      await app.settle();
      expect(_askedAfter(app, asked).skip(2).first, '50/$searchPageSize');
    });

    testWidgets('a radius and a filter chosen on the screen come back with it, from the top', (
      tester,
    ) async {
      final app = await searchBulb(tester, _catalog(45));
      await scrollResultsTo(tester, find.text('Bulb 30'), 300);
      await tester.tap(find.widgetWithText(ActionChip, 'Filters'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(ChoiceChip, '10 km'));
      await tester.ensureVisible(find.text('Verified businesses only'));
      await tester.tap(find.text('Verified businesses only'));
      await tester.pump();
      await tester.ensureVisible(find.text('Apply filters'));
      await tester.tap(find.text('Apply filters'));
      await app.settle();

      await restart(tester, app, after: const Duration(minutes: 1));

      expect(app.searches.last.queryParameters, containsPair('radiusKm', '10'));
      expect(app.searches.last.queryParameters, containsPair('verifiedOnly', 'true'));
      expect(find.widgetWithText(InputChip, 'Within 10 km'), findsOneWidget);
      expect(
        tester.widget<FilterChip>(find.widgetWithText(FilterChip, 'Verified')).selected,
        isTrue,
      );
      expect(_listPosition(tester).pixels, 0);
    });

    testWidgets('a restored search that now fails shows the failure', (tester) async {
      collectReportedErrors();
      var isFailing = false;
      final app = await searchBulb(
        tester,
        (request) => isFailing ? const FakeResponse(500) : _catalog(45)(request),
      );
      await scrollResultsTo(tester, find.text('Bulb 45'), 300);

      isFailing = true;
      await restart(tester, app, after: const Duration(minutes: 1));

      expect(find.text("We couldn't load the results."), findsOneWidget);
    });
  });

  group('otherwise from the top, with a page of 20', () {
    for (final (name, after) in [
      ('more than 30 minutes after its last use', restoredListFor + const Duration(seconds: 1)),
      ('a last use in the future (the clock was set back)', const Duration(minutes: -1)),
    ]) {
      testWidgets(name, (tester) async {
        final app = await searchBulb(tester, _catalog(45));
        await scrollResultsTo(tester, find.text('Bulb 45'), 300);
        final asked = app.searches.length;

        await restart(tester, app, after: after);

        expect(_askedAfter(app, asked), ['null/$searchPageSize']);
        expect(_listPosition(tester).pixels, 0);
        expect(find.text('Bulb 1'), findsOneWidget);

        // Ended again a minute later: the list from the top is the one that comes back.
        await restart(tester, app, after: const Duration(minutes: 1));
        expect(_listPosition(tester).pixels, 0);
      });
    }

    testWidgets('a list never used: no results, so no time', (tester) async {
      final app = await searchBulb(tester, (_) => resultsPage([]));
      final asked = app.searches.length;

      await restart(tester, app, after: Duration.zero);

      expect(_askedAfter(app, asked), ['null/$searchPageSize']);
      expect(find.text('No matches within 5 km'), findsOneWidget);
    });
  });
}
