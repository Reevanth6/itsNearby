import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/features/customer/all_categories_screen.dart';
import 'package:itsnearby/features/customer/category_list_screen.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:itsnearby/main.dart';
import 'package:material_ui/material_ui.dart';

import '../support/test_app.dart';

const _homeServices = {'code': 'HOME_SERVICES', 'name': 'Home services', 'isRestricted': false};
const _applianceRepair = {
  'code': 'APPLIANCE_REPAIR',
  'name': 'Appliance repair',
  'isRestricted': false,
};

void _recover(FakeHttpAdapter adapter) {
  adapter
    ..statusCode = 200
    ..body = {
      'items': [_homeServices],
    };
}

/// The home's tiles, in the order shown.
List<String> _tiles(WidgetTester tester) => [
  for (final button in tester.widgetList<OutlinedButton>(find.byType(OutlinedButton)))
    // The area button, above them, has an arrow beside its text.
    if (button.child case Text(:final data?)) data,
];

/// The home's shortcut requests; the location chip asks the API too (LOC-01.7).
List<RequestOptions> _shortcutRequests(FakeHttpAdapter adapter) => [
  for (final request in adapter.requests)
    if (request.path == '/v1/category-clusters') request,
];

void main() {
  testWidgets('home shows the search box first, then the shortcuts and All categories last '
      '(SCR-MC-03, DEC-011)', (tester) async {
    final adapter = FakeHttpAdapter(
      body: {
        'items': [_homeServices, _applianceRepair],
      },
    );
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    await pumpApp(tester, container);

    expect(
      find.widgetWithText(SearchBoxButton, 'Search a product, service or shop'),
      findsOneWidget,
    );
    expect(find.text('Browse categories'), findsOneWidget);
    expect(_tiles(tester), ['Home services', 'Appliance repair', 'All categories']);
    expect(_shortcutRequests(adapter).single.queryParameters, {'lang': 'en', 'shortcuts': 'true'});
    // NFR-11.1: every tile is at least 48 dp tall.
    for (final tile in tester.widgetList<OutlinedButton>(find.byType(OutlinedButton))) {
      expect(tester.getSize(find.byWidget(tile)).height, greaterThanOrEqualTo(48));
    }
  });

  testWidgets('with letters twice the size each tile has the whole row (WCAG 1.4.4)', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(360, 1600);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    final adapter = FakeHttpAdapter(
      body: {
        'items': [_homeServices, _applianceRepair],
      },
    );
    final container = testContainer(adapter);
    addTearDown(container.dispose);
    Rect tile(String name) => tester.getRect(find.widgetWithText(OutlinedButton, name));

    await pumpApp(tester, container);
    expect(tile('Home services').top, tile('Appliance repair').top);

    tester.platformDispatcher.textScaleFactorTestValue = 2;
    await tester.pumpAndSettle();
    expect(tile('Home services').width, 360 - 2 * 16);
    expect(tile('Appliance repair').top, greaterThan(tile('Home services').bottom));
  });

  testWidgets('a shortcut opens its cluster\'s categories', (tester) async {
    final adapter = FakeHttpAdapter(
      body: {
        'items': [_homeServices],
      },
    );
    final container = testContainer(adapter);
    addTearDown(container.dispose);
    await pumpApp(tester, container);

    await tester.tap(find.widgetWithText(OutlinedButton, 'Home services'));
    await tester.pumpAndSettle();

    expect(find.byType(CategoryListScreen), findsOneWidget);
    expect(find.widgetWithText(PageTitle, 'Home services'), findsOneWidget);
    expect(adapter.requests.last.queryParameters, {'lang': 'en', 'cluster': 'HOME_SERVICES'});
  });

  testWidgets('All categories opens the All-categories screen', (tester) async {
    final container = testContainer(FakeHttpAdapter());
    addTearDown(container.dispose);
    await pumpApp(tester, container);

    await tester.tap(find.widgetWithText(OutlinedButton, 'All categories'));
    await tester.pumpAndSettle();

    expect(find.byType(AllCategoriesScreen), findsOneWidget);
  });

  testWidgets('home is fully Kannada on a Kannada device (D013)', (tester) async {
    final adapter = FakeHttpAdapter();
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    await pumpApp(tester, container, locale: const Locale('kn'));

    expect(find.text('ಉತ್ಪನ್ನ, ಸೇವೆ ಅಥವಾ ಅಂಗಡಿಯನ್ನು ಹುಡುಕಿ'), findsOneWidget);
    expect(find.text('ವರ್ಗಗಳನ್ನು ನೋಡಿ'), findsOneWidget);
    expect(_shortcutRequests(adapter).single.queryParameters, {'lang': 'kn', 'shortcuts': 'true'});
  });

  testWidgets('with no shortcuts set, All categories is still offered', (tester) async {
    final container = testContainer(FakeHttpAdapter());
    addTearDown(container.dispose);

    await pumpApp(tester, container, locale: const Locale('kn'));

    expect(_tiles(tester), ['ಎಲ್ಲಾ ವರ್ಗಗಳು']);
  });

  testWidgets('a dead API shows the error after 2 automatic retries, and All categories stays', (
    tester,
  ) async {
    final adapter = FakeHttpAdapter(statusCode: 500);
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    await pumpApp(tester, container);

    expect(find.text('Categories could not be loaded.'), findsOneWidget);
    expect(find.widgetWithText(TextButton, 'Try again'), findsOneWidget);
    expect(_tiles(tester), ['All categories']);
    expect(_shortcutRequests(adapter), hasLength(3));
  });

  testWidgets('"Try again" recovers with one tap (WCAG 2.1 AA 2.5.1)', (tester) async {
    final adapter = FakeHttpAdapter(statusCode: 500);
    final container = testContainer(adapter);
    addTearDown(container.dispose);
    await pumpApp(tester, container);

    _recover(adapter);
    await tester.tap(find.widgetWithText(TextButton, 'Try again'));
    await tester.pumpAndSettle();

    expect(_tiles(tester), ['Home services', 'All categories']);
  });

  testWidgets('pull-to-refresh also recovers', (tester) async {
    final adapter = FakeHttpAdapter(statusCode: 500);
    final container = testContainer(adapter);
    addTearDown(container.dispose);
    await pumpApp(tester, container);

    _recover(adapter);
    await tester.fling(find.byType(ListView), const Offset(0, 400), 1000);
    await tester.pumpAndSettle();

    expect(_tiles(tester), ['Home services', 'All categories']);
  });

  testWidgets('shows a spinner while the shortcuts load', (tester) async {
    final container = testContainer(FakeHttpAdapter());
    addTearDown(container.dispose);

    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: const ItsNearbyApp(locale: Locale('en')),
      ),
    );

    expect(find.byType(CircularProgressIndicator), findsOneWidget);
    await tester.pumpAndSettle();
  });

  testWidgets('customers never see the provider switch (ARC-07.7)', (tester) async {
    final container = testContainer(FakeHttpAdapter());
    addTearDown(container.dispose);

    await pumpApp(tester, container);

    expect(find.text('Provider mode'), findsNothing);
  });
}
