import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/provider/hours/hours_checks.dart';
import 'package:itsnearby/features/provider/hours/hours_draft.dart';

// The checks before a save, as API-40.10's BranchHoursRules (UX SCR-MP-04; PO AC-m2.5).

HoursDraft _draftOf(List<(int, String?, String?)> ranges, {String kind = openingKind}) {
  var draft = HoursDraft.of(const []);
  if (kind != openingKind) draft = draft.withKind(kind);
  for (final day in weekDays) {
    final ofDay = [
      for (final (dayOfWeek, opensAt, closesAt) in ranges)
        if (dayOfWeek == day) TimeRange(opensAt: opensAt, closesAt: closesAt),
    ];
    if (ofDay.isNotEmpty) {
      draft = draft.withDay(kind, day, DayDraft(choice: DayChoice.setTimes, ranges: ofDay));
    }
  }
  return draft;
}

RangeKey _key(int dayOfWeek, int index, {String kind = openingKind}) =>
    (kind: kind, dayOfWeek: dayOfWeek, index: index);

void main() {
  test('ranges that are fine have no problem; touching ranges do not overlap', () {
    final draft = _draftOf([
      (1, '09:00', '13:00'),
      (1, '13:00', '18:00'),
      (2, '21:00', '02:00'),
      (3, '02:00', '06:00'),
    ]);

    expect(problemsOf(draft), isEmpty);
  });

  test('a range missing a time is incomplete; one opening as it closes is refused', () {
    final problems = problemsOf(
      _draftOf([(1, '09:00', null), (2, null, '10:00'), (3, '10:00', '10:00')]),
    );

    expect(problems[_key(1, 0)], isA<IncompleteRange>());
    expect(problems[_key(2, 0)], isA<IncompleteRange>());
    expect(problems[_key(3, 0)], isA<SameTimes>());
  });

  test('00:00 to midnight is a whole day, not the same time', () {
    expect(problemsOf(_draftOf([(1, '00:00', '24:00')])), isEmpty);
  });

  test('an overlap is the later range, naming the earlier one', () {
    final problems = problemsOf(_draftOf([(1, '09:00', '13:00'), (1, '12:00', '15:00')]));

    expect(problems.keys, [_key(1, 1)]);
    final overlap = problems[_key(1, 1)]! as OverlapsRange;
    expect(
      (overlap.otherDay, overlap.other),
      (1, const TimeRange(opensAt: '09:00', closesAt: '13:00')),
    );
  });

  test("an overnight range is checked against the next day's morning", () {
    final problems = problemsOf(_draftOf([(1, '21:00', '03:00'), (2, '02:00', '06:00')]));

    expect((problems[_key(2, 0)]! as OverlapsRange).otherDay, 1);
  });

  test("Sunday's overnight range is checked against Monday morning", () {
    final problems = problemsOf(_draftOf([(1, '01:00', '06:00'), (7, '22:00', '02:00')]));

    expect(problems.keys, [_key(7, 0)]);
    expect((problems[_key(7, 0)]! as OverlapsRange).otherDay, 1);
  });

  test('a Sunday night that ends as Monday opens does not overlap it', () {
    expect(problemsOf(_draftOf([(1, '06:00', '09:00'), (7, '22:00', '06:00')])), isEmpty);
  });

  test('an all-day day overlaps an overnight range from the day before', () {
    final draft = _draftOf([(1, '21:00', '02:00')])
        .withDay(openingKind, 2, DayDraft.closed.choose(DayChoice.allDay));

    expect(problemsOf(draft)[_key(2, 0)], isA<OverlapsRange>());
  });

  test('kinds are checked apart: an opening range may overlap an emergency one', () {
    var draft = _draftOf([(1, '09:00', '13:00')]).withKind(emergencyKind);
    draft = draft.withDay(
      emergencyKind,
      1,
      const DayDraft(
        choice: DayChoice.setTimes,
        ranges: [TimeRange(opensAt: '10:00', closesAt: '12:00')],
      ),
    );

    expect(problemsOf(draft), isEmpty);
    expect(
      problemsOf(_draftOf([(1, '09:00', '13:00'), (1, '10:00', '12:00')], kind: emergencyKind))
          .keys,
      [_key(1, 1, kind: emergencyKind)],
    );
  });

  test("the API's regular[i] refusals land on the ranges in the order they were sent", () {
    var draft = _draftOf([(1, '09:00', '13:00'), (3, '10:00', '12:00')]).withKind(emergencyKind);
    draft = draft.withDay(emergencyKind, 2, DayDraft.closed.choose(DayChoice.allDay));
    expect(draft.toIntervals().map((interval) => interval.scheduleKind), [
      openingKind,
      openingKind,
      emergencyKind,
    ]);

    final refusals = refusalsOf(draft, [
      'regular[1]',
      'regular[2]',
      'regular[9]',
      'regular',
      'note',
    ]);

    expect(refusals.keys, [_key(3, 0), _key(2, 0, kind: emergencyKind)]);
    expect(refusals.values.every((problem) => problem is RefusedRange), isTrue);
  });
}
