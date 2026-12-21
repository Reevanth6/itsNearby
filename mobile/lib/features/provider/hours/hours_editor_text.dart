import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart';
import 'hours_checks.dart';
import 'hours_draft.dart';

// The editor's words (UX SCR-MP-04 Hours, M6). Unlike the profile's interval text, a range that
// closes after midnight says "next day", and a close at 24:00 says "Midnight".

/// A section's header.
String kindTitleOf(AppLocalizations strings, String kind) => switch (kind) {
  serviceKind => strings.mpHoursService,
  emergencyKind => strings.mpHoursEmergency,
  _ => strings.mpHoursOpening,
};

/// "9:00 AM", or "Midnight" for a close at 24:00.
String timeTextOf(AppLocalizations strings, String time) =>
    time == midnightClose ? strings.mpHoursMidnight : clockText(strings.localeName, time);

/// Whether a complete range closes on the next day: its close is before its open.
bool isOvernight(TimeRange range) =>
    range.closesAt != midnightClose && range.closesAt!.compareTo(range.opensAt!) < 0;

/// "9:00 AM – 1:00 PM", or "9:00 PM – 2:00 AM (next day)".
String rangeTextOf(AppLocalizations strings, TimeRange range) {
  final (from, to) = (timeTextOf(strings, range.opensAt!), timeTextOf(strings, range.closesAt!));
  return isOvernight(range) ? strings.mpHoursOvernight(from, to) : '$from – $to';
}

/// "Tuesday–Friday", or each day named for "every day".
String copiedDaysOf(AppLocalizations strings, CopyTarget target) => switch (target) {
  CopyTarget.weekdays =>
    '${dayName(strings.localeName, target.days.first)}–'
        '${dayName(strings.localeName, target.days.last)}',
  CopyTarget.everyDay => target.days.map((day) => dayName(strings.localeName, day)).join(', '),
};

/// The error under a range.
String problemTextOf(AppLocalizations strings, RangeKey key, RangeProblem problem) =>
    switch (problem) {
      IncompleteRange() => strings.mpHoursErrIncomplete,
      SameTimes() => strings.mpHoursErrSame,
      OverlapsRange(:final otherDay, :final other) => strings.mpHoursErrOverlap(
        otherDay == key.dayOfWeek
            ? timeTextOf(strings, other.opensAt!)
            : '${dayName(strings.localeName, otherDay)} ${timeTextOf(strings, other.opensAt!)}',
        timeTextOf(strings, other.closesAt!),
      ),
      RefusedRange() => strings.mpCommonInvalid,
    };

/// "Opening hours: Monday, time range 1", a link in the error summary.
String rangeNameOf(AppLocalizations strings, RangeKey key) =>
    '${kindTitleOf(strings, key.kind)}: '
    '${strings.mpHoursRange(dayName(strings.localeName, key.dayOfWeek), key.index + 1)}';
