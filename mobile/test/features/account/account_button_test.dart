import 'dart:async';

import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/account/legal_screen.dart';
import 'package:itsnearby/features/account/sign_in_sheet.dart';
import 'package:itsnearby/features/provider/today/today_screen.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/sign_in_steps.dart';
import '../../support/test_app.dart';
import '../../support/url_launcher.dart';
import '../provider/provider_fixtures.dart';

/// Stands in for ST-041's Call button: it needs a session first (ADR-12).
class _CallButton extends ConsumerWidget {
  const _CallButton(this.results);

  final List<bool> results;

  @override
  Widget build(BuildContext context, WidgetRef ref) => Scaffold(
    body: TextButton(
      onPressed: () async => results.add(await ensureSignedIn(context, ref)),
      child: const Text('Call'),
    ),
  );
}

void main() {
  testWidgets('nothing shows while the stored session is checked, then the account menu', (
    tester,
  ) async {
    final api = FakeIdentityApi(DateTime.now);
    final gate = Completer<void>();
    api.answers['/v1/auth/token/refresh'] = (_) async {
      await gate.future;
      return api.signedIn('refresh-1');
    };
    final container = testContainer(
      api.adapter,
      store: FakeSessionStore(refreshToken: 'refresh-0'),
    );
    addTearDown(container.dispose);

    await pumpApp(tester, container);
    expect(find.text('Sign in'), findsNothing, reason: 'no "Sign in" flash for a returning user');
    expect(find.byTooltip('Account'), findsNothing);

    gate.complete();
    await tester.pumpAndSettle();
    expect(find.byTooltip('Account'), findsOneWidget);
  });

  testWidgets('Sign out ends the session and offers Sign in again', (tester) async {
    final api = FakeIdentityApi(DateTime.now);
    final container = await _signedIn(tester, api, locale: const Locale('kn'));

    await _choose(tester, 'ಸೈನ್ ಔಟ್', menu: 'ಖಾತೆ');

    expect(api.requestsTo('/v1/auth/logout').single.data, isNull, reason: 'this device only');
    expect(find.widgetWithText(FilledButton, 'ಸೈನ್ ಇನ್'), findsOneWidget);
    expect(container.read(sessionProvider), isA<GuestSession>());
  });

  testWidgets('a sign-out the Keystore refuses says so and keeps the menu to try again', (
    tester,
  ) async {
    final api = FakeIdentityApi(DateTime.now);
    final store = FakeSessionStore(refreshToken: 'refresh-0');
    await _signedIn(tester, api, store: store);
    store.failure = PlatformException(code: 'keystore');

    await _choose(tester, 'Sign out');

    expect(tester.takeException(), isA<PlatformException>(), reason: 'reported (CS-17)');
    expect(find.widgetWithText(SnackBar, 'Something went wrong. Try again.'), findsOneWidget);
    expect(find.byTooltip('Account'), findsOneWidget);
  });

  group('Sign out of all devices (DEC-060 item 6)', () {
    testWidgets('asks first, and Cancel keeps the session', (tester) async {
      final api = FakeIdentityApi(DateTime.now);
      final container = await _signedIn(tester, api);

      await _choose(tester, 'Sign out of all devices');
      expect(find.text('Sign out of all devices?'), findsOneWidget);
      final cancel = tester.widget<TextButton>(find.widgetWithText(TextButton, 'Cancel'));
      expect(cancel.autofocus, isTrue, reason: 'the safe choice has the first focus');
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();

      expect(api.requestsTo('/v1/auth/logout'), isEmpty);
      expect(container.read(sessionProvider), isA<SignedInSession>());
    });

    testWidgets('confirmed, it ends every session of the account (API-10.5)', (tester) async {
      final api = FakeIdentityApi(DateTime.now);
      final container = await _signedIn(tester, api);

      await _choose(tester, 'Sign out of all devices');
      await tester.tap(find.text('Sign out everywhere'));
      await tester.pumpAndSettle();

      expect(api.requestsTo('/v1/auth/logout').single.data, {'allDevices': true});
      expect(container.read(sessionProvider), isA<GuestSession>());
    });

    testWidgets('closing the dialog another way keeps the session', (tester) async {
      final api = FakeIdentityApi(DateTime.now);
      await _signedIn(tester, api);

      await _choose(tester, 'Sign out of all devices');
      await tester.tapAt(Offset.zero);
      await tester.pumpAndSettle();

      expect(api.requestsTo('/v1/auth/logout'), isEmpty);
    });
  });

  group('a status change still waiting to be sent (UX M5)', () {
    /// One change, old enough that it waits to be asked about rather than going out on its own.
    FakeLiveStatusQueueStorage waitingOne() => FakeLiveStatusQueueStorage(
      storedQueue([
        queuedChange(
          durationHours: 4,
          queuedAt: DateTime.now().subtract(const Duration(minutes: 20)),
        ),
      ]),
    );

    testWidgets('sign-out names it first, and "Stay signed in" keeps both', (tester) async {
      final api = FakeIdentityApi(DateTime.now);
      final queue = waitingOne();
      final container = await _signedIn(tester, api, queueStorage: queue);

      await _choose(tester, 'Sign out');
      expect(
        find.text("1 status change hasn't been sent. Sign out anyway? It will be discarded."),
        findsOneWidget,
      );
      final stay = tester.widget<TextButton>(find.widgetWithText(TextButton, 'Stay signed in'));
      expect(stay.autofocus, isTrue, reason: 'the safe choice has the first focus');
      await tester.tap(find.text('Stay signed in'));
      await tester.pumpAndSettle();

      expect(container.read(sessionProvider), isA<SignedInSession>());
      expect(queue.kept, isNotNull);
    });

    testWidgets('signed out anyway, the change is discarded', (tester) async {
      final api = FakeIdentityApi(DateTime.now);
      final queue = waitingOne();
      final container = await _signedIn(tester, api, queueStorage: queue);

      await _choose(tester, 'Sign out');
      await tester.tap(find.widgetWithText(TextButton, 'Sign out'));
      await tester.pumpAndSettle();

      expect(container.read(sessionProvider), isA<GuestSession>());
      expect(queue.kept, isNull);
    });

    testWidgets('"Sign out of all devices" names it too', (tester) async {
      final api = FakeIdentityApi(DateTime.now);
      await _signedIn(tester, api, queueStorage: waitingOne());

      await _choose(tester, 'Sign out of all devices');

      expect(find.textContaining("1 status change hasn't been sent."), findsOneWidget);
      expect(find.text('Sign out of all devices?'), findsOneWidget);
    });
  });

  group('the mode switch (02 SCR-MC-15, ARC-07.7.1)', () {
    testWidgets('no role, draft or claim: "List your business" opens the web (AC-m1.1)', (
      tester,
    ) async {
      final opened = mockUrlLauncher();
      await _signedIn(tester, FakeIdentityApi(DateTime.now));

      await tester.tap(find.byTooltip('Account'));
      await tester.pumpAndSettle();
      expect(find.text('Switch to business mode'), findsNothing);
      await tester.tap(find.text('List your business'));
      await tester.pumpAndSettle();

      expect(opened, ['$webBaseUrl/provider/onboarding']);
    });

    testWidgets('an open claim alone: "Switch to business mode" opens Today (AC-m1.2)', (
      tester,
    ) async {
      final api = FakeIdentityApi(DateTime.now)..hasProviderOnboarding = true;
      api.answers['/v1/provider/businesses'] = (_) => const FakeResponse(200, {'items': []});
      final container = await _signedIn(tester, api);

      await _choose(tester, 'Switch to business mode');

      expect(container.read(appModeProvider), AppMode.provider);
      expect(find.byType(TodayScreen), findsOneWidget);

      await _choose(tester, 'Customer mode');
      expect(container.read(appModeProvider), AppMode.customer);
    });
  });

  group('the other rows of the account sheet (ST-097, UX-56)', () {
    testWidgets('"Your data" opens the website\'s page for it', (tester) async {
      final opened = mockUrlLauncher();
      await _signedIn(tester, FakeIdentityApi(DateTime.now));

      await tester.tap(find.byTooltip('Account'));
      await tester.pumpAndSettle();
      expect(find.text('Your account'), findsOneWidget);
      expect(find.text('Download it, or delete your account'), findsOneWidget);
      await tester.tap(find.text('Your data'));
      await tester.pumpAndSettle();

      expect(opened, ['$webBaseUrl/en/account']);
    });

    testWidgets('"Terms, privacy and grievances" opens the legal page (LEG-01)', (tester) async {
      await _signedIn(tester, FakeIdentityApi(DateTime.now));

      await tester.tap(find.byTooltip('Account'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Terms, privacy and grievances').last);
      await tester.pumpAndSettle();

      expect(find.byType(LegalScreen), findsOneWidget);
    });

    testWidgets('closed without a choice, nothing happens', (tester) async {
      final container = await _signedIn(tester, FakeIdentityApi(DateTime.now));

      await tester.tap(find.byTooltip('Account'));
      await tester.pumpAndSettle();
      await tester.tapAt(const Offset(20, 20));
      await tester.pumpAndSettle();

      expect(find.text('Your account'), findsNothing);
      expect(container.read(sessionProvider), isA<SignedInSession>());
    });
  });

  testWidgets('an action that needs a session waits for sign-in, then goes on (ADR-12)', (
    tester,
  ) async {
    DateTime now() => tester.binding.clock.now();
    final api = FakeIdentityApi(now);
    final container = testContainer(api.adapter, clock: now);
    addTearDown(container.dispose);
    final results = <bool>[];
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: MaterialApp(
          // English: MaterialApp adds the default Material and widget strings itself.
          localizationsDelegates: const [AppLocalizations.delegate],
          home: _CallButton(results),
        ),
      ),
    );

    await tester.tap(find.text('Call'));
    await tester.pumpAndSettle();
    expect(find.byType(SignInSheet), findsOneWidget);
    await closeSheet(tester);
    expect(results, [false], reason: 'leaving sign-in cancels the action');

    await tester.tap(find.text('Call'));
    await tester.pumpAndSettle();
    await toCodeStep(tester);
    await verify(tester, '123456');
    expect(results, [false, true], reason: 'back on the same screen, and the action goes on');

    await tester.tap(find.text('Call'));
    await tester.pumpAndSettle();
    expect(results, [false, true, true], reason: 'signed in: no sign-in at all');
    expect(find.byType(SignInSheet), findsNothing);
  });
}

Future<ProviderContainer> _signedIn(
  WidgetTester tester,
  FakeIdentityApi api, {
  FakeSessionStore? store,
  FakeLiveStatusQueueStorage? queueStorage,
  Locale locale = const Locale('en'),
}) async {
  final container = testContainer(
    api.adapter,
    store: store ?? FakeSessionStore(refreshToken: 'refresh-0'),
    liveStatusQueueStorage: queueStorage,
  );
  addTearDown(container.dispose);
  await pumpApp(tester, container, locale: locale);
  return container;
}

Future<void> _choose(WidgetTester tester, String action, {String menu = 'Account'}) async {
  await tester.tap(find.byTooltip(menu));
  await tester.pumpAndSettle();
  await tester.tap(find.text(action));
  await tester.pumpAndSettle();
}
