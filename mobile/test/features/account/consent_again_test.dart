import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/account/sign_in_screen.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';

/// Stands in for the profile's Call button: it needs a full session first (ADR-12).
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

/// Design ST-043 §2.1 and UX §10 (ID-02.0, DEC-006, security S-3): a stored session whose account
/// lacks consents is asked only for them, nothing ticked for the user, before an action goes on.
void main() {
  late FakeIdentityApi api;
  late FakeSessionStore store;
  late ProviderContainer container;
  late List<bool> results;

  Future<void> openWithMissingConsents(WidgetTester tester) async {
    DateTime now() => tester.binding.clock.now();
    api = FakeIdentityApi(now)..missingConsents = List.of(requiredConsents);
    store = FakeSessionStore(refreshToken: 'refresh-0');
    container = testContainer(api.adapter, store: store, clock: now);
    addTearDown(container.dispose);
    // Not awaited here: the widget test's clock only moves as it pumps.
    unawaited(container.read(sessionProvider.notifier).restore());
    await tester.pumpAndSettle();
    expect(container.read(sessionProvider), isA<ConsentsMissingSession>());
    results = [];
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: MaterialApp(
          localizationsDelegates: const [AppLocalizations.delegate],
          home: _CallButton(results),
        ),
      ),
    );
    await tester.tap(find.text('Call'));
    await tester.pumpAndSettle();
  }

  List<String> consentWrites() => [
    for (final request in api.requestsTo('/v1/me/consents'))
      if (request.method == 'PUT') request.method,
  ];

  /// Leaves the step, so its sign-out ends inside the test rather than after it.
  Future<void> leave(WidgetTester tester) async {
    await tester.pageBack();
    await tester.pumpAndSettle();
  }

  Finder box(String label) => find.widgetWithText(CheckboxListTile, label);

  testWidgets('asks only for the consents, nothing ticked', (tester) async {
    await openWithMissingConsents(tester);

    expect(find.text('Finish signing in'), findsOneWidget);
    expect(find.text('Accept the terms to use calls and directions.'), findsOneWidget);
    expect(find.byType(TextField), findsNothing, reason: 'no number and no code');
    for (final tile in tester.widgetList<CheckboxListTile>(find.byType(CheckboxListTile))) {
      expect(tile.value, isFalse);
    }
    await leave(tester);
  });

  testWidgets('records them once ticked, and the action goes on', (tester) async {
    await openWithMissingConsents(tester);

    await tester.tap(box('I accept the Terms of Use and the Privacy Notice'));
    await tester.tap(box('I am 18 or older'));
    await tester.tap(find.widgetWithText(FilledButton, 'Continue'));
    await tester.pumpAndSettle();

    expect(consentWrites(), hasLength(1));
    expect(results, [true]);
    expect(container.read(sessionProvider), isA<SignedInSession>());
  });

  testWidgets('without the terms, says so and records nothing', (tester) async {
    await openWithMissingConsents(tester);

    await tester.tap(box('I am 18 or older'));
    await tester.tap(find.widgetWithText(FilledButton, 'Continue'));
    await tester.pumpAndSettle();

    expect(
      find.text('Accept the Terms of Use and the Privacy Notice to continue.'),
      findsOneWidget,
    );
    expect(consentWrites(), isEmpty);
    await leave(tester);
  });

  testWidgets('under 18, records nothing and leaving ends the session (LEG-02)', (tester) async {
    await openWithMissingConsents(tester);

    await tester.tap(box('I accept the Terms of Use and the Privacy Notice'));
    await tester.tap(find.widgetWithText(FilledButton, 'Continue'));
    await tester.pumpAndSettle();
    expect(consentWrites(), isEmpty);
    await tester.tap(find.text('Continue browsing'));
    await tester.pumpAndSettle();

    expect(results, [false]);
    expect(container.read(sessionProvider), isA<GuestSession>());
  });

  testWidgets('Back records nothing, ends the session, and the action doesn\'t run', (
    tester,
  ) async {
    await openWithMissingConsents(tester);

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(consentWrites(), isEmpty);
    expect(results, [false]);
    expect(container.read(sessionProvider), isA<GuestSession>());
    expect(store.refreshToken, isNull);
  });

  testWidgets('a write that fails says so; leaving then ends the session', (tester) async {
    await openWithMissingConsents(tester);
    api.answers['/v1/me/consents'] = (request) => request.method == 'GET'
        ? {
            'missing': requiredConsents,
            'currentVersions': {for (final type in requiredConsents) type: '2026-11'},
          }
        : problem(503, 'dependency_unavailable');

    await tester.tap(box('I accept the Terms of Use and the Privacy Notice'));
    await tester.tap(box('I am 18 or older'));
    await tester.tap(find.widgetWithText(FilledButton, 'Continue'));
    await tester.pumpAndSettle();
    expect(find.text('Finish signing in'), findsOneWidget);

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(results, [false]);
    expect(container.read(sessionProvider), isA<GuestSession>());
  });
}
