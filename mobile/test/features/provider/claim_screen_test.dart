import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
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
  testWidgets('AC-m3.1: the header, and the timeline newest first with the current step marked', (
    tester,
  ) async {
    await openClaimScreen(tester);

    expect(find.text('Your claim: Ravi Stores'), findsOneWidget);
    expect(find.text('Claim of an existing listing'), findsOneWidget);
    expect(find.text('Your relationship: Owner'), findsOneWidget);
    expect(find.text('Status: Being reviewed'), findsOneWidget);
    expect(
      find.text('We usually review within 3 working days. Your listing doesn\'t change meanwhile.'),
      findsOneWidget,
    );

    await tester.scrollUntilVisible(
      find.text('What happened'),
      200,
      scrollable: find.byType(Scrollable).first,
    );
    final steps = tester.widgetList<ListTile>(find.byType(ListTile));
    final titles = [
      for (final step in steps)
        if (step.title case final Text title) title.data,
    ];
    expect(titles.sublist(titles.length - 2), ['Being reviewed', 'Submitted – waiting for review']);
    // 11:33 UTC is 5:03 PM in Bengaluru.
    expect(find.text(clock('Dec 19, 2026, 5:03 PM')), findsOneWidget);
    expect(find.text(clock('Dec 18, 2026, 10:00 AM')), findsOneWidget);

    final current = tester.widget<Text>(find.text('Being reviewed'));
    expect(current.style?.fontWeight, FontWeight.bold);
    final earlier = tester.widget<Text>(find.text('Submitted – waiting for review'));
    expect(earlier.style?.fontWeight, isNull);
    expect(
      tester.getSemantics(find.text('Being reviewed')),
      isSemantics(isSelected: true, hasSelectedState: true),
    );
  });

  testWidgets('a new business, by a representative', (tester) async {
    await openClaimScreen(
      tester,
      claim: claimDetailJson(
        claimType: 'NEW_BUSINESS_VERIFICATION',
        relationship: 'AUTHORIZED_REPRESENTATIVE',
      ),
    );

    expect(find.text('New business verification'), findsOneWidget);
    expect(find.text('Your relationship: Authorised representative'), findsOneWidget);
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

  testWidgets('no files yet', (tester) async {
    await openClaimScreen(tester);

    expect(find.text('No files added yet.'), findsOneWidget);
  });

  testWidgets(
    "INFO_REQUESTED: the request, the team's note, until when, and Reply on the web (AC-m3.2)",
    (tester) async {
      final opened = mockUrlLauncher();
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

      expect(find.text('Status: We need more from you'), findsOneWidget);
      expect(find.textContaining('The name on your document is different'), findsOneWidget);
      expect(find.text('Reply by Dec 31, 2026.'), findsOneWidget);
      expect(find.text('Message from our team'), findsOneWidget);
      expect(find.text('Send a bill with the shop name.'), findsOneWidget);
      expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsOneWidget);
      expect(find.bySemanticsLabel('Reply. Opens in your browser'), findsOneWidget);
      expectFullWidthAction(tester, find.widgetWithText(OutlinedButton, 'Withdraw claim'));
      expectFullWidthAction(tester, find.widgetWithText(OutlinedButton, 'Reply'));

      await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Reply'));
      expect(opened, ['$webBaseUrl/provider/claims/claim-1']);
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

    expect(find.text('Status: Not submitted yet'), findsOneWidget);
    expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsOneWidget);
    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Finish on web'));
    expect(opened, ['$webBaseUrl/provider/claims/claim-1']);
  });

  testWidgets('APPEALED: being looked at again, and no withdrawal during an appeal', (
    tester,
  ) async {
    await openClaimScreen(tester, claim: claimDetailJson(status: 'APPEALED'));

    expect(find.text('Status: Appeal sent – being reviewed again'), findsOneWidget);
    expect(find.textContaining('We usually review within 3 working days.'), findsOneWidget);
    expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsNothing);
  });

  for (final (status, text) in [
    ('WITHDRAWN', 'Status: Withdrawn by you'),
    ('EXPIRED', 'Status: Closed – no reply within 14 days'),
    ('REVOKED', 'Status: Verification withdrawn'),
  ]) {
    testWidgets('$status: start a new claim on the web', (tester) async {
      final opened = mockUrlLauncher();
      await openClaimScreen(tester, claim: claimDetailJson(status: status));

      expect(find.text(text), findsOneWidget);
      expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsNothing);
      await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Start a new claim'));
      expect(opened, ['$webBaseUrl/provider/onboarding']);
    });
  }

  testWidgets('a status the app does not know is shown as sent, with no action', (tester) async {
    await openClaimScreen(tester, claim: claimDetailJson(status: 'CONFLICT_REVIEW'));

    expect(find.text('Status: CONFLICT_REVIEW'), findsOneWidget);
    expect(find.byType(OutlinedButton), findsNothing);
    expect(find.byType(FilledButton), findsNothing);
  });

  group('APPROVED', () {
    testWidgets('an existing listing: confirmed, and Go to Today reads Today again', (
      tester,
    ) async {
      final app = await openClaimScreen(tester, claim: claimDetailJson(status: 'APPROVED'));

      expect(find.text('Status: Approved – you\'re verified'), findsOneWidget);
      expect(find.text("We've confirmed you run this business."), findsOneWidget);
      expect(find.textContaining('no shop location'), findsNothing);
      expectFullWidthAction(tester, find.widgetWithText(FilledButton, 'Go to Today'));
      final businessReads = app.api.requestsTo(businessesPath).length;
      final claimsReads = app.api.requestsTo(claimsPath).length;

      await tapAndSettle(tester, find.widgetWithText(FilledButton, 'Go to Today'));

      expect(find.text('Your claim'), findsNothing);
      expect(app.api.requestsTo(businessesPath).length, businessReads + 1);
      expect(app.api.requestsTo(claimsPath).length, claimsReads + 1);
    });

    testWidgets('a new business has no shop location yet', (tester) async {
      await openClaimScreen(
        tester,
        claim: claimDetailJson(status: 'APPROVED', claimType: 'NEW_BUSINESS_VERIFICATION'),
      );

      expect(find.textContaining('no shop location'), findsOneWidget);
    });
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

      expect(find.text('Status: Not approved'), findsOneWidget);
      expect(find.text("The details in your documents don't match this business."), findsOneWidget);
      expect(find.text('You can appeal until Jan 18, 2027.'), findsOneWidget);
      expect(find.text('The address is in another area.'), findsOneWidget);
      expect(find.widgetWithText(FilledButton, 'Send appeal'), findsOneWidget);
      expect(find.widgetWithText(OutlinedButton, 'Withdraw claim'), findsNothing);
      expectFullWidthAction(tester, find.widgetWithText(FilledButton, 'Send appeal'));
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
        expect(find.widgetWithText(FilledButton, 'Send appeal'), findsNothing);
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
      expect(find.text('Status: Being reviewed'), findsOneWidget);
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
    expect(find.text(kn.mpClaimStatusLine(kn.mpClaimStatusRejected)), findsOneWidget);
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

/// UX M1: each action is the list's width inside its padding, and at least 48 dp tall as drawn
/// (its Material), not only as tapped: the tap target is padded to 48 dp whatever its look.
void expectFullWidthAction(WidgetTester tester, Finder action) {
  final size = tester.getSize(find.descendant(of: action, matching: find.byType(Material)).first);
  expect(size.height, greaterThanOrEqualTo(48));
  final list = find.byType(ListView);
  final padding = tester.widget<ListView>(list).padding!.horizontal;
  expect(size.width, tester.getSize(list).width - padding);
}
