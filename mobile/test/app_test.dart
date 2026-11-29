import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/features/customer/customer_home_screen.dart';
import 'package:itsnearby/main.dart' as app;
import 'package:material_ui/material_ui.dart';

import 'support/test_app.dart';

void main() {
  testWidgets('app opens on the customer home with the brand theme (D015)', (tester) async {
    final container = testContainer(FakeHttpAdapter());
    addTearDown(container.dispose);

    await pumpApp(tester, container);

    expect(find.byType(CustomerHomeScreen), findsOneWidget);
    final materialApp = tester.widget<MaterialApp>(find.byType(MaterialApp));
    expect(materialApp.supportedLocales, [const Locale('en'), const Locale('kn')]);
    expect(materialApp.darkTheme?.brightness, Brightness.dark);
  });

  testWidgets('window title comes from the localization bundle', (tester) async {
    final container = testContainer(FakeHttpAdapter());
    addTearDown(container.dispose);

    await pumpApp(tester, container, locale: const Locale('kn'));

    expect(tester.widget<Title>(find.byType(Title)).title, 'itsNearby');
  });

  test('the app starts inside a Riverpod scope with the app retry policy', () {
    final root = app.itsNearbyRoot(isReleaseBuild: false);

    expect(root, isA<ProviderScope>());
    final scope = root as ProviderScope;
    expect(scope.child, isA<app.ItsNearbyApp>());
    expect(scope.retry, same(appRetryPolicy));
  });

  test('a release build without an API URL does not start', () {
    expect(() => app.itsNearbyRoot(isReleaseBuild: true), throwsStateError);
  });
}
