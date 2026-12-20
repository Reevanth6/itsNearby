import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/url_launcher.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

void main() {
  testWidgets('an owner of a verified business sees the four parts and no figures (AC-m1.4)', (
    tester,
  ) async {
    await openToday(tester);

    expect(find.widgetWithText(AppBar, 'Ravi Stores'), findsOneWidget);
    expect(find.text('Your role: Owner'), findsOneWidget);
    expect(find.text('Verified – we\'ve confirmed you run this business.'), findsOneWidget);
    expect(find.text('Changes stay private until verification is approved.'), findsNothing);
    expect(find.text('Status for Indiranagar'), findsOneWidget);
    expect(find.text('No status set. Customers see only your hours.'), findsOneWidget);
    expect(find.text(clock('2 hours – until 2:00 PM')), findsOneWidget);
    expect(find.text('Needs your attention (0)'), findsOneWidget);
    expect(find.text('Nothing needs your attention.'), findsOneWidget);
    await tester.ensureVisible(find.text('Your listing is free forever'));
    await tester.pumpAndSettle();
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

  testWidgets('an ended status is "Not recently confirmed", never the status (AC-m1.6, INV-06)', (
    tester,
  ) async {
    await openToday(
      tester,
      answers: {
        branchesPath(): (_) => {
          'items': [
            branchJson(
              liveStatus: {
                'status': 'AVAILABLE',
                'expiresAt': '2026-12-20T03:30:00Z',
                'isCurrent': false,
              },
            ),
          ],
        },
      },
    );

    expect(find.text(clock('Not recently confirmed (last: Available, 9:00 AM)')), findsOneWidget);
    expect(find.text('Recently ended'), findsOneWidget);
    expect(
      find.text('Indiranagar: Not recently confirmed (last: Available, 3 hours ago)'),
      findsOneWidget,
    );
    expect(find.text('Needs your attention (0)'), findsOneWidget, reason: 'not counted (web N6)');
    expect(find.byType(FilledButton), findsNothing, reason: 'no button reads as current');
  });

  testWidgets('a status the server read as current but that has since ended is not current', (
    tester,
  ) async {
    await openToday(
      tester,
      answers: {
        branchesPath(): (_) => {
          'items': [
            branchJson(
              liveStatus: {
                'status': 'BUSY',
                'expiresAt': '2026-12-20T06:00:00Z',
                'isCurrent': true,
              },
            ),
          ],
        },
      },
    );

    expect(find.text(clock('Not recently confirmed (last: Busy, 11:30 AM)')), findsOneWidget);
    expect(find.byType(FilledButton), findsNothing);
  });

  testWidgets('a current status is read as current and its button is selected', (tester) async {
    await openToday(
      tester,
      answers: {
        branchesPath(): (_) => {
          'items': [
            branchJson(
              liveStatus: {
                'status': 'BUSY',
                'expiresAt': '2026-12-20T08:30:00Z',
                'isCurrent': true,
              },
            ),
          ],
        },
      },
    );

    expect(find.text(clock('Busy until 2:00 PM')), findsOneWidget);
    expect(find.widgetWithText(FilledButton, 'Busy'), findsOneWidget);
    expect(
      tester.getSemantics(find.widgetWithText(FilledButton, 'Busy')),
      isSemantics(isSelected: true),
    );
  });

  group('the live status can not be set', () {
    testWidgets('on a temporarily closed business', (tester) async {
      await openToday(
        tester,
        answers: {
          businessesPath: (_) => {
            'items': [businessJson(operationalStatus: 'TEMPORARILY_CLOSED')],
          },
        },
      );

      expect(
        find.text(
          'Your business is marked temporarily closed. Customers see that instead of a status.',
        ),
        findsOneWidget,
      );
      expect(find.text('Busy'), findsNothing);
    });

    testWidgets('on a draft branch', (tester) async {
      await openToday(
        tester,
        answers: {
          branchesPath(): (_) => {
            'items': [branchJson(status: 'DRAFT')],
          },
        },
      );

      expect(
        find.text(
          'Publish this branch first. Customers can\'t see a status on an unpublished branch.',
        ),
        findsOneWidget,
      );
    });

    testWidgets('by a catalog editor, who sees nothing to manage (UX: no dead controls)', (
      tester,
    ) async {
      await openToday(
        tester,
        answers: {
          businessesPath: (_) => {
            'items': [
              businessJson(roles: ['CATALOG_EDITOR']),
            ],
          },
        },
      );

      expect(find.text('Your role: Catalog editor'), findsOneWidget);
      expect(find.text('Nothing to manage here yet. Ask the owner for access.'), findsOneWidget);
      expect(find.text('Status for Indiranagar'), findsNothing);
      expect(find.text('Verification'), findsNothing);
    });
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
    expect(find.textContaining('Status for'), findsNothing);
  });

  testWidgets('the owner closes the business on the web (AC-W1)', (tester) async {
    final opened = mockUrlLauncher();
    await openToday(tester);

    await tester.ensureVisible(find.text('Close temporarily or permanently'));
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

      expect(find.widgetWithText(AppBar, 'Asha Clinic'), findsOneWidget);
      expect(find.text('Status for Jayanagar'), findsOneWidget);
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

      expect(find.widgetWithText(AppBar, 'Ravi Stores'), findsOneWidget);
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

      expect(find.text('Status for Koramangala'), findsOneWidget);
      expect(find.bySemanticsLabel('Branch: Koramangala. Change branch.'), findsOneWidget);

      await tester.tap(find.byIcon(Icons.arrow_drop_down));
      await tester.pumpAndSettle();
      await tester.tapAt(const Offset(10, 10));
      await tester.pumpAndSettle();
      expect(find.text('Status for Koramangala'), findsOneWidget);
      semantics.dispose();
    });
  });

  testWidgets('the overflow menu opens the web, or customer mode', (tester) async {
    final opened = mockUrlLauncher();
    final (api: _, :container) = await openToday(tester);

    await tester.tap(find.byIcon(Icons.more_vert));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Open on web'));
    await tester.pumpAndSettle();
    expect(opened, ['$webBaseUrl/provider/b/business-1']);

    await tester.tap(find.byIcon(Icons.more_vert));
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

    expect(find.widgetWithText(AppBar, 'ರವಿ ಸ್ಟೋರ್ಸ್'), findsOneWidget);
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
