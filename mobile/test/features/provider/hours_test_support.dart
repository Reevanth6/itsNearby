import 'dart:async';

import 'package:dio/dio.dart' show RequestOptions;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/hours/day_section.dart';
import 'package:itsnearby/features/provider/hours/time_buttons.dart';
import 'package:material_ui/material_ui.dart';

import 'provider_fixtures.dart';
import 'today_test_support.dart';

// Opening SCR-MP-04's hours editor from Today (ST-054 m2b), with a time picker the test drives.

String hoursPath([String branchId = 'branch-1']) => '/v1/provider/branches/$branchId/hours';

/// The times the picker gives, in order; once they run out it is cancelled. [initials] records
/// where each pick opened.
class FakeTimePicks {
  FakeTimePicks([List<TimeOfDay> times = const []]) : _times = [...times];

  final List<TimeOfDay> _times;
  final initials = <TimeOfDay>[];

  void add(int hour, [int minute = 0]) => _times.add(TimeOfDay(hour: hour, minute: minute));

  Future<TimeOfDay?> pick(BuildContext context, TimeOfDay initial) async {
    initials.add(initial);
    return _times.isEmpty ? null : _times.removeAt(0);
  }
}

/// Today, then "Opening hours": the editor for branch-1, which has [regularHours] at version 3.
Future<TodayApp> openHours(
  WidgetTester tester, {
  List<Map<String, Object>> regularHours = const [],
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
  FakeTimePicks? picks,
  bool usesRealPicker = false,
}) async {
  final app = await openToday(
    tester,
    answers: {
      schedulePath(): (_) => scheduleJson(regularHours: regularHours),
      hoursPath(): (_) => {'id': 'branch-1', 'version': 4},
      ...answers,
    },
    overrides: [
      if (!usesRealPicker) timePickProvider.overrideWithValue((picks ?? FakeTimePicks()).pick),
    ],
  );
  final entry = find.widgetWithText(ListTile, 'Opening hours');
  await tester.scrollUntilVisible(entry, 200);
  await tester.ensureVisible(entry);
  await tester.pumpAndSettle();
  await tester.tap(entry);
  await tester.pumpAndSettle();
  return app;
}

/// The card of ISO [day] (1 = Monday) in the [section]th section (0 = opening hours).
Finder dayCard(int day, {int section = 0}) => find.byType(DaySection).at(section * 7 + day - 1);

/// [matching] within [day]'s card.
Finder inDay(int day, Finder matching, {int section = 0}) => find.descendant(
  of: dayCard(day, section: section),
  matching: matching,
);

/// Taps the first of [matching] in [day]'s card, or the last one.
Future<void> tapIn(
  WidgetTester tester,
  int day,
  Finder matching, {
  int section = 0,
  bool isLast = false,
}) async {
  final found = inDay(day, matching, section: section);
  final target = isLast ? found.last : found.first;
  await tester.ensureVisible(target);
  await tester.pumpAndSettle();
  await tester.tap(target);
  await tester.pumpAndSettle();
}

/// Chooses "Set times" on [day] and picks its first range's times from the test's picks.
Future<void> setTimes(WidgetTester tester, int day, {int section = 0}) async {
  await tapIn(tester, day, find.text('Set times'), section: section);
  await tapIn(tester, day, find.textContaining('Opens'), section: section);
  await tapIn(tester, day, find.textContaining('Closes'), section: section);
}

Future<void> save(WidgetTester tester) async {
  await tester.tap(find.widgetWithText(FilledButton, 'Save opening hours'));
  await tester.pumpAndSettle();
}

bool isSaveOn(WidgetTester tester) =>
    tester
        .widget<FilledButton>(find.widgetWithText(FilledButton, 'Save opening hours'))
        .onPressed !=
    null;

/// Back, then Leave: the edits go with the screen.
Future<void> leave(WidgetTester tester) async {
  await tester.pageBack();
  await tester.pumpAndSettle();
  await tester.tap(find.text('Leave'));
  await tester.pumpAndSettle();
}
