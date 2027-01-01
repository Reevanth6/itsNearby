import 'package:intl/intl.dart';

import '../../../core/profile/public_branch.dart';
import '../../../core/search/card_hours.dart';
import '../../../l10n/generated/app_localizations.dart';

// Hours as the profile shows them (UX review ST-043 §10): 12-hour times and day names from intl in
// the app's language, in Asia/Kolkata, as the web's hours-text.ts.

/// India has one time zone and no daylight saving: Asia/Kolkata is a fixed UTC+05:30.
const _indiaOffset = Duration(hours: 5, minutes: 30);

/// 2026-12-14 was a Monday: day names are read from the week that starts there.
final _aMonday = DateTime.utc(2026, 12, 14);
const _hoursPerDay = 24;
const _isoWeek = [1, 2, 3, 4, 5, 6, 7];
const _allDayOpens = '00:00';
const _allDayCloses = '24:00';

/// One day of the week as the profile lists it.
typedef DayHours = ({int dayOfWeek, String name, List<String> intervals});

/// Days in a row with the same hours, first and last by name, as the web's `dayRunsOf`.
typedef DayRun = ({String first, String last, int days, String intervals});

/// "Monday" or "ಸೋಮವಾರ" for an ISO day (1 = Monday).
String dayName(String localeName, int dayOfWeek) =>
    DateFormat.EEEE(localeName).format(_aMonday.add(Duration(days: dayOfWeek - 1)));

/// "HH:mm" as a 12-hour time ("9:00 AM"); "24:00" is midnight.
String clockText(String localeName, String time) {
  final hours = int.parse(time.substring(0, 2)) % _hoursPerDay;
  final minutes = int.parse(time.substring(3, 5));
  return DateFormat.jm(localeName).format(DateTime.utc(2026, 1, 1, hours, minutes));
}

/// [moment] as Bengaluru's wall clock, in a UTC [DateTime] so intl formats it as is.
DateTime inIndia(DateTime moment) => moment.toUtc().add(_indiaOffset);

/// "14 Dec" for a "YYYY-MM-DD" date.
String dateText(String localeName, String date) =>
    DateFormat('d MMM', localeName).format(DateTime.parse(date));

/// "14 Dec" or "24 Dec – 2 Jan" for a special row's dates.
String specialDatesText(String localeName, SpecialHours row) => row.dateFrom == row.dateTo
    ? dateText(localeName, row.dateFrom)
    : '${dateText(localeName, row.dateFrom)} – ${dateText(localeName, row.dateTo)}';

/// A special row's hours: its interval, "Emergencies only", or closed.
String specialText(AppLocalizations strings, String localeName, SpecialHours row) {
  final (opensAt, closesAt) = (row.opensAt, row.closesAt);
  if (row.kind == specialHoursKind && opensAt != null && closesAt != null) {
    return _intervalText(localeName, opensAt, closesAt);
  }
  return row.kind == emergencyOnlyKind ? strings.hoursEmergencyOnly : strings.hoursClosedDay;
}

/// The rows that decide open now, as the API's (01 §4.6): OPENING, or SERVICE when there are none.
/// Empty means hours not provided.
List<WeeklyHours> decidingRows(List<WeeklyHours> regular) {
  final opening = regular.where((row) => row.scheduleKind == openingSchedule).toList();
  return opening.isNotEmpty
      ? opening
      : regular.where((row) => row.scheduleKind == serviceSchedule).toList();
}

/// Monday to Sunday with each day's intervals in order; a day with none is closed.
List<DayHours> weekOf(String localeName, List<WeeklyHours> rows, String allDayText) => [
  for (final dayOfWeek in _isoWeek)
    (
      dayOfWeek: dayOfWeek,
      name: dayName(localeName, dayOfWeek),
      intervals: [
        for (final row
            in rows.where((row) => row.dayOfWeek == dayOfWeek).toList()
              ..sort((first, second) => first.opensAt.compareTo(second.opensAt)))
          row.opensAt == _allDayOpens && row.closesAt == _allDayCloses
              ? allDayText
              : _intervalText(localeName, row.opensAt, row.closesAt),
      ],
    ),
];

/// A week in as few lines as it takes; days without hours are left out.
List<DayRun> dayRunsOf(List<DayHours> week) {
  final runs = <DayRun>[];
  var isJoined = false;
  for (final day in week) {
    final text = day.intervals.join(', ');
    if (isJoined && runs.last.intervals == text) {
      final run = runs.removeLast();
      runs.add((first: run.first, last: day.name, days: run.days + 1, intervals: text));
    } else if (text.isNotEmpty) {
      runs.add((first: day.name, last: day.name, days: 1, intervals: text));
    }
    isJoined = text.isNotEmpty;
  }
  return runs;
}

/// "Every day", "Monday" or "Monday – Friday".
String daysText(AppLocalizations strings, DayRun run) => switch (run.days) {
  DateTime.daysPerWeek => strings.hoursEveryDay,
  1 => run.first,
  _ => '${run.first} – ${run.last}',
};

/// "Open now · Closes 9:00 PM", "Closed now · Opens Monday 9:00 AM", or "Hours not provided", from
/// the API's own open now and next change (design ST-043 §3: never worked out on the phone).
String openNowText(AppLocalizations strings, String localeName, ProfileHours hours, DateTime now) {
  final openNow = hours.openNow;
  if (openNow == null) return strings.hoursNotProvided;
  final status = openNow ? strings.hoursOpenNow : strings.hoursClosedNow;
  final change = hours.nextChange;
  if (change == null) return status;
  final at = inIndia(change.at);
  final time = DateFormat.jm(localeName).format(at);
  final next = openNow
      ? strings.hoursClosesAt(time)
      : _isSameDay(at, inIndia(now))
      ? strings.hoursOpensToday(time)
      : strings.hoursOpensAt(DateFormat.EEEE(localeName).format(at), time);
  return '$status · $next';
}

/// "Open now · Closes 9:00 PM", "Closed now · Opens 10:00 AM", or the state alone, on a search card
/// (ST-097), as the web's `openStateText`.
String cardOpenText(AppLocalizations strings, CardHours hours, DateTime now) {
  final localeName = strings.localeName;
  final clock = DateFormat('HH:mm', 'en').format(inIndia(now));
  if (hours.isOpen) {
    final current = hours.today
        .where((one) => one.opensAt.compareTo(clock) <= 0 && clock.compareTo(one.closesAt) < 0)
        .firstOrNull;
    // A day that ends at midnight may go on after it: the card can't tell, so it names no time.
    if (current == null || current.closesAt == _allDayCloses) return strings.hoursOpenNow;
    final time = clockText(localeName, current.closesAt);
    return '${strings.hoursOpenNow} · ${strings.hoursClosesAt(time)}';
  }
  final next = hours.today.where((one) => clock.compareTo(one.opensAt) < 0).firstOrNull;
  if (next == null) return strings.hoursClosedNow;
  final time = clockText(localeName, next.opensAt);
  return '${strings.hoursClosedNow} · ${strings.hoursOpensToday(time)}';
}

String _intervalText(String localeName, String opensAt, String closesAt) =>
    '${clockText(localeName, opensAt)} – ${clockText(localeName, closesAt)}';

bool _isSameDay(DateTime first, DateTime second) =>
    first.year == second.year && first.month == second.month && first.day == second.day;
