import 'package:flutter/foundation.dart';

import '../../../core/provider/provider_models.dart';

// The weekly hours as the editor holds them (ST-054 m2b; UX SCR-MP-04 Hours, M6): per kind, per
// day, a choice and its ranges. Immutable: each edit gives a new draft, so Undo keeps the old one.

const openingKind = 'OPENING';
const serviceKind = 'SERVICE';
const emergencyKind = 'EMERGENCY';

/// The kinds the editor knows, in the order it shows them (API-40.10).
const editedKinds = [openingKind, serviceKind, emergencyKind];

const midnightClose = '24:00';
const _allDayOpens = '00:00';
const daysPerWeek = 7;

/// 01 §4.6: at most this many ranges a day, for each kind.
const maxRangesPerDay = 3;

/// ISO days, Monday first.
const weekDays = [1, 2, 3, 4, 5, 6, 7];

/// Where Monday's hours are copied (UX SCR-MP-04): "Copy Monday's hours to Tuesday–Friday" or
/// "…to every day".
enum CopyTarget {
  weekdays([2, 3, 4, 5]),
  everyDay([2, 3, 4, 5, 6, 7]);

  const CopyTarget(this.days);

  final List<int> days;
}

final _closedWeek = List<DayDraft>.unmodifiable([for (final _ in weekDays) DayDraft.closed]);

/// A day's three-way choice (UX M6).
enum DayChoice { closed, setTimes, allDay }

/// One range as typed: a time is null until it is picked. "24:00" is Midnight, as a close only.
@immutable
class TimeRange {
  const TimeRange({this.opensAt, this.closesAt});

  final String? opensAt;
  final String? closesAt;

  bool get isComplete => opensAt != null && closesAt != null;

  @override
  bool operator ==(Object other) =>
      other is TimeRange && other.opensAt == opensAt && other.closesAt == closesAt;

  @override
  int get hashCode => Object.hash(opensAt, closesAt);
}

/// A day of one kind. [ranges] are kept while another choice is made, so choosing "Set times"
/// again gives them back; only [effectiveRanges] are saved.
@immutable
class DayDraft {
  const DayDraft({required this.choice, this.ranges = const []});

  static const closed = DayDraft(choice: DayChoice.closed);

  final DayChoice choice;
  final List<TimeRange> ranges;

  /// What the day saves: none when closed, 00:00–24:00 when open all day.
  List<TimeRange> get effectiveRanges => switch (choice) {
    DayChoice.closed => const [],
    DayChoice.allDay => const [TimeRange(opensAt: _allDayOpens, closesAt: midnightClose)],
    DayChoice.setTimes => ranges,
  };

  /// [choice] made; "Set times" on a day with no range gives it an empty one to fill in.
  DayDraft choose(DayChoice choice) => DayDraft(
    choice: choice,
    ranges: choice == DayChoice.setTimes && ranges.isEmpty ? const [TimeRange()] : ranges,
  );

  DayDraft withRange(int index, TimeRange range) =>
      DayDraft(choice: choice, ranges: [...ranges]..[index] = range);

  DayDraft withAddedRange() => DayDraft(choice: choice, ranges: [...ranges, const TimeRange()]);

  /// Removing the last range closes the day, as there is nothing left to open.
  DayDraft withoutRange(int index) {
    final left = [...ranges]..removeAt(index);
    return DayDraft(choice: left.isEmpty ? DayChoice.closed : choice, ranges: left);
  }

  /// Days are compared by what they save.
  @override
  bool operator ==(Object other) =>
      other is DayDraft && listEquals(other.effectiveRanges, effectiveRanges);

  @override
  int get hashCode => Object.hashAll(effectiveRanges);
}

/// The week of every kind the branch has. The API stores no other kind (API-40.10 refuses one),
/// so the draft holds the whole schedule.
@immutable
class HoursDraft {
  const HoursDraft._(this.kinds);

