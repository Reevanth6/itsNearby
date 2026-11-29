import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/features/customer/customer_home_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../support/test_app.dart';

Future<void> _openProviderMode(WidgetTester tester, {Locale locale = const Locale('en')}) async {
  final container = testContainer(FakeHttpAdapter(), hasProviderAccess: true);
  addTearDown(container.dispose);
  container.read(appModeProvider.notifier).switchToProvider();
  await pumpApp(tester, container, locale: locale);
}

void main() {
  testWidgets('provider home lists the provider tools (ARC-07.7)', (tester) async {
    await _openProviderMode(tester);

    expect(find.widgetWithText(AppBar, 'Provider mode'), findsOneWidget);
    for (final tool in ['My branches', 'Offers and stock', 'Live status', 'Reviews']) {
      expect(find.widgetWithText(ListTile, tool), findsOneWidget);
    }
  });

  testWidgets('provider home is in Kannada on a Kannada device', (tester) async {
    await _openProviderMode(tester, locale: const Locale('kn'));

    expect(find.text('ನನ್ನ ಶಾಖೆಗಳು'), findsOneWidget);
    expect(find.text('ಗ್ರಾಹಕ ಮೋಡ್'), findsOneWidget);
  });

  testWidgets('customer mode button returns to the customer home', (tester) async {
    await _openProviderMode(tester);

    await tester.tap(find.widgetWithText(TextButton, 'Customer mode'));
    await tester.pumpAndSettle();

    expect(find.byType(CustomerHomeScreen), findsOneWidget);
  });
}
