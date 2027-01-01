import 'dart:async';

import 'package:dio/dio.dart' show DioException;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:itsnearby/features/provider/special/special_form_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'hours_test_support.dart';
import 'provider_fixtures.dart';
import 'special_test_support.dart';
import 'today_test_support.dart';

// SCR-MP-04's add form (ST-054 m2b2; UX SCR-MP-04 Special days; PO AC-m2.7, AC-m2.10; security
// ST-053 S-68). Today is 2026-12-20 in Bengaluru.

final _christmas = specialJson('special-1', '2026-12-24', dateTo: '2026-12-26');

void main() {
  testWidgets('AC-m2.7: a closure is added from today on, and the list reads again', (
    tester,
  ) async {
    final dates = FakeDatePicks()..add(DateTime(2026, 12, 25), DateTime(2026, 12, 26));
    final app = await openSpecialDays(
      tester,
      dates: dates,
      answers: {specialPath(): (_) => savedNewYear},
    );
    await openForm(tester);

    await tapAndSettle(tester, dateButton('From'));

    final asked = dates.asked.single;
    expect((asked.first, asked.last), (DateTime(2026, 12, 20), DateTime(2027, 12, 20)));
    expect(find.text('25 Dec 2026'), findsOneWidget);
    expect(find.text('26 Dec 2026'), findsOneWidget);

    await submit(tester);

    expect(addsSent(app), [
      {'dateFrom': '2026-12-25', 'dateTo': '2026-12-26', 'kind': 'CLOSED'},
    ]);
    expect(find.byType(SpecialFormScreen), findsNothing);
    expect(find.text('Added to this branch.'), findsOneWidget);
    expect(app.api.requestsTo(schedulePath()), hasLength(2));
  });

  testWidgets('special hours send their times, and the note trimmed', (tester) async {
    final times = FakeTimePicks()..add(10);
    final app = await openWithDates(tester, times: times);
    await chooseKind(tester, 'Special hours');
    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Opens'));
    await tapAndSettle(tester, find.text('Open until midnight'));
    await enterNote(tester, '  New Year party  ');

    expect(find.text('Closes Midnight'), findsOneWidget);
    await submit(tester);

    expect(addsSent(app), [
      {
        'dateFrom': '2026-12-31',
        'dateTo': '2026-12-31',
        'kind': 'SPECIAL_HOURS',
        'opensAt': '10:00',
        'closesAt': '24:00',
        'note': 'New Year party',
      },
    ]);
  });

  testWidgets('hours past midnight say that they end the next day', (tester) async {
    final times = FakeTimePicks()
      ..add(20)
      ..add(2);
    await openWithDates(tester, times: times);
    await chooseKind(tester, 'Special hours');
    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Opens'));
    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Closes'));

    expect(find.text(clock('8:00 PM – 2:00 AM (next day)')), findsOneWidget);
  });

  testWidgets('From and To stand side by side, and one over the other in large letters', (
    tester,
  ) async {
    await openWithDates(tester);
    double top(String label) => tester.getTopLeft(dateButton(label)).dy;
    expect(top('From'), top('To'));

    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await tester.pumpAndSettle();

    expect(top('From'), lessThan(top('To')));
  });

  testWidgets('a picked date opens the picker there again; a cancelled pick keeps it', (
    tester,
  ) async {
    final dates = FakeDatePicks()..add(DateTime(2026, 12, 31));
    await openSpecialDays(tester, dates: dates);
    await openForm(tester);
    await tapAndSettle(tester, dateButton('From'));

    await tapAndSettle(tester, dateButton('To'));

    expect(
      dates.asked.last.initial,
      DateTimeRange(start: DateTime(2026, 12, 31), end: DateTime(2026, 12, 31)),
    );
    expect(find.text('31 Dec 2026'), findsNWidgets(2));
  });

  group("the form's checks, before anything is sent", () {
    testWidgets('no dates; special hours without both times', (tester) async {
      final app = await openSpecialDays(tester);
      await openForm(tester);
      await chooseKind(tester, 'Emergency service only');

      await submit(tester);

      expect(find.text('Choose a date.'), findsOneWidget);
      expect(find.text('Enter both an opening and a closing time.'), findsOneWidget);
      expect(addsSent(app), isEmpty);
    });

    testWidgets('the same opening and closing time; a control character in the note', (
      tester,
    ) async {
      final times = FakeTimePicks()
        ..add(10)
        ..add(10);
      final app = await openWithDates(tester, times: times);
      await chooseKind(tester, 'Special hours');
      await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Opens'));
      await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Closes'));
      await enterNote(tester, 'Back\tsoon');

      await submit(tester);

      expect(find.text("Opening and closing times can't be the same."), findsOneWidget);
      expect(find.text('Keep the note to one line.'), findsOneWidget);
      expect(addsSent(app), isEmpty);
    });

    testWidgets("an overlap with a listed row names that row's dates", (tester) async {
      final dates = FakeDatePicks()..add(DateTime(2026, 12, 26), DateTime(2026, 12, 28));
      final app = await openSpecialDays(tester, specialHours: [_christmas], dates: dates);
      await openForm(tester);
      await tapAndSettle(tester, dateButton('From'));

      await submit(tester);

      expect(
        find.text(
          'This overlaps your entry for 24 Dec – 26 Dec. Change the dates or delete that entry '
          'first.',
        ),
        findsOneWidget,
      );
      expect(addsSent(app), isEmpty);
    });

    testWidgets('a closure needs no times; going back to it hides them', (tester) async {
      final app = await openWithDates(tester);
      await chooseKind(tester, 'Special hours');
      expect(find.widgetWithText(OutlinedButton, 'Opens'), findsOneWidget);

      await chooseKind(tester, 'Closed');
      await submit(tester);

      expect(find.widgetWithText(OutlinedButton, 'Opens'), findsNothing);
      expect(addsSent(app), hasLength(1));
    });
  });

  group('S-68: the key is kept with its body until a definite answer', () {
    testWidgets('after no answer, the same add sends the same key; an edit, a new one', (
      tester,
    ) async {
      final answers = <FakeResponse?>[
        null,
        null,
        const FakeResponse(400, {'code': 'x'}),
        null,
      ];
      final app = await openWithDates(
        tester,
        answers: {
          specialPath(): (request) {
            final answer = answers.removeAt(0);
            if (answer == null) {
              throw DioException.connectionError(requestOptions: request, reason: 'offline');
            }
            return answer;
          },
        },
      );

      await submit(tester);
      backOnline(app);
      await tester.pumpAndSettle();
      await submit(tester);
      final [first, second] = keysSent(app);
      expect(second, first, reason: 'same body, no answer yet: same key');

      await enterNote(tester, 'Closed for stock-taking');
      backOnline(app);
      await tester.pumpAndSettle();
      await submit(tester);
      final third = keysSent(app).last;
      expect(third, isNot(first), reason: 'another body: another key');

      await submit(tester);
      expect(keysSent(app).last, isNot(third), reason: 'a 400 was definite: a new key');
    });

    testWidgets('a send still in progress (409) keeps the key', (tester) async {
      final responses = [
        const FakeResponse(409, {'code': 'idempotency_in_progress'}),
        savedNewYear,
      ];
      final app = await openWithDates(tester, answer: () => responses.removeAt(0));

      await submit(tester);
      expect(find.text('Something went wrong. Try again.'), findsOneWidget);
      await submit(tester);

      final [first, second] = keysSent(app);
      expect(second, first);
      expect(find.byType(SpecialFormScreen), findsNothing);
    });
  });

  testWidgets('AC-m2.10: offline, Add is off with Needs a connection; the form stays filled', (
    tester,
  ) async {
    final app = await openWithDates(tester);

    app.container.read(apiReachProvider.notifier).unreachable();
    await tester.pumpAndSettle();

    expect(isEnabled(tester, find.widgetWithText(FilledButton, 'Add')), isFalse);
    expect(find.text('Needs a connection'), findsOneWidget);
    expect(find.text('31 Dec 2026'), findsNWidgets(2));
    expect(addsSent(app), isEmpty);
  });

  group('leaving while something is on its way', () {
    for (final isRefused in [false, true]) {
      testWidgets('an add that ends after the form closed (refused: $isRefused)', (tester) async {
        final answer = Completer<Object?>();
        final app = await openWithDates(tester, answer: () => answer.future);
        await tester.tap(find.widgetWithText(FilledButton, 'Add'));
        await tester.pump();

        await tester.pageBack();
        await tester.pumpAndSettle();
        answer.complete(isRefused ? const FakeResponse(409, {'code': 'conflict'}) : savedNewYear);
        await tester.pumpAndSettle();

        expect(find.byType(SpecialFormScreen), findsNothing);
        expect(find.text('Added to this branch.'), findsNothing);
        expect(app.api.requestsTo(schedulePath()), hasLength(1), reason: 'nothing read again');
      });
    }

    testWidgets('a read after a 409 that ends after the form closed', (tester) async {
      final reRead = Completer<Object?>();
      var reads = 0;
      await openWithDates(
        tester,
        answer: () => const FakeResponse(409, {'code': 'conflict'}),
        answers: {schedulePath(): (_) => reads++ == 0 ? scheduleJson() : reRead.future},
      );
      await tester.tap(find.widgetWithText(FilledButton, 'Add'));
      await tester.pump();

      await tester.pageBack();
      await tester.pumpAndSettle();
      reRead.complete(scheduleJson());
      await tester.pumpAndSettle();

      expect(find.byType(SpecialFormScreen), findsNothing);
    });

    testWidgets('a date pick that ends after the form closed', (tester) async {
      final dates = FakeDatePicks()..held = Completer();
      await openSpecialDays(tester, dates: dates);
      await openForm(tester);
      await tester.tap(dateButton('From'));
      await tester.pump();

      await tester.pageBack();
      await tester.pumpAndSettle();
      dates.held!.complete(
        DateTimeRange(start: DateTime(2026, 12, 31), end: DateTime(2026, 12, 31)),
      );
      await tester.pumpAndSettle();

      expect(find.byType(SpecialFormScreen), findsNothing);
    });
  });

  testWidgets("the app's date picker is the range picker, from today to a year ahead", (
    tester,
  ) async {
    await openSpecialDays(tester, usesRealPicker: true);
    await openForm(tester);

    await tapAndSettle(tester, dateButton('From'));

    expect(find.byType(DateRangePickerDialog), findsOneWidget);
  });
}
