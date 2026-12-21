import 'dart:async';

import 'package:dio/dio.dart' show DioException;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/special/special_form_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'hours_test_support.dart';
import 'provider_fixtures.dart';
import 'special_test_support.dart';
import 'today_test_support.dart';

// SCR-MP-04's add form, refused (ST-054 m2b2; UX SCR-MP-04 Special days; PO AC-m2.7; DEC-054 item
// 5). Today is 2026-12-20 in Bengaluru.

void main() {
  group("the API's refusals", () {
    for (final (response, field, text) in [
      (
        const FakeResponse(422, {'code': 'contact_details_not_allowed'}),
        'note',
        'Remove phone numbers, emails and chat links – add them as contacts instead.',
      ),
      (fieldRefusal('dateFrom'), 'dates', 'Choose today or a later date.'),
      (fieldRefusal('dateTo'), 'dates', 'Choose a date within the next year.'),
      (fieldRefusal('note'), 'note', 'Check this field.'),
    ]) {
      testWidgets('${response.statusCode} ${response.body}: on the $field', (tester) async {
        await openWithDates(tester, answer: () => response);

        await submit(tester);

        expect(find.text(text), findsOneWidget);
        expect(find.byType(SpecialFormScreen), findsOneWidget, reason: 'the form stays');
      });
    }

    testWidgets('a time the API refuses is shown on the times', (tester) async {
      final times = FakeTimePicks()
        ..add(10)
        ..add(14);
      await openWithDates(tester, times: times, answer: () => fieldRefusal('opensAt'));
      await chooseKind(tester, 'Special hours');
      await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Opens'));
      await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Closes'));

      await submit(tester);

      expect(find.text('Check this field.'), findsOneWidget);
    });

    testWidgets('a refusal of a field the form does not show is said under Add', (tester) async {
      await openWithDates(tester, answer: () => fieldRefusal('kind'));

      await submit(tester);

      expect(find.text("This couldn't be added. Check the details."), findsOneWidget);
    });

    testWidgets('a refusal goes where the form was when it was sent', (tester) async {
      final answer = Completer<Object?>();
      await openWithDates(tester, answer: () => answer.future);
      await tester.tap(find.widgetWithText(FilledButton, 'Add'));
      await tester.pump();

      await chooseKind(tester, 'Special hours');
      answer.complete(fieldRefusal('opensAt'));
      await tester.pumpAndSettle();

      expect(find.text("This couldn't be added. Check the details."), findsOneWidget);
      expect(find.text('Check this field.'), findsNothing);
    });

    testWidgets('a refusal of times hidden since it was sent is said under Add', (tester) async {
      final times = FakeTimePicks()
        ..add(10)
        ..add(14);
      final answer = Completer<Object?>();
      await openWithDates(tester, times: times, answer: () => answer.future);
      await chooseKind(tester, 'Special hours');
      await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Opens'));
      await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Closes'));
      await tester.tap(find.widgetWithText(FilledButton, 'Add'));
      await tester.pump();

      await chooseKind(tester, 'Closed');
      answer.complete(fieldRefusal('opensAt'));
      await tester.pumpAndSettle();

      expect(find.text("This couldn't be added. Check the details."), findsOneWidget);
    });

    testWidgets('an edit clears a refusal; the checks run again on Add', (tester) async {
      await openWithDates(tester, answer: () => fieldRefusal('note'));
      await submit(tester);
      expect(find.text('Check this field.'), findsOneWidget);

      await enterNote(tester, 'Shorter');

      expect(find.text('Check this field.'), findsNothing);
    });

    for (final (response, text) in [
      (
        const FakeResponse(422, {'code': 'special_hours_limit_reached'}),
        'This branch has the most holidays and special hours it can hold.',
      ),
      (
        const FakeResponse(400, {'code': 'validation_failed'}),
        "This couldn't be added. Check the details.",
      ),
      (
        const FakeResponse(403, {'code': 'forbidden'}),
        "We can't find this branch, or you don't have access to it any more.",
      ),
      (const FakeResponse(429, {'code': 'rate_limited'}), 'Too many changes. Try again later.'),
      (const FakeResponse(500, {'code': 'internal'}), 'Something went wrong. Try again.'),
    ]) {
      testWidgets('${response.statusCode} ${response.body} says why under Add', (tester) async {
        await openWithDates(tester, answer: () => response);

        await submit(tester);

        expect(find.text(text), findsOneWidget);
      });
    }

    testWidgets("an add that can't reach the API says so", (tester) async {
      await openWithDates(
        tester,
        answers: {
          specialPath(): (request) =>
              throw DioException.connectionError(requestOptions: request, reason: 'offline'),
        },
      );

      await submit(tester);

      expect(find.text("You're offline. Connect to the internet and try again."), findsOneWidget);
    });
  });

  group('409: a row added elsewhere overlaps', () {
    testWidgets('the rows are read again, and the one met is named', (tester) async {
      var reads = 0;
      final app = await openWithDates(
        tester,
        answer: () => const FakeResponse(409, {'code': 'conflict'}),
        answers: {
          schedulePath(): (_) => scheduleJson(
            specialHours: [
              if (reads++ > 0) specialJson('special-5', '2026-12-30', dateTo: '2027-01-01'),
            ],
          ),
        },
      );

      await submit(tester);

      expect(
        find.text(
          'This overlaps your entry for 30 Dec – 1 Jan. Change the dates or delete that entry '
          'first.',
        ),
        findsOneWidget,
      );
      expect(app.api.requestsTo(schedulePath()).length, greaterThan(1));
    });

    testWidgets('when the read again fails, the overlap is named without dates', (tester) async {
      var reads = 0;
      await openWithDates(
        tester,
        answer: () => const FakeResponse(409, {'code': 'conflict'}),
        answers: {
          schedulePath(): (_) =>
              reads++ == 0 ? scheduleJson() : const FakeResponse(500, {'code': 'internal'}),
        },
      );

      await submit(tester);

      expect(find.text('It overlaps a holiday or special hours already set.'), findsOneWidget);
    });
  });
}
