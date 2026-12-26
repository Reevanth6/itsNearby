import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/features/customer/category_list_screen.dart';
import 'package:itsnearby/features/customer/location/location_picker_screen.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../support/test_app.dart';

const _homeServicesCluster = {
  'code': 'HOME_SERVICES',
  'name': 'Home services',
  'isRestricted': false,
};
const _retailCluster = {
  'code': 'EVERYDAY_RETAIL',
  'name': 'Groceries & daily needs',
  'isRestricted': false,
};
const _homeServices = {
  'id': 'c1',
  'slug': 'home-services',
  'name': 'Home services',
  'cluster': 'HOME_SERVICES',
  'hasChildren': true,
};
const _plumbing = {
  'id': 'c11',
  'slug': 'plumbing',
  'name': 'Plumbing',
  'cluster': 'HOME_SERVICES',
  'hasChildren': false,
};
const _electrician = {
  'id': 'c12',
  'slug': 'electrician',
  'name': 'Electrician',
  'cluster': 'HOME_SERVICES',
  'hasChildren': false,
};

/// A small taxonomy: two clusters; Home services (with children) and Plumbing at the cluster's top;
/// a search finds Plumbing.
Object? _taxonomy(RequestOptions request) => switch ((request.path, request.queryParameters)) {
  ('/v1/category-clusters', {'shortcuts': _}) => {
    'items': [_homeServicesCluster],
  },
  ('/v1/category-clusters', _) => {
    'items': [_homeServicesCluster, _retailCluster],
  },
  ('/v1/categories', {'parentId': _}) => {
    'items': [_plumbing, _electrician],
  },
  ('/v1/categories', {'q': 'zzz'}) => {'items': <Object>[]},
  ('/v1/categories', {'q': _}) => {
    'items': [_plumbing],
  },
  ('/v1/categories', {'cluster': 'EVERYDAY_RETAIL'}) => {'items': <Object>[]},
  _ => {
    'items': [_homeServices, _plumbing],
  },
};

Future<FakeHttpAdapter> _openAllCategories(
  WidgetTester tester, {
  Locale locale = const Locale('en'),
}) async {
  final adapter = FakeHttpAdapter(respond: _taxonomy);
  final container = testContainer(adapter);
  addTearDown(container.dispose);
  await pumpApp(tester, container, locale: locale);
  await tester.tap(find.byType(OutlinedButton).last);
  await tester.pumpAndSettle();
  return adapter;
}

Future<void> _tapTile(WidgetTester tester, String name) async {
  await tester.tap(find.widgetWithText(ListTile, name));
  await tester.pumpAndSettle();
}

Future<void> _search(WidgetTester tester, String text) async {
  await tester.enterText(find.byType(TextFormField), text);
  await tester.testTextInput.receiveAction(TextInputAction.search);
  await tester.pumpAndSettle();
}

List<String> _tileNames(WidgetTester tester) => [
  for (final tile in tester.widgetList<ListTile>(find.byType(ListTile)))
    (tile.title! as Text).data!,
];

