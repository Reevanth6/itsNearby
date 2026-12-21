import 'package:flutter/foundation.dart';

import 'hours_draft.dart';

// API-40.10's checks, repeated before a save (UX SCR-MP-04 Hours; PO AC-m2.5). The API still
// decides: this is BranchHoursRules in Dart, so its answers and the API's are the same.

const _minutesPerDay = 24 * 60;
const _minutesPerWeek = daysPerWeek * _minutesPerDay;

/// Where a range is: its kind, its ISO day and its place in the day (0 for an "Open 24 hours" day).
typedef RangeKey = ({String kind, int dayOfWeek, int index});

/// Why a range can't be saved.
@immutable
sealed class RangeProblem {
  const RangeProblem();
}

final class IncompleteRange extends RangeProblem {
  const IncompleteRange();
}

final class SameTimes extends RangeProblem {
  const SameTimes();
}

/// The range overlaps [other], an earlier one of its kind on [otherDay], which may be the day
/// before (an overnight range) or Sunday, for a Monday.
final class OverlapsRange extends RangeProblem {
  const OverlapsRange(this.otherDay, this.other);

  final int otherDay;
  final TimeRange other;
}

/// The API refused it for a reason the phone doesn't check (API-40.10 `errors[]`).
final class RefusedRange extends RangeProblem {
  const RefusedRange();
}

/// Every range of [draft] that can't be saved. A range is reported once: its own problem first,
/// then its overlap with an earlier range of its kind, as the API reports them.
Map<RangeKey, RangeProblem> problemsOf(HoursDraft draft) => {
  for (final kind in draft.kinds.keys) ..._problemsOfKind(_rangesOf(draft, kind)),
};

/// The API's `regular[i]` refusals, on the ranges [draft] sent in that order.
Map<RangeKey, RangeProblem> refusalsOf(HoursDraft draft, List<String> fields) {
  final keys = [
    for (final kind in draft.kinds.keys)
      for (final (key, _) in _rangesOf(draft, kind)) key,
  ];
  return {
    for (final field in fields)
      if (_sentIndexOf(field) case final index? when index < keys.length)
        keys[index]: const RefusedRange(),
  };
}

/// [kind]'s ranges in the order a save sends them: Monday first, each day's in its order.
List<(RangeKey, TimeRange)> _rangesOf(HoursDraft draft, String kind) => [
  for (final day in weekDays)
    for (final (index, range) in draft.daysOf(kind)[day - 1].effectiveRanges.indexed)
      ((kind: kind, dayOfWeek: day, index: index), range),
];

Map<RangeKey, RangeProblem> _problemsOfKind(List<(RangeKey, TimeRange)> ranges) {
  final problems = <RangeKey, RangeProblem>{};
  final checked = <(RangeKey, TimeRange, (int, int))>[];
  for (final (key, range) in ranges) {
    final span = _spanOf(key.dayOfWeek, range);
    if (span == null) {
      problems[key] = range.isComplete ? const SameTimes() : const IncompleteRange();
      continue;
    }
    final earlier = checked.where((other) => _overlaps(other.$3, span)).firstOrNull;
    if (earlier != null) problems[key] = OverlapsRange(earlier.$1.dayOfWeek, earlier.$2);
    checked.add((key, range, span));
  }
  return problems;
}

/// The range's minutes on the week, from Monday's midnight; null when it is incomplete or opens
/// and closes at the same time. A close before the open is the next day's (03 §3.2).
(int, int)? _spanOf(int dayOfWeek, TimeRange range) {
  final (opens, closes) = (_minutesOf(range.opensAt), _minutesOf(range.closesAt));
  if (opens == null || closes == null || opens == closes) return null;
  final dayStart = (dayOfWeek - 1) * _minutesPerDay;
  return (dayStart + opens, dayStart + closes + (closes > opens ? 0 : _minutesPerDay));
}

final _sentField = RegExp(r'^regular\[(\d+)\]$');

int? _sentIndexOf(String field) => switch (_sentField.firstMatch(field)) {
  final match? => int.parse(match.group(1)!),
  null => null,
};

int? _minutesOf(String? time) => switch (time) {
  null => null,
  _ => int.parse(time.substring(0, 2)) * 60 + int.parse(time.substring(3, 5)),
};

/// Touching ranges (one closes as the next opens) don't overlap; a range past Sunday's midnight
/// goes on from Monday's.
bool _overlaps((int, int) first, (int, int) second) =>
    _partsOf(first)
        .any((part) => _partsOf(second).any((other) => part.$1 < other.$2 && other.$1 < part.$2));

List<(int, int)> _partsOf((int, int) range) => range.$2 <= _minutesPerWeek
    ? [range]
    : [(range.$1, _minutesPerWeek), (0, range.$2 - _minutesPerWeek)];
