import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:itsnearby/features/customer/customer_home_screen.dart';
import 'package:itsnearby/main.dart' as app;

// On-device smoke test: the real entry point starts in customer mode (D015, ARC-07.7).
// The API is not running on the emulator, so the home shows its "could not load" state. A fresh
// install has no stored session, so the real Keystore read (flutter_secure_storage) ends in the
// guest view (ST-014).
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('app launches into the customer home', (tester) async {
    app.main();
    await tester.pumpAndSettle(const Duration(seconds: 2));

    expect(find.byType(CustomerHomeScreen), findsOneWidget);
    expect(find.text('Sign in'), findsOneWidget);
  });
}
