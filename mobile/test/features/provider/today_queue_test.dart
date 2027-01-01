import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/live_status_queue.dart';
import 'package:itsnearby/features/provider/today/today_providers.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// Today with changes queued offline (ST-054 m2; PO AC-m2.8, AC-m2.9; UX B2, M5 and Q6).

const _saved = {'status': 'BUSY', 'expiresAt': '2026-12-20T08:30:00Z', 'tag': 's1'};

Object _offline(RequestOptions request) =>
    throw DioException.connectionError(requestOptions: request, reason: 'offline');

/// Today opened with [entries] already queued for user-1, each sent with [answer].
Future<TodayApp> openWithQueued(
  WidgetTester tester,
  Object? Function(RequestOptions request) answer, {
  List<QueuedLiveStatus> entries = const [],
}) => openToday(
  tester,
  queueStorage: FakeLiveStatusQueueStorage(
    storedQueue(entries.isEmpty ? [queuedChange()] : entries),
  ),
  answers: {liveStatusPath(): answer},
);

void main() {
  testWidgets('offline, a tap waits; it goes with the next answer and says so (AC-m2.8, B2)', (
    tester,
  ) async {
    final (:api, :container) = await openToday(tester, answers: {liveStatusPath(): _offline});

    await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
    await tester.pumpAndSettle();

    expect(
      find.text("Busy – 4 hours from when it's sent. Pending – will send when online"),
      findsOneWidget,
    );
    expect(
      find.descendant(
        of: find.widgetWithText(OutlinedButton, 'Busy'),
        matching: find.text('Waiting to send'),
      ),
      findsOneWidget,
    );
    expect(anyTick, findsNothing, reason: 'a waiting change never looks current');
    expect(find.textContaining("You're offline. Status changes will be sent"), findsOneWidget);
    expect(find.text(clock('Last loaded 12:00 PM')), findsOneWidget);
    final firstKey = api.requestsTo(liveStatusPath()).single.headers['Idempotency-Key'];

    api.answers[liveStatusPath()] = (_) => _saved;
    container.invalidate(branchesProvider);
    await tester.pumpAndSettle();

    final sent = api.requestsTo(liveStatusPath()).last;
    expect(sent.headers['Idempotency-Key'], firstKey);
    expect(find.text(clock('Sent when you came back online: Busy until 2:00 PM.')), findsOneWidget);
    expect(find.textContaining('Pending – will send when online'), findsNothing);
    expect(find.textContaining("You're offline."), findsNothing);
  });

  group('a queued change dropped is told, until dismissed (AC-m2.9, UX M5)', () {
    testWidgets('changed elsewhere (412)', (tester) async {
      await openWithQueued(tester, (_) => problem(412, 'version_conflict'));

      expect(
        find.text("Your change for Indiranagar wasn't sent: the status was changed elsewhere."),
        findsOneWidget,
      );
      await tester.tap(find.byTooltip('Dismiss'));
      await tester.pumpAndSettle();
      expect(find.textContaining("wasn't sent"), findsNothing);
    });

    testWidgets('its duration ran out', (tester) async {
      await openWithQueued(
        tester,
        (_) => _saved,
        entries: [queuedChange(queuedAt: todayNow.subtract(const Duration(hours: 3)))],
      );

      expect(
        find.text("Your Busy status for Indiranagar wasn't sent – it would already have ended."),
        findsOneWidget,
      );
    });

    testWidgets('refused: the reason', (tester) async {
      await openWithQueued(tester, (_) => problem(422, 'invalid_state_transition'));

      expect(
        find.text(
          "Your change for Indiranagar wasn't sent: Live status can be set only while the "
          'business is open and managed.',
        ),
        findsOneWidget,
      );
    });

    testWidgets('refused for another reason: the general one', (tester) async {
      await openWithQueued(tester, (_) => problem(409, 'idempotency_key_reused'));

      expect(
        find.text("Your change for Indiranagar wasn't sent: Something went wrong. Try again."),
        findsOneWidget,
      );
    });

    testWidgets('no access', (tester) async {
      await openWithQueued(tester, (_) => problem(404, 'not_found'));

      expect(
        find.descendant(
          of: find.byType(ListTile),
          matching: find.text(
            "We can't find this branch, or you don't have access to it any more.",
          ),
        ),
        findsOneWidget,
      );
    });
  });

  testWidgets('an old change asks before it goes, and "Send now" sends it (DEC-060 item 4)', (
    tester,
  ) async {
    final (:api, container: _) = await openWithQueued(
      tester,
      (_) => _saved,
      entries: [queuedChange(queuedAt: todayNow.subtract(const Duration(minutes: 20)))],
    );
    expect(api.requestsTo(liveStatusPath()), isEmpty);
    expect(find.text(clock('This change is from 11:40 AM. Send it now?')), findsOneWidget);

    await tester.tap(find.text('Send now'));
    await tester.pumpAndSettle();

    expect(api.requestsTo(liveStatusPath()), hasLength(1));
    expect(find.text(clock('Sent when you came back online: Busy until 2:00 PM.')), findsOneWidget);
  });

  testWidgets('"Cancel" drops a waiting change, and nothing is sent', (tester) async {
    final (:api, container: _) = await openWithQueued(
      tester,
      (_) => _saved,
      entries: [queuedChange(queuedAt: todayNow.subtract(const Duration(minutes: 20)))],
    );

    await tester.tap(find.widgetWithText(TextButton, 'Cancel'));
    await tester.pumpAndSettle();

    expect(find.textContaining('Send it now?'), findsNothing);
    expect(api.requestsTo(liveStatusPath()), isEmpty);
  });

  testWidgets('opened offline, Today says how many changes wait (UX Q6)', (tester) async {
    await openToday(
      tester,
      queueStorage: FakeLiveStatusQueueStorage(
        storedQueue([queuedChange(), queuedChange(branchId: 'branch-2', idempotencyKey: 'k2')]),
      ),
      answers: {
        businessesPath: _offline,
        liveStatusPath(): _offline,
        liveStatusPath('branch-2'): _offline,
      },
    );

    expect(
      find.text("You're offline. Connect to the internet to see your business."),
      findsOneWidget,
    );
    expect(find.text('2 status changes are waiting to send.'), findsOneWidget);
  });
}
