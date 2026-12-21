import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/provider_models.dart';
import 'package:itsnearby/features/provider/hours/hours_draft.dart';

// The weekly hours as the editor holds them (ST-054 m2b; UX M6; PO AC-m2.4, AC-m2.5).

WeeklyInterval _interval(int day, String opensAt, String closesAt, {String kind = openingKind}) =>
    WeeklyInterval(scheduleKind: kind, dayOfWeek: day, opensAt: opensAt, closesAt: closesAt);

List<(String, int, String, String)> _sent(HoursDraft draft) => [
  for (final interval in draft.toIntervals())
    (interval.scheduleKind, interval.dayOfWeek, interval.opensAt, interval.closesAt),
];

void main() {
  test('a read: opening hours always, other kinds only when the branch has them', () {
    expect(HoursDraft.of(const []).kinds.keys, [openingKind]);
    expect(HoursDraft.of([_interval(3, '08:00', '10:00', kind: emergencyKind)]).kinds.keys, [
      openingKind,
      emergencyKind,
    ]);
    expect(HoursDraft.of([_interval(3, '08:00', '10:00', kind: serviceKind)]).kinds.keys, [
      openingKind,
      serviceKind,
    ]);
  });

  test(
    'a day: no interval is closed, 00:00–24:00 alone is open all day, else set times (UX M6)',
    () {
      final draft = HoursDraft.of([
        _interval(1, '00:00', '24:00'),
        _interval(2, '00:00', '24:00'),
        _interval(2, '00:00', '23:00'),
        _interval(3, '09:00', '13:00'),
        _interval(3, '14:00', '18:00'),
        _interval(4, '00:00', '23:00'),
      ]);
      final days = draft.daysOf(openingKind);

      expect(days[0].choice, DayChoice.allDay);
      expect(days[1].choice, DayChoice.setTimes, reason: 'two ranges are not one all-day range');
      expect(days[2].ranges, const [
        TimeRange(opensAt: '09:00', closesAt: '13:00'),
        TimeRange(opensAt: '14:00', closesAt: '18:00'),
      ]);
      expect(days[3].choice, DayChoice.setTimes, reason: 'it closes at 23:00, not midnight');
      expect(days[4].choice, DayChoice.closed);
    },
  );

  test('what a save sends: closed sends nothing, all day 00:00–24:00, set times each range', () {
    final draft = HoursDraft.of(const [])
        .withDay(openingKind, 1, DayDraft.closed.choose(DayChoice.allDay))
        .withDay(
          openingKind,
          2,
          const DayDraft(
            choice: DayChoice.setTimes,
            ranges: [TimeRange(opensAt: '21:00', closesAt: '02:00')],
          ),
        );

    expect(_sent(draft), [(openingKind, 1, '00:00', '24:00'), (openingKind, 2, '21:00', '02:00')]);
  });

  test(
    '"Set times" gives a closed day an empty range, and its ranges come back after a switch',
    () {
      final opened = DayDraft.closed.choose(DayChoice.setTimes);
      expect(opened.ranges, const [TimeRange()]);

      const typed = DayDraft(
        choice: DayChoice.setTimes,
        ranges: [TimeRange(opensAt: '09:00', closesAt: '13:00')],
      );
      final closedAgain = typed.choose(DayChoice.closed);
      expect(closedAgain.effectiveRanges, isEmpty);
      expect(closedAgain.choose(DayChoice.setTimes).ranges, typed.ranges);
    },
  );

  test('ranges are edited, added and removed; removing the last one closes the day', () {
    final day = DayDraft.closed
        .choose(DayChoice.setTimes)
        .withRange(0, const TimeRange(opensAt: '09:00', closesAt: '13:00'))
        .withAddedRange();

    expect(day.ranges, const [TimeRange(opensAt: '09:00', closesAt: '13:00'), TimeRange()]);
    expect(day.withoutRange(1).choice, DayChoice.setTimes);
    expect(day.withoutRange(1).withoutRange(0).choice, DayChoice.closed);
  });

  test("copying puts Monday's day on the days named, and on no other", () {
    final monday = DayDraft.closed.choose(DayChoice.allDay);
    final draft = HoursDraft.of([_interval(6, '10:00', '12:00')]).withDay(openingKind, 1, monday);

    final weekdays = draft.withMondayCopiedTo(openingKind, CopyTarget.weekdays);
    expect(
      [for (final day in weekdays.daysOf(openingKind)) day.choice],
      [
        DayChoice.allDay,
        DayChoice.allDay,
        DayChoice.allDay,
        DayChoice.allDay,
        DayChoice.allDay,
        DayChoice.setTimes,
        DayChoice.closed,
      ],
    );
    final everyDay = draft.withMondayCopiedTo(openingKind, CopyTarget.everyDay);
    expect(everyDay.daysOf(openingKind).every((day) => day == monday), isTrue);
  });

  test('a kind is added closed, removed, or taken from another draft', () {
    final read = HoursDraft.of([_interval(1, '08:00', '10:00', kind: emergencyKind)]);
    final added = HoursDraft.of(const []).withKind(emergencyKind);

    expect(added.daysOf(emergencyKind).every((day) => day == DayDraft.closed), isTrue);
    expect(_sent(added), isEmpty);
    expect(read.withoutKind(emergencyKind).kinds.keys, [openingKind]);
    expect(_sent(added.withKindOf(read, emergencyKind)), [(emergencyKind, 1, '08:00', '10:00')]);
    expect(read.withKindOf(HoursDraft.of(const []), emergencyKind).kinds.keys, [
      openingKind,
    ], reason: 'the other draft has no such kind: it goes');
  });

  test('the kinds keep their order whatever is edited first', () {
    final draft = HoursDraft.of(const []).withKind(emergencyKind).withKind(serviceKind);

    expect(draft.kinds.keys, editedKinds);
  });

  test('drafts are equal when they would save the same, whatever is kept for a switch back', () {
    const typed = DayDraft(
      choice: DayChoice.closed,
      ranges: [TimeRange(opensAt: '09:00', closesAt: '13:00')],
    );
    final empty = HoursDraft.of(const []);
    final kept = empty.withDay(openingKind, 1, typed);

    expect(kept, empty);
    expect(kept.hashCode, empty.hashCode);
    expect(kept.isKindEqual(empty, openingKind), isTrue);
    expect(empty.withDay(openingKind, 1, typed.choose(DayChoice.setTimes)), isNot(empty));
    expect(empty.withKind(emergencyKind), empty, reason: 'a week closed saves as none');
    expect(
      empty
          .withKind(emergencyKind)
          .withDay(emergencyKind, 1, DayDraft.closed.choose(DayChoice.allDay)),
      isNot(empty),
    );
    expect(typed == typed.choose(DayChoice.closed), isTrue);
    expect(typed.hashCode, DayDraft.closed.hashCode);
    expect(const TimeRange(opensAt: '09:00').hashCode, const TimeRange(opensAt: '09:00').hashCode);
    expect(const TimeRange(opensAt: '09:00'), isNot(const TimeRange(closesAt: '09:00')));
    expect(empty == Object(), isFalse);
    expect(typed == Object(), isFalse);
  });
}
