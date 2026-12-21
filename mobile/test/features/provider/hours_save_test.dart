import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:itsnearby/features/provider/hours/hours_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'hours_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// Saving SCR-MP-04's weekly hours (ST-054 m2b; UX SCR-MP-04 Hours, Q6, the Common table; PO
// AC-m2.4, AC-m2.6, AC-m2.10; the checks before saving are in hours_problems_test.dart).

final _opening = intervalJson(1, '09:00', '13:00');
final _emergency = intervalJson(6, '22:00', '02:00', kind: 'EMERGENCY');

/// Monday's first range now opens at the next pick.
Future<void> _editMonday(WidgetTester tester) => tapIn(tester, 1, find.textContaining('Opens'));

void main() {
  testWidgets(
    "AC-m2.4: editing Monday's opening hours sends the emergency hours unchanged, then Hours saved",
    (tester) async {
      final picks = FakeTimePicks()..add(10);
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [_opening, _emergency],
        picks: picks,
      );
      expect(find.text('Emergency service hours'), findsNWidgets(2), reason: 'header and switch');

      await _editMonday(tester);
      await save(tester);

      final request = api.requestsTo(hoursPath()).single;
      expect(request.data, {
        'regular': [intervalJson(1, '10:00', '13:00'), _emergency],
      });
      expect(request.headers['If-Match'], '"3"');
      expect(find.text('Hours saved'), findsOneWidget);
      expect(isSaveOn(tester), isFalse, reason: 'nothing left to save');
      expect(api.requestsTo(schedulePath()), hasLength(2), reason: 'read again after the save');
      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(
        api.requestsTo(branchesPath()),
        hasLength(2),
        reason: 'back on Today, its branches are read again: "add opening hours" follows',
      );
    },
  );

  testWidgets('a second save goes over the version the first one gave', (tester) async {
    final picks = FakeTimePicks()
      ..add(10)
      ..add(11);
    final (:api, container: _) = await openHours(tester, regularHours: [_opening], picks: picks);

    await _editMonday(tester);
    await save(tester);
    await _editMonday(tester);
    expect(find.text('Hours saved'), findsNothing, reason: 'an edit clears the line');
    await save(tester);

    expect(
      [for (final request in api.requestsTo(hoursPath())) request.headers['If-Match']],
      ['"3"', '"4"'],
    );
  });

  testWidgets('switching the emergency hours off deletes them on save (02 SCR-MP-04)', (
    tester,
  ) async {
    final (:api, container: _) = await openHours(tester, regularHours: [_opening, _emergency]);

    await tester.ensureVisible(find.byType(SwitchListTile));
    await tester.tap(find.byType(SwitchListTile));
    await tester.pumpAndSettle();
    await save(tester);

    expect(api.requestsTo(hoursPath()).single.data, {
      'regular': [_opening],
    });
  });

  group('someone saved first: 412 (AC-m2.6)', () {
    testWidgets('the edits stay, the hours are read again, and a save goes over the new version', (
      tester,
    ) async {
      final picks = FakeTimePicks()..add(10);
      var saves = 0;
      var reads = 0;
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [_opening, _emergency],
        picks: picks,
        answers: {
          // The read after the 412: someone changed the emergency hours and Tuesday's opening.
          schedulePath(): (_) => ++reads == 1
              ? scheduleJson(regularHours: [_opening, _emergency])
              : scheduleJson(
                  version: 9,
                  regularHours: [
                    _opening,
                    intervalJson(2, '08:00', '12:00'),
                    intervalJson(6, '20:00', '23:00', kind: 'EMERGENCY'),
                  ],
                ),
          hoursPath(): (_) => ++saves == 1
              ? const FakeResponse(412, {'code': 'version_conflict'})
              : {'id': 'branch-1', 'version': 10},
        },
      );
      await _editMonday(tester);

      await save(tester);

      expect(
        find.text('This was changed by someone else – reload to see the latest.'),
        findsOneWidget,
      );
      expect(inDay(1, find.text(clock('Opens 10:00 AM'))), findsOneWidget, reason: 'kept');
      expect(
        inDay(6, find.text(clock('Opens 8:00 PM')), section: 1),
        findsOneWidget,
        reason: 'a kind the user did not edit is brought up to date',
      );
      expect(
        inDay(2, find.text('Set times')),
        findsOneWidget,
        reason: 'opening was edited: it stays as the user left it',
      );
      expect(inDay(2, find.byType(FilterChip)), findsNothing);

      await save(tester);
      final second = api.requestsTo(hoursPath()).last;
      expect(second.headers['If-Match'], '"9"');
      expect(second.data, {
        'regular': [
          intervalJson(1, '10:00', '13:00'),
          intervalJson(6, '20:00', '23:00', kind: 'EMERGENCY'),
        ],
      });
      expect(find.textContaining('changed by someone else'), findsNothing);
    });

    testWidgets('Reload the latest drops the edits for what was read', (tester) async {
      final picks = FakeTimePicks()..add(10);
      var reads = 0;
      await openHours(
        tester,
        regularHours: [_opening],
        picks: picks,
        answers: {
          schedulePath(): (_) => ++reads == 1
              ? scheduleJson(regularHours: [_opening])
              : scheduleJson(version: 9, regularHours: [intervalJson(1, '07:00', '13:00')]),
          hoursPath(): (_) => const FakeResponse(412, {'code': 'version_conflict'}),
        },
      );
      await _editMonday(tester);
      await save(tester);

      await tester.tap(find.text('Reload the latest (your unsaved changes will be lost)'));
      await tester.pumpAndSettle();

      expect(inDay(1, find.text(clock('Opens 7:00 AM'))), findsOneWidget);
      expect(find.textContaining('changed by someone else'), findsNothing);
      expect(isSaveOn(tester), isFalse);
    });

    testWidgets('a read again that fails still says so; the next save meets the 412 again', (
      tester,
    ) async {
      final picks = FakeTimePicks()..add(10);
      var reads = 0;
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [_opening],
        picks: picks,
        answers: {
          schedulePath(): (_) => ++reads == 1
              ? scheduleJson(regularHours: [_opening])
              : const FakeResponse(500, {'code': 'internal'}),
          hoursPath(): (_) => const FakeResponse(412, {'code': 'version_conflict'}),
        },
      );
      await _editMonday(tester);

      await save(tester);
      await save(tester);

      expect(find.textContaining('changed by someone else'), findsOneWidget);
      expect(
        [for (final request in api.requestsTo(hoursPath())) request.headers['If-Match']],
        ['"3"', '"3"'],
      );
    });
  });

  testWidgets('a save that fails says why and keeps the edits', (tester) async {
    final picks = FakeTimePicks()..add(10);
    FakeResponse? answer = const FakeResponse(404, {'code': 'not_found'});
    await openHours(
      tester,
      regularHours: [_opening],
      picks: picks,
      answers: {
        hoursPath(): (request) =>
            answer ??
            (throw DioException.connectionError(requestOptions: request, reason: 'offline')),
      },
    );
    await _editMonday(tester);

    for (final (response, text) in [
      (
        const FakeResponse(404, {'code': 'not_found'}),
        "We can't find this branch, or you don't have access to it any more.",
      ),
      (const FakeResponse(429, {'code': 'rate_limited'}), 'Too many changes. Try again later.'),
      (const FakeResponse(500, {'code': 'internal'}), 'Something went wrong. Try again.'),
      (const FakeResponse(400, {'code': 'validation_failed'}), 'Something went wrong. Try again.'),
    ]) {
      answer = response;
      await save(tester);
      expect(find.text(text), findsOneWidget, reason: '${response.statusCode}');
    }
    // Last: a save that can't reach the API also turns the app offline, and Save off with it.
    answer = null;
    await save(tester);
    expect(find.text("You're offline. Connect to the internet and try again."), findsOneWidget);
    expect(inDay(1, find.text(clock('Opens 10:00 AM'))), findsOneWidget);
  });

  testWidgets('AC-m2.10: offline, Save is off with Needs a connection; nothing is queued', (
    tester,
  ) async {
    final picks = FakeTimePicks()..add(10);
    final (:api, :container) = await openHours(tester, regularHours: [_opening], picks: picks);
    await _editMonday(tester);

    container.read(apiReachProvider.notifier).unreachable();
    await tester.pumpAndSettle();

    expect(isSaveOn(tester), isFalse);
    expect(find.text('Needs a connection'), findsOneWidget);
    expect(inDay(1, find.text(clock('Opens 10:00 AM'))), findsOneWidget, reason: 'edits stay');

    container.read(apiReachProvider.notifier).answered(null);
    await tester.pumpAndSettle();
    expect(isSaveOn(tester), isTrue);
    expect(api.requestsTo(hoursPath()), isEmpty, reason: 'no save of its own on reconnect');
  });

  group('leaving with edits (wp.common.unsaved)', () {
    Future<void> back(WidgetTester tester) async {
      await tester.pageBack();
      await tester.pumpAndSettle();
    }

    testWidgets('asks first: Stay keeps the edits, Leave goes back to Today', (tester) async {
      final picks = FakeTimePicks()..add(10);
      await openHours(tester, regularHours: [_opening], picks: picks);
      await _editMonday(tester);

      await back(tester);
      expect(find.text('You have unsaved changes. Leave anyway?'), findsOneWidget);
      await tester.tap(find.text('Stay'));
      await tester.pumpAndSettle();
      expect(inDay(1, find.text(clock('Opens 10:00 AM'))), findsOneWidget);

      await back(tester);
      await tester.tap(find.text('Leave'));
      await tester.pumpAndSettle();
      expect(find.byType(HoursScreen), findsNothing);
    });

    testWidgets('with nothing edited, Back leaves at once', (tester) async {
      await openHours(tester, regularHours: [_opening]);

      await back(tester);

      expect(find.text('You have unsaved changes. Leave anyway?'), findsNothing);
      expect(find.byType(HoursScreen), findsNothing);
    });
  });

  group('leaving while a call is on its way', () {
    Future<void> leave(WidgetTester tester) async {
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.tap(find.text('Leave'));
      await tester.pumpAndSettle();
    }

    testWidgets('a save that ends after the screen closed changes nothing', (tester) async {
      final picks = FakeTimePicks()..add(10);
      final answer = Completer<Object?>();
      final (:api, container: _) = await openHours(
        tester,
        regularHours: [_opening],
        picks: picks,
        answers: {hoursPath(): (_) => answer.future},
      );
      await _editMonday(tester);
      await tester.tap(find.widgetWithText(FilledButton, 'Save'));
      await tester.pump();

      await leave(tester);
      answer.complete({'id': 'branch-1', 'version': 4});
      await tester.pumpAndSettle();

      expect(find.byType(HoursScreen), findsNothing);
      expect(
        api.requestsTo(schedulePath()),
        hasLength(1),
        reason: 'nothing read for a gone screen',
      );
    });

    testWidgets('a read after a 412 that ends after the screen closed changes nothing', (
      tester,
    ) async {
      final picks = FakeTimePicks()..add(10);
      final reRead = Completer<Object?>();
      var reads = 0;
      await openHours(
        tester,
        regularHours: [_opening],
        picks: picks,
        answers: {
          schedulePath(): (_) =>
              ++reads == 1 ? scheduleJson(regularHours: [_opening]) : reRead.future,
          hoursPath(): (_) => const FakeResponse(412, {'code': 'version_conflict'}),
        },
      );
      await _editMonday(tester);
      await tester.tap(find.widgetWithText(FilledButton, 'Save'));
      await tester.pump();
      await tester.pump();

      await leave(tester);
      reRead.complete(scheduleJson(version: 9, regularHours: [_opening]));
      await tester.pumpAndSettle();

      expect(find.byType(HoursScreen), findsNothing);
      expect(tester.takeException(), isNull);
    });
  });

  group('the read fails', () {
    testWidgets('no access says so', (tester) async {
      await openHours(
        tester,
        answers: {
          schedulePath(): (_) => const FakeResponse(404, {'code': 'not_found'}),
        },
      );

      expect(
        find.text("We can't find this branch, or you don't have access to it any more."),
        findsOneWidget,
      );
    });

    testWidgets('anything else offers Try again', (tester) async {
      var reads = 0;
      await openHours(
        tester,
        answers: {
          schedulePath(): (_) => ++reads == 1
              ? const FakeResponse(500, {'code': 'internal'})
              : scheduleJson(regularHours: [_opening]),
        },
      );
      expect(find.text("We couldn't load this. Try again."), findsOneWidget);

      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();

      expect(inDay(1, find.text(clock('Opens 9:00 AM'))), findsOneWidget);
    });
  });
}
