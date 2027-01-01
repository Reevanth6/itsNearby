import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/features/customer/all_categories_screen.dart';
import 'package:itsnearby/features/customer/category_list_screen.dart';
import 'package:itsnearby/features/customer/customer_home_screen.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:itsnearby/features/customer/search/search_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'results_test_app.dart';

// SRCH-06.1 (ST-036 slice 3b, design §13): every way to the results is a route Android brings back
// after ending the app, so the results come back with the screens under them, and Back goes
// through those screens as before.

const _cluster = {'code': 'HOME_SERVICES', 'name': 'Home services', 'isRestricted': false};
const _electrical = {'id': 'cat-1', 'slug': 'electrical', 'name': 'Electrical'};
const _bulbs = {'id': 'cat-2', 'slug': 'bulbs', 'name': 'Bulbs', 'hasChildren': false};

/// The cluster holds Electrical, whose child is Bulbs; a category search finds Bulbs.
Object? _categories(RequestOptions request) => switch (request.queryParameters) {
  {'parentId': _} || {'q': _} => {
    'items': [_bulbs],
  },
  _ => {
    'items': [
      {..._electrical, 'hasChildren': true},
    ],
  },
};

Future<ResultsApp> _open(WidgetTester tester, {List<Object?> cards = const []}) async {
  final app = await ResultsApp.open(tester, answer: (_) => resultsPage(cards));
  app.identity.answers['/v1/category-clusters'] = (_) => {
    'items': [_cluster],
  };
  app.identity.answers['/v1/categories'] = _categories;
  return app;
}

Future<void> _tap(WidgetTester tester, ResultsApp app, String text) async {
  await tester.tap(find.text(text).last);
  await app.settle();
}

Future<void> _back(WidgetTester tester) async {
  await tester.binding.handlePopRoute();
  await tester.pumpAndSettle();
}

Finder _titled(String title) => find.widgetWithText(PageTitle, title);

void main() {
  testWidgets('a typed search comes back over the search screen and the home', (tester) async {
    final app = await _open(tester, cards: [resultCard(1)]);
    await app.search('bulb');

    await restartFromSavedState(tester, app.container);
    await app.settle();

    expect(find.text('1 result within 5 km'), findsOneWidget);
    expect(cardTitles(tester), ['Bulb 1']);
    await _back(tester);
    expect(find.byType(SearchScreen), findsOneWidget);
    await _back(tester);
    expect(find.byType(CustomerHomeScreen), findsOneWidget);
  });

  testWidgets("a sub-category's results come back over its parent, the cluster and all "
      'categories', (tester) async {
    final app = await _open(tester, cards: [resultCard(1)]);
    await _tap(tester, app, 'All categories');
    await _tap(tester, app, 'Home services');
    await _tap(tester, app, 'Electrical');
    await _tap(tester, app, 'Bulbs');

    await restartFromSavedState(tester, app.container);
    await app.settle();

    expect(_titled('Bulbs'), findsOneWidget);
    expect(app.searches.last.queryParameters, containsPair('categoryId', 'cat-2'));
    await _back(tester);
    expect(_titled('Electrical'), findsOneWidget);
    expect(find.text('Bulbs'), findsOneWidget);
    await _back(tester);
    expect(_titled('Home services'), findsOneWidget);
    await _back(tester);
    expect(find.byType(AllCategoriesScreen), findsOneWidget);
    await _back(tester);
    expect(find.byType(CustomerHomeScreen), findsOneWidget);
  });

  testWidgets("a category search's results come back over the search", (tester) async {
    final app = await _open(tester, cards: [resultCard(1)]);
    await _tap(tester, app, 'All categories');
    await _tap(tester, app, 'Home services');
    await tester.enterText(find.widgetWithText(TextFormField, 'Search categories'), 'bul');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await app.settle();
    await _tap(tester, app, 'Bulbs');

    await restartFromSavedState(tester, app.container);
    await app.settle();

    expect(_titled('Bulbs'), findsOneWidget);
    await _back(tester);
    expect(_titled('Categories matching “bul”'), findsOneWidget);
    await _back(tester);
    expect(_titled('Home services'), findsOneWidget);
  });

  testWidgets('all categories opened from no results comes back over them', (tester) async {
    final app = await _open(tester);
    await app.search('zzz');
    await _tap(tester, app, 'Browse categories');

    await restartFromSavedState(tester, app.container);
    await app.settle();

    expect(find.byType(AllCategoriesScreen), findsOneWidget);
    await _back(tester);
    expect(find.text('No matches within 5 km'), findsOneWidget);
    await _back(tester);
    expect(find.byType(SearchScreen), findsOneWidget);
  });

  group("arguments another version wrote, that don't read", () {
    testWidgets('open an empty search, or the root categories', (tester) async {
      await tester.pumpWidget(const SizedBox.shrink());
      final context = tester.element(find.byType(SizedBox));
      Widget screenOf(Route<void> route) => (route as MaterialPageRoute<void>).builder(context);

      final results = screenOf(ResultsScreen.route(context, {'text': 7})) as ResultsScreen;
      final categories =
          screenOf(CategoryListScreen.route(context, {'name': 7})) as CategoryListScreen;

      expect(results.query.text, isEmpty);
      expect(results.query.category, isNull);
      expect(results.query.origin, isNull);
      expect((categories.scope, categories.parentId, categories.isSearch), (null, null, false));
    });
  });
}
