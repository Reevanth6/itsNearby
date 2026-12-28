import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/account/sign_in_screen.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:itsnearby/features/customer/results/card_contact_runner.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/url_launcher.dart';
import 'results_test_app.dart';

const _clicks = '/v1/events/contact-click';

/// Call and Directions on result cards (design ST-043 §4, UX review §10, ADR-12, DEC-033): their
/// own targets, which never open the profile; each tap counted with its place (API-21.6, ENG-04).
void main() {
  late List<String> opened;

  /// Results with a potential seller first, then [card] second, for a guest unless [signedInAs].
  Future<ResultsApp> openResults(
    WidgetTester tester, {
    required Map<String, Object?> card,
    String? signedInAs,
    Map<String, Object?> profile = const {},
  }) async {
    opened = mockUrlLauncher();
    final app = await ResultsApp.open(
      tester,
      signedInAs: signedInAs,
      answer: (_) => resultsPage([
        resultCard(
          1,
          kind: 'POTENTIAL_SELLER',
          changes: const {'contactAccess': 'SIGN_IN_REQUIRED'},
        ),
        resultCard(2, kind: 'PROVIDER', changes: {'branchId': branchId, ...card}),
      ]),
    );
    app.identity
      ..missingConsents = const []
      ..answers['/v1/branches/$branchId'] = (request) => branchAnswer(
        changes: {if (request.headers['Authorization'] != null) ...signedInChanges, ...profile},
      );
    await app.search('electrician');
    return app;
  }

  Map<Object?, Object?> onlyClick(ResultsApp app) =>
      app.identity.requestsTo(_clicks).single.data as Map<Object?, Object?>;

  group('a guest', () {
    testWidgets('sees "Sign in to call" and Directions, on first-party cards only', (tester) async {
      await openResults(tester, card: const {'contactAccess': 'SIGN_IN_REQUIRED'});

      expect(find.text('Sign in to call'), findsOneWidget);
      // It asks to sign in first, which TalkBack says (ADR-12).
      expect(find.text('Directions'), findsOneWidget);
      expect(find.bySemanticsLabel('Sign in for directions'), findsOneWidget);
      expect(find.text('Call'), findsNothing);
    });

    testWidgets('is not asked to sign in to call a shop without a phone (BUG-035)', (tester) async {
      await openResults(
        tester,
        card: const {'contactAccess': 'SIGN_IN_REQUIRED', 'hasPhone': false},
      );

      expect(find.text('Sign in to call'), findsNothing);
      expect(find.text('Directions'), findsOneWidget);
    });

    testWidgets('signs in from a card, and the dialer opens without the profile', (tester) async {
      final app = await openResults(tester, card: const {'contactAccess': 'SIGN_IN_REQUIRED'});

      await tester.tap(find.text('Sign in to call'));
      await tester.pumpAndSettle();
      expect(find.byType(SignInScreen), findsOneWidget);
      await app.signInFromSignInScreen();
      await app.settle();

      expect(opened, ['tel:+919845012345']);
      expect(find.byType(BranchProfileScreen), findsNothing);
      expect(onlyClick(app), containsPair('rankPosition', 2));
      expect(onlyClick(app), containsPair('resultKind', 'PROVIDER'));
    });

    // Signing in reads the list again, which takes the card away before a real connection has
    // answered for the branch (BUG-047).
    for (final (label, uri) in [
      ('Sign in to call', 'tel:+919845012345'),
      ('Directions', 'geo:12.935,77.624?q=12.935,77.624'),
    ]) {
      testWidgets('signs in with "$label", and it opens though the list was read again meanwhile', (
        tester,
      ) async {
        final app = await openResults(tester, card: const {'contactAccess': 'SIGN_IN_REQUIRED'});
        final held = Completer<Object?>();
        app.identity.answers['/v1/branches/$branchId'] = (_) => held.future;

        await tester.tap(find.text(label));
        await tester.pumpAndSettle();
        await app.signInFromSignInScreen();
        await app.settle();
        expect(app.searches, hasLength(2));
        expect(opened, isEmpty);
        held.complete(branchAnswer(changes: signedInChanges));
        await app.settle();

        expect(opened, [uri]);
        expect(onlyClick(app), containsPair('rankPosition', 2));
        expect(find.byType(BranchProfileScreen), findsNothing);
      });
    }

    testWidgets('who searches again while the branch is read gets nothing opened (§9)', (
      tester,
    ) async {
      final app = await openResults(tester, card: const {'contactAccess': 'SIGN_IN_REQUIRED'});
      final held = Completer<Object?>();
      app.identity.answers['/v1/branches/$branchId'] = (_) => held.future;

      await tester.tap(find.text('Sign in to call'));
      await tester.pumpAndSettle();
      await app.signInFromSignInScreen();
      await app.settle();
      expect(app.identity.requestsTo('/v1/branches/$branchId'), hasLength(1));
      await tester.tap(find.text('10 km'));
      await app.settle();
      held.complete(branchAnswer(changes: signedInChanges));
      await app.settle();

      expect(opened, isEmpty);
      expect(app.identity.requestsTo(_clicks), isEmpty);
      expect(find.byType(SnackBar), findsNothing);
    });

    testWidgets('who leaves the results while the branch is read gets nothing opened (§9)', (
      tester,
    ) async {
      final app = await openResults(tester, card: const {'contactAccess': 'SIGN_IN_REQUIRED'});
      final held = Completer<Object?>();
      app.identity.answers['/v1/branches/$branchId'] = (_) => held.future;

      await tester.tap(find.text('Sign in to call'));
      await tester.pumpAndSettle();
      await app.signInFromSignInScreen();
      await app.settle();
      // The card goes with the list, as with a new search.
      await tester.pageBack();
      await tester.pumpAndSettle();
      held.complete(branchAnswer(changes: signedInChanges));
      await app.settle();

      expect(opened, isEmpty);
      expect(app.identity.requestsTo(_clicks), isEmpty);
      expect(find.byType(SnackBar), findsNothing);
    });

    testWidgets('of a service area gets no Directions (LOC-05.1)', (tester) async {
      await openResults(
        tester,
        card: const {
          'contactAccess': 'SIGN_IN_REQUIRED',
          'locationType': 'SERVICE_AREA_ONLY',
          'distanceKm': null,
        },
      );

      expect(find.text('Sign in to call'), findsOneWidget);
      expect(find.byIcon(Icons.directions), findsNothing);
    });
  });

  group('a signed-in user', () {
    const available = {
      'contactAccess': 'AVAILABLE',
      'primaryPhone': '+919845012345',
      'directionsAvailable': true,
    };

    testWidgets("calls the card's phone, counted with its place", (tester) async {
      final app = await openResults(tester, card: available, signedInAs: 'stored');

      await tester.tap(find.text('Call'));
      await tester.pumpAndSettle();

      expect(opened, ['tel:+919845012345']);
      expect(find.byType(BranchProfileScreen), findsNothing);
      expect(onlyClick(app), containsPair('kind', 'CALL'));
      expect(onlyClick(app), containsPair('rankPosition', 2));
      // The card's number is never read as the profile's.
      expect(app.identity.requestsTo('/v1/branches/$branchId'), isEmpty);
    });

    testWidgets('calls even when the click is never answered (S-5)', (tester) async {
      final app = await openResults(tester, card: available, signedInAs: 'stored');
      app.identity.answers[_clicks] = (_) => Completer<Object?>().future;

      await tester.tap(find.text('Call'));
      await tester.pumpAndSettle();

      expect(opened, ['tel:+919845012345']);
      expect(app.identity.requestsTo(_clicks), hasLength(1));
    });

    testWidgets("gets directions from the profile's point, without opening it", (tester) async {
      final app = await openResults(tester, card: available, signedInAs: 'stored');

      await tester.tap(find.text('Directions'));
      await app.settle();

      expect(opened, ['geo:12.935,77.624?q=12.935,77.624']);
      expect(find.byType(BranchProfileScreen), findsNothing);
      expect(onlyClick(app), containsPair('kind', 'DIRECTIONS'));
    });

    testWidgets('with no well-formed phone and no Directions sees no buttons (S-4)', (
      tester,
    ) async {
      await openResults(
        tester,
        card: const {'contactAccess': 'AVAILABLE', 'primaryPhone': '98450 12345'},
        signedInAs: 'stored',
      );

      expect(find.text('Call'), findsNothing);
      expect(find.byIcon(Icons.directions), findsNothing);
    });

    testWidgets('the buttons are 48 dp, and the card still opens the profile', (tester) async {
      await openResults(tester, card: available, signedInAs: 'stored');

      for (final button in [
        find.widgetWithText(FilledButton, 'Call'),
        find.widgetWithText(OutlinedButton, 'Directions'),
      ]) {
        expect(tester.getSize(button).height, greaterThanOrEqualTo(48));
      }
      await tester.tap(find.text('Shop 2'));
      await tester.pumpAndSettle();
      expect(find.byType(BranchProfileScreen), findsOneWidget);
    });
  });

  testWidgets('a business closed for good offers nothing (DEC-034)', (tester) async {
    await openResults(
      tester,
      card: const {'contactAccess': 'SIGN_IN_REQUIRED', 'operationalStatus': 'PERMANENTLY_CLOSED'},
    );

    expect(find.text('Sign in to call'), findsNothing);
    expect(find.byIcon(Icons.directions), findsNothing);
  });

  testWidgets('a card drawn with no runner over it says what is missing', (tester) async {
    late BuildContext context;
    await tester.pumpWidget(
      Builder(
        builder: (built) {
          context = built;
          return const SizedBox.shrink();
        },
      ),
    );

    expect(
      () => CardContactRunner.of(context),
      throwsA(
        isA<AssertionError>().having(
          (error) => error.message,
          'message',
          'A result card needs a CardContactRunner over it',
        ),
      ),
    );
  });
}
