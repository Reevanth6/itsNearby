import 'package:material_ui/material_ui.dart';

import '../../../core/look/segments.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart';
import 'hours_checks.dart';
import 'hours_draft.dart';
import 'hours_editor_text.dart';
import 'time_buttons.dart';

/// One day of one kind (UX SCR-MP-04 Hours; ST-097), a part of its kind's card: its name, "Closed /
/// Set times / Open 24 hours", and for set times each range, its error, and Add up to 3.
class DaySection extends StatelessWidget {
  const DaySection({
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
    return Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: 8,
        children: [
          Semantics(header: true, child: Text(name, style: Theme.of(context).textTheme.titleSmall)),
          Segments<DayChoice>(
            labels: {
              DayChoice.closed: strings.mpHoursDayClosed,
              DayChoice.setTimes: strings.mpHoursDaySetTimes,
              DayChoice.allDay: strings.hoursAllDay,
            },
            chosen: day.choice,
            onChosen: (choice) => onChanged(day.choose(choice)),
          ),
          if (day.choice == DayChoice.allDay && problems[allDayKey] != null)
            ProblemText(
              key: keyOf(allDayKey),
              text: problemTextOf(strings, allDayKey, problems[allDayKey]!),
            ),
          if (day.choice == DayChoice.setTimes) ...[
            for (final (index, range) in day.ranges.indexed) _rangeRow(name, index, range),
            if (day.ranges.length >= maxRangesPerDay) Text(strings.mpHoursMax),
          ],
        ],
      ),
    );
  }

  Widget _rangeRow(String name, int index, TimeRange range) {
    final rangeKey = (kind: kind, dayOfWeek: dayOfWeek, index: index);
    final isLast = index == day.ranges.length - 1;
    return _RangeRow(
      key: keyOf(rangeKey),
      dayName: name,
      number: index + 1,
      range: range,
      problem: problems[rangeKey],
      problemKey: rangeKey,
      onChanged: (changed) => onChanged(day.withRange(index, changed)),
      onAdd: isLast && day.ranges.length < maxRangesPerDay
          ? () => onChanged(day.withAddedRange())
          : null,
      // A day's only range goes with "Closed".
      onRemove: day.ranges.length > 1 ? () => onChanged(day.withoutRange(index)) : null,
    );
  }
}

/// "Opens" and "Closes", then its links: "Add hours", "Open until midnight" and, of several,
/// Remove; the overnight echo and the range's error. TalkBack reads it as one: "Monday, time range
/// 1: 9:00 AM – 1:00 PM".
class _RangeRow extends StatelessWidget {
  const _RangeRow({
    super.key,
    required this.dayName,
    required this.number,
    required this.range,
    required this.problem,
    required this.problemKey,
    required this.onChanged,
    required this.onAdd,
    required this.onRemove,
  });

  final String dayName;
  final int number;
  final TimeRange range;
  final RangeProblem? problem;
  final RangeKey problemKey;
  final ValueChanged<TimeRange> onChanged;
  final VoidCallback? onAdd;
  final VoidCallback? onRemove;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final echo = range.isComplete ? rangeTextOf(strings, range) : null;
    final problemText = switch (problem) {
      final RangeProblem problem => problemTextOf(strings, problemKey, problem),
      null => null,
    };
    return Semantics(
      container: true,
      label: [strings.mpHoursRange(dayName, number), ?echo, ?problemText].join(': '),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TimeButtons(range: range, onChanged: onChanged),
          if (echo != null && isOvernight(range)) ExcludeSemantics(child: Text(echo)),
          if (problemText != null) ExcludeSemantics(child: ProblemText(text: problemText)),
          _links(strings),
        ],
      ),
    );
  }

  Widget _links(AppLocalizations strings) {
    String textOf(String? time) => time == null ? '' : timeTextOf(strings, time);
    return Wrap(
      spacing: 20,
      crossAxisAlignment: WrapCrossAlignment.center,
      children: [
        if (onAdd != null)
          TextButton(
            style: startLinkStyle,
            onPressed: onAdd,
            child: Text(
              '+ ${strings.mpHoursAddShort}',
              semanticsLabel: strings.mpHoursAdd(dayName),
            ),
          ),
        if (range.closesAt != midnightClose) UntilMidnightLink(range: range, onChanged: onChanged),
        if (onRemove != null)
          IconButton(
            tooltip: strings.mpHoursRemove(dayName, textOf(range.opensAt), textOf(range.closesAt)),
            icon: const Icon(Icons.delete_outline),
            onPressed: onRemove,
          ),
      ],
    );
  }
}

/// A field's error, in the error colour.
class ProblemText extends StatelessWidget {
  const ProblemText({super.key, required this.text});

  final String text;

  @override
  Widget build(BuildContext context) =>
      Text(text, style: TextStyle(color: Theme.of(context).colorScheme.error));
}
