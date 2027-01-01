import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/look/info_card.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import '../../support/url_launcher.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-03, the caller's claim (ST-054 m3a; UX SCR-MP-03; PO AC-m3.1, AC-m3.3, AC-m3.6, AC-m3.7):
// what it shows for each status. The withdrawal is in claim_withdraw_test, the appeal in
// claim_appeal_test.

void main() {
  testWidgets('AC-m3.1: the header, and the timeline in order with the current step marked', (
    tester,
  ) async {
    await openClaimScreen(tester);

    expect(find.text('Ravi Stores'), findsOneWidget);
    expect(find.text('Your role: Owner'), findsOneWidget);
    expect(find.bySemanticsLabel('Status: Being reviewed'), findsOneWidget);
    expect(
      find.text('We usually review within 3 working days. Your listing doesn\'t change meanwhile.'),
      findsOneWidget,
    );

    await tester.scrollUntilVisible(
      find.text('What happened'),
      200,
      scrollable: find.byType(Scrollable).first,
    );
    final (first, last) = (
      find.text('Submitted – waiting for review'),
      find.descendant(
        of: find.widgetWithText(InfoCard, 'What happened'),
        matching: find.text('Being reviewed'),
      ),
    );
    expect(tester.getTopLeft(first).dy, lessThan(tester.getTopLeft(last).dy));
    expect(find.text('18 Dec 2026'), findsOneWidget);
    expect(find.text('19 Dec 2026'), findsOneWidget);
    expect(
      tester.getSemantics(last),
      isSemantics(label: 'Being reviewed\n19 Dec 2026', isSelected: true, hasSelectedState: true),
    );
    expect(tester.getSemantics(first), isSemantics(isSelected: false));
  });

  testWidgets('a new business, by a representative', (tester) async {
    await openClaimScreen(
      tester,
      claim: claimDetailJson(
        claimType: 'NEW_BUSINESS_VERIFICATION',
        relationship: 'AUTHORIZED_REPRESENTATIVE',
      ),
    );

    expect(find.text('Your role: Authorised representative'), findsOneWidget);
  });

  testWidgets("the files: each one's type and review, never the file (S-4)", (tester) async {
    await openClaimScreen(
      tester,
      claim: claimDetailJson(
        evidence: [
          evidenceJson(hasReference: true),
          evidenceJson(id: 'evidence-2', evidenceType: 'UTILITY_BILL', status: 'INSUFFICIENT'),
          evidenceJson(id: 'evidence-3', evidenceType: 'SHOP_PASSBOOK', status: 'ON_HOLD'),
        ],
      ),
    );

    expect(find.text('Your documents'), findsOneWidget);
    expect(find.text('GST certificate'), findsOneWidget);
    expect(find.text('Added · GSTIN added'), findsOneWidget);
    expect(find.text("Electricity or water bill with the shop's address"), findsOneWidget);
    expect(find.text('Not enough on its own'), findsOneWidget);
    // A type or status the app doesn't know is shown as sent.
    expect(find.text('SHOP_PASSBOOK'), findsOneWidget);
    expect(find.text('ON_HOLD'), findsOneWidget);
    expect(find.text('No files added yet.'), findsNothing);
  });

  testWidgets("a draft with no files says none yet: they're added on the web (A-UX2)", (
    tester,
  ) async {
    await openClaimScreen(tester, claim: claimDetailJson(status: 'DRAFT'));

    expect(find.text('No files added yet.'), findsOneWidget);
    expect(find.text('No files are kept with this claim.'), findsNothing);
  });

  testWidgets('no files yet, while the claim takes them (W-UX7)', (tester) async {
    await openClaimScreen(tester, claim: claimDetailJson(status: 'INFO_REQUESTED'));
    await tester.scrollUntilVisible(
      find.text('No files added yet.'),
      200,
      scrollable: find.byType(Scrollable).first,
    );

    expect(find.text('No files added yet.'), findsOneWidget);
  });

  testWidgets(
    "INFO_REQUESTED: the request, the team's note, until when, the files and the reply (AC-m3.2)",
    (tester) async {
      await openClaimScreen(
        tester,
        claim: claimDetailJson(
          status: 'INFO_REQUESTED',
          decisionReasonCode: 'NAME_MISMATCH',
          infoRequested: 'Send a bill with the shop name.',
          // 18:31 UTC on 30 December is 31 December in Bengaluru.
          respondBy: '2026-12-30T18:31:00Z',
        ),
      );

      expect(find.bySemanticsLabel('Status: We need more from you'), findsOneWidget);
      expect(find.textContaining('The name on your document is different'), findsOneWidget);
      expect(find.text('Reply by 31 Dec 2026.'), findsOneWidget);
      expect(find.text('Message from our team'), findsOneWidget);
      expect(find.text('Send a bill with the shop name.'), findsOneWidget);
      expect(find.text('Add more evidence'), findsOneWidget);
      final withdraw = find.widgetWithText(OutlinedButton, 'Withdraw claim');
      await tester.scrollUntilVisible(withdraw, 200, scrollable: find.byType(Scrollable).first);
      expect(find.widgetWithText(FilledButton, 'Write your reply'), findsOneWidget);
      expect(withdraw, findsOneWidget);
      // m3a's web Reply is gone: the phone replies itself.
      expect(find.bySemanticsLabel('Reply. Opens in your browser'), findsNothing);
      expectFullWidthAction(tester, withdraw);
    },
  );

  testWidgets('INFO_REQUESTED without a date or a code shows neither line', (tester) async {
    await openClaimScreen(tester, claim: claimDetailJson(status: 'INFO_REQUESTED'));

    expect(find.textContaining('Reply by'), findsNothing);
    expect(find.text('See the message from our team.'), findsNothing);
    expect(find.text('Message from our team'), findsNothing);
  });

  testWidgets('DRAFT: Finish on web, which can still be withdrawn', (tester) async {
    final opened = mockUrlLauncher();
    await openClaimScreen(tester, claim: claimDetailJson(status: 'DRAFT'));

    expect(find.bySemanticsLabel('Status: Not submitted yet'), findsOneWidget);
    expect(find.textContaining('Submit it by'), findsNothing); // an older API gives no date
    expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsOneWidget);
    await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Finish on web'));
    expect(opened, ['$webBaseUrl/provider/claims/claim-1']);
  });

  testWidgets('DRAFT: until when it can be submitted, and what goes then (DEC-099)', (
    tester,
  ) async {
    await openClaimScreen(
      tester,
      // 18:31 UTC on 17 March is 18 March in Bengaluru.
      claim: claimDetailJson(status: 'DRAFT', submitBy: '2027-03-17T18:31:00Z'),
    );

    expect(
      find.text(
        'Submit it by 18 Mar 2027. After that we close it and delete its files and your note.',
      ),
      findsOneWidget,
    );
  });

  testWidgets('APPEALED: being looked at again, and no withdrawal during an appeal', (
    tester,
  ) async {
    await openClaimScreen(tester, claim: claimDetailJson(status: 'APPEALED'));

    expect(find.bySemanticsLabel('Status: Appeal sent – being reviewed again'), findsOneWidget);
    expect(find.textContaining('We usually review within 3 working days.'), findsOneWidget);
    expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsNothing);
  });

  for (final (status, text) in [
    ('WITHDRAWN', 'Status: Withdrawn by you'),
    ('EXPIRED', "Status: Closed – we didn't hear from you in time"),
    ('REVOKED', 'Status: Verification withdrawn'),
  ]) {
    testWidgets('$status: start a new claim on the web', (tester) async {
      final opened = mockUrlLauncher();
      await openClaimScreen(tester, claim: claimDetailJson(status: status));

      expect(find.bySemanticsLabel(text), findsOneWidget);
      expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsNothing);
      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Start a new claim'));
      expect(opened, ['$webBaseUrl/provider/onboarding']);
    });
  }

  testWidgets('a status the app does not know is shown as sent, with no action', (tester) async {
    await openClaimScreen(tester, claim: claimDetailJson(status: 'CONFLICT_REVIEW'));

    expect(find.bySemanticsLabel('Status: CONFLICT_REVIEW'), findsOneWidget);
    expect(find.byType(OutlinedButton), findsNothing);
    expect(find.byType(FilledButton), findsNothing);
  });

  group('APPROVED', () {
    testWidgets('an existing listing: confirmed, and Go to Today reads Today again', (
      tester,
    ) async {
      final app = await openClaimScreen(tester, claim: claimDetailJson(status: 'APPROVED'));

      expect(find.bySemanticsLabel('Status: Approved – you\'re verified'), findsOneWidget);
      expect(find.text("We've confirmed you run this business."), findsOneWidget);
      expect(find.textContaining("Customers can't find it"), findsNothing);
      expectFullWidthAction(tester, find.widgetWithText(FilledButton, 'Go to Today'));
      final businessReads = app.api.requestsTo(businessesPath).length;
      final claimsReads = app.api.requestsTo(claimsPath).length;

      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Go to Today'));

      expect(find.text('Your claim'), findsNothing);
      expect(app.api.requestsTo(businessesPath).length, businessReads + 1);
      expect(app.api.requestsTo(claimsPath).length, claimsReads + 1);
    });

    // DEC-059 item 3, BUG-079, BUG-083: a business created here isn't found until a branch is
    // published, and the claim stays there to be opened long after.
    final newBusiness = claimDetailJson(status: 'APPROVED', claimType: 'NEW_BUSINESS_VERIFICATION');
    final whatToPublish = find.text(
      "Customers can't find it until you publish your shop's address or the areas you serve.",
    );

    for (final (name, statuses) in [
      ('it has no branch', <String>[]),
      ('its branches wait to be published', ['DRAFT', 'HIDDEN']),
    ]) {
      testWidgets('a new business says what to publish while $name', (tester) async {
        await openClaimScreen(
          tester,
          claim: newBusiness,
          answers: {
            branchesPath(): (_) => {
              'items': [for (final status in statuses) branchJson(id: status, status: status)],
            },
          },
        );

        expect(whatToPublish, findsOneWidget);
      });
    }

    for (final (name, answer) in [
      (
        'a branch is published',
        {
          'items': [branchJson(status: 'HIDDEN'), branchJson(id: 'branch-2')],
        },
      ),
      (
        'our team suspended its branch',
        {
          'items': [branchJson(status: 'SUSPENDED')],
        },
      ),
      ("the branches can't be read", const FakeResponse(503)),
    ]) {
      testWidgets('a new business says nothing of it when $name', (tester) async {
        await openClaimScreen(tester, claim: newBusiness, answers: {branchesPath(): (_) => answer});

        expect(find.text("We've confirmed you run this business."), findsOneWidget);
        expect(whatToPublish, findsNothing);
      });
    }
  });

  testWidgets('BUG-083: published on the web since Today was opened: the claim reads it again', (
    tester,
  ) async {
    final asTodayThenTheClaimRead = ['DRAFT', 'PUBLISHED'];
    await openClaimScreen(
      tester,
      claim: claimDetailJson(status: 'APPROVED', claimType: 'NEW_BUSINESS_VERIFICATION'),
      answers: {
        branchesPath(): (_) => {
          'items': [branchJson(status: asTodayThenTheClaimRead.removeAt(0))],
        },
      },
    );

    expect(asTodayThenTheClaimRead, isEmpty);
    expect(find.textContaining("Customers can't find it"), findsNothing);
  });

  group('REJECTED (AC-m3.3)', () {
    testWidgets("the reason, the team's note, until when, and Appeal", (tester) async {
      await openClaimScreen(
        tester,
        claim: claimDetailJson(
          status: 'REJECTED',
          decisionReasonCode: 'MISMATCH',
          decisionNote: 'The address is in another area.',
          isAppealable: true,
          appealBy: '2027-01-18T04:30:00Z',
        ),
      );

      expect(find.bySemanticsLabel('Status: Not approved'), findsOneWidget);
      expect(find.text("The details in your documents don't match this business."), findsOneWidget);
      expect(find.text('You can appeal until 18 Jan 2027.'), findsOneWidget);
      expect(find.text('The address is in another area.'), findsOneWidget);
      await tester.scrollUntilVisible(
        find.widgetWithText(FilledButton, 'Write your appeal'),
        200,
        scrollable: find.byType(Scrollable).first,
      );
      expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsNothing);
      expectFullWidthAction(tester, find.widgetWithText(FilledButton, 'Write your appeal'));
    });

    for (final (reason, line) in [
      ('APPEALED', "You've already appealed this decision."),
      ('WINDOW_PASSED', 'The 30 days to appeal have passed.'),
      ('BUSINESS_VERIFIED', "This business is now verified, so this decision can't be appealed."),
    ]) {
      testWidgets('closed to appeal, $reason: says why, and Appeal is gone', (tester) async {
        await openClaimScreen(
          tester,
          claim: claimDetailJson(status: 'REJECTED', appealClosedReason: reason),
        );

        expect(find.text(line), findsOneWidget);
        expect(find.widgetWithText(FilledButton, 'Write your appeal'), findsNothing);
      });
    }

    testWidgets('an unknown reason points at the note; a blank note is not shown', (tester) async {
      await openClaimScreen(
        tester,
        claim: claimDetailJson(
          status: 'REJECTED',
          decisionReasonCode: 'NEW_CODE',
          decisionNote: '   ',
          appealClosedReason: 'SOMETHING_NEW',
        ),
      );

      expect(find.text('See the message from our team.'), findsOneWidget);
      expect(find.text('Message from our team'), findsNothing);
      expect(find.byType(FilledButton), findsNothing);
    });
  });

  group('the read fails (AC-m3.6)', () {
    testWidgets("another's claim is not available, and retry reads it again", (tester) async {
      var answers = 0;
      final app = await openClaimScreen(
        tester,
        answer: (_) => ++answers == 1 ? problem(404, 'not_found') : claimDetailJson(),
      );

      expect(find.text("We can't find this page, or you don't have access to it."), findsOneWidget);
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.bySemanticsLabel('Status: Being reviewed'), findsOneWidget);
      expect(claimReads(app), 2);
    });
  });

  testWidgets('AC-m3.7: in Kannada the states, reasons and actions come from KN keys', (
    tester,
  ) async {
    final kn = lookupAppLocalizations(const Locale('kn'));
    await openClaimScreen(
      tester,
      locale: const Locale('kn'),
      claim: claimDetailJson(decisionReasonCode: 'MISMATCH', status: 'REJECTED'),
    );

    expect(find.text(kn.mpClaimPageTitle), findsOneWidget);
    expect(find.bySemanticsLabel(kn.mpClaimStatusLine(kn.mpClaimStatusRejected)), findsOneWidget);
    expect(find.text(kn.mpClaimReasonMismatch), findsOneWidget);
    await tester.scrollUntilVisible(
      find.text(kn.mpClaimHistory),
      200,
      scrollable: find.byType(Scrollable).first,
    );
    expect(find.text(kn.mpClaimStatusSubmitted), findsOneWidget);
    expect(
      kn.mpClaimStatusRejected,
      isNot(lookupAppLocalizations(const Locale('en')).mpClaimStatusRejected),
    );
  });
}
