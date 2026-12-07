import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'identity_api.dart';
import 'test_app.dart';

// Steps of the SCR-MC-18 sign-in screen shared by its widget tests.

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
  await tester.tap(find.widgetWithText(TextButton, signIn));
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
  await tester.enterText(find.byType(TextField), mobile);
  if (acceptsLegal) await tester.tap(find.byType(CheckboxListTile).first);
  if (isAdult) await tester.tap(find.byType(CheckboxListTile).last);
  await tester.pump();
}

/// Taps step 1's only filled button, "Send code" in any language.
Future<void> sendCode(WidgetTester tester) async {
  await tester.tap(find.byType(FilledButton));
  await tester.pumpAndSettle();
}

Future<void> toCodeStep(WidgetTester tester) async {
  await fillPhoneStep(tester);
  await sendCode(tester);
}

/// Types [code] and taps step 2's only filled button, "Verify and sign in" in any language.
Future<void> verify(WidgetTester tester, String code) async {
  await tester.enterText(find.byType(TextField), code);
  await tester.tap(find.byType(FilledButton));
  await tester.pumpAndSettle();
}

FilledButton filledButton(WidgetTester tester, String label) =>
    tester.widget<FilledButton>(find.widgetWithText(FilledButton, label));

OutlinedButton resendButton(WidgetTester tester) =>
    tester.widget<OutlinedButton>(find.byType(OutlinedButton));

/// The resend button's label: "Resend code", its countdown, or "Get a new code".
String resendLabel(WidgetTester tester) => (tester.widget<Text>(
  find.descendant(of: find.byType(OutlinedButton), matching: find.byType(Text)),
)).data!;
