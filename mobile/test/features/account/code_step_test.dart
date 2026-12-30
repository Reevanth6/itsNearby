import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/screen_privacy.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/customer/customer_home_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/sign_in_steps.dart';
import '../../support/test_app.dart';

void main() {
  group('step 2: the code (SCR-MC-18)', () {
    testWidgets('a guest signs in and comes back to the same screen, state kept (ADR-12, ID-02)', (
      tester,
    ) async {
      DateTime now() => tester.binding.clock.now();
      final api = FakeIdentityApi(now);
      final container = testContainer(api.adapter, clock: now);
      addTearDown(container.dispose);
      await pumpApp(tester, container);
      final home = tester.element(find.byType(CustomerHomeScreen));
      await tester.tap(find.widgetWithText(TextButton, 'Sign in'));
      await tester.pumpAndSettle();
      // The number's step has nothing to hide; the code's is kept out of screenshots.
      expect(find.byType(PrivateScreen), findsNothing);

      await toCodeStep(tester);
      expect(find.byType(PrivateScreen), findsOneWidget);
      expect(find.text('We sent a code to +91XXXXXX0001.'), findsOneWidget);
      final codeField = tester.widget<TextField>(find.byType(TextField));
      expect(codeField.autofillHints, [AutofillHints.oneTimeCode]);
      await verify(tester, '123456');

      // The same home, not a new one: nothing on it was rebuilt from scratch or loaded again.
      expect(tester.element(find.byType(CustomerHomeScreen)), same(home));
      expect(find.byTooltip('Account'), findsOneWidget);
      expect(container.read(sessionProvider), isA<SignedInSession>());
      expect(
        [for (final request in api.requests) '${request.method} ${request.path}'],
        [
          'GET /v1/category-clusters',
          // The location chip: nothing chosen yet, so the IP's area (LOC-01.7, DEC-016).
          'GET /v1/geocode/approximate-area',
          'POST /v1/auth/otp/challenges',
          'POST /v1/auth/otp/verify',
          'GET /v1/me/consents',
          'PUT /v1/me/consents',
          // Back on the home: the account's recent searches replace the guest's (API-30.7, ENG-02).
          'GET /v1/me/search-history',
        ],
      );
    });

    testWidgets('a provider who signs in is offered provider mode (ARC-07.7)', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      api.hasProviderAccess = true;

      await toCodeStep(tester);
      await verify(tester, '123456');

      await tester.tap(find.byTooltip('Account'));
      await tester.pumpAndSettle();
      expect(find.text('Switch to business mode'), findsOneWidget);
    });

    testWidgets('a code that is not 6 digits is refused before any request', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      await toCodeStep(tester);

      await verify(tester, '123');

      expect(find.text('Enter the 6-digit code.'), findsOneWidget);
      expect(api.requestsTo('/v1/auth/otp/verify'), isEmpty);
    });

    testWidgets('the error at the code goes once six digits are typed, not before (BUG-082)', (
      tester,
    ) async {
      await openSignIn(tester);
      await toCodeStep(tester);
      const error = 'Enter the 6-digit code.';
      await verify(tester, '');
      expect(find.text(error), findsOneWidget);

      await tester.enterText(find.byType(TextField), '12345');
      await tester.pump();
      expect(find.text(error), findsOneWidget);

      await tester.enterText(find.byType(TextField), '123456');
      await tester.pump();
      expect(find.text(error), findsNothing);
    });

    testWidgets('a wrong code says so until another is typed; a spent one goes on saying it', (
      tester,
    ) async {
      final (:api, container: _) = await openSignIn(tester);
      api.answers['/v1/auth/otp/verify'] = (_) => problem(401, 'otp_invalid');
      await toCodeStep(tester);
      const error = 'Incorrect code. 4 attempts left.';
      await verify(tester, '000000');
      expect(find.text(error), findsOneWidget);

      await tester.enterText(find.byType(TextField), '111111');
      await tester.pump();
      expect(find.text(error), findsNothing);

      for (var attempt = 2; attempt <= 5; attempt++) {
        await verify(tester, '000000');
      }
      await tester.enterText(find.byType(TextField), '111111');
      await tester.pump();
      expect(find.text('No attempts left. Request a new code.'), findsOneWidget);
    });

    testWidgets('wrong codes count down the attempts; the fifth asks for a new code', (
      tester,
    ) async {
      final (:api, container: _) = await openSignIn(tester);
      api.answers['/v1/auth/otp/verify'] = (_) => problem(401, 'otp_invalid');
      await toCodeStep(tester);

      await verify(tester, '000000');
      expect(find.text('Incorrect code. 4 attempts left.'), findsOneWidget);
      for (var attempt = 2; attempt <= 5; attempt++) {
        await verify(tester, '000000');
      }

      expect(find.text('No attempts left. Request a new code.'), findsOneWidget);
      expect(filledButton(tester, 'Verify and sign in').onPressed, isNull);
      expect(resendLabel(tester), 'Get a new code');

      await tester.tap(find.byType(OutlinedButton));
      await tester.pumpAndSettle();
      expect(api.requestsTo('/v1/auth/otp/challenges'), hasLength(2));
      expect(find.text('A new code is on its way.'), findsOneWidget);
      expect(tester.widget<TextField>(find.byType(TextField)).controller!.text, isEmpty);

      api.answers.remove('/v1/auth/otp/verify');
      await verify(tester, '123456');
      expect(find.byType(CustomerHomeScreen), findsOneWidget);
    });

    testWidgets('resend waits for the time the API gives, counts down, then sends again', (
      tester,
    ) async {
      final (:api, container: _) = await openSignIn(tester);
      await toCodeStep(tester);

      expect(resendLabel(tester), 'Resend code in 30 s');
      expect(resendButton(tester).onPressed, isNull);
      await tester.pump(const Duration(seconds: 1));
      expect(resendLabel(tester), 'Resend code in 29 s');
      await tester.pump(const Duration(seconds: 29));
      expect(resendLabel(tester), 'Resend code');

      await tester.tap(find.byType(OutlinedButton));
      await tester.pumpAndSettle();

      expect(
        api
            .requestsTo('/v1/auth/otp/challenges/challenge-1/resend')
            .single
            .headers['Accept-Language'],
        'en',
      );
      expect(find.text('A new code is on its way.'), findsOneWidget);
      expect(resendLabel(tester), 'Resend code in 30 s');
    });

    testWidgets('a rate limit holds only the request that got it, and counts down', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      await toCodeStep(tester);
      api.answers['/v1/auth/otp/verify'] = (_) =>
          problem(429, 'rate_limited', retryAfterSeconds: 40);

      await verify(tester, '123456');

      expect(find.text('Too many attempts. Try again in 40 s.'), findsOneWidget);
      expect(filledButton(tester, 'Verify and sign in').onPressed, isNull);
      await tester.pump(const Duration(seconds: 30));
      expect(resendButton(tester).onPressed, isNotNull, reason: 'resend has its own limit');
      await tester.pump(const Duration(seconds: 10));
      expect(find.textContaining('Too many attempts'), findsNothing);
      expect(filledButton(tester, 'Verify and sign in').onPressed, isNotNull);
    });

    testWidgets('a send limit without Retry-After holds Send code for 60 s', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      api.answers['/v1/auth/otp/challenges'] = (_) => problem(429, 'rate_limited');

      await fillPhoneStep(tester);
      await sendCode(tester);

      expect(find.text('Too many attempts. Try again in 60 s.'), findsOneWidget);
      expect(filledButton(tester, 'Send code').onPressed, isNull);
      await tester.pump(const Duration(seconds: 60));
      expect(filledButton(tester, 'Send code').onPressed, isNotNull);
    });

    testWidgets('an expired code offers a new one, which counts against the send limit', (
      tester,
    ) async {
      final (:api, container: _) = await openSignIn(tester);
      await toCodeStep(tester);
      api.answers['/v1/auth/otp/verify'] = (_) => problem(401, 'otp_expired');
      await verify(tester, '123456');
      expect(find.text('Code expired. Request a new one.'), findsOneWidget);
      api.answers['/v1/auth/otp/challenges'] = (_) =>
          problem(429, 'rate_limited', retryAfterSeconds: 5);

      await tester.tap(find.byType(OutlinedButton));
      await tester.pumpAndSettle();

      expect(find.text('Too many attempts. Try again in 5 s.'), findsOneWidget);
      expect(resendButton(tester).onPressed, isNull);
      await tester.pump(const Duration(seconds: 5));
      expect(resendButton(tester).onPressed, isNotNull);
    });

    for (final (description, answer, message) in [
      (
        'a code that cannot be sent',
        problem(503, 'dependency_unavailable'),
        "Couldn't send the code. Try again shortly.",
      ),
      ('a blocked account', problem(403, 'forbidden'), "This account can't sign in."),
      ('an unexpected failure', problem(500, 'internal'), 'Something went wrong. Try again.'),
    ]) {
      testWidgets('$description says so', (tester) async {
        final (:api, container: _) = await openSignIn(tester);
        api.answers['/v1/auth/otp/challenges'] = (_) => answer;

        await fillPhoneStep(tester);
        await sendCode(tester);

        expect(find.text(message), findsOneWidget);
        expect(find.text('Send code'), findsOneWidget, reason: 'still on step 1');
      });
    }

    testWidgets('no connection says to check it', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      api.answers['/v1/auth/otp/challenges'] = (request) =>
          throw DioException.connectionError(requestOptions: request, reason: 'offline');

      await fillPhoneStep(tester);
      await sendCode(tester);

      expect(
        find.text("We couldn't reach PeekNear. Check your connection and try again."),
        findsOneWidget,
      );
    });

    testWidgets('the API refusing the number or the code marks that field', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      api.answers['/v1/auth/otp/challenges'] = (_) => problem(400, 'validation_failed');
      await fillPhoneStep(tester);
      await sendCode(tester);
      expect(
        find.text('Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.'),
        findsOneWidget,
      );

      api.answers.remove('/v1/auth/otp/challenges');
      api.answers['/v1/auth/otp/verify'] = (_) => problem(400, 'validation_failed');
      await sendCode(tester);
      await verify(tester, '123456');
      expect(find.text('Enter the 6-digit code.'), findsOneWidget);
    });

    testWidgets('Change number goes back to step 1 with the number kept', (tester) async {
      final (:api, container: _) = await openSignIn(tester);
      await toCodeStep(tester);

      await tester.tap(find.widgetWithText(TextButton, 'Change number'));
      await tester.pumpAndSettle();

      expect(find.text('Send code'), findsOneWidget);
      expect(tester.widget<TextField>(find.byType(TextField)).controller!.text, testMobile);
      expect(api.requestsTo('/v1/auth/logout'), isEmpty);
    });
  });

  group('when saving the consents fails (ID-02.0)', () {
    Future<SignInUnderTest> codeWorkedConsentsFailed(WidgetTester tester) async {
      final signIn = await openSignIn(tester);
      await toCodeStep(tester);
      signIn.api.answers['/v1/me/consents'] = (_) => problem(503, 'unavailable');
      await verify(tester, '123456');
      expect(find.text('Something went wrong. Try again.'), findsOneWidget);
      return signIn;
    }

    testWidgets('a retry saves only the consents, then goes back signed in', (tester) async {
      final (:api, :container) = await codeWorkedConsentsFailed(tester);
      api.answers.remove('/v1/me/consents');

      await tester.tap(find.widgetWithText(FilledButton, 'Verify and sign in'));
      await tester.pumpAndSettle();

      expect(api.requestsTo('/v1/auth/otp/verify'), hasLength(1));
      expect(find.byType(CustomerHomeScreen), findsOneWidget);
      expect(container.read(sessionProvider), isA<SignedInSession>());
    });

    testWidgets('Change number ends that session first', (tester) async {
      final (:api, :container) = await codeWorkedConsentsFailed(tester);

      await tester.tap(find.widgetWithText(TextButton, 'Change number'));
      await tester.pumpAndSettle();

      expect(api.requestsTo('/v1/auth/logout'), hasLength(1));
      expect(container.read(sessionProvider), isA<GuestSession>());
      expect(find.text('Send code'), findsOneWidget);
    });

    testWidgets('leaving ends that session, so no account is left without its consents', (
      tester,
    ) async {
      final (:api, :container) = await codeWorkedConsentsFailed(tester);

      await tester.pageBack();
      await tester.pumpAndSettle();

      expect(find.byType(CustomerHomeScreen), findsOneWidget);
      expect(api.requestsTo('/v1/auth/logout'), hasLength(1));
      expect(container.read(sessionProvider), isA<GuestSession>());
      expect(find.widgetWithText(TextButton, 'Sign in'), findsOneWidget);
    });
  });
}
