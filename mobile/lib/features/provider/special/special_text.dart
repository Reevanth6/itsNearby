import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart';
import '../hours/hours_draft.dart';
import '../hours/hours_editor_text.dart';
import '../today/today_text.dart';
import 'special_checks.dart';

const _badRequestStatus = 400;
const _unprocessableStatus = 422;
const _tooManyRequestsStatus = 429;

// The words and dates of SCR-MP-04's special days (ST-054 m2b2; UX SCR-MP-04 Special days).

/// Today in Bengaluru, "YYYY-MM-DD", from the server's time as the phone estimates it (UX N3), so
/// a phone set a day wrong doesn't offer yesterday or hide today's row.
String indiaDateOf(DateTime serverNow) => dateKeyOf(inIndia(serverNow));

/// [date]'s calendar day as "YYYY-MM-DD", whatever its time zone.
String dateKeyOf(DateTime date) =>
    '${date.year.toString().padLeft(4, '0')}-'
    '${date.month.toString().padLeft(2, '0')}-'
    '${date.day.toString().padLeft(2, '0')}';

/// A "YYYY-MM-DD" date as the date pickers take it: a local midnight.
DateTime pickerDateOf(String dateKey) {
  final date = DateTime.parse(dateKey);
  return DateTime(date.year, date.month, date.day);
}

/// DEC-054: a row that started before today is ended early (it ends yesterday), not deleted, and
/// can't be put back: its first days are history. One that starts today is deleted.
bool hasStarted(SpecialHoursEntry entry, String today) => entry.dateFrom.compareTo(today) < 0;

/// "25 Dec", or "24 Dec – 2 Jan" for more than one day.
String datesTextOf(AppLocalizations strings, String dateFrom, String dateTo) => dateFrom == dateTo
    ? dateText(strings.localeName, dateFrom)
    : '${dateText(strings.localeName, dateFrom)} – ${dateText(strings.localeName, dateTo)}';

String entryDatesOf(AppLocalizations strings, SpecialHoursEntry entry) =>
    datesTextOf(strings, entry.dateFrom, entry.dateTo);

String kindTextOf(AppLocalizations strings, String kind) => switch (kind) {
  kindClosed => strings.mpSpecialKindClosed,
  kindSpecialHours => strings.mpSpecialKindSpecial,
  kindEmergencyOnly => strings.mpSpecialKindEmergency,
  _ => strings.mpSpecialKindOther,
};

/// UX: the kind is shown as text and an icon.
IconData kindIconOf(String kind) => switch (kind) {
  kindClosed => Icons.event_busy,
  kindEmergencyOnly => Icons.medical_services_outlined,
  _ => Icons.schedule,
};

/// "Special hours, 10:00 AM – 2:00 PM": the kind, and its hours when it has them.
String kindAndHoursOf(AppLocalizations strings, SpecialHoursEntry entry) {
  final (opensAt, closesAt) = (entry.opensAt, entry.closesAt);
  final kind = kindTextOf(strings, entry.kind);
  if (opensAt == null || closesAt == null) return kind;
  return '$kind, ${rangeTextOf(strings, TimeRange(opensAt: opensAt, closesAt: closesAt))}';
}

String problemTextOfSpecial(AppLocalizations strings, SpecialProblem problem) => switch (problem) {
  NoDates() => strings.mpSpecialErrDate,
  PastDate() => strings.mpSpecialErrPast,
  TooFarDate() => strings.mpSpecialErrTooFar,
  OverlapsEntry(:final other?) => strings.mpSpecialErrOverlap(entryDatesOf(strings, other)),
  OverlapsEntry() => strings.mpSpecialErrOverlapSet,
  NoTimes() => strings.mpHoursErrIncomplete,
  SameSpecialTimes() => strings.mpHoursErrSame,
  NoteNotOneLine() => strings.mpSpecialErrNoteLine,
  NoteHasContacts() => strings.mpSpecialErrContact,
  RefusedField() => strings.mpCommonInvalid,
};

/// What a refused add or delete says when it is not of one field.
String failureTextOf(AppLocalizations strings, ApiProblem problem) {
  if (isNoAccess(problem)) return strings.mpCommonNoAccess;
  if (isLimitReached(problem)) return strings.mpSpecialErrLimit;
  if (problem == ApiProblem.network) return strings.mpCommonNetwork;
  if (problem.status == _tooManyRequestsStatus) return strings.mpCommonTryLater;
  if (problem.status == _badRequestStatus || problem.status == _unprocessableStatus) {
    return strings.mpSpecialErrRefused;
  }
  return strings.genericError;
}