void main() {
  testWidgets('All categories lists the clusters that have categories (SCR-MC-12)', (tester) async {
    final adapter = await _openAllCategories(tester);

    expect(find.widgetWithText(PageTitle, 'All categories'), findsOneWidget);
    expect(_tileNames(tester), ['Home services', 'Groceries & daily needs']);
    expect(adapter.requests.last.queryParameters, {'lang': 'en'});
    expect(find.widgetWithText(TextFormField, 'Search categories'), findsOneWidget);
  });

  testWidgets('a cluster lists its categories; one with sub-categories opens them (DEC-011)', (
    tester,
  ) async {
    final adapter = await _openAllCategories(tester);

    await _tapTile(tester, 'Home services');
    expect(adapter.requests.last.queryParameters, {'lang': 'en', 'cluster': 'HOME_SERVICES'});
    expect(_tileNames(tester), ['Home services', 'Plumbing']);
    // Only a category with sub-categories shows that it opens a list.
    expect(
      tester.widget<ListTile>(find.widgetWithText(ListTile, 'Home services')).trailing,
      isA<Icon>(),
    );
    expect(tester.widget<ListTile>(find.widgetWithText(ListTile, 'Plumbing')).trailing, isNull);

    await _tapTile(tester, 'Home services');
    expect(adapter.requests.last.queryParameters, {'lang': 'en', 'parentId': 'c1'});
    expect(_tileNames(tester), ['Plumbing', 'Electrician']);
  });

  testWidgets('choosing a category without sub-categories asks for an area first when none is '
      'known; leaving without one stays (DEC-016, ST-036)', (tester) async {
    await _openAllCategories(tester);
    await _tapTile(tester, 'Home services');

    await _tapTile(tester, 'Plumbing');
    expect(find.byType(LocationPickerScreen), findsOneWidget);

    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.byType(CategoryListScreen), findsOneWidget);
    expect(find.byType(ResultsScreen), findsNothing);
  });

  testWidgets('a search from All categories looks in every cluster', (tester) async {
    final adapter = await _openAllCategories(tester);

    await _search(tester, '  plumb  ');

    expect(adapter.requests.last.queryParameters, {'lang': 'en', 'q': 'plumb'});
    expect(find.widgetWithText(PageTitle, 'Categories matching “plumb”'), findsOneWidget);
    expect(_tileNames(tester), ['Plumbing']);
    // The search box keeps the query, ready to refine.
    expect(find.widgetWithText(TextFormField, 'plumb'), findsOneWidget);
  });

  testWidgets('a search from a cluster or its sub-categories stays within the cluster', (
    tester,
  ) async {
    final adapter = await _openAllCategories(tester);
    await _tapTile(tester, 'Home services');
    await _tapTile(tester, 'Home services');

    await _search(tester, 'tap');

    expect(adapter.requests.last.queryParameters, {
      'lang': 'en',
      'cluster': 'HOME_SERVICES',
      'q': 'tap',
    });
  });

  testWidgets('a blank search does nothing', (tester) async {
    final adapter = await _openAllCategories(tester);
    final requestsBefore = adapter.requests.length;

    await _search(tester, '   ');

    expect(find.byType(CategoryListScreen), findsNothing);
    expect(adapter.requests, hasLength(requestsBefore));
  });

  testWidgets('a search is cut to the 60 UTF-16 code units the API accepts', (tester) async {
    await _openAllCategories(tester);

    await tester.enterText(find.byType(TextFormField), 'a' * 70);

    expect(tester.widget<EditableText>(find.byType(EditableText)).controller.text, 'a' * 60);
  });

  testWidgets('a Kannada search is cut by code units, so the API never refuses it (DEC-010)', (
    tester,
  ) async {
    await _openAllCategories(tester, locale: const Locale('kn'));

    // 25 conjuncts of 3 code units each: 75 units, over the API's 60, in only 50 characters.
    await tester.enterText(find.byType(TextFormField), 'ಕ್ಷ' * 25);

    final text = tester.widget<EditableText>(find.byType(EditableText)).controller.text;
    expect(text, 'ಕ್ಷ' * 20);
    expect(text.length, 60);
  });

  testWidgets('says when nothing matches and when a list is empty', (tester) async {
    await _openAllCategories(tester);
    await _search(tester, 'zzz');
    expect(find.text('No categories match “zzz”.'), findsOneWidget);

    await tester.pageBack();
    await tester.pumpAndSettle();
    await _tapTile(tester, 'Groceries & daily needs');
    expect(find.text('No categories yet.'), findsOneWidget);
  });

  testWidgets('category screens are fully Kannada on a Kannada device (D013)', (tester) async {
    final adapter = await _openAllCategories(tester, locale: const Locale('kn'));
    expect(find.widgetWithText(PageTitle, 'ಎಲ್ಲಾ ವರ್ಗಗಳು'), findsOneWidget);
    expect(find.widgetWithText(TextFormField, 'ವರ್ಗಗಳನ್ನು ಹುಡುಕಿ'), findsOneWidget);

    await _search(tester, 'ನಲ್ಲಿ');

    expect(adapter.requests.last.queryParameters, {'lang': 'kn', 'q': 'ನಲ್ಲಿ'});
    expect(find.widgetWithText(PageTitle, '“ನಲ್ಲಿ” ಗೆ ಹೊಂದುವ ವರ್ಗಗಳು'), findsOneWidget);
  });

  group('when the API fails', () {
    Future<FakeHttpAdapter> openFailing(WidgetTester tester) async {
      final adapter = await _openAllCategories(tester);
      adapter.statusCode = 503;
      return adapter;
    }

    void recover(FakeHttpAdapter adapter) => adapter.statusCode = 200;

    testWidgets('a category list shows the error with a one-tap retry (WCAG 2.1 AA 2.5.1)', (
      tester,
    ) async {
      final adapter = await openFailing(tester);
      await _tapTile(tester, 'Home services');
      expect(find.text('Categories could not be loaded.'), findsOneWidget);

      recover(adapter);
      await tester.tap(find.widgetWithText(TextButton, 'Try again'));
      await tester.pumpAndSettle();

      expect(_tileNames(tester), ['Home services', 'Plumbing']);
    });

    testWidgets('pull-to-refresh also recovers a category list', (tester) async {
      final adapter = await openFailing(tester);
      await _tapTile(tester, 'Home services');

      recover(adapter);
      await tester.fling(find.byType(ListView), const Offset(0, 400), 1000);
      await tester.pumpAndSettle();

      expect(_tileNames(tester), ['Home services', 'Plumbing']);
    });

    testWidgets('All categories shows the error and recovers by retry and by refresh', (
      tester,
    ) async {
      final adapter = FakeHttpAdapter(respond: _taxonomy);
      final container = testContainer(adapter);
      addTearDown(container.dispose);
      await pumpApp(tester, container);
      adapter.statusCode = 503;
      await tester.tap(find.byType(OutlinedButton).last);
      await tester.pumpAndSettle();
      expect(find.text('Categories could not be loaded.'), findsOneWidget);

      recover(adapter);
      await tester.tap(find.widgetWithText(TextButton, 'Try again'));
      await tester.pumpAndSettle();
      expect(_tileNames(tester), ['Home services', 'Groceries & daily needs']);

      await tester.fling(find.byType(ListView), const Offset(0, 400), 1000);
      await tester.pumpAndSettle();
      expect(_tileNames(tester), ['Home services', 'Groceries & daily needs']);
    });
  });

  testWidgets('shows a spinner while a list loads', (tester) async {
    await _openAllCategories(tester);

    await tester.tap(find.widgetWithText(ListTile, 'Home services'));
    await tester.pump();

    // The new route's first frame is built offstage (for hero flights), while its list loads.
    expect(find.byType(CircularProgressIndicator, skipOffstage: false), findsOneWidget);
    await tester.pumpAndSettle();
  });
}
