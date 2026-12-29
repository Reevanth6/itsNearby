import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-04's live status (ST-054 m2; PO AC-m2.1 to AC-m2.3, AC-m2.8, AC-m2.11, AC-m2.12).

const _busyUntil = {
  'status': 'BUSY',
  'setAt': '2026-12-20T06:30:00Z',
  'expiresAt': '2026-12-20T08:30:00Z',
  'isCurrent': true,
};

Object _offline(RequestOptions request) =>
    throw DioException.connectionError(requestOptions: request, reason: 'offline');

/// Today, then "Change": SCR-MP-04 for branch-1.
Future<TodayApp> openStatus(
  WidgetTester tester, {
  Map<String, Object? Function(RequestOptions request)> answers = const {},
  Locale locale = const Locale('en'),
  DateTime Function()? clock,
  FakeLiveStatusQueueStorage? queueStorage,
}) async {
  final app = await openToday(
    tester,
    answers: answers,
    locale: locale,
    clock: clock,
    queueStorage: queueStorage,
  );
  await tester.tap(find.widgetWithText(TextButton, 'Change'));
  await tester.pumpAndSettle();
  return app;
}

Finder _chip(String label) => find.widgetWithText(ChoiceChip, label);

bool _isSelected(WidgetTester tester, String label) =>
    tester.widget<ChoiceChip>(_chip(label)).selected;

