import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_suggestions.dart';
import 'package:itsnearby/features/customer/search/recent_searches_section.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:itsnearby/features/customer/search/suggestion_list.dart';
import 'package:material_ui/material_ui.dart';

import 'recent_searches.dart';
import 'test_app.dart';

// Steps of the search page (SCR-MC-04) shared by its widget tests.

/// What the home's box is called, and what both boxes show while empty.
const searchBoxName = 'Search a product, service or shop';
const searchHint = 'Product, service or shop';
const suggestionsPath = '/v1/search/suggestions';

Map<String, Object?> suggestionAnswer(String text, String kind, {String locale = 'en'}) => {
  'text': text,
  'kind': kind,
  'id': kind == 'RECENT' ? null : 'id-$text',
  'locale': locale,
};

/// Plumbing's suggestions, in an order the screen must regroup.
const plumbingSuggestions = {
  'suggestions': [
    {'text': 'Plumbers Lane', 'kind': 'LOCALITY', 'id': 'locality-1', 'locale': 'en'},
    {'text': 'Plumbing', 'kind': 'CATEGORY', 'id': 'category-1', 'locale': 'en'},
    {'text': 'Plumbo taps', 'kind': 'BRAND', 'id': 'brand-1', 'locale': 'en'},
  ],
  'didYouMean': null,
};

/// The API answering [suggestions] to every ask for suggestions.
FakeHttpAdapter suggestionsApi([Object? suggestions = plumbingSuggestions]) =>
    FakeHttpAdapter(respond: (request) => request.path == suggestionsPath ? suggestions : null);

List<RequestOptions> suggestionAsks(FakeHttpAdapter adapter) => [
  for (final request in adapter.requests)
    if (request.path == suggestionsPath) request,
];

/// The home with a guest's [recents] on this phone, then its search box tapped.
Future<FakeRecentSearchStore> openSearch(
  WidgetTester tester,
  FakeHttpAdapter adapter, {
  List<String> recents = const [],
  Locale locale = const Locale('en'),
}) async {
  final store = FakeRecentSearchStore.holding(recents);
  final container = testContainer(adapter, recentSearchStore: store);
  addTearDown(container.dispose);
  await pumpApp(tester, container, locale: locale);
  await tester.tap(find.byType(SearchBoxButton));
  await tester.pumpAndSettle();
  return store;
}

Future<void> typeSearch(WidgetTester tester, String text) async {
  await tester.enterText(find.byType(TextField), text);
  await tester.pump(suggestionDelay);
  await tester.pumpAndSettle();
}

/// What the list shows, top to bottom: group headings and suggestions.
List<String> shownSuggestions(WidgetTester tester) => [
  for (final text in tester.widgetList<Text>(
    find.descendant(of: find.byType(SuggestionList), matching: find.byType(Text)),
  ))
    text.data ?? text.textSpan!.toPlainText(),
];

/// The recent searches before anything is typed, top to bottom.
List<String> shownRecents(WidgetTester tester) => [
  for (final tile in tester.widgetList<ListTile>(
    find.descendant(of: find.byType(RecentSearchesSection), matching: find.byType(ListTile)),
  ))
    (tile.title! as Text).data!,
];

String typedSearch(WidgetTester tester) =>
    tester.widget<TextField>(find.byType(TextField)).controller!.text;
