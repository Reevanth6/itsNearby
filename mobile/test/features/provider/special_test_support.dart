import 'dart:async';

import 'package:dio/dio.dart' show RequestOptions;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_reach.dart';
import 'package:itsnearby/features/provider/hours/time_buttons.dart';
import 'package:itsnearby/features/provider/special/special_fields.dart';
import 'package:itsnearby/features/provider/special/special_form_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import 'hours_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// Opening SCR-MP-04's special days from Today (ST-054 m2b2), with pickers the test drives. Today
// is 2026-12-20 in Bengaluru (todayNow).

String specialPath([String branchId = 'branch-1']) =>
    '/v1/provider/branches/$branchId/special-hours';

/// The date ranges the picker gives, in order; once they run out it is cancelled. [asked] records
/// the first and last day each pick allowed, and where it started.
class FakeDatePicks {
  FakeDatePicks([List<DateTimeRange> ranges = const []]) : _ranges = [...ranges];

  final List<DateTimeRange> _ranges;
  final asked = <({DateTime first, DateTime last, DateTimeRange? initial})>[];

  /// What the next pick waits for, when a test holds it.
  Completer<DateTimeRange?>? held;

  void add(DateTime start, [DateTime? end]) =>
      _ranges.add(DateTimeRange(start: start, end: end ?? start));

  Future<DateTimeRange?> pick(
    BuildContext context, {
    required DateTime first,
    required DateTime last,
    DateTimeRange? initial,
  }) async {
    asked.add((first: first, last: last, initial: initial));
    if (held case final Completer<DateTimeRange?> held) return held.future;
    return _ranges.isEmpty ? null : _ranges.removeAt(0);
  }
}

/// Today, then "Holidays and special hours" for branch-1, which has [specialHours].
Future<TodayApp> openSpecialDays(
  WidgetTester tester, {
  List<Map<String, Object?>> specialHours = const [],
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
  FakeDatePicks? dates,
  FakeTimePicks? times,
  bool usesRealPicker = false,
}) async {
  final app = await openToday(
    tester,
    answers: {
      schedulePath(): (_) => scheduleJson(specialHours: specialHours),
      ...answers,
    },
    overrides: [
      if (!usesRealPicker) ...[
        dateRangePickProvider.overrideWithValue((dates ?? FakeDatePicks()).pick),
        timePickProvider.overrideWithValue((times ?? FakeTimePicks()).pick),
      ],
    ],
  );
  await tapAndSettle(tester, find.widgetWithText(ListTile, 'Holidays and special hours'));
  return app;
}

/// The list's Add, which opens the form.
Future<void> openForm(WidgetTester tester) =>
    tapAndSettle(tester, find.widgetWithText(FilledButton, 'Add a holiday or special hours'));

/// The form's Add.
Future<void> submit(WidgetTester tester) =>
    tapAndSettle(tester, find.widgetWithText(FilledButton, 'Add'));

Future<void> tapAndSettle(WidgetTester tester, Finder target) async {
  // The screen's list comes first; the note's field has a Scrollable of its own.
  await tester.scrollUntilVisible(target, 200, scrollable: find.byType(Scrollable).first);
  await tester.ensureVisible(target);
  await tester.pumpAndSettle();
  await tester.tap(target);
  await tester.pumpAndSettle();
}

/// The button of the date named [label], under its name.
Finder dateButton(String label) => find.descendant(
  of: find.widgetWithText(DateField, label),
  matching: find.byType(OutlinedButton),
);

/// The delete button of the row of [dates].
Finder deleteOf(String dates) => find.byTooltip('Delete $dates');

bool isEnabled(WidgetTester tester, Finder button) =>
    tester.widget<ButtonStyleButton>(button).onPressed != null;

/// The body of each add sent, in order.
List<Object?> addsSent(TodayApp app) => [
  for (final request in app.api.requestsTo(specialPath()))
    if (request.method == 'POST') request.data,
];

List<Object?> keysSent(TodayApp app) => [
  for (final request in app.api.requestsTo(specialPath()))
    if (request.method == 'POST') request.headers['Idempotency-Key'],
];

/// The add's answer when it is saved.
final savedNewYear = FakeResponse(201, specialJson('special-9', '2026-12-31'));

/// The form open with New Year's Eve picked; [answer] answers each add.
Future<TodayApp> openWithDates(
  WidgetTester tester, {
  FutureOr<Object?> Function()? answer,
  FakeTimePicks? times,
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
  List<Map<String, Object?>> specialHours = const [],
}) async {
  final dates = FakeDatePicks()..add(DateTime(2026, 12, 31));
  final app = await openSpecialDays(
    tester,
    specialHours: specialHours,
    dates: dates,
    times: times,
    answers: {specialPath(): (_) => answer == null ? savedNewYear : answer(), ...answers},
  );
  await openForm(tester);
  await tapAndSettle(tester, dateButton('From'));
  return app;
}

Future<void> chooseKind(WidgetTester tester, String kind) =>
    tapAndSettle(tester, find.widgetWithText(RadioListTile<String>, kind));

Future<void> enterNote(WidgetTester tester, String text) async {
  final note = find.byType(TextField);
  if (note.evaluate().isEmpty) {
    // From the top, wherever the last tap or answer left the form.
    final form = find.byType(Scrollable).first;
    await tester.drag(form, const Offset(0, 3000));
    await tester.pumpAndSettle();
    await tester.scrollUntilVisible(note, 200, scrollable: form);
  }
  await tester.enterText(find.byType(TextField), text);
  await tester.pumpAndSettle();
}

FakeResponse fieldRefusal(String field) => FakeResponse(400, {
  'code': 'validation_failed',
  'errors': [
    {'field': field, 'code': 'invalid', 'message': '$field is wrong.'},
  ],
});

void backOnline(TodayApp app) => app.container.read(apiReachProvider.notifier).answered(null);
