import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart';
import 'hours_checks.dart';
import 'hours_draft.dart';
import 'hours_editor_text.dart';

/// Text this many times its size or more gets the choice as a vertical list (UX SCR-MP-04: at
/// 200 % the three segments don't fit side by side).
const _largeTextScale = 1.5;

/// Where a picker opens on a range with no time yet.
const _firstPick = TimeOfDay(hour: 9, minute: 0);

/// Picks a time; the app's is `showTimePicker`, which offers its text-input mode (UX M6).
typedef TimePick = Future<TimeOfDay?> Function(BuildContext context, TimeOfDay initial);

final timePickProvider = Provider<TimePick>(
  (ref) =>
      (context, initial) => showTimePicker(context: context, initialTime: initial),
);

/// One day of one kind (UX SCR-MP-04 Hours): its name, "Closed / Set times / Open 24 hours", and
/// for set times each range with its error, Remove, and Add up to 3.
class DayCard extends StatelessWidget {
  const DayCard({
    super.key,
    required this.kind,
    required this.dayOfWeek,
    required this.day,
    required this.problems,
    required this.keyOf,
    required this.onChanged,
  });

  final String kind;
  final int dayOfWeek;
  final DayDraft day;

  /// The problems shown, by range key; only this day's are read.
  final Map<RangeKey, RangeProblem> problems;

  /// The key of a range's widget, so the error summary can scroll to it.
  final GlobalKey Function(RangeKey key) keyOf;
  final ValueChanged<DayDraft> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final name = dayName(strings.localeName, dayOfWeek);
    final allDayKey = (kind: kind, dayOfWeek: dayOfWeek, index: 0);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Semantics(
              header: true,
              child: Text(name, style: Theme.of(context).textTheme.titleSmall),
            ),
            _ChoicePicker(day: day, onChanged: onChanged),
            if (day.choice == DayChoice.allDay && problems[allDayKey] != null)
              ProblemText(
                key: keyOf(allDayKey),
                text: problemTextOf(strings, allDayKey, problems[allDayKey]!),
              ),
            if (day.choice == DayChoice.setTimes) ..._ranges(strings, name),
          ],
        ),
      ),
    );
  }

  List<Widget> _ranges(AppLocalizations strings, String name) {
    final isFull = day.ranges.length >= maxRangesPerDay;
    return [
      for (final (index, range) in day.ranges.indexed) _rangeRow(name, index, range),
      TextButton.icon(
        onPressed: isFull ? null : () => onChanged(day.withAddedRange()),
        icon: const Icon(Icons.add),
        label: Text(strings.mpHoursAdd(name)),
      ),
      if (isFull) Text(strings.mpHoursMax),
    ];
  }

  Widget _rangeRow(String name, int index, TimeRange range) {
    final rangeKey = (kind: kind, dayOfWeek: dayOfWeek, index: index);
    return _RangeRow(
      key: keyOf(rangeKey),
      dayName: name,
      number: index + 1,
      range: range,
      problem: problems[rangeKey],
      problemKey: rangeKey,
      onChanged: (changed) => onChanged(day.withRange(index, changed)),
      onRemove: () => onChanged(day.withoutRange(index)),
    );
  }
}

class _ChoicePicker extends StatelessWidget {
  const _ChoicePicker({required this.day, required this.onChanged});

  final DayDraft day;
  final ValueChanged<DayDraft> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final labels = {
      DayChoice.closed: strings.mpHoursDayClosed,
      DayChoice.setTimes: strings.mpHoursDaySetTimes,
      DayChoice.allDay: strings.hoursAllDay,
    };
    void choose(DayChoice? choice) => onChanged(day.choose(choice!));
    if (MediaQuery.textScalerOf(context).scale(1) >= _largeTextScale) {
      return RadioGroup<DayChoice>(
        groupValue: day.choice,
        onChanged: choose,
        child: Column(
          children: [
            for (final MapEntry(key: choice, value: label) in labels.entries)
              RadioListTile<DayChoice>(value: choice, title: Text(label)),
          ],
        ),
      );
    }
    return SegmentedButton<DayChoice>(
      showSelectedIcon: false,
      segments: [
        for (final MapEntry(key: choice, value: label) in labels.entries)
          ButtonSegment(value: choice, label: Text(label)),
      ],
      selected: {day.choice},
      onSelectionChanged: (chosen) => choose(chosen.single),
    );
  }
}

