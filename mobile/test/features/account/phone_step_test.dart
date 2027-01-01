import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/account/sign_in_sheet.dart';
import 'package:itsnearby/features/customer/customer_home_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/sign_in_steps.dart';
import '../../support/test_app.dart';

void main() {
  group('step 1: phone and consents (SCR-MC-18)', () {
    testWidgets('shows +91, the Terms and Privacy consent with its links, and 18 or older', (
      tester,
    ) async {
      await openSignIn(tester);

      expect(
        find.descendant(of: find.byType(SignInSheet), matching: find.text('Sign in')),
        findsOneWidget,
      );
      expect(find.text("We'll send a 6-digit code to your WhatsApp."), findsOneWidget);
      expect(find.text('+91'), findsOneWidget);
      expect(
        find.text('I accept the Terms of Use and the Privacy Notice', findRichText: true),
        findsOneWidget,
      );
      expect(find.text('I am 18 or older'), findsOneWidget);
      final mobileField = tester.widget<TextField>(inSheet(TextField));
      expect(mobileField.keyboardType, TextInputType.phone);
      expect(mobileField.autofillHints, [AutofillHints.telephoneNumberNational]);
    });

    testWidgets('a number that is not a 10-digit Indian mobile is refused before any request', (
      tester,
    ) async {
      final (:api, container: _) = await openSignIn(tester);

      await fillPhoneStep(tester, mobile: '5999900001');
      await sendCode(tester);

      expect(
        find.text('Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.'),
        findsOneWidget,
      );
      expect(api.requestsTo('/v1/auth/otp/challenges'), isEmpty);
    });

    testWidgets('the error at the number goes once it is right, not before (BUG-068)', (
      tester,
    ) async {
      await openSignIn(tester);
      const error = 'Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.';
      await sendCode(tester);
      expect(find.text(error), findsOneWidget);

      await tester.enterText(inSheet(TextField), '99999');
      await tester.pump();
      expect(find.text(error), findsOneWidget);

      await tester.enterText(inSheet(TextField), testMobile);
      await tester.pump();
      expect(find.text(error), findsNothing);
    });

    testWidgets('the error at the Terms goes once they are accepted (BUG-068)', (tester) async {
      await openSignIn(tester);
      await fillPhoneStep(tester, acceptsLegal: false);
      await sendCode(tester);
      const error = 'Accept the Terms of Use and the Privacy Notice to continue.';
      expect(find.text(error), findsOneWidget);

      await tester.tap(legalBox);
      await tester.pump();
      expect(find.text(error), findsNothing);
    });

    testWidgets('to a screen reader each box is itself, not the form around it (BUG-069)', (
      tester,
    ) async {
      final handle = tester.ensureSemantics();
      await openSignIn(tester);
      void expectOwnNode(String label) {
        final node = tester.getSemantics(inSheet(EditableText));
        expect(node.label, label);
        expect(node.rect.height, lessThan(100));
      }

      expectOwnNode('Mobile number');
      await toCodeStep(tester);
      expectOwnNode('6-digit code');
      handle.dispose();
    });

    testWidgets('the Terms and Privacy Notice must be accepted first (LEG-04)', (tester) async {
      final (:api, container: _) = await openSignIn(tester);

      await fillPhoneStep(tester, acceptsLegal: false);
      await sendCode(tester);

      expect(
        find.text('Accept the Terms of Use and the Privacy Notice to continue.'),
        findsOneWidget,
      );
      expect(tester.widget<Checkbox>(legalBox).isError, isTrue);
      expect(api.requestsTo('/v1/auth/otp/challenges'), isEmpty);
    });

    testWidgets('under 18 stays a guest; Continue browsing goes back (LEG-02)', (tester) async {
      final (:api, :container) = await openSignIn(tester);

      await fillPhoneStep(tester, isAdult: false);
      await sendCode(tester);

      expect(
        find.text(
          'You need to be 18 or older to create an account. You can still search and browse.',
        ),
        findsOneWidget,
      );
      expect(api.requestsTo('/v1/auth/otp/challenges'), isEmpty);

      await tester.tap(find.widgetWithText(TextButton, 'Continue browsing'));
      await tester.pumpAndSettle();
      expect(find.byType(CustomerHomeScreen), findsOneWidget);
      expect(container.read(sessionProvider), isA<GuestSession>());
    });

    testWidgets('confirming the age afterwards hides the under-18 notice and sends the code', (
      tester,
    ) async {
      await openSignIn(tester);
      await fillPhoneStep(tester, isAdult: false);
      await sendCode(tester);

      await tester.tap(adultBox);
      await sendCode(tester);

      expect(find.textContaining('You need to be 18'), findsNothing);
      expect(find.text('We sent a code to +91XXXXXX0001.'), findsOneWidget);
    });

    testWidgets('the words beside a box tick it too', (tester) async {
      await openSignIn(tester);

      await tester.tap(find.text('I am 18 or older'));
      await tester.tapOnText(find.textRange.ofSubstring('I accept the'));
      await tester.pump();

      expect(tester.widget<Checkbox>(adultBox).value, isTrue);
      expect(tester.widget<Checkbox>(legalBox).value, isTrue);
    });

    testWidgets('unticking a box takes the consent back', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      await fillPhoneStep(tester);

      await tester.tap(legalBox);
      await sendCode(tester);

      expect(
        find.text('Accept the Terms of Use and the Privacy Notice to continue.'),
        findsOneWidget,
      );
      expect(api.requestsTo('/v1/auth/otp/challenges'), isEmpty);
    });

    // BUG-064: a pause of 15 minutes for a mistyped number is not one for the corrected number.
    testWidgets('codes paused hold Send code until the number is corrected', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      api.answers['/v1/auth/otp/challenges'] = (_) =>
          problem(503, 'dependency_unavailable', retryAfterSeconds: 866);
      await fillPhoneStep(tester);
      await sendCode(tester);
      final send = find.widgetWithText(FilledButton, 'Send code');
      const paused = "We can't send codes right now. Try again in 15 minutes.";
      expect(find.text(paused), findsOneWidget);
      expect(tester.widget<FilledButton>(send).onPressed, isNull);
      api.answers.remove('/v1/auth/otp/challenges');

      await tester.enterText(inSheet(TextField), '9876500042');
      await tester.pump();
      expect(find.text(paused), findsNothing);
      await sendCode(tester);

      expect(find.textContaining('We sent a code to'), findsOneWidget);
    });

    testWidgets('Terms and Privacy open the current versions in the browser (LEG-04)', (
      tester,
    ) async {
      final launched = <String>[];
      var canOpen = true;
      tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
        const MethodChannel('plugins.flutter.io/url_launcher'),
        (call) async {
          launched.add((call.arguments as Map<Object?, Object?>)['url']! as String);
          return canOpen;
        },
      );
      addTearDown(
        () => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
          const MethodChannel('plugins.flutter.io/url_launcher'),
          null,
        ),
      );
      await openSignIn(tester, locale: const Locale('kn'));

      await tester.tapOnText(find.textRange.ofSubstring('ಬಳಕೆಯ ನಿಯಮಗಳು'));
      await tester.pumpAndSettle();
      canOpen = false;
      await tester.tapOnText(find.textRange.ofSubstring('ಗೌಪ್ಯತಾ ಸೂಚನೆ'));
      await tester.pumpAndSettle();

      expect(launched, [
        'http://10.0.2.2:3000/kn/legal/terms',
        'http://10.0.2.2:3000/kn/legal/privacy',
      ]);
      expect(find.text('ಏನೋ ತಪ್ಪಾಗಿದೆ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.'), findsOneWidget, reason: 'no browser');
      expect(tester.widget<Checkbox>(legalBox).value, isFalse, reason: 'a link ticks nothing');
    });
  });
}
