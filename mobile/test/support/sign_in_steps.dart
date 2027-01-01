import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/account/sign_in_sheet.dart';
import 'package:material_ui/material_ui.dart';

import 'identity_api.dart';
import 'test_app.dart';

// Steps of the SCR-MC-18 sign-in sheet shared by its widget tests. The page stays behind the sheet,
// with buttons of its own, so everything is looked for in the sheet.

Finder inSheet(Type type) =>
    find.descendant(of: find.byType(SignInSheet), matching: find.byType(type));

/// The box of the Terms and the Privacy Notice, then that of 18 or older.
Finder get legalBox => inSheet(Checkbox).first;
Finder get adultBox => inSheet(Checkbox).last;

/// "Resend code", its countdown, or "Get a new code": the first of the two links under the button.
Finder get resendFinder => inSheet(TextButton).first;

/// The fake API and the app's container of a sign-in under test.
typedef SignInUnderTest = ({FakeIdentityApi api, ProviderContainer container});

/// Opens sign-in from the home's app bar, the way a guest does.
Future<SignInUnderTest> openSignIn(
  WidgetTester tester, {
  Locale locale = const Locale('en'),
}) async {
  DateTime now() => tester.binding.clock.now();
  final api = FakeIdentityApi(now);
  final container = testContainer(api.adapter, clock: now);
  addTearDown(container.dispose);
  await pumpApp(tester, container, locale: locale);
  final signIn = locale.languageCode == 'kn' ? 'ಸೈನ್ ಇನ್' : 'Sign in';
  await tester.tap(find.widgetWithText(FilledButton, signIn));
  await tester.pumpAndSettle();
  return (api: api, container: container);
}

/// Types the number and ticks the boxes asked for (step 1).
Future<void> fillPhoneStep(
  WidgetTester tester, {
  String mobile = testMobile,
  bool acceptsLegal = true,
  bool isAdult = true,
}) async {
  await tester.enterText(inSheet(TextField), mobile);
  if (acceptsLegal) await tester.tap(legalBox);
  if (isAdult) await tester.tap(adultBox);
  await tester.pump();
}

/// Taps step 1's only filled button, "Send code" in any language.
Future<void> sendCode(WidgetTester tester) async {
  await tester.tap(inSheet(FilledButton));
  await tester.pumpAndSettle();
}

Future<void> toCodeStep(WidgetTester tester) async {
  await fillPhoneStep(tester);
  await sendCode(tester);
}

/// Types [code] and taps step 2's only filled button, "Verify and sign in" in any language.
Future<void> verify(WidgetTester tester, String code) async {
  await tester.enterText(inSheet(TextField), code);
  await tester.tap(inSheet(FilledButton));
  await tester.pumpAndSettle();
}

/// Leaves by the cross.
Future<void> closeSheet(WidgetTester tester) async {
  await tester.tap(find.byType(CloseButton));
  await tester.pumpAndSettle();
}

FilledButton filledButton(WidgetTester tester, String label) =>
    tester.widget<FilledButton>(find.widgetWithText(FilledButton, label));

TextButton resendButton(WidgetTester tester) => tester.widget<TextButton>(resendFinder);

/// The resend button's label: "Resend code", its countdown, or "Get a new code".
String resendLabel(WidgetTester tester) =>
    (tester.widget<Text>(find.descendant(of: resendFinder, matching: find.byType(Text)))).data!;