void main() {
  testWidgets('the durations come from the server, 4 h preselected (AC-m2.1, DEC-072)', (
    tester,
  ) async {
    final (:api, container: _) = await openStatus(
      tester,
      answers: {
        liveStatusPath(): (_) => {..._busyUntil, 'tag': 's1'},
      },
    );

    expect(find.text('Status for Indiranagar'), findsOneWidget);
    expect(find.text('For how long?'), findsOneWidget);
    expect(_isSelected(tester, '4 hours'), isTrue);
    expect(find.text(clock('4 hours – until 4:00 PM')), findsOneWidget);
    expect(_isSelected(tester, '1 hour'), isFalse);
    expect(_chip(clock('Until closing (9:00 PM)')), findsOneWidget);
    expect(find.byType(ChoiceChip), findsNWidgets(7), reason: 'six durations and closing');

    await tester.tap(_chip('24 hours'));
    await tester.pumpAndSettle();
    expect(find.text(clock('24 hours – until 12:00 PM (tomorrow)')), findsOneWidget);
    await tester.tap(_chip('2 hours'));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
    await tester.pumpAndSettle();

    expect(api.requestsTo(liveStatusPath()).single.data, {'status': 'BUSY', 'durationHours': 2});
    expect(
      find.text(
        clock(
          'Status set: Busy until 2:00 PM. After this time customers see “Not recently confirmed”.',
        ),
      ),
      findsOneWidget,
    );
    expect(api.requestsTo(schedulePath()), hasLength(2), reason: 'read again after the set');
  });

  testWidgets('"Until closing" sends until: CLOSING', (tester) async {
    final (:api, container: _) = await openStatus(
      tester,
      answers: {
        liveStatusPath(): (_) => {..._busyUntil, 'tag': 's1'},
      },
    );

    await tester.tap(_chip(clock('Until closing (9:00 PM)')));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(OutlinedButton, 'Available'));
    await tester.pumpAndSettle();

    expect(api.requestsTo(liveStatusPath()).single.data, {
      'status': 'AVAILABLE',
      'until': 'CLOSING',
    });
  });

  testWidgets('an overnight close says "tomorrow" (UX M3)', (tester) async {
    await openStatus(
      tester,
      answers: {schedulePath(): (_) => scheduleJson(untilClosingEndsAt: '2026-12-20T20:30:00Z')},
    );

    expect(_chip(clock('Until closing (2:00 AM (tomorrow))')), findsOneWidget);
  });

  group('"Until closing" when it can\'t be taken (AC-m2.2, UX M3)', () {
    testWidgets('offline while open: still shown, but it needs a connection', (tester) async {
      final (api: _, :container) = await openStatus(tester);
      final untilClosing = _chip(clock('Until closing (9:00 PM)'));
      expect(tester.widget<ChoiceChip>(untilClosing).onSelected, isNotNull);

      container.read(apiReachProvider.notifier).unreachable();
      await tester.pumpAndSettle();

      expect(tester.widget<ChoiceChip>(untilClosing).onSelected, isNull);
      expect(find.text('Needs a connection'), findsOneWidget);
    });

    testWidgets('closed now: not offered, and why', (tester) async {
      await openStatus(
        tester,
        answers: {schedulePath(): (_) => scheduleJson(isOpenNow: false, untilClosingEndsAt: null)},
      );

      expect(find.byType(ChoiceChip), findsNWidgets(6));
      expect(
        find.text(
          "Your branch is closed now, so “Until closing” isn't available. Choose a duration.",
        ),
        findsOneWidget,
      );
    });

    testWidgets('no hours: not offered, and why', (tester) async {
      await openStatus(
        tester,
        answers: {schedulePath(): (_) => scheduleJson(isOpenNow: null, untilClosingEndsAt: null)},
      );

      expect(find.text('Add your opening hours to use “Until closing”.'), findsOneWidget);
    });

    testWidgets('closed since the read: the 422 says so, the durations stay', (tester) async {
      await openStatus(
        tester,
        answers: {liveStatusPath(): (_) => problem(422, 'invalid_state_transition')},
      );

      await tester.tap(_chip(clock('Until closing (9:00 PM)')));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
      await tester.pumpAndSettle();

      expect(
        find.text(
          "Your branch is closed now, so “Until closing” isn't available. Choose a duration.",
        ),
        findsOneWidget,
      );
      expect(_chip('4 hours'), findsOneWidget);
    });
  });

  testWidgets('every button is in view on a small phone, below the six lengths (BUG-041)', (
    tester,
  ) async {
    final semantics = tester.ensureSemantics();
    await openStatus(tester);
    tester.view.physicalSize = const Size(360, 640);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpAndSettle();

    expect(
      tester.getSemantics(_chip('24 hours')).label,
      clock('24 hours – until 12:00 PM (tomorrow)'),
    );
    semantics.dispose();
    expect(
      tester.getRect(find.widgetWithText(OutlinedButton, 'Unavailable')).bottom,
      lessThan(640),
    );
  });

  testWidgets('TalkBack reads the current line as one, and each button with its duration', (
    tester,
  ) async {
    final semantics = tester.ensureSemantics();
    await openStatus(
      tester,
      answers: {schedulePath(): (_) => scheduleJson(liveStatus: _busyUntil)},
    );

    expect(
      find.bySemanticsLabel(clock('Status for Indiranagar: Busy until 2:00 PM')),
      findsOneWidget,
    );
    expect(
      find.bySemanticsLabel(clock('Busy. Set for 4 hours – until 4:00 PM. Current status')),
      findsOneWidget,
    );
    expect(
      find.bySemanticsLabel(clock('Available. Set for 4 hours – until 4:00 PM')),
      findsOneWidget,
    );
    semantics.dispose();
  });

  testWidgets('a status that ends while open is no longer current, without a reload (AC-m2.3)', (
    tester,
  ) async {
    var now = todayNow;
    await openStatus(
      tester,
      clock: () => now,
      answers: {
        schedulePath(): (_) =>
            scheduleJson(liveStatus: {..._busyUntil, 'expiresAt': '2026-12-20T06:45:00Z'}),
      },
    );
    expect(find.widgetWithText(FilledButton, 'Busy'), findsOneWidget);

    now = todayNow.add(const Duration(minutes: 15));
    await tester.pump(const Duration(minutes: 15));
    await tester.pumpAndSettle();

    expect(find.text(clock('Not recently confirmed (last: Busy, 12:15 PM)')), findsOneWidget);
    expect(find.byType(FilledButton), findsNothing, reason: 'no button is active');
    expect(find.text('Clear status'), findsNothing);
  });

  testWidgets('back in the foreground, the status is read again (AC-m2.3)', (tester) async {
    final (:api, container: _) = await openStatus(tester);
    final reads = api.requestsTo(schedulePath()).length;

    tester.binding
      ..handleAppLifecycleStateChanged(AppLifecycleState.inactive)
      ..handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pumpAndSettle();

    expect(api.requestsTo(schedulePath()).length, greaterThan(reads));
  });

  testWidgets('"Clear status" clears it, with no dialog', (tester) async {
    final (:api, container: _) = await openStatus(
      tester,
      answers: {
        schedulePath(): (_) => scheduleJson(liveStatus: _busyUntil),
        liveStatusPath(): (_) => const FakeResponse(204),
      },
    );

    await tester.tap(find.text('Clear status'));
    await tester.pumpAndSettle();

    expect(api.requestsTo(liveStatusPath()).single.method, 'DELETE');
    expect(find.text('Status cleared'), findsOneWidget);
  });

  testWidgets('offline, a tap waits to be sent and never looks current (AC-m2.8, UX B2)', (
    tester,
  ) async {
    await openStatus(tester, answers: {liveStatusPath(): _offline});

    await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
    await tester.pumpAndSettle();

    expect(
      find.text("Busy – 4 hours from when it's sent. Pending – will send when online"),
      findsOneWidget,
    );
    expect(find.widgetWithText(OutlinedButton, 'Busy · Waiting to send'), findsOneWidget);
    expect(find.byType(FilledButton), findsNothing);
    expect(find.textContaining("You're offline. Status changes will be sent"), findsOneWidget);
    expect(find.text('Needs a connection'), findsOneWidget, reason: '"Until closing" needs one');
    expect(tester.widget<ChoiceChip>(_chip(clock('Until closing (9:00 PM)'))).onSelected, isNull);
  });

  testWidgets('a 429 counts down, and the buttons wait for it', (tester) async {
    await openStatus(
      tester,
      answers: {liveStatusPath(): (_) => problem(429, 'rate_limited', retryAfterSeconds: 65)},
    );

    await tester.tap(find.widgetWithText(OutlinedButton, 'Busy'));
    await tester.pumpAndSettle();

    expect(find.text('Too many changes. Try again in 1:05.'), findsOneWidget);
    expect(
      tester.widget<OutlinedButton>(find.widgetWithText(OutlinedButton, 'Busy')).onPressed,
      isNull,
    );
  });

  testWidgets('a waiting change that was dropped says so here too, until dismissed (UX M5)', (
    tester,
  ) async {
    await openStatus(
      tester,
      answers: {liveStatusPath(): (_) => problem(412, 'version_conflict')},
      queueStorage: FakeLiveStatusQueueStorage(storedQueue([queuedChange()])),
    );
    const notice = "Your change for Indiranagar wasn't sent: the status was changed elsewhere.";
    expect(find.text(notice), findsOneWidget);

    await tester.tap(find.byTooltip('Dismiss'));
    await tester.pumpAndSettle();

    expect(find.text(notice), findsNothing);
  });

  group('a read that fails', () {
    testWidgets('no access: says so, with Try again', (tester) async {
      await openStatus(tester, answers: {schedulePath(): (_) => problem(404, 'not_found')});

      expect(
        find.text("We can't find this branch, or you don't have access to it any more."),
        findsOneWidget,
      );
    });

    testWidgets('anything else: Try again reads it again', (tester) async {
      var reads = 0;
      final (:api, container: _) = await openStatus(
        tester,
        answers: {schedulePath(): (_) => ++reads == 1 ? problem(500, 'internal') : scheduleJson()},
      );
      expect(find.text("We couldn't load this. Try again."), findsOneWidget);

      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();

      expect(find.text('For how long?'), findsOneWidget);
      expect(api.requestsTo(schedulePath()), hasLength(2));
    });
  });

  testWidgets('speaks Kannada (AC-m2.12)', (tester) async {
    await openStatus(tester, locale: const Locale('kn'), answers: {liveStatusPath(): _offline});

    expect(find.text('ಎಷ್ಟು ಹೊತ್ತು?'), findsOneWidget);
    await tester.tap(find.widgetWithText(OutlinedButton, 'ಕಾರ್ಯನಿರತ'));
    await tester.pumpAndSettle();

    expect(find.textContaining('ಬಾಕಿ ಇದೆ – ಆನ್‌ಲೈನ್ ಆದಾಗ ಕಳುಹಿಸಲಾಗುತ್ತದೆ'), findsOneWidget);
    expect(find.textContaining('ಕಳುಹಿಸಲು ಕಾಯುತ್ತಿದೆ'), findsOneWidget);
  });
}
