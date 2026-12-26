import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/core/look/header_panel.dart';
import 'package:itsnearby/features/customer/location/locality_search.dart';
import 'package:itsnearby/features/customer/location/location_chip.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:itsnearby/features/customer/search/search_screen.dart';
import 'package:itsnearby/features/customer/search/suggestion_list.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/location_app.dart';
import 'results_test_app.dart';

// The search page's header as the owner approved it (DEC-095): Back, the logo and the area; the
// search box; the distances and Filters.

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
  setUpAll(() async {
    final inter = FontLoader('Inter');
    for (final weight in ['Regular', 'SemiBold', 'Bold', 'ExtraBold']) {
      inter.addFont(rootBundle.load('assets/fonts/Inter-$weight.ttf'));
    }
    await inter.load();
  });

  testWidgets('the logo is on top with the area beside it, then the search box, the distances and '
      'Filters, all in view on a small phone', (tester) async {
    usePhone(tester);
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage(resultCards(1, 3)));
    await app.search('bulb');

    expect(tester.takeException(), isNull);
    expect(_inBar(find.byType(BrandLogo)), findsOneWidget);
    // "last used" is said (LOC-01.8), under the area's name.
    expect(_inBar(find.text('Koramangala\nlast used')), findsOneWidget);
    expect(find.bySemanticsLabel('Koramangala · last used, search location'), findsOneWidget);
    final logo = tester.getRect(find.byType(BrandLogo));
    final area = tester.getRect(find.byType(AreaButton));
    expect(logo.size, const Size(114, 28));
    expect(logo.right, lessThan(area.left));
    expect(area.right, lessThanOrEqualTo(360));
    expect(area.height, greaterThanOrEqualTo(48));

    final box = tester.getRect(find.byType(SearchBoxButton));
    final auto = tester.getRect(find.widgetWithText(ChoiceChip, 'Auto'));
    final filters = tester.getRect(find.widgetWithText(ActionChip, 'Filters'));
    expect(box.top, greaterThan(logo.bottom));
    expect(auto.top, greaterThan(box.bottom));
    expect(filters.center.dy, moreOrLessEquals(auto.center.dy, epsilon: 1));
    expect(filters.right, lessThanOrEqualTo(360));
  });

  testWidgets('at letters 1.3 times the usual, the distances and Filters still share a row', (
    tester,
  ) async {
    usePhone(tester, textScale: 1.3);
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('bulb');

    expect(tester.takeException(), isNull);
    final auto = tester.getRect(find.widgetWithText(ChoiceChip, 'Auto'));
    final filters = tester.getRect(find.widgetWithText(ActionChip, 'Filters'));
    expect(filters.center.dy, moreOrLessEquals(auto.center.dy, epsilon: 1));
    expect(filters.left, greaterThan(auto.right));
    expect(filters.right, lessThanOrEqualTo(360));
    expect(tester.getRect(find.byType(AreaButton)).right, lessThanOrEqualTo(360));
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

  testWidgets('an area too long for the bar goes under it, whole', (tester) async {
    usePhone(tester);
    final app = await ResultsApp.open(
      tester,
      hasArea: false,
      approximate: {'locality': koramangalaJson, 'attribution': 'IP Geolocation by DB-IP'},
      answer: (_) => resultsPage([resultCard(1)]),
    );
    await app.search('bulb');

    expect(_inBar(find.byType(AreaButton)), findsNothing);
    expect(
      find.descendant(
        of: find.byType(HeaderPanel),
        matching: find.text('Approximate area: Koramangala · Change'),
      ),
      findsOneWidget,
    );
    // The credit its licence asks for stays with it.
    expect(find.text('IP Geolocation by DB-IP'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  for (final (name, isBeside) in [
    ('Vinayaka Layout', true), // 15 letters
    ('Bommanahalli', true),
    ('WWWWWWWWWWWWWW', false), // 14, all wide
    ('Hosur Sarjapura Road Layout', false),
  ]) {
    testWidgets('$name is ${isBeside ? 'beside' : 'under'} the logo, by its width', (tester) async {
      usePhone(tester);
      final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
      await app.search('bulb');
      app.identity.answers['/v1/localities'] = (_) => {
        'items': [
          {...koramangalaJson, 'id': 'locality-9', 'name': name},
        ],
      };
      await tester.tap(find.byType(AreaButton));
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextField), 'ho');
      await tester.pump(localitySearchDebounce);
      await tester.pumpAndSettle();
      await tester.tap(find.text(name).last);
      await tester.pumpAndSettle();

      expect(tester.takeException(), isNull);
      expect(_inBar(find.byType(AreaButton)), isBeside ? findsOneWidget : findsNothing);
      expect(find.text(name), findsOneWidget);
      expect(tester.getSize(find.byType(BrandLogo)), const Size(114, 28));
      expect(tester.getRect(find.byType(AreaButton)).right, lessThanOrEqualTo(360));
    });
  }

  testWidgets('a short area last used goes under the bar at 1.8 times the letters, as two lines of '
      'them are higher than it', (tester) async {
    usePhone(tester, textScale: 1.8);
    final app = await ResultsApp.open(
      tester,
      area: LocalityChoice(
        point: koramangala.point,
        localityId: 'locality-8',
        chosenAt: koramangala.chosenAt,
        label: 'BTM',
      ),
      answer: (_) => resultsPage([resultCard(1)]),
    );
    await app.search('bulb');

    expect(_inBar(find.byType(AreaButton)), findsNothing);
    expect(find.text('BTM · last used'), findsOneWidget);
  });

  testWidgets('at twice the letters each part has its line, and the header scrolls away with the '
      'results (WCAG 1.4.4)', (tester) async {
    usePhone(tester, textScale: 2);
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage(resultCards(1, 6)));
    await app.search('bulb');

    expect(tester.takeException(), isNull);
    expect(tester.getSize(find.byType(BrandLogo)), const Size(114, 28));
    expect(_inBar(find.byType(AreaButton)), findsNothing);
    expect(find.text('Koramangala · last used'), findsOneWidget);
    final auto = tester.getRect(find.widgetWithText(ChoiceChip, 'Auto'));
    final filters = tester.getRect(find.widgetWithText(ActionChip, 'Filters'));
    expect(filters.top, greaterThanOrEqualTo(auto.bottom));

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
    expect(find.text('Results for “bulb”').hitTestable(), findsNothing);
  });

  testWidgets('the distance chosen at the end of the row stays in view after the new search', (
    tester,
  ) async {
    usePhone(tester, textScale: 2);
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    await app.search('bulb');
    final farthest = find.widgetWithText(ChoiceChip, '50 km');
    await tester.ensureVisible(farthest);
    await tester.pumpAndSettle();

    await tester.tap(farthest);
    await app.settle();

    expect(app.searches.last.queryParameters['radiusKm'], '50');
    expect(tester.widget<ChoiceChip>(farthest).selected, isTrue);
    expect(farthest.hitTestable(), findsOneWidget);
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