  /// The draft of what the API sent: a day open 00:00–24:00 is "Open 24 hours", a day with no
  /// interval is closed. Opening hours are always shown, even when there are none.
  factory HoursDraft.of(List<WeeklyInterval> intervals) => HoursDraft._({
    for (final kind in editedKinds)
      if (kind == openingKind || intervals.any((interval) => interval.scheduleKind == kind))
        kind: [for (final day in weekDays) _dayOf(intervals, kind, day)],
  });

  /// Each kind's seven days, Monday first, in the order of [editedKinds].
  final Map<String, List<DayDraft>> kinds;

  List<DayDraft> daysOf(String kind) => kinds[kind]!;

  HoursDraft withDay(String kind, int dayOfWeek, DayDraft day) =>
      _withKind(kind, [...daysOf(kind)]..[dayOfWeek - 1] = day);

  /// The kind added with every day closed (02 SCR-MP-04: the emergency hours toggle).
  HoursDraft withKind(String kind) => _withKind(kind, _closedWeek);

  /// The kind removed: a save deletes its intervals (the emergency hours switched off).
  HoursDraft withoutKind(String kind) => HoursDraft._({...kinds}..remove(kind));

  /// Monday's day of [kind] on each day of [target] (UX SCR-MP-04 copying).
  HoursDraft withMondayCopiedTo(String kind, CopyTarget target) {
    final days = target.days;
    final monday = daysOf(kind).first;
    return _withKind(kind, [
      for (final day in weekDays) days.contains(day) ? monday : daysOf(kind)[day - 1],
    ]);
  }

  /// [kind] as [other] has it: a re-read after a 412 brings in what the user didn't edit.
  HoursDraft withKindOf(HoursDraft other, String kind) => switch (other.kinds[kind]) {
    final List<DayDraft> days => _withKind(kind, days),
    null => withoutKind(kind),
  };

  /// Whether [kind] saves the same in both: a kind with every day closed saves as none.
  bool isKindEqual(HoursDraft other, String kind) =>
      listEquals(_savedDaysOf(kind), other._savedDaysOf(kind));

  List<DayDraft> _savedDaysOf(String kind) => kinds[kind] ?? _closedWeek;

  /// What API-40.10 is sent: every kind, the ones not edited as read (PO AC-m2.4).
  List<WeeklyInterval> toIntervals() => [
    for (final MapEntry(key: kind, value: days) in kinds.entries)
      for (final day in weekDays)
        for (final range in days[day - 1].effectiveRanges)
          WeeklyInterval(
            scheduleKind: kind,
            dayOfWeek: day,
            opensAt: range.opensAt!,
            closesAt: range.closesAt!,
          ),
  ];

  HoursDraft _withKind(String kind, List<DayDraft> days) =>
      HoursDraft._({for (final known in editedKinds) known: ?_daysFor(known, kind, days)});

  List<DayDraft>? _daysFor(String known, String kind, List<DayDraft> days) =>
      known == kind ? days : kinds[known];

  @override
  bool operator ==(Object other) =>
      other is HoursDraft && editedKinds.every((kind) => isKindEqual(other, kind));

  @override
  int get hashCode => Object.hashAll([for (final kind in editedKinds) ..._savedDaysOf(kind)]);
}

DayDraft _dayOf(List<WeeklyInterval> intervals, String kind, int dayOfWeek) {
  final ranges = [
    for (final interval in intervals)
      if (interval.scheduleKind == kind && interval.dayOfWeek == dayOfWeek)
        TimeRange(opensAt: interval.opensAt, closesAt: interval.closesAt),
  ];
  if (ranges.isEmpty) return DayDraft.closed;
  final isAllDay =
      ranges.length == 1 &&
      ranges.single.opensAt == _allDayOpens &&
      ranges.single.closesAt == midnightClose;
  return DayDraft(
    choice: isAllDay ? DayChoice.allDay : DayChoice.setTimes,
    ranges: isAllDay ? const [] : ranges,
  );
}
