import '../../../core/api_problem.dart';
import '../../../core/provider/provider_models.dart';

// The add form's checks (ST-054 m2b2; UX SCR-MP-04 Special days; PO AC-m2.7), as API-40.11's
// SpecialHoursRules: a closure has no times, the other kinds both, different; the note is one
// public line. The picker keeps the dates between today and a year ahead; the API's refusal of a
// date (a form left open past midnight) is shown on the dates.

const kindClosed = 'CLOSED';
const kindSpecialHours = 'SPECIAL_HOURS';
const kindEmergencyOnly = 'EMERGENCY_ONLY';
const specialKinds = [kindClosed, kindSpecialHours, kindEmergencyOnly];

/// SpecialHoursRules' MaxDaysAhead and MaxNoteLength.
const maxDaysAhead = 365;
const maxNoteLength = 200;

const _badRequestStatus = 400;
const _conflictStatus = 409;
const _unprocessableStatus = 422;
const _tooManyRequestsStatus = 429;
const _firstServerErrorStatus = 500;
const _contactDetailsCode = 'contact_details_not_allowed';
const _limitCode = 'special_hours_limit_reached';
const _inProgressCode = 'idempotency_in_progress';
const _overlapCode = 'conflict';

/// A control character, as the API's `char.IsControl` refuses in the note: C0, DEL and C1
/// (security ST-053 S-74).
final _controlCharacter = RegExp('[\u0000-\u001f\u007f-\u009f]');

/// What the form holds; dates "YYYY-MM-DD".
class SpecialDraft {
  const SpecialDraft({
    this.dateFrom,
    this.dateTo,
    this.kind = kindClosed,
    this.opensAt,
    this.closesAt,
    this.note = '',
  });

  final String? dateFrom;
  final String? dateTo;
  final String kind;
  final String? opensAt;
  final String? closesAt;
  final String note;

  bool get hasTimes => kind != kindClosed;

  SpecialDraft copyWith({String? dateFrom, String? dateTo, String? kind, String? note}) =>
      SpecialDraft(
        dateFrom: dateFrom ?? this.dateFrom,
        dateTo: dateTo ?? this.dateTo,
        kind: kind ?? this.kind,
        opensAt: opensAt,
        closesAt: closesAt,
        note: note ?? this.note,
      );

  /// The same with these times; a null one is not chosen yet.
  SpecialDraft withTimes(String? opensAt, String? closesAt) => SpecialDraft(
    dateFrom: dateFrom,
    dateTo: dateTo,
    kind: kind,
    opensAt: opensAt,
    closesAt: closesAt,
    note: note,
  );

  /// API-40.11's body: no times for a closure, the note trimmed and left out when blank. Only
  /// called once [problemsOfDraft] found nothing, so the dates and the times are there.
  SpecialHoursEntry toEntry() {
    final note = this.note.trim();
    return SpecialHoursEntry(
      dateFrom: dateFrom!,
      dateTo: dateTo!,
      kind: kind,
      opensAt: hasTimes ? opensAt : null,
      closesAt: hasTimes ? closesAt : null,
      note: note.isEmpty ? null : note,
    );
  }
}

/// The form's fields, each shown with its error.
enum SpecialField { dates, times, note }

sealed class SpecialProblem {
  const SpecialProblem();
}

class NoDates extends SpecialProblem {
  const NoDates();
}

class PastDate extends SpecialProblem {
  const PastDate();
}

class TooFarDate extends SpecialProblem {
  const TooFarDate();
}

/// Overlaps [other], or a row the phone hasn't seen when [other] is null.
class OverlapsEntry extends SpecialProblem {
  const OverlapsEntry(this.other);

  final SpecialHoursEntry? other;
}

class NoTimes extends SpecialProblem {
  const NoTimes();
}

class SameSpecialTimes extends SpecialProblem {
  const SameSpecialTimes();
}

class NoteNotOneLine extends SpecialProblem {
  const NoteNotOneLine();
}

class NoteHasContacts extends SpecialProblem {
  const NoteHasContacts();
}

/// A field the API refused for a reason the phone doesn't check.
class RefusedField extends SpecialProblem {
  const RefusedField();
}

/// The first row of [rows] whose dates meet [dateFrom] to [dateTo], both ends included.
SpecialHoursEntry? overlapOf(String dateFrom, String dateTo, List<SpecialHoursEntry> rows) {
  for (final row in rows) {
    if (row.dateFrom.compareTo(dateTo) <= 0 && dateFrom.compareTo(row.dateTo) <= 0) return row;
  }
  return null;
}

/// The phone's checks of [draft] against the branch's [rows].
Map<SpecialField, SpecialProblem> problemsOfDraft(
  SpecialDraft draft,
  List<SpecialHoursEntry> rows,
) {
  final problems = <SpecialField, SpecialProblem>{};
  final (dateFrom, dateTo) = (draft.dateFrom, draft.dateTo);
  if (dateFrom == null || dateTo == null) {
    problems[SpecialField.dates] = const NoDates();
  } else if (overlapOf(dateFrom, dateTo, rows) case final SpecialHoursEntry other) {
    problems[SpecialField.dates] = OverlapsEntry(other);
  }
  if (draft.hasTimes) {
    if (draft.opensAt == null || draft.closesAt == null) {
      problems[SpecialField.times] = const NoTimes();
    } else if (draft.opensAt == draft.closesAt) {
      problems[SpecialField.times] = const SameSpecialTimes();
    }
  }
  if (_controlCharacter.hasMatch(draft.note)) {
    problems[SpecialField.note] = const NoteNotOneLine();
  }
  return problems;
}

/// The field a 400 or a 422 names, with its problem; null when the field isn't on the form [sent]
/// was sent from (a kind, or times for a closure), so the refusal is said under Add instead.
(SpecialField, SpecialProblem)? refusalOf(ApiProblem problem, SpecialDraft sent) {
  if (problem.code == _contactDetailsCode) return (SpecialField.note, const NoteHasContacts());
  if (problem.status != _badRequestStatus || problem.errors.isEmpty) return null;
  return switch (problem.errors.first.field) {
    'dateFrom' => (SpecialField.dates, const PastDate()),
    'dateTo' => (SpecialField.dates, const TooFarDate()),
    'note' => (SpecialField.note, const RefusedField()),
    'opensAt' || 'closesAt' when sent.hasTimes => (SpecialField.times, const RefusedField()),
    _ => null,
  };
}

/// API-40.11's 409 for dates that overlap another row, by its code: a send still in progress is
/// a 409 too, and any other 409 is said as it came (developer lesson: a refusal read again
/// names the codes that can mean it).
bool isOverlap(ApiProblem problem) =>
    problem.status == _conflictStatus && problem.code == _overlapCode;

bool isLimitReached(ApiProblem problem) =>
    problem.status == _unprocessableStatus && problem.code == _limitCode;

/// Whether the add may have happened or may still happen (security ST-053 S-68): no answer, an
/// answer the phone couldn't read, a 5xx, a 429 or a send still in progress. Its key is then kept
/// with its body, so trying again can't add the row twice.
bool mayStillBeAdded(ApiProblem problem) =>
    problem.status == 0 ||
    problem.status >= _firstServerErrorStatus ||
    problem.status == _tooManyRequestsStatus ||
    problem.code == _inProgressCode;
