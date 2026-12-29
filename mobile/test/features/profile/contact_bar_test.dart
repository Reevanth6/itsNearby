import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart' show GlobalCupertinoLocalizations;
import 'package:dio/dio.dart';
import 'package:flutter_localizations/flutter_localizations.dart' show GlobalWidgetsLocalizations;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/account/sign_in_screen.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';
import '../../support/url_launcher.dart';

const _path = '/v1/branches/$branchId';
const _clicks = '/v1/events/contact-click';

/// The profile's contact bar (SCR-MC-07, design ST-043 §4, UX review §10): a guest's sign-in
/// buttons and the return to action (ADR-12, DEC-033), a signed-in user's Call, WhatsApp and
/// Directions, and none for a business closed for good (DEC-034).
void main() {
  late FakeIdentityApi api;
  late ProviderContainer container;
  late List<String> opened;

  /// The profile, opened from a screen under it; [signedIn] answers a request with a token,
  /// [guest] one without.
  Future<void> openProfile(
    WidgetTester tester, {
    Map<String, Object?> guest = const {},
    FutureOr<Object?> Function()? signedIn,
    bool isSignedIn = false,
    Locale locale = const Locale('en'),
  }) async {
    final now = DateTime.utc(2026, 12, 15, 10);
    api = FakeIdentityApi(() => now)..missingConsents = const [];
    api.answers[_path] = (RequestOptions request) => request.headers['Authorization'] == null
        ? branchAnswer(changes: guest)
        : (signedIn?.call() ?? branchAnswer(changes: {...guest, ...signedInChanges}));
    container = testContainer(
      api.adapter,
      clock: () => now,
      store: FakeSessionStore(refreshToken: isSignedIn ? 'stored' : null),
    );
    addTearDown(container.dispose);
    // As the app does at start (main.dart).
    unawaited(container.read(sessionProvider.notifier).restore());
    opened = mockUrlLauncher();
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: MaterialApp(
          locale: locale,
          supportedLocales: AppLocalizations.supportedLocales,
          localizationsDelegates: const [
            AppLocalizations.delegate,
            GlobalMaterialLocalizations.delegate,
            GlobalCupertinoLocalizations.delegate,
            GlobalWidgetsLocalizations.delegate,
          ],
          home: Builder(
            builder: (context) => TextButton(
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(
                  builder: (_) => const BranchProfileScreen(branchId: branchId),
                ),
              ),
              child: const Text('Results'),
            ),
          ),
        ),
      ),
    );
    await settle(tester);
    await tester.tap(find.text('Results'));
    await settle(tester);
  }

  /// Signs in while sign-in is open, as its screen would, and goes back with true.
  Future<void> signInFromSignInScreen(WidgetTester tester) async {
    final signingIn = container.read(sessionProvider.notifier).verifyCode('c-1', '123456');
    await tester.pumpAndSettle();
    await signingIn;
    tester.state<NavigatorState>(find.byType(Navigator)).pop(true);
  }

  Finder button(String text) => find.ancestor(
    of: find.text(text),
    matching: find.byWidgetPredicate((widget) => widget is ButtonStyleButton),
  );

  group('a guest', () {
    testWidgets('sees sign-in buttons, and no number (ADR-12)', (tester) async {
      await openProfile(tester);

      expect(find.text('Sign in to call'), findsOneWidget);
      expect(find.bySemanticsLabel('Sign in for directions'), findsOneWidget);
      expect(find.text('WhatsApp'), findsNothing);
      expect(find.textContaining('+91'), findsNothing);
    });

    testWidgets('of a service area gets no Directions, even behind sign-in (LOC-05.1)', (
      tester,
    ) async {
      await openProfile(tester, guest: serviceAreaChanges);

      expect(find.text('Sign in to call'), findsOneWidget);
      expect(find.bySemanticsLabel('Sign in for directions'), findsNothing);
    });

    testWidgets('signs in, and the dialer opens with the number read after it', (tester) async {
      await openProfile(tester);

      await tester.tap(find.text('Sign in to call'));
      await tester.pumpAndSettle();
      expect(find.byType(SignInScreen), findsOneWidget);
      await signInFromSignInScreen(tester);
      await tester.pumpAndSettle();

      expect(opened, ['tel:+919845012345']);
      expect(api.requestsTo(_path).last.headers['Authorization'], isNotNull);
      final click = api.requestsTo(_clicks).single.data as Map<Object?, Object?>;
      expect(click['kind'], 'CALL');
      expect(click, isNot(contains('rankPosition')));
      // The bar now shows the signed-in buttons.
      expect(find.text('Call +91 98450 12345'), findsOneWidget);
    });

    testWidgets('signs in for directions, and their maps app opens (ADR-13.3)', (tester) async {
      await openProfile(tester);

      await tester.tap(find.bySemanticsLabel('Sign in for directions'));
      await tester.pumpAndSettle();
      await signInFromSignInScreen(tester);
      await tester.pumpAndSettle();

      expect(opened, ['geo:12.935,77.624?q=12.935,77.624']);
    });

    testWidgets('who leaves sign-in gets nothing opened', (tester) async {
      await openProfile(tester);

      await tester.tap(find.text('Sign in to call'));
      await tester.pumpAndSettle();
      await tester.pageBack();
      await tester.pumpAndSettle();

      expect(opened, isEmpty);
      expect(api.requestsTo(_clicks), isEmpty);
      expect(find.text('Sign in to call'), findsOneWidget);
      // Not read again as a guest, so no "no phone" message either.
      expect(api.requestsTo(_path), hasLength(1));
      expect(find.byType(SnackBar), findsNothing);
    });

    for (final (outcome, answer) in [
      ('its answer', () => branchAnswer(changes: signedInChanges)),
      ('a failure', () => problem(404, 'not_found')),
    ]) {
      testWidgets('who goes Back while the branch is read again gets nothing from $outcome (§9)', (
        tester,
      ) async {
        final held = Completer<Object?>();
        await openProfile(tester, signedIn: () => held.future);

        await tester.tap(find.text('Sign in to call'));
        await tester.pumpAndSettle();
        await signInFromSignInScreen(tester);
        await tester.pumpAndSettle();
        expect(find.bySemanticsLabel('Loading…'), findsOneWidget);
        await tester.pageBack();
        await tester.pumpAndSettle();
        held.complete(answer());
        await tester.pumpAndSettle();

        expect(opened, isEmpty);
        expect(api.requestsTo(_clicks), isEmpty);
        expect(find.byType(SnackBar), findsNothing);
      });
    }

    for (final (name, tap, changes, message) in [
      (
        'no phone',
        'Sign in to call',
        {'contacts': <Object>[]},
        "This business hasn't shared a phone number",
      ),
      (
        'no point',
        'Sign in for directions',
        {'directionsAvailable': false},
        "Directions aren't available for this business",
      ),
    ]) {
      testWidgets('signs in and finds $name: nothing opens, and a snackbar says why (§10)', (
        tester,
      ) async {
        await openProfile(
          tester,
          signedIn: () => branchAnswer(changes: {...signedInChanges, ...changes}),
        );

        await tester.tap(find.bySemanticsLabel(tap));
        await tester.pumpAndSettle();
        await signInFromSignInScreen(tester);
        await tester.pumpAndSettle();

        expect(opened, isEmpty);
        expect(find.text(message), findsOneWidget);
        await tester.pump(const Duration(seconds: 5));
        await tester.pumpAndSettle();
        expect(find.text(message), findsNothing);
      });
    }

    testWidgets('signs in and the read fails: nothing opens, and a snackbar says so', (
      tester,
    ) async {
      await openProfile(tester, signedIn: () => problem(404, 'not_found'));

      await tester.tap(find.text('Sign in to call'));
      await tester.pumpAndSettle();
      await signInFromSignInScreen(tester);
      await tester.pumpAndSettle();

      expect(opened, isEmpty);
      expect(find.text("We couldn't load this business. Try again shortly."), findsOneWidget);
    });
  });

  group('the website (ST-121 design §8)', () {
    testWidgets('a guest signs in for it, and it opens in the browser, uncounted', (tester) async {
      await openProfile(
        tester,
        guest: const {'hasWebsite': true},
        signedIn: () => branchAnswer(changes: {...signedInChanges, ...websiteChanges}),
      );
      expect(find.text('Website'), findsOneWidget);
      expect(find.textContaining('sriganesh'), findsNothing);

      await tester.tap(find.bySemanticsLabel('Sign in to open the website'));
      await tester.pumpAndSettle();
      expect(find.byType(SignInScreen), findsOneWidget);
      await signInFromSignInScreen(tester);
      await tester.pumpAndSettle();

      expect(opened, ['https://sriganesh.example.in/shop']);
      expect(api.requestsTo(_clicks), isEmpty);
    });

    testWidgets('that has gone by the time a guest signed in opens nothing, and says so', (
      tester,
    ) async {
      await openProfile(
        tester,
        guest: const {'hasWebsite': true},
        signedIn: () => branchAnswer(changes: signedInChanges),
      );

      await tester.tap(find.bySemanticsLabel('Sign in to open the website'));
      await tester.pumpAndSettle();
      await signInFromSignInScreen(tester);
      await tester.pumpAndSettle();

      expect(opened, isEmpty);
      expect(find.text('This business has no website here any more'), findsOneWidget);
      expect(find.text('Website'), findsNothing);
    });

    testWidgets('is the last of a signed-in bar, two buttons to a line, and opens at a tap', (
      tester,
    ) async {
      await openProfile(
        tester,
        isSignedIn: true,
        signedIn: () => branchAnswer(changes: {...signedInChanges, ...websiteChanges}),
      );

      double top(String text) => tester.getTopLeft(button(text)).dy;
      expect(top('WhatsApp'), top('Call +91 98450 12345'));
      expect(top('Website'), top('Directions'));
      expect(top('Website'), greaterThan(top('WhatsApp')));
      expect(tester.getSize(button('Website')).height, greaterThanOrEqualTo(48));
      await tester.tap(find.text('Website'));
      await tester.pumpAndSettle();
      expect(opened, ['https://sriganesh.example.in/shop']);
      expect(api.requestsTo(_clicks), isEmpty);
    });

    testWidgets('is a bar of its own for a business with nothing else to press', (tester) async {
      await openProfile(
        tester,
        guest: const {...serviceAreaChanges, 'hasPhone': false, 'hasWebsite': true},
      );

      expect(find.text('Sign in to call'), findsNothing);
      expect(find.text('Website'), findsOneWidget);
    });
  });

  group('a signed-in user', () {
    testWidgets('calls, messages and gets directions, each counted (API-21.6)', (tester) async {
      await openProfile(tester, isSignedIn: true);

      await tester.tap(find.text('Call +91 98450 12345'));
      await tester.tap(find.text('WhatsApp'));
      await tester.tap(find.text('Directions'));
      await tester.pumpAndSettle();

      expect(opened, [
        'tel:+919845012345',
        'https://wa.me/919845012345',
        'geo:12.935,77.624?q=12.935,77.624',
      ]);
      expect(
        api.requestsTo(_clicks).map((click) => (click.data as Map<Object?, Object?>)['kind']),
        ['CALL', 'WHATSAPP', 'DIRECTIONS'],
      );
    });

    testWidgets('hears the number in its groups, and each button is 48 dp high (§10)', (
      tester,
    ) async {
      final semantics = tester.ensureSemantics();
      await openProfile(tester, isSignedIn: true);

      expect(find.bySemanticsLabel('Call, Phone 9 8 4 5 0, 1 2 3 4 5'), findsOneWidget);
      expect(find.bySemanticsLabel('Contact Sri Ganesh Electricals'), findsOneWidget);
      for (final text in ['Call +91 98450 12345', 'WhatsApp', 'Directions']) {
        expect(tester.getSize(button(text)).height, greaterThanOrEqualTo(48));
      }
      semantics.dispose();
    });

    testWidgets('of a service area gets no Directions (LOC-05.1)', (tester) async {
      await openProfile(tester, isSignedIn: true, guest: serviceAreaChanges);

      expect(find.text('Call +91 98450 12345'), findsOneWidget);
      expect(find.text('Directions'), findsNothing);
    });

    testWidgets('with no well-formed number or point gets no bar (S-4)', (tester) async {
      await openProfile(
        tester,
        isSignedIn: true,
        signedIn: () => branchAnswer(
          changes: {
            ...signedInChanges,
            'contacts': [
              {'kind': 'PHONE', 'value': '98450 12345', 'isPrimary': true},
            ],
            'directionsAvailable': false,
          },
        ),
      );

      expect(find.text('Call'), findsNothing);
      expect(find.textContaining('98450'), findsNothing);
      expect(find.text('Directions'), findsNothing);
    });
  });

  testWidgets('a business closed for good offers nothing (DEC-034)', (tester) async {
    await openProfile(tester, guest: const {'operationalStatus': 'PERMANENTLY_CLOSED'});
    expect(find.text('Sign in to call'), findsNothing);

    await tester.pumpWidget(const SizedBox.shrink());
    await openProfile(
      tester,
      isSignedIn: true,
      guest: const {'operationalStatus': 'PERMANENTLY_CLOSED'},
    );
    expect(find.text('WhatsApp'), findsNothing);
    expect(find.textContaining('Call'), findsNothing);
  });

  testWidgets('at 200 % text in Kannada the bar wraps rather than clips (NFR-11)', (tester) async {
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

    await openProfile(tester, locale: const Locale('kn'));
    expect(tester.takeException(), isNull);

    await tester.pumpWidget(const SizedBox.shrink());
    await openProfile(tester, isSignedIn: true, locale: const Locale('kn'));
    expect(tester.takeException(), isNull);
    expect(find.textContaining('+91 98450 12345'), findsOneWidget);
  });
}

/// A stored session is restored through timers that no frame waits for, so `pumpAndSettle` alone
/// can stop before the signed-in answer is shown.
Future<void> settle(WidgetTester tester) async {
  for (var step = 0; step < 5; step++) {
    await tester.pump(const Duration(milliseconds: 20));
  }
  await tester.pumpAndSettle();
}
