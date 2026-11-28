import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/features/provider/provider_home_screen.dart';
import 'package:itsnearby/main.dart';
import 'package:material_ui/material_ui.dart';

import '../support/test_app.dart';

const _plumbing = {'id': 'c1', 'slug': 'plumbing', 'name': 'Plumbing'};

void main() {
  testWidgets('home shows the search box first, then category shortcuts (SCR-MC-03, D009)', (
    tester,
  ) async {
    final container = testContainer(
      FakeHttpAdapter(
        body: {
          'items': [_plumbing],
        },
      ),
    );
    addTearDown(container.dispose);

    await pumpApp(tester, container);

    expect(find.widgetWithText(TextField, 'Search a product, service or shop'), findsOneWidget);
    expect(find.text('Browse categories'), findsOneWidget);
    expect(find.widgetWithText(ActionChip, 'Plumbing'), findsOneWidget);
    await tester.tap(find.widgetWithText(ActionChip, 'Plumbing'));
  });

  testWidgets('home is fully Kannada on a Kannada device (D013)', (tester) async {
    final adapter = FakeHttpAdapter();
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    await pumpApp(tester, container, locale: const Locale('kn'));

    expect(find.text('ಉತ್ಪನ್ನ, ಸೇವೆ ಅಥವಾ ಅಂಗಡಿಯನ್ನು ಹುಡುಕಿ'), findsOneWidget);
    expect(find.text('ವರ್ಗಗಳನ್ನು ನೋಡಿ'), findsOneWidget);
    expect(adapter.requests.single.queryParameters, {'lang': 'kn'});
  });

  testWidgets('empty category list shows the empty state', (tester) async {
    final container = testContainer(FakeHttpAdapter());
    addTearDown(container.dispose);

    await pumpApp(tester, container);

    expect(find.text('No categories yet.'), findsOneWidget);
    expect(find.byType(ActionChip), findsNothing);
  });

  testWidgets('a failed request shows a retry hint and pull-to-refresh recovers', (tester) async {
    final adapter = FakeHttpAdapter(statusCode: 503);
    final container = testContainer(adapter);
    addTearDown(container.dispose);

    await pumpApp(tester, container);
    expect(find.text('Categories could not be loaded. Pull down to try again.'), findsOneWidget);

    adapter
      ..statusCode = 200
      ..body = {
        'items': [_plumbing],
      };
    await tester.fling(find.byType(ListView), const Offset(0, 400), 1000);
    await tester.pumpAndSettle();

    expect(find.widgetWithText(ActionChip, 'Plumbing'), findsOneWidget);
    expect(adapter.requests, hasLength(2));
  });

  testWidgets('shows a spinner while categories load', (tester) async {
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

  testWidgets('providers can switch to provider mode from the home', (tester) async {
    final container = testContainer(FakeHttpAdapter(), hasProviderAccess: true);
    addTearDown(container.dispose);

    await pumpApp(tester, container);
    await tester.tap(find.widgetWithText(TextButton, 'Provider mode'));
    await tester.pumpAndSettle();

    expect(container.read(appModeProvider), AppMode.provider);
    expect(find.byType(ProviderHomeScreen), findsOneWidget);
  });
}
