import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-01's live status as Today shows it (INV-06, AC-m1.6): current, ended, ending while open,
// and where it can't be set.

void main() {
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
    expect(find.textContaining('Until '), findsNothing, reason: 'it holds no more');
    expect(find.text('Recently ended'), findsOneWidget);
    expect(
      find.text('Indiranagar: Not recently confirmed (last: Available, 3 hours ago)'),
      findsOneWidget,
    );
    expect(find.textContaining('Needs your attention'), findsNothing, reason: 'not counted (N6)');
    expect(find.text('Nothing needs your attention.'), findsOneWidget);
    expect(anyTick, findsNothing, reason: 'no button reads as current');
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
    expect(anyTick, findsNothing);
  });

  testWidgets('a status that ends while Today is open stops reading as current (INV-06)', (
    tester,
  ) async {
    var now = todayNow;
    await openToday(
      tester,
      clock: () => now,
      answers: {
        branchesPath(): (_) => {
          'items': [
            branchJson(
              liveStatus: {
                'status': 'BUSY',
                'expiresAt': '2026-12-20T06:31:00Z',
                'isCurrent': true,
              },
            ),
          ],
        },
      },
    );
    expect(statusHeading('Busy until 12:01 PM'), findsOneWidget);
    expect(tickOn('Busy'), findsOneWidget);

    now = todayNow.add(const Duration(minutes: 2));
    await tester.pump(const Duration(minutes: 1));

    expect(find.text(clock('Not recently confirmed (last: Busy, 12:01 PM)')), findsOneWidget);
    expect(anyTick, findsNothing);
    expect(
      find.text('Indiranagar: Not recently confirmed (last: Busy, 1 minute ago)'),
      findsOneWidget,
    );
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

    expect(statusHeading('Busy until 2:00 PM'), findsOneWidget);
    expect(find.text('Live status'), findsOneWidget);
    expect(find.text(clock('Until 2:00 PM')), findsOneWidget);
    expect(tickOn('Busy'), findsOneWidget);
    expect(
      tester.getSemantics(find.widgetWithText(OutlinedButton, 'Busy')),
      isSemantics(isSelected: true),
    );
    expect(tickOn('Available'), findsNothing);
  });

  testWidgets('TalkBack reads each button with its length, and which is current', (tester) async {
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

    for (final label in [
      'Busy. Set for 4 hours – until 4:00 PM. Current status',
      'Available. Set for 4 hours – until 4:00 PM',
    ]) {
      expect(find.bySemanticsLabel(clock(label)), findsOneWidget);
    }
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
      expect(find.text('Live status'), findsNothing);
      expect(find.text('Verification'), findsNothing);
    });
  });
}
