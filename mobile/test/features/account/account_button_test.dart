import 'dart:async';

import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/account/sign_in_screen.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';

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
  testWidgets('nothing shows while the stored session is checked, then Sign out (SCR-MC-15)', (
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
    expect(find.text('Sign out'), findsNothing);

    gate.complete();
    await tester.pumpAndSettle();
    expect(find.widgetWithText(TextButton, 'Sign out'), findsOneWidget);
  });

  testWidgets('Sign out ends the session and offers Sign in again', (tester) async {
    final api = FakeIdentityApi(DateTime.now);
    final container = testContainer(
      api.adapter,
      store: FakeSessionStore(refreshToken: 'refresh-0'),
    );
    addTearDown(container.dispose);
    await pumpApp(tester, container, locale: const Locale('kn'));

    await tester.tap(find.widgetWithText(TextButton, 'ಸೈನ್ ಔಟ್'));
    await tester.pumpAndSettle();

    expect(api.requestsTo('/v1/auth/logout'), hasLength(1));
    expect(find.widgetWithText(TextButton, 'ಸೈನ್ ಇನ್'), findsOneWidget);
  });

  testWidgets('a sign-out the Keystore refuses says so and keeps Sign out to try again', (
    tester,
  ) async {
    final api = FakeIdentityApi(DateTime.now);
    final store = FakeSessionStore(refreshToken: 'refresh-0');
    final container = testContainer(api.adapter, store: store);
    addTearDown(container.dispose);
    await pumpApp(tester, container);
    store.failure = PlatformException(code: 'keystore');

    await tester.tap(find.widgetWithText(TextButton, 'Sign out'));
    await tester.pumpAndSettle();

    expect(tester.takeException(), isA<PlatformException>(), reason: 'reported (CS-17)');
    expect(find.widgetWithText(SnackBar, 'Something went wrong. Try again.'), findsOneWidget);
    expect(find.widgetWithText(TextButton, 'Sign out'), findsOneWidget);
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
    expect(find.byType(SignInScreen), findsOneWidget);
    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(results, [false], reason: 'leaving sign-in cancels the action');

    await tester.tap(find.text('Call'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), testMobile);
    await tester.tap(find.byType(CheckboxListTile).first);
    await tester.tap(find.byType(CheckboxListTile).last);
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), '123456');
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();
    expect(results, [false, true], reason: 'back on the same screen, and the action goes on');

    await tester.tap(find.text('Call'));
    await tester.pumpAndSettle();
    expect(results, [false, true, true], reason: 'signed in: no sign-in screen at all');
    expect(find.byType(SignInScreen), findsNothing);
  });
}
