import 'dart:async';

import 'package:dio/dio.dart' show DioException;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/features/provider/special/special_days_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'provider_fixtures.dart';
import 'special_test_support.dart';
import 'today_test_support.dart';

// SCR-MP-04's list of holidays and special hours (ST-054 m2b2; UX SCR-MP-04 Special days; PO
// AC-m2.7, AC-m2.10). Today is 2026-12-20 in Bengaluru.

final _christmas = specialJson('special-1', '2026-12-24', dateTo: '2026-12-26', note: 'Family');
final _newYear = specialJson(
  'special-2',
  '2026-12-31',
  kind: 'SPECIAL_HOURS',
  opensAt: '10:00',
  closesAt: '14:00',
);

/// Began yesterday: a delete ends it early (DEC-054).
final _started = specialJson('special-3', '2026-12-19', dateTo: '2026-12-21');

void main() {
  testWidgets('AC-m2.7: the rows from today on, with dates, kind, hours, note and Delete', (
    tester,
  ) async {
    await openSpecialDays(tester, specialHours: [_christmas, _newYear]);

    expect(find.text('24 Dec – 26 Dec'), findsOneWidget);
    expect(find.text('Family'), findsOneWidget);
    expect(find.text('31 Dec'), findsOneWidget);
    expect(find.text(clock('10:00 AM – 2:00 PM')), findsOneWidget);
    expect(find.widgetWithText(StateLabel, 'Closed'), findsOneWidget);
    expect(find.widgetWithText(StateLabel, 'Special hours'), findsOneWidget);
    expect(find.text('Indiranagar · Ravi Stores'), findsOneWidget, reason: 'the branch is named');
    expect(deleteOf('24 Dec – 26 Dec'), findsOneWidget);
    expect(deleteOf('31 Dec'), findsOneWidget);
  });

  testWidgets('with no rows it says none are coming up', (tester) async {
    await openSpecialDays(tester);

    expect(find.text('No holidays or special hours coming up.'), findsOneWidget);
  });

  group('delete', () {
    testWidgets('a row not started yet is deleted, with Undo that adds it back', (tester) async {
      var reads = 0;
      final app = await openSpecialDays(
        tester,
        answers: {
          schedulePath(): (_) => scheduleJson(specialHours: [if (reads++ == 0) _christmas]),
          '${specialPath()}/special-1': (_) => const FakeResponse(204),
          specialPath(): (_) => FakeResponse(201, specialJson('special-9', '2026-12-24')),
        },
      );

      await tapAndSettle(tester, deleteOf('24 Dec – 26 Dec'));

      expect(app.api.requestsTo('${specialPath()}/special-1').single.method, 'DELETE');
      expect(find.text('Deleted 24 Dec – 26 Dec'), findsOneWidget);
      expect(find.text('No holidays or special hours coming up.'), findsOneWidget);

      await tester.tap(find.widgetWithText(SnackBarAction, 'Undo'));
      await tester.pumpAndSettle();

      expect(addsSent(app), [
        {'dateFrom': '2026-12-24', 'dateTo': '2026-12-26', 'kind': 'CLOSED', 'note': 'Family'},
      ]);
      expect(keysSent(app).single, isNotNull);
      expect(find.text('Added back.'), findsOneWidget);
      expect(app.api.requestsTo(schedulePath()), hasLength(3), reason: 'read after each change');
    });

    testWidgets('DEC-054: a row that had started is ended early, and has no Undo', (tester) async {
      await openSpecialDays(
        tester,
        specialHours: [_started],
        answers: {'${specialPath()}/special-3': (_) => const FakeResponse(204)},
      );

      await tapAndSettle(tester, deleteOf('19 Dec – 21 Dec'));

      expect(find.text('Deleted. Today is back to your usual hours.'), findsOneWidget);
      expect(find.widgetWithText(SnackBarAction, 'Undo'), findsNothing);
    });

    testWidgets('a refused delete says why, and the list reads again', (tester) async {
      final app = await openSpecialDays(
        tester,
        specialHours: [_christmas],
        answers: {
          '${specialPath()}/special-1': (_) => const FakeResponse(404, {'code': 'not_found'}),
        },
      );

      await tapAndSettle(tester, deleteOf('24 Dec – 26 Dec'));

      expect(
        find.text("We can't find this branch, or you don't have access to it any more."),
        findsOneWidget,
      );
      expect(app.api.requestsTo(schedulePath()), hasLength(2));
    });

    testWidgets('an Undo the API refuses says why', (tester) async {
      await openSpecialDays(
        tester,
        specialHours: [_christmas],
        answers: {
          '${specialPath()}/special-1': (_) => const FakeResponse(204),
          specialPath(): (_) => const FakeResponse(409, {'code': 'conflict'}),
        },
      );
      await tapAndSettle(tester, deleteOf('24 Dec – 26 Dec'));

      await tester.tap(find.widgetWithText(SnackBarAction, 'Undo'));
      await tester.pumpAndSettle();

      expect(find.text('Something went wrong. Try again.'), findsOneWidget);
    });

    testWidgets('while a delete is on its way, Delete and Add are off', (tester) async {
      final answer = Completer<Object?>();
      await openSpecialDays(
        tester,
        specialHours: [_christmas, _newYear],
        answers: {'${specialPath()}/special-1': (_) => answer.future},
      );

      await tester.tap(deleteOf('24 Dec – 26 Dec'));
      await tester.pump();

      expect(tester.widget<IconButton>(_iconButtonOf('31 Dec')).onPressed, isNull);
      expect(isEnabled(tester, _addButton), isFalse);
      answer.complete(const FakeResponse(204));
      await tester.pumpAndSettle();
      expect(isEnabled(tester, _addButton), isTrue);
    });
  });

  testWidgets('AC-m2.10: offline, Add and Delete are off with Needs a connection', (tester) async {
    final app = await openSpecialDays(tester, specialHours: [_christmas]);

    app.container.read(apiReachProvider.notifier).unreachable();
    await tester.pumpAndSettle();

    expect(isEnabled(tester, _addButton), isFalse);
    expect(tester.widget<IconButton>(_iconButtonOf('24 Dec – 26 Dec')).onPressed, isNull);
    expect(find.text('Needs a connection'), findsOneWidget);
  });

  group('the read', () {
    testWidgets('a failed read offers Try again, which reads again', (tester) async {
      var reads = 0;
      await openSpecialDays(
        tester,
        answers: {
          schedulePath(): (_) => reads++ == 0
              ? const FakeResponse(500, {'code': 'internal'})
              : scheduleJson(specialHours: [_christmas]),
        },
      );
      expect(find.text("We couldn't load this. Try again."), findsOneWidget);

      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();

      expect(find.text('24 Dec – 26 Dec'), findsOneWidget);
    });

    testWidgets('a branch the caller lost says so', (tester) async {
      await openSpecialDays(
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
  });

  group('leaving while a call is on its way', () {
    Future<void> leave(WidgetTester tester) async {
      await tester.pageBack();
      await tester.pumpAndSettle();
    }

    for (final isRefused in [false, true]) {
      testWidgets('a delete that ends after the screen closed (refused: $isRefused)', (
        tester,
      ) async {
        final answer = Completer<Object?>();
        final app = await openSpecialDays(
          tester,
          specialHours: [_christmas],
          answers: {'${specialPath()}/special-1': (_) => answer.future},
        );
        await tester.tap(deleteOf('24 Dec – 26 Dec'));
        await tester.pump();

        await leave(tester);
        answer.complete(FakeResponse(isRefused ? 404 : 204, const {'code': 'not_found'}));
        await tester.pumpAndSettle();

        expect(find.byType(SpecialDaysScreen), findsNothing);
        expect(app.api.requestsTo(schedulePath()), hasLength(1), reason: 'nothing read again');
      });

      testWidgets('an Undo that ends after the screen closed (refused: $isRefused)', (
        tester,
      ) async {
        final answer = Completer<Object?>();
        final app = await openSpecialDays(
          tester,
          specialHours: [_christmas],
          answers: {
            '${specialPath()}/special-1': (_) => const FakeResponse(204),
            specialPath(): (_) => answer.future,
          },
        );
        await tapAndSettle(tester, deleteOf('24 Dec – 26 Dec'));
        await tester.tap(find.widgetWithText(SnackBarAction, 'Undo'));
        await tester.pump();

        await leave(tester);
        answer.complete(
          isRefused
              ? const FakeResponse(409, {'code': 'conflict'})
              : FakeResponse(201, specialJson('special-9', '2026-12-24')),
        );
        await tester.pumpAndSettle();

        expect(find.byType(SpecialDaysScreen), findsNothing);
        expect(app.api.requestsTo(schedulePath()), hasLength(2), reason: 'only after the delete');
      });
    }
  });

  testWidgets("a delete that can't reach the API says so", (tester) async {
    await openSpecialDays(
      tester,
      specialHours: [_christmas],
      answers: {
        '${specialPath()}/special-1': (request) =>
            throw DioException.connectionError(requestOptions: request, reason: 'offline'),
      },
    );

    await tapAndSettle(tester, deleteOf('24 Dec – 26 Dec'));

    expect(find.text("You're offline. Connect to the internet and try again."), findsOneWidget);
  });
}

final _addButton = find.widgetWithText(FilledButton, 'Add a holiday or special hours');

Finder _iconButtonOf(String dates) =>
    find.ancestor(of: deleteOf(dates), matching: find.byType(IconButton));
