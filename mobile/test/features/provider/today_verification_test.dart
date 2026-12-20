import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/url_launcher.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-01's verification card (UX M1, AC-m1.4, AC-m1.5): each state and its one action.

void main() {
  group('the verification card opens the web for its action (m1)', () {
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

    testWidgets('information asked for: Reply, and the attention row (AC-m1.7)', (tester) async {
      final opened = await tapAction(
        tester,
        verificationStatus: 'UNVERIFIED',
        claimStatus: 'INFO_REQUESTED',
        line: 'We need more information',
        action: 'Reply',
      );
      expect(opened, ['$webBaseUrl/provider/claims/claim-1']);

      expect(find.text('Needs your attention (1)'), findsOneWidget);
      final row = find.text('Ravi Stores: our team needs more information for your claim');
      await tester.ensureVisible(row);
      await tester.pumpAndSettle();
      await tester.tap(row);
      await tester.pumpAndSettle();
      expect(opened, hasLength(2));
    });

    testWidgets("not approved, the caller's claim: See details", (tester) async {
      final opened = await tapAction(
        tester,
        verificationStatus: 'REJECTED',
        claimStatus: 'REJECTED',
        line: 'Not approved.',
        action: 'See details',
      );
      expect(opened, ['$webBaseUrl/provider/claims/claim-1']);
    });
  });

  for (final (status, line) in [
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
    expect(find.text('Busy'), findsNothing);
  });
}
