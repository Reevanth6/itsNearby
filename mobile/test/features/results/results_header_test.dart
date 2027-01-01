import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/core/look/header_panel.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:itsnearby/features/customer/search/search_screen.dart';
import 'package:itsnearby/features/customer/search/suggestion_list.dart';
import 'package:itsnearby/features/provider/today/today_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/app_fonts.dart';
import '../../support/location_app.dart';
import 'results_test_app.dart';

// The results' header as the owner approved it (ST-097, DEC-121): Back, the logo and the account;
// the search box; the area; Filters and the quick choices.

void usePhone(WidgetTester tester, {Size size = const Size(360, 740), double textScale = 1}) {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
}

final _onPage = find.byType(ResultsScreen);
Finder _inBar(Finder finder) => find.descendant(of: find.byType(BrandBar), matching: finder);

void main() {
  // What fits is measured in the app's own letters; the tests' font is far wider.
  setUpAll(loadAppFonts);

  for (final textScale in [1.0, 1.3]) {
    testWidgets('the logo and the account are on top, then the search box, the area, and Filters '
        'with the quick choices, on a small phone with letters of $textScale', (tester) async {
      usePhone(tester, textScale: textScale);
      final app = await ResultsApp.open(tester, answer: (_) => resultsPage(resultCards(1, 3)));
      await app.search('bulb');

      expect(tester.takeException(), isNull);
      expect(tester.getSize(_inBar(find.byType(BrandLogo))), const Size(114, 28));
      expect(_inBar(find.widgetWithText(FilledButton, 'Sign in')).hitTestable(), findsOneWidget);
      final rows = [
        tester.getRect(find.byType(BrandBar)),
        tester.getRect(find.byType(SearchBoxButton)),
        // "last used" is said (LOC-01.8).
        tester.getRect(find.text('Near Koramangala · last used')),
        tester.getRect(find.widgetWithText(ActionChip, 'Filters')),
        tester.getRect(find.text('3 results within 5 km')),
      ];
      for (var row = 1; row < rows.length; row++) {
        expect(rows[row].top, greaterThanOrEqualTo(rows[row - 1].bottom), reason: 'row $row');
      }
      final change = tester.getRect(find.widgetWithText(TextButton, 'Change area'));
      expect(change.center.dy, moreOrLessEquals(rows[2].center.dy, epsilon: 1));
      expect(change.right, lessThanOrEqualTo(360));
      final openNow = tester.getRect(find.widgetWithText(FilterChip, 'Open now'));
      expect(openNow.center.dy, moreOrLessEquals(rows[3].center.dy, epsilon: 1));
      expect(openNow.right, lessThanOrEqualTo(360));
      expect(openNow.height, greaterThanOrEqualTo(48));
    });
  }

  testWidgets('a signed-in person has the account menu there; a switch to business mode shows it, '
      'not the results over it', (tester) async {
    final app = await ResultsApp.open(
      tester,
      signedInAs: 'refresh-0',
      hasProviderOnboarding: true,
      answer: (_) => resultsPage([resultCard(1)]),
    );
    app.identity.answers['/v1/provider/businesses'] = (_) => const {'items': <Object>[]};
    await app.search('bulb');

    await tester.tap(_inBar(find.byTooltip('Account')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Switch to business mode'));
    await tester.pumpAndSettle();

    expect(find.byType(TodayScreen), findsOneWidget);
    expect(_onPage, findsNothing);
  });

  testWidgets('the cross in the box opens the search with nothing typed', (tester) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('bulb');

    await tester.tap(find.byTooltip('Clear search text'));
    await tester.pumpAndSettle();

    expect(tester.widget<TextField>(find.byType(TextField)).controller!.text, isEmpty);
    expect(find.text('Browse categories'), findsOneWidget);
  });

  group('over the results', () {
    final semantics = find.bySemanticsLabel;

    testWidgets('how many there are, once all are shown, and what was searched for to a screen '
        'reader', (tester) async {
      final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
      await app.search('bulb');

      expect(find.text('1 result within 5 km'), findsOneWidget);
      expect(semantics('Results for “bulb”, 1 result within 5 km'), findsOneWidget);
    });

    testWidgets('"More than" while there are more to show', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (_) => resultsPage(resultCards(1, 20), next: 'c2', radiusKm: 10),
      );
      await app.search('bulb');

      expect(find.text('More than 20 results within 10 km'), findsOneWidget);
    });

    testWidgets('with none, what was searched for: the page says the rest', (tester) async {
      final app = await ResultsApp.open(tester, answer: (_) => resultsPage([]));
      await app.search('bulb');

      expect(find.text('Results for “bulb”'), findsOneWidget);
      expect(find.text('No matches within 5 km'), findsOneWidget);
    });
  });

  testWidgets('the search box holds the words, and opens the search with them, to change', (
    tester,
  ) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('bulb');
    expect(find.widgetWithText(SearchBoxButton, 'bulb'), findsOneWidget);
    expect(
      find.bySemanticsLabel('bulb, Search a product, service or shop'),
      findsOneWidget,
      reason: 'read as what it holds, then what it is for',
    );

    await tester.tap(find.byType(SearchBoxButton));
    await tester.pumpAndSettle();

    final field = tester.widget<TextField>(find.byType(TextField)).controller!;
    expect(field.text, 'bulb');
    // Their suggestions show at once, with nothing typed.
    expect(tester.widget<SuggestionList>(find.byType(SuggestionList)).asked, 'bulb');

    await app.search('led bulb');
    expect(find.widgetWithText(SearchBoxButton, 'led bulb'), findsOneWidget);
    expect(app.searches.last.queryParameters['q'], 'led bulb');
  });

  testWidgets('a search page brought back with something else in its place starts empty', (
    tester,
  ) async {
    await tester.pumpWidget(const SizedBox());
    final context = tester.element(find.byType(SizedBox));

    Widget pageOf(Object? arguments) =>
        (SearchScreen.route(context, arguments) as MaterialPageRoute<void>).builder(context);

    expect((pageOf('bulb') as SearchScreen).initialText, 'bulb');
    expect((pageOf(null) as SearchScreen).initialText, '');
    expect((pageOf(7) as SearchScreen).initialText, '');
  });

  testWidgets('an approximate area has the credit its licence asks for with it', (tester) async {
    usePhone(tester);
    final app = await ResultsApp.open(
      tester,
      hasArea: false,
      approximate: {'locality': koramangalaJson, 'attribution': 'IP Geolocation by DB-IP'},
      answer: (_) => resultsPage([resultCard(1)]),
    );
    await app.search('bulb');

    Finder inPanel(String text) =>
        find.descendant(of: find.byType(HeaderPanel), matching: find.text(text));
    expect(inPanel('Approximate area: Koramangala'), findsOneWidget);
    expect(inPanel('IP Geolocation by DB-IP'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('at twice the letters each part has its line, and the header scrolls away with the '
      'results (WCAG 1.4.4)', (tester) async {
    usePhone(tester, textScale: 2);
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage(resultCards(1, 6)));
    await app.search('bulb');

    expect(tester.takeException(), isNull);
    expect(tester.getSize(find.byType(BrandLogo)), const Size(114, 28));
    final area = tester.getRect(find.text('Near Koramangala · last used'));
    final change = tester.getRect(find.widgetWithText(TextButton, 'Change area'));
    expect(change.top, greaterThanOrEqualTo(area.bottom));

    await scrollResultsTo(tester, find.text('Bulb 6'), 300);
    expect(find.byType(HeaderPanel).hitTestable(), findsNothing);
    expect(find.byType(BrandLogo).hitTestable(), findsOneWidget);
  });

  testWidgets('with usual letters the header stays while the results scroll under it', (
    tester,
  ) async {
    usePhone(tester);
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage(resultCards(1, 12)));
    await app.search('bulb');

    await scrollResultsTo(tester, find.text('Bulb 12'), 300);

    expect(find.byType(SearchBoxButton).hitTestable(), findsOneWidget);
    expect(find.widgetWithText(ActionChip, 'Filters').hitTestable(), findsOneWidget);
    expect(find.text('12 results within 5 km').hitTestable(), findsNothing);
  });

  testWidgets('a quick choice at the end of the row stays in view after the new search', (
    tester,
  ) async {
    usePhone(tester, textScale: 2);
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('bulb');
    final last = find.widgetWithText(FilterChip, 'Verified');
    await tester.ensureVisible(last);
    await tester.pumpAndSettle();

    await tester.tap(last);
    await app.settle();

    expect(app.searches.last.queryParameters['verifiedOnly'], 'true');
    expect(tester.widget<FilterChip>(last).selected, isTrue);
    expect(last.hitTestable(), findsOneWidget);
  });

  testWidgets('until it is known who searches, the page has its header and its name', (
    tester,
  ) async {
    final held = Completer<void>();
    final app = await ResultsApp.open(
      tester,
      sessionStore: HeldSessionStore(held),
      answer: (_) => resultsPage([resultCard(1)]),
    );
    await app.search('bulb');

    expect(_onPage, findsOneWidget);
    expect(find.text('Results for “bulb”'), findsOneWidget);
    expect(find.bySemanticsLabel('Searching…'), findsOneWidget);
    expect(app.searches, isEmpty);

    held.complete();
    await app.settle();
    expect(cardTitles(tester), ['Bulb 1']);
  });
}
