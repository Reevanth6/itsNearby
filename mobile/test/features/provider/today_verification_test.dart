import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/features/provider/claim/claim_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import '../../support/url_launcher.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-01's verification card (UX M1, AC-m1.4, AC-m1.5): each state and its one action; a
// claim of the caller's opens SCR-MP-03 (ST-054 m3a).

void main() {
  group('a business not sent yet is finished on the web', () {
    Future<List<String>> tapAction(
      WidgetTester tester, {
      required String verificationStatus,
      required String claimStatus,
      required String line,
      required String action,
    }) async {
      final opened = mockUrlLauncher();
      await openToday(
        tester,
        answers: {
          businessesPath: (_) => {
            'items': [businessJson(verificationStatus: verificationStatus)],
          },
          claimsPath: (_) => {
            'items': [claimJson(status: claimStatus)],
          },
        },
      );
      expect(find.text(line), findsOneWidget);
      await tester.tap(find.widgetWithText(OutlinedButton, action));
      await tester.pumpAndSettle();
      return opened;
    }

    testWidgets('not submitted: Finish on web', (tester) async {
      final opened = await tapAction(
        tester,
        verificationStatus: 'UNVERIFIED',
        claimStatus: 'WITHDRAWN',
        line: 'Not submitted for verification yet.',
        action: 'Finish on web',
      );
      expect(opened, ['$webBaseUrl/provider/b/business-1']);
    });
  });

  group("the caller's claim opens SCR-MP-03 (m3a)", () {
    Future<void> tapClaimAction(
      WidgetTester tester, {
      required String verificationStatus,
      required String claimStatus,
      required String line,
      required String action,
    }) async {
      await openToday(
        tester,
        answers: {
          businessesPath: (_) => {
            'items': [businessJson(verificationStatus: verificationStatus)],
          },
          claimsPath: (_) => {
            'items': [claimJson(status: claimStatus)],
          },
          claimPath(): (_) => claimDetailJson(status: claimStatus),
        },
      );
      expect(find.text(line), findsOneWidget);
      await tester.tap(find.widgetWithText(OutlinedButton, action));
      await tester.pumpAndSettle();
      expect(find.byType(ClaimScreen), findsOneWidget);
    }

    Future<void> openAsked(
      WidgetTester tester, {
      required Object? Function() claimAnswer,
      List<Object> reports = const [],
    }) => openToday(
      tester,
      answers: {
        businessesPath: (_) => {
          'items': [businessJson(verificationStatus: 'UNVERIFIED')],
        },
        claimsPath: (_) => {
          'items': [claimJson(status: 'INFO_REQUESTED')],
        },
        claimPath(): (_) => claimAnswer(),
        '/v1/provider/reports': (_) => {'items': reports},
      },
    );

    const asked = 'Our team needs more information for your claim.';

    testWidgets('information asked for: what needs attention, by when, and Reply (AC-m1.7)', (
      tester,
    ) async {
      await openAsked(
        tester,
        claimAnswer: () =>
            claimDetailJson(status: 'INFO_REQUESTED', respondBy: '2026-12-24T06:30:00Z'),
      );

      expect(find.text('Needs your attention (1)'), findsOneWidget);
      expect(find.text('$asked Reply by 24 Dec 2026.'), findsOneWidget);
      expect(find.text('Verification'), findsNothing, reason: 'said once');
      await tester.tap(find.widgetWithText(FilledButton, 'Reply'));
      await tester.pumpAndSettle();
      expect(find.byType(ClaimScreen), findsOneWidget);
      expect(find.bySemanticsLabel('Status: We need more from you'), findsOneWidget);
    });

    testWidgets("a deadline that can't be read holds nothing up", (tester) async {
      await openAsked(tester, claimAnswer: () => problem(500, 'internal'));

      expect(find.text(asked), findsOneWidget);
      expect(find.widgetWithText(FilledButton, 'Reply'), findsOneWidget);
    });

    testWidgets('after a report, Reply is not a second amber button (UX-58)', (tester) async {
      await openAsked(
        tester,
        claimAnswer: () => claimDetailJson(status: 'INFO_REQUESTED'),
        reports: [
          {
            'id': 'report-1',
            'branchId': 'branch-1',
            'offer': null,
            'reason': 'WRONG_HOURS',
            'people': 2,
            'lastReportedOn': '2026-12-19',
            'answerBy': '2026-12-22T06:30:00Z',
            'currentPhone': null,
            'version': 3,
          },
        ],
      );

      await showOnToday(tester, asked);
      expect(find.widgetWithText(OutlinedButton, 'Reply'), findsOneWidget);
      expect(
        find.byType(FilledButton, skipOffstage: false),
        findsOneWidget,
        reason: 'the first thing that needs an answer',
      );
    });

    testWidgets("not approved, the caller's claim: See details", (tester) async {
      await tapClaimAction(
        tester,
        verificationStatus: 'REJECTED',
        claimStatus: 'REJECTED',
        line: 'Not approved.',
        action: 'See details',
      );
    });

    testWidgets("being checked, the caller's claim: See details, to follow or withdraw it", (
      tester,
    ) async {
      await tapClaimAction(
        tester,
        verificationStatus: 'UNVERIFIED',
        claimStatus: 'IN_REVIEW',
        line: 'Being checked. This usually takes up to 3 working days.',
        action: 'See details',
      );
      expect(find.text('Withdraw claim'), findsOneWidget);
    });
  });

  for (final (status, line) in [
    ('PENDING', 'Being checked. This usually takes up to 3 working days.'),
    ('REVOKED', 'Verification was withdrawn. Contact support.'),
    ('REJECTED', 'Not approved.'),
    ('ON_HOLD', 'ON_HOLD'),
  ]) {
    testWidgets('$status: "$line" with no action', (tester) async {
      await openToday(
        tester,
        answers: {
          businessesPath: (_) => {
            'items': [businessJson(verificationStatus: status)],
          },
        },
      );
      expect(find.text(line), findsOneWidget);
      expect(find.byType(OutlinedButton), findsNWidgets(3), reason: 'the status buttons only');
    });
  }

  // DEC-059 item 3, as the web's overview says it.
  group('a verified business that customers cannot find (BUG-086)', () {
    const line =
        "Customers can't find it until you publish your shop's address or the areas you serve.";

    Future<void> openWith(
      WidgetTester tester, {
      required List<String> branchStatuses,
      List<String> roles = const ['OWNER'],
      String verificationStatus = 'VERIFIED',
      String operationalStatus = 'ACTIVE',
    }) => openToday(
      tester,
      answers: {
        businessesPath: (_) => {
          'items': [
            businessJson(
              roles: roles,
              verificationStatus: verificationStatus,
              operationalStatus: operationalStatus,
            ),
          ],
        },
        branchesPath(): (_) => {
          'items': [
            for (final (index, status) in branchStatuses.indexed)
              branchJson(id: 'branch-$index', status: status),
          ],
        },
      },
    );

    for (final branchStatuses in [
      <String>[],
      ['DRAFT', 'HIDDEN'],
    ]) {
      testWidgets('branches $branchStatuses: its owner is told, and can go on on the web', (
        tester,
      ) async {
        final opened = mockUrlLauncher();
        await openWith(tester, branchStatuses: branchStatuses);

        expect(find.text("Verified – we've confirmed you run this business."), findsOneWidget);
        expect(find.text(line), findsOneWidget);
        await tester.tap(find.widgetWithText(OutlinedButton, 'Open on web'));
        await tester.pumpAndSettle();
        expect(opened, ['$webBaseUrl/provider/b/business-1']);
      });
    }

    testWidgets('nothing is said once a branch is published', (tester) async {
      await openWith(tester, branchStatuses: ['DRAFT', 'PUBLISHED']);
      expect(find.text(line), findsNothing);
      expect(find.widgetWithText(OutlinedButton, 'Open on web'), findsNothing);
    });

    testWidgets('nor of a branch staff suspended: its owner can add nothing', (tester) async {
      await openWith(tester, branchStatuses: ['DRAFT', 'SUSPENDED']);
      expect(find.text(line), findsNothing);
    });

    testWidgets('nor to a branch manager, who sees their own branches only', (tester) async {
      await openWith(tester, branchStatuses: ['DRAFT'], roles: ['BRANCH_MANAGER']);
      expect(find.text(line), findsNothing);
    });

    testWidgets('nor before it is verified', (tester) async {
      await openWith(tester, branchStatuses: [], verificationStatus: 'PENDING');
      expect(find.text(line), findsNothing);
    });

    testWidgets('nor while the business is suspended', (tester) async {
      await openWith(tester, branchStatuses: [], operationalStatus: 'SUSPENDED');
      expect(find.text(line), findsNothing);
    });

    testWidgets("nor while its branches can't be read", (tester) async {
      await openToday(tester, answers: {branchesPath(): (_) => throw StateError('no answer')});
      expect(find.text(line), findsNothing);
    });
  });

  testWidgets('a suspended business says so and its status buttons are gone (UX M1)', (
    tester,
  ) async {
    await openToday(
      tester,
      answers: {
        businessesPath: (_) => {
          'items': [businessJson(operationalStatus: 'SUSPENDED')],
        },
      },
    );

    expect(find.text('Your business is suspended. Contact support.'), findsNWidgets(2));
    expect(find.text('Verified business'), findsNothing, reason: 'nothing vouches for it now');
    expect(find.text('Busy'), findsNothing);
  });
}