/// "Opens" and "Closes" as 48 dp buttons, "Midnight" for a close at 24:00, Remove, the overnight
/// echo and the range's error. TalkBack reads it as one: "Monday, time range 1: 9:00 AM – 1:00 PM".
class _RangeRow extends ConsumerWidget {
  const _RangeRow({
    super.key,
    required this.dayName,
    required this.number,
    required this.range,
    required this.problem,
    required this.problemKey,
    required this.onChanged,
    required this.onRemove,
  });

  final String dayName;
  final int number;
  final TimeRange range;
  final RangeProblem? problem;
  final RangeKey problemKey;
  final ValueChanged<TimeRange> onChanged;
  final VoidCallback onRemove;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final (opensAt, closesAt) = (range.opensAt, range.closesAt);
    final from = opensAt == null ? '' : timeTextOf(strings, opensAt);
    final to = closesAt == null ? '' : timeTextOf(strings, closesAt);
    final echo = range.isComplete ? rangeTextOf(strings, range) : null;
    final problemText = switch (problem) {
      final RangeProblem problem => problemTextOf(strings, problemKey, problem),
      null => null,
    };
    return Semantics(
      container: true,
      label: [strings.mpHoursRange(dayName, number), ?echo, ?problemText].join(': '),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Wrap(
            spacing: 8,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              LabelledValueButton(
                label: strings.mpHoursOpens,
                value: from,
                onPressed: () => _pick(
                  context,
                  ref,
                  opensAt,
                  (time) => TimeRange(opensAt: time, closesAt: closesAt),
                ),
              ),
              LabelledValueButton(
                label: strings.mpHoursCloses,
                value: to,
                onPressed: () => _pick(
                  context,
                  ref,
                  closesAt,
                  (time) => TimeRange(opensAt: opensAt, closesAt: time),
                ),
              ),
              FilterChip(
                label: Text(strings.mpHoursMidnight),
                selected: closesAt == midnightClose,
                onSelected: (isMidnight) => onChanged(
                  TimeRange(opensAt: opensAt, closesAt: isMidnight ? midnightClose : null),
                ),
              ),
              IconButton(
                tooltip: strings.mpHoursRemove(dayName, from, to),
                icon: const Icon(Icons.delete_outline),
                onPressed: onRemove,
              ),
            ],
          ),
          if (echo != null && isOvernight(range)) ExcludeSemantics(child: Text(echo)),
          if (problemText != null) ExcludeSemantics(child: ProblemText(text: problemText)),
        ],
      ),
    );
  }

  Future<void> _pick(
    BuildContext context,
    WidgetRef ref,
    String? current,
    TimeRange Function(String time) rangeWith,
  ) async {
    final picked = await pickTimeText(context, ref, current);
    if (picked == null) return;
    onChanged(rangeWith(picked));
  }
}

/// A time picked from [current], or from 9:00 when there is none yet, as "HH:mm"; null when the
/// picker is cancelled.
Future<String?> pickTimeText(BuildContext context, WidgetRef ref, String? current) async {
  final initial = current == null || current == midnightClose ? _firstPick : _timeOf(current);
  final picked = await ref.read(timePickProvider)(context, initial);
  return picked == null ? null : _textOf(picked);
}

/// A 48 dp button with its label, and its value (a time, a date) once there is one.
class LabelledValueButton extends StatelessWidget {
  const LabelledValueButton({
    super.key,
    required this.label,
    required this.value,
    required this.onPressed,
  });

  final String label;
  final String value;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) => OutlinedButton(
    style: OutlinedButton.styleFrom(minimumSize: const Size(96, 48)),
    onPressed: onPressed,
    child: Text(value.isEmpty ? label : '$label $value'),
  );
}

/// A field's error, in the error colour.
class ProblemText extends StatelessWidget {
  const ProblemText({super.key, required this.text});

  final String text;

  @override
  Widget build(BuildContext context) =>
      Text(text, style: TextStyle(color: Theme.of(context).colorScheme.error));
}

TimeOfDay _timeOf(String time) =>
    TimeOfDay(hour: int.parse(time.substring(0, 2)), minute: int.parse(time.substring(3, 5)));

String _textOf(TimeOfDay time) =>
    '${time.hour.toString().padLeft(2, '0')}:${time.minute.toString().padLeft(2, '0')}';
