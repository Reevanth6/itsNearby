import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/url_launcher.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

void main() {
  testWidgets('an owner of a verified business sees the four parts and no figures (AC-m1.4)', (
    tester,
  ) async {
    await openToday(tester);

    expect(find.widgetWithText(PageTitle, 'Ravi Stores'), findsOneWidget);
    expect(find.text('Your role: Owner'), findsOneWidget);
    expect(find.text('Verified business'), findsOneWidget);
    expect(find.text('Verification'), findsNothing, reason: 'nothing more to say of it');
    expect(find.text('Changes stay private until verification is approved.'), findsNothing);
    expect(statusHeading(noStatusSet), findsOneWidget);
    expect(find.text('Not set'), findsOneWidget);
    expect(find.text('A new status lasts 4 hours.'), findsOneWidget);
    expect(find.textContaining('Needs your attention'), findsNothing);
    await showOnToday(tester, 'Nothing needs your attention.');
    await showOnToday(tester, 'Your listing is free forever');
    expect(find.text('Your listing is free forever'), findsOneWidget);
  });

  testWidgets('a claimant sees the claim being checked and the private banner (AC-m1.5)', (
    tester,
  ) async {
    await openToday(
      tester,
      answers: {
        businessesPath: (_) => {
          'items': [businessJson(roles: [], verificationStatus: 'UNVERIFIED')],
        },
        claimsPath: (_) => {
          'items': [claimJson()],
        },
      },
    );

    expect(find.text('Being checked. This usually takes up to 3 working days.'), findsOneWidget);
    expect(find.text('Changes stay private until verification is approved.'), findsOneWidget);
    expect(find.text('Not verified yet'), findsOneWidget);
    expect(find.text('Verified business'), findsNothing);
    expect(
      find.text('Your role: Owner'),
      findsOneWidget,
      reason: "a draft's creator, as on the web",
    );
  });

  testWidgets('the attention list names each item and opens the web to publish (AC-m1.7)', (
    tester,
  ) async {
    final semantics = tester.ensureSemantics();
    final opened = mockUrlLauncher();
    await openToday(
      tester,
      answers: {
        branchesPath(): (_) => {
          'items': [
            branchJson(
              publishBlockers: ['PHOTO'],
              hasHours: false,
              locationReview: {'reason': 'staff only'},
            ),
          ],
        },
      },
    );

    expect(find.text('Needs your attention (3)'), findsOneWidget);
    expect(
      tester.getTopLeft(find.text('Needs your attention (3)')).dy,
      lessThan(tester.getTopLeft(find.text('Live status')).dy),
      reason: 'what needs an answer comes first (UX-57)',
    );
    expect(find.text('Indiranagar: waiting for our team to check the location'), findsOneWidget);
    expect(find.text('Indiranagar: add opening hours'), findsOneWidget);
    await tester.ensureVisible(find.text('Indiranagar: not ready to publish – 1 item missing'));
    await tester.pumpAndSettle();
    expect(
      find.bySemanticsLabel(
        'Indiranagar: not ready to publish – 1 item missing. Opens in your browser',
      ),
      findsOneWidget,
    );
    await tester.tap(find.text('Indiranagar: not ready to publish – 1 item missing'));
    await tester.pumpAndSettle();
    expect(opened, ['$webBaseUrl/provider/b/business-1']);
    semantics.dispose();
  });

  testWidgets('a shop placed by its typed address is confirmed on its web page (ST-119)', (
    tester,
  ) async {
    const row =
        "Indiranagar: confirm its location. Tap once when you're there, so distances are exact";
    final semantics = tester.ensureSemantics();
    final opened = mockUrlLauncher();
    await openToday(
      tester,
      answers: {
        branchesPath(): (_) => {
          'items': [branchJson(isLocationApproximate: true)],
        },
      },
    );

    expect(find.text('Needs your attention (1)'), findsOneWidget);
    await tester.ensureVisible(find.text(row));
    await tester.pumpAndSettle();
    expect(find.bySemanticsLabel('$row. Opens in your browser'), findsOneWidget);
    await tester.tap(find.text(row));
    await tester.pumpAndSettle();
    expect(opened, ['$webBaseUrl/provider/b/business-1/branches/branch-1#branch-location']);
    semantics.dispose();
  });

  testWidgets('a branch manager with no branch is told so (web emptyManager)', (tester) async {
    await openToday(
      tester,
      answers: {
        businessesPath: (_) => {
          'items': [
            businessJson(roles: ['BRANCH_MANAGER']),
          ],
        },
        branchesPath(): (_) => {'items': <Object>[]},
      },
    );

    expect(find.text('Your role: Branch manager'), findsOneWidget);
    expect(find.text("You don't manage any branch of this business yet."), findsOneWidget);
    expect(
      find.text('Close temporarily or permanently'),
      findsNothing,
      reason: 'owner only (AC-W3)',
    );
  });

  testWidgets('an owner with no branch yet sees no status control and no manager line', (
    tester,
  ) async {
    await openToday(
      tester,
      answers: {
        branchesPath(): (_) => {'items': <Object>[]},
      },
    );

    expect(find.text("You don't manage any branch of this business yet."), findsNothing);
    expect(find.text('Live status'), findsNothing);
  });

  testWidgets('the owner closes the business on the web (AC-W1)', (tester) async {
    final opened = mockUrlLauncher();
    await openToday(tester);

    await tester.scrollUntilVisible(find.text('Close temporarily or permanently'), 200);
    await tester.pumpAndSettle();
    await tester.tap(find.text('Close temporarily or permanently'));
    await tester.pumpAndSettle();

    expect(opened, ['$webBaseUrl/provider/b/business-1/profile']);
  });

  group('the business and branch switchers (AC-m1.3)', () {
    testWidgets('several businesses: the sheet lists them and the choice is shown', (tester) async {
      final (:api, container: _) = await openToday(
        tester,
        answers: {
          businessesPath: (_) => {
            'items': [businessJson(), businessJson(id: 'business-2', name: 'Asha Clinic')],
          },
          branchesPath('business-2'): (_) => {
            'items': [branchJson(id: 'branch-9', name: 'Jayanagar')],
          },
        },
      );

      await tester.tap(find.text('Ravi Stores'));
      await tester.pumpAndSettle();
      expect(find.text('Choose a business'), findsOneWidget);
      await tester.tap(find.text('Asha Clinic'));
      await tester.pumpAndSettle();

      expect(find.widgetWithText(PageTitle, 'Asha Clinic'), findsOneWidget);
      expect(statusHeading(noStatusSet, branch: 'Jayanagar'), findsOneWidget);
      expect(api.requestsTo(branchesPath('business-2')), hasLength(1));
    });

    testWidgets('closing the business sheet changes nothing', (tester) async {
      await openToday(
        tester,
        answers: {
          businessesPath: (_) => {
            'items': [businessJson(), businessJson(id: 'business-2', name: 'Asha Clinic')],
          },
        },
      );

      await tester.tap(find.text('Ravi Stores'));
      await tester.pumpAndSettle();
      await tester.tapAt(const Offset(10, 10));
      await tester.pumpAndSettle();

      expect(find.widgetWithText(PageTitle, 'Ravi Stores'), findsOneWidget);
    });

    testWidgets('several branches: only those listed, read as "Branch: …. Change branch."', (
      tester,
    ) async {
      final semantics = tester.ensureSemantics();
      await openToday(
        tester,
        answers: {
          branchesPath(): (_) => {
            'items': [
              branchJson(),
              branchJson(id: 'branch-2', name: 'Koramangala', localityName: null),
            ],
          },
        },
      );

      expect(
        find.bySemanticsLabel('Branch: Indiranagar, Indiranagar. Change branch.'),
        findsOneWidget,
      );
      await tester.tap(find.byIcon(Icons.arrow_drop_down));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Koramangala').last);
      await tester.pumpAndSettle();

      expect(statusHeading(noStatusSet, branch: 'Koramangala'), findsOneWidget);
      expect(find.bySemanticsLabel('Branch: Koramangala. Change branch.'), findsOneWidget);

      await tester.tap(find.byIcon(Icons.arrow_drop_down));
      await tester.pumpAndSettle();
      await tester.tapAt(const Offset(10, 10));
      await tester.pumpAndSettle();
      expect(statusHeading(noStatusSet, branch: 'Koramangala'), findsOneWidget);
      semantics.dispose();
    });
  });

  testWidgets('a row opens the web, and the account sheet customer mode', (tester) async {
    final opened = mockUrlLauncher();
    final (api: _, :container) = await openToday(tester);

    await showOnToday(tester, 'Open on web');
    await tester.tap(find.text('Open on web'));
    await tester.pumpAndSettle();
    expect(opened, ['$webBaseUrl/provider/b/business-1']);

    await tester.tap(find.byTooltip('Account'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Customer mode').last);
    await tester.pumpAndSettle();
    expect(container.read(appModeProvider), AppMode.customer);
  });

  testWidgets('Today is in Kannada on a Kannada device (AC-m1.10)', (tester) async {
    await openToday(
      tester,
      locale: const Locale('kn'),
      answers: {
        businessesPath: (_) => {
          'items': [businessJson(nameKn: 'ರವಿ ಸ್ಟೋರ್ಸ್', verificationStatus: 'PENDING')],
        },
        branchesPath(): (_) => {
          'items': [branchJson(nameKn: 'ಇಂದಿರಾನಗರ', hasHours: false)],
        },
      },
    );

    expect(find.widgetWithText(PageTitle, 'ರವಿ ಸ್ಟೋರ್ಸ್'), findsOneWidget);
    expect(
      find.text('ಪರಿಶೀಲನೆ ನಡೆಯುತ್ತಿದೆ. ಸಾಮಾನ್ಯವಾಗಿ 3 ಕೆಲಸದ ದಿನಗಳವರೆಗೆ ಬೇಕಾಗುತ್ತದೆ.'),
      findsOneWidget,
    );
    expect(
      find.text('ಪರಿಶೀಲನೆ ಅನುಮೋದನೆಯಾಗುವವರೆಗೆ ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಖಾಸಗಿಯಾಗಿರುತ್ತವೆ.'),
      findsOneWidget,
    );
    expect(find.text('ಇಂದಿರಾನಗರ: ತೆರೆಯುವ ಸಮಯ ಸೇರಿಸಿ'), findsOneWidget);
    await tester.dragUntilVisible(
      find.text('ನಿಮ್ಮ ಪಟ್ಟಿ ಎಂದೆಂದಿಗೂ ಉಚಿತ'),
      find.byType(ListView),
      const Offset(0, -200),
    );
    expect(find.text('ನಿಮ್ಮ ಪಟ್ಟಿ ಎಂದೆಂದಿಗೂ ಉಚಿತ'), findsOneWidget);
  });
}
