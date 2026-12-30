import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/claim/claim_screen.dart';
import 'package:material_ui/material_ui.dart';

import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// BUG-045 (UX-AD-03): what our team writes with an approval or an upheld appeal is on the claim's
// screen, and Today's verification card leads to it. A rejection's and a request's notes are in
// claim_screen_test.

const message = 'Welcome! Please add your Sunday hours.';

void main() {
  group("the claim's screen", () {
    for (final (status, says) in [
      ('APPROVED', "Status: Approved – you're verified"),
      ('IN_REVIEW', 'Status: Being reviewed'),
    ]) {
      testWidgets('$status, decided with a message', (tester) async {
        await openClaimScreen(
          tester,
          claim: claimDetailJson(status: status, decisionNote: message),
        );

        expect(find.text(says), findsOneWidget);
        expect(find.text('Message from our team'), findsOneWidget);
        expect(find.text(message), findsOneWidget);
      });

      testWidgets('$status, decided without one', (tester) async {
        await openClaimScreen(tester, claim: claimDetailJson(status: status));

        expect(find.text(says), findsOneWidget);
        expect(find.text('Message from our team'), findsNothing);
      });
    }
  });

  group("Today's verification card", () {
    final toMessage = find.widgetWithText(OutlinedButton, 'Message from our team');
    final toDetails = find.widgetWithText(OutlinedButton, 'See details');

    Future<void> openWith(
      WidgetTester tester, {
      required String claimStatus,
      bool? hasMessage = true,
      String verificationStatus = 'VERIFIED',
      String branchStatus = 'PUBLISHED',
    }) => openToday(
      tester,
      answers: {
        businessesPath: (_) => {
          'items': [businessJson(verificationStatus: verificationStatus)],
        },
        branchesPath(): (_) => {
          'items': [branchJson(status: branchStatus)],
        },
        claimsPath: (_) => {
          'items': [claimJson(status: claimStatus, hasMessage: hasMessage)],
        },
        claimPath(): (_) => claimDetailJson(status: claimStatus, decisionNote: message),
      },
    );

    Future<void> expectOpensTheMessage(WidgetTester tester) async {
      await tester.tap(toMessage);
      await tester.pumpAndSettle();
      expect(find.byType(ClaimScreen), findsOneWidget);
      expect(find.text(message), findsOneWidget);
    }

    testWidgets('verified, with a message: it opens the claim that has it', (tester) async {
      await openWith(tester, claimStatus: 'APPROVED');

      expect(find.text("Verified – we've confirmed you run this business."), findsOneWidget);
      await expectOpensTheMessage(tester);
    });

    testWidgets('verified, and customers cannot find it yet: both ways on, the web first', (
      tester,
    ) async {
      await openWith(tester, claimStatus: 'APPROVED', branchStatus: 'DRAFT');

      final toWeb = find.widgetWithText(OutlinedButton, 'Open on web');
      expect(tester.getTopLeft(toWeb).dy, lessThan(tester.getTopLeft(toMessage).dy));
      await expectOpensTheMessage(tester);
    });

    // The API of the release before says nothing of a message.
    for (final hasMessage in [false, null]) {
      testWidgets('verified, hasMessage $hasMessage: no way to a message', (tester) async {
        await openWith(tester, claimStatus: 'APPROVED', hasMessage: hasMessage);

        expect(find.text("Verified – we've confirmed you run this business."), findsOneWidget);
        expect(toMessage, findsNothing);
      });
    }

    testWidgets("verified by someone else's claim: the caller's refusal isn't its message", (
      tester,
    ) async {
      await openWith(tester, claimStatus: 'REJECTED');

      expect(toMessage, findsNothing);
    });

    testWidgets('in review again after an upheld appeal, with a message', (tester) async {
      await openWith(tester, claimStatus: 'IN_REVIEW', verificationStatus: 'UNVERIFIED');

      expect(toDetails, findsNothing);
      await expectOpensTheMessage(tester);
    });

    testWidgets('in review without one: See details, as before', (tester) async {
      await openWith(
        tester,
        claimStatus: 'IN_REVIEW',
        verificationStatus: 'UNVERIFIED',
        hasMessage: false,
      );

      expect(toMessage, findsNothing);
      expect(toDetails, findsOneWidget);
    });
  });
}
