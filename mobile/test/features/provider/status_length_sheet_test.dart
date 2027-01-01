import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/app_fonts.dart';
import '../../support/test_app.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-04's "For how long?" over Today (ST-054 m2, ST-097; PO AC-m2.1 to AC-m2.3, AC-m2.8,
// AC-m2.11).

const _busy = {
  'status': 'BUSY',
  'setAt': '2026-12-20T06:30:00Z',
  'expiresAt': '2026-12-20T08:30:00Z',
  'isCurrent': true,
};

const _after = 'After this time customers see “Not recently confirmed”.';
const _closedNow =
    "Your branch is closed now, so “Until closing” isn't available. Choose a duration.";
final _untilClosing = clock('Until closing (9:00 PM)');

Map<String, Object?> _saved(String status, String expiresAt) => {
  'status': status,
  'setAt': '2026-12-20T06:30:00Z',
  'expiresAt': expiresAt,
  'isCurrent': true,
  'tag': 's1',
};

Object _offline(RequestOptions request) =>
    throw DioException.connectionError(requestOptions: request, reason: 'offline');

/// Today, then "Change": the sheet for branch-1.
Future<TodayApp> _openSheet(
  WidgetTester tester, {
  Map<String, Object? Function(RequestOptions request)> answers = const {},
  DateTime Function()? clock,
}) async {
  final app = await openToday(tester, answers: answers, clock: clock);
  await _change(tester);
  return app;
}

Future<void> _change(WidgetTester tester) => _tap(tester, find.text('Change'));

Future<void> _tap(WidgetTester tester, Finder target) async {
  await tester.ensureVisible(target);
  await tester.pumpAndSettle();
  await tester.tap(target);
  await tester.pumpAndSettle();
}

Future<void> _closeSheet(WidgetTester tester) async {
  await tester.tapAt(const Offset(10, 10));
  await tester.pumpAndSettle();
  expect(_title, findsNothing);
}

final _title = find.text('For how long?');

Finder _chip(String label) => find.widgetWithText(ChoiceChip, label);

Finder _setButton(String label) => find.widgetWithText(FilledButton, label);

bool _isSelected(WidgetTester tester, String label) =>
    tester.widget<ChoiceChip>(_chip(label)).selected;

void main() {
  setUpAll(loadAppFonts);

  testWidgets('the lengths come from the server, 4 hours first (AC-m2.1, DEC-072)', (tester) async {
    final (:api, container: _) = await _openSheet(
      tester,
      answers: {liveStatusPath(): (_) => _saved('AVAILABLE', '2026-12-20T08:31:00Z')},
    );

    expect(_title, findsOneWidget);
    expect(_isSelected(tester, '4 hours'), isTrue);
    expect(_isSelected(tester, '1 hour'), isFalse);
    expect(_chip(_untilClosing), findsOneWidget);
    expect(find.byType(ChoiceChip), findsNWidgets(7), reason: 'six lengths and closing');
    expect(find.text(clock('Available until 4:00 PM. $_after')), findsOneWidget);
    expect(find.text('Clear status'), findsNothing, reason: 'none is set');

    await _tap(tester, _chip('24 hours'));
    expect(find.text(clock('Available until 12:00 PM (tomorrow). $_after')), findsOneWidget);
    await _tap(tester, _chip('2 hours'));
    await _tap(tester, _setButton('Set Available for 2 hours'));

    expect(api.requestsTo(liveStatusPath()).single.data, {
      'status': 'AVAILABLE',
      'durationHours': 2,
    });
    expect(_title, findsNothing, reason: 'Today says what came of it');
    expect(
      find.text(clock('Status set: Available until 2:01 PM. $_after')),
      findsOneWidget,
      reason: "the server's end time, not the estimate",
    );
  });

  testWidgets('while a status holds, the button sets that one for the new length', (tester) async {
    final (:api, container: _) = await _openSheet(
      tester,
      answers: {
        schedulePath(): (_) => scheduleJson(liveStatus: _busy, liveStatusTag: 's0'),
        liveStatusPath(): (_) => _saved('BUSY', '2026-12-20T07:30:00Z'),
      },
    );

    expect(find.byType(FilledButton), findsOneWidget, reason: 'one amber button (UX-58)');
    await _tap(tester, _chip('1 hour'));
    await _tap(tester, _setButton('Set Busy for 1 hour'));

    expect(api.requestsTo(liveStatusPath()).single.data, {'status': 'BUSY', 'durationHours': 1});
  });

  testWidgets('the length chosen is kept for the next status (owner, 2027-01-01)', (tester) async {
    final (:api, container: _) = await _openSheet(
      tester,
      answers: {liveStatusPath(): (_) => _saved('BUSY', '2026-12-20T08:30:00Z')},
    );

    await _tap(tester, _chip('2 hours'));
    await _closeSheet(tester);
    expect(api.requestsTo(liveStatusPath()), isEmpty, reason: 'choosing sets nothing');
    expect(find.text('A new status lasts 2 hours.'), findsOneWidget);
    await _tap(tester, find.widgetWithText(OutlinedButton, 'Busy'));

    expect(api.requestsTo(liveStatusPath()).single.data, {'status': 'BUSY', 'durationHours': 2});
    expect(find.text('A new status lasts 2 hours.'), findsOneWidget, reason: 'and the one after');
    await _change(tester);
    expect(_isSelected(tester, '2 hours'), isTrue);
  });

  group('"Until closing"', () {
    testWidgets('sends until: CLOSING', (tester) async {
      final (:api, container: _) = await _openSheet(
        tester,
        answers: {liveStatusPath(): (_) => _saved('AVAILABLE', '2026-12-20T15:30:00Z')},
      );

      await _tap(tester, _chip(_untilClosing));
      await _tap(tester, _setButton(clock('Set Available until 9:00 PM')));

      expect(api.requestsTo(liveStatusPath()).single.data, {
        'status': 'AVAILABLE',
        'until': 'CLOSING',
      });
    });

    testWidgets('an overnight close says "tomorrow" (UX M3)', (tester) async {
      await _openSheet(
        tester,
        answers: {schedulePath(): (_) => scheduleJson(untilClosingEndsAt: '2026-12-20T20:30:00Z')},
      );

      expect(_chip(clock('Until closing (2:00 AM (tomorrow))')), findsOneWidget);
    });

    testWidgets('once the branch has closed, Today is back at the usual length', (tester) async {
      var now = todayNow;
      await _openSheet(
        tester,
        clock: () => now,
        answers: {schedulePath(): (_) => scheduleJson(untilClosingEndsAt: '2026-12-20T07:30:00Z')},
      );
      await _tap(tester, _chip(clock('Until closing (1:00 PM)')));
      await _closeSheet(tester);
      expect(find.text(clock('Until closing (1:00 PM)')), findsOneWidget);

      now = todayNow.add(const Duration(hours: 1));
      await tester.pump(const Duration(hours: 1));
      await tester.pumpAndSettle();

      expect(find.text('A new status lasts 4 hours.'), findsOneWidget);
    });

    testWidgets('offline while open: still shown, but it needs a connection (AC-m2.2)', (
      tester,
    ) async {
      final (api: _, :container) = await _openSheet(tester);
      await _tap(tester, _chip(_untilClosing));
      expect(_isSelected(tester, _untilClosing), isTrue);

      container.read(apiReachProvider.notifier).unreachable();
      await tester.pumpAndSettle();

      expect(tester.widget<ChoiceChip>(_chip(_untilClosing)).onSelected, isNull);
      expect(find.text('Needs a connection'), findsOneWidget);
      expect(_isSelected(tester, '4 hours'), isTrue);
    });

    testWidgets('closed now: not offered, and why', (tester) async {
      await _openSheet(
        tester,
        answers: {schedulePath(): (_) => scheduleJson(isOpenNow: false, untilClosingEndsAt: null)},
      );

      expect(find.byType(ChoiceChip), findsNWidgets(6));
      expect(find.text(_closedNow), findsOneWidget);
    });

    testWidgets('no hours: not offered, and why', (tester) async {
      await _openSheet(
        tester,
        answers: {schedulePath(): (_) => scheduleJson(isOpenNow: null, untilClosingEndsAt: null)},
      );

      expect(find.byType(ChoiceChip), findsNWidgets(6));
      expect(find.text('Add your opening hours to use “Until closing”.'), findsOneWidget);
    });

    testWidgets('closed since the read: Today says so', (tester) async {
      await _openSheet(
        tester,
        answers: {liveStatusPath(): (_) => problem(422, 'invalid_state_transition')},
      );

      await _tap(tester, _chip(_untilClosing));
      await _tap(tester, _setButton(clock('Set Available until 9:00 PM')));

      expect(find.text(_closedNow), findsOneWidget);
    });
  });

  testWidgets('every button is in view on a small phone, and a length is read with its end', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(360, 640);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await _openSheet(tester, answers: {schedulePath(): (_) => scheduleJson(liveStatus: _busy)});

    expect(
      tester.getSemantics(_chip('24 hours')).label,
      clock('24 hours – until 12:00 PM (tomorrow)'),
    );
    expect(tester.getRect(find.text('Clear status')).bottom, lessThan(640));
  });

  testWidgets('a status that ends while the sheet is open is not set again (AC-m2.3)', (
    tester,
  ) async {
    var now = todayNow;
    await _openSheet(
      tester,
      clock: () => now,
      answers: {
        schedulePath(): (_) =>
            scheduleJson(liveStatus: {..._busy, 'expiresAt': '2026-12-20T06:45:00Z'}),
      },
    );
    expect(_setButton('Set Busy for 4 hours'), findsOneWidget);

    now = todayNow.add(const Duration(minutes: 15));
    await tester.pump(const Duration(minutes: 15));
    await tester.pumpAndSettle();

    expect(_setButton('Set Available for 4 hours'), findsOneWidget);
    expect(find.text('Clear status'), findsNothing);
  });

  testWidgets('back in the foreground, the status is read again (AC-m2.3)', (tester) async {
    final (:api, container: _) = await _openSheet(tester);
    final reads = api.requestsTo(schedulePath()).length;

    tester.binding
      ..handleAppLifecycleStateChanged(AppLifecycleState.inactive)
      ..handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pumpAndSettle();

    expect(api.requestsTo(schedulePath()).length, greaterThan(reads));
  });

  testWidgets('"Clear status" clears it, with no dialog', (tester) async {
    final (:api, container: _) = await _openSheet(
      tester,
      answers: {
        schedulePath(): (_) => scheduleJson(liveStatus: _busy),
        liveStatusPath(): (_) => const FakeResponse(204),
      },
    );

    await _tap(tester, find.text('Clear status'));

    expect(api.requestsTo(liveStatusPath()).single.method, 'DELETE');
    expect(_title, findsNothing);
    expect(find.text('Status cleared'), findsOneWidget);
  });

  testWidgets('offline, what the sheet sets waits on Today (AC-m2.8, UX B2)', (tester) async {
    await _openSheet(tester, answers: {liveStatusPath(): _offline});

    await _tap(tester, _setButton('Set Available for 4 hours'));

    expect(
      find.text("Available – 4 hours from when it's sent. Pending – will send when online"),
      findsOneWidget,
    );
    expect(anyTick, findsNothing);
  });

  group('a read that fails', () {
    testWidgets('no access: says so, with Try again', (tester) async {
      await _openSheet(tester, answers: {schedulePath(): (_) => problem(404, 'not_found')});

      expect(
        find.text("We can't find this branch, or you don't have access to it any more."),
        findsOneWidget,
      );
      expect(find.text('Try again'), findsOneWidget);
    });

    testWidgets('anything else: Try again reads it again', (tester) async {
      var reads = 0;
      final (:api, container: _) = await _openSheet(
        tester,
        answers: {schedulePath(): (_) => ++reads == 1 ? problem(500, 'internal') : scheduleJson()},
      );
      expect(find.text("We couldn't load this. Try again."), findsOneWidget);

      await _tap(tester, find.text('Try again'));

      expect(_setButton('Set Available for 4 hours'), findsOneWidget);
      expect(api.requestsTo(schedulePath()), hasLength(2));
    });
  });
}
