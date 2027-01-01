import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/account/sign_in_sheet.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/app_fonts.dart';
import '../../support/identity_api.dart';
import '../../support/sign_in_steps.dart';
import '../../support/test_app.dart';

void main() {
  setUpAll(loadAppFonts);

  testWidgets('back waits while a request is in flight', (tester) async {
    final (:api, container: _) = await openSignIn(tester);
    final gate = Completer<void>();
    api.answers['/v1/auth/otp/challenges'] = (_) async {
      await gate.future;
      return api.challenge('challenge-1');
    };
    await fillPhoneStep(tester);
    await tester.tap(find.widgetWithText(FilledButton, 'Send code'));
    await tester.pump();
    expect(find.byType(LinearProgressIndicator), findsOneWidget);

    // The progress bar animates while busy, so frames are pumped for a while, not to settle.
    await tester.binding.handlePopRoute();
    await tester.pump(const Duration(milliseconds: 500));
    expect(find.byType(SignInSheet), findsOneWidget);

    gate.complete();
    await tester.pumpAndSettle();
    expect(find.text('We sent a code to +91XXXXXX0001.'), findsOneWidget);
  });

  testWidgets('a drag down waits for the request too, then closes the sheet', (tester) async {
    final (:api, container: _) = await openSignIn(tester);
    final gate = Completer<void>();
    api.answers['/v1/auth/otp/challenges'] = (_) async {
      await gate.future;
      return api.challenge('challenge-1');
    };
    await fillPhoneStep(tester);
    await tester.tap(find.widgetWithText(FilledButton, 'Send code'));
    await tester.pump();

    await tester.fling(find.byType(BrandLogo).last, const Offset(0, 500), 2000);
    await tester.pump(const Duration(milliseconds: 500));
    expect(find.byType(SignInSheet), findsOneWidget);

    gate.complete();
    await tester.pumpAndSettle();
    await tester.fling(find.byType(BrandLogo).last, const Offset(0, 500), 2000);
    await tester.pumpAndSettle();
    expect(find.byType(SignInSheet), findsNothing);
  });

  testWidgets('a tap on the page beside the sheet leaves it, still a guest', (tester) async {
    final (api: _, :container) = await openSignIn(tester);

    await tester.tapAt(const Offset(20, 20));
    await tester.pumpAndSettle();

    expect(find.byType(SignInSheet), findsNothing);
    expect(container.read(sessionProvider), isA<GuestSession>());
  });

  testWidgets('the page behind stays a guest\'s until the consents are saved (ID-02.0)', (
    tester,
  ) async {
    final (:api, :container) = await openSignIn(tester);
    await toCodeStep(tester);
    api.answers['/v1/me/consents'] = (_) => problem(503, 'unavailable');
    await verify(tester, '123456');

    // The API answers an account without its consents nothing but 403 consent_required.
    expect(api.requestsTo('/v1/me/search-history'), isEmpty);
    expect(container.read(sessionProvider), isA<ConsentsMissingSession>());
    expect(find.byTooltip('Account'), findsNothing);

    api.answers.remove('/v1/me/consents');
    await verify(tester, '123456');
    expect(api.requestsTo('/v1/me/search-history'), hasLength(1));
    expect(find.byTooltip('Account'), findsOneWidget);
  });

  testWidgets('the countdown keeps to one line beside "Change number"', (tester) async {
    tester.view.physicalSize = const Size(360, 780);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await openSignIn(tester);
    await toCodeStep(tester);

    final resend = tester.getRect(resendFinder);
    final change = tester.getRect(find.widgetWithText(TextButton, 'Change number'));
    expect(resend.height, 48);
    expect(change.top, resend.top);
  });

  testWidgets('a small phone with twice the letters shows both steps whole (WCAG 1.4.4)', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(320, 640);
    tester.view.devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearAllTestValues);
    await openSignIn(tester);
    await tester.enterText(inSheet(TextField), testMobile);
    for (final box in [legalBox, adultBox]) {
      await tester.ensureVisible(box);
      await tester.tap(box);
    }
    await tester.ensureVisible(inSheet(FilledButton));
    await sendCode(tester);

    await tester.ensureVisible(find.text('Change number'));
    await tester.pumpAndSettle();
    final resend = tester.getRect(resendFinder);
    final change = tester.getRect(find.widgetWithText(TextButton, 'Change number'));
    expect(change.top, greaterThanOrEqualTo(resend.bottom), reason: 'one under the other');
    expect(tester.takeException(), isNull);
  });

  testWidgets('the whole flow is in Kannada on a Kannada device (D013)', (tester) async {
    final (:api, container: _) = await openSignIn(tester, locale: const Locale('kn'));

    expect(find.text('ಸೈನ್ ಇನ್ ಮಾಡಿ'), findsOneWidget);
    expect(find.text('ನನಗೆ 18 ಅಥವಾ ಅದಕ್ಕಿಂತ ಹೆಚ್ಚು ವಯಸ್ಸಾಗಿದೆ'), findsOneWidget);
    await toCodeStep(tester);
    expect(find.text('+91XXXXXX0001 ಗೆ ಕೋಡ್ ಕಳುಹಿಸಿದ್ದೇವೆ.'), findsOneWidget);
    expect(resendLabel(tester), '30 ಸೆಕೆಂಡುಗಳಲ್ಲಿ ಕೋಡ್ ಮತ್ತೆ ಕಳುಹಿಸಿ');
    expect(
      (api.requestsTo('/v1/auth/otp/challenges').single.data as Map<String, Object?>)['locale'],
      'kn',
    );

    api.answers['/v1/auth/otp/verify'] = (_) => problem(401, 'otp_invalid');
    await verify(tester, '000000');
    expect(find.text('ತಪ್ಪಾದ ಕೋಡ್. ಇನ್ನೂ 4 ಪ್ರಯತ್ನಗಳು ಉಳಿದಿವೆ.'), findsOneWidget);
  });
}
