import 'package:material_ui/material_ui.dart';

import '../../../core/look/info_card.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'day_section.dart';
import 'hours_checks.dart';
import 'hours_draft.dart';
import 'hours_editor_text.dart';

// The parts of the hours editor around the day cards (UX SCR-MP-04 Hours, Q6 and the Common
// table's 412 row).

/// One kind's header, its hint, the two copy buttons and its seven days in one card.
class KindSection extends StatelessWidget {
  const KindSection({
    super.key,
    required this.kind,
    required this.hasTitle,
    required this.days,
    required this.problems,
    required this.keyOf,
    required this.onDayChanged,
    required this.onCopy,
  });

  final String kind;
  final bool hasTitle;
  final List<DayDraft> days;
  final Map<RangeKey, RangeProblem> problems;
  final GlobalKey Function(RangeKey key) keyOf;
  final void Function(int dayOfWeek, DayDraft day) onDayChanged;
  final ValueChanged<CopyTarget> onCopy;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    Widget copyPill(String label, CopyTarget target) => OutlinedButton(
      style: OutlinedButton.styleFrom(
        minimumSize: const Size(48, 48),
        padding: const EdgeInsets.symmetric(horizontal: 8),
        shape: const StadiumBorder(),
        textStyle: Theme.of(context).textTheme.labelMedium,
      ),
      onPressed: () => onCopy(target),
      child: Text(label, textAlign: TextAlign.center),
    );
    return Padding(
      padding: const EdgeInsets.only(top: 12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (hasTitle)
            Semantics(
              header: true,
              child: Text(
                kindTitleOf(strings, kind),
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
          if (kind == emergencyKind) Text(strings.mpHoursEmergencyHint),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              copyPill(strings.mpHoursCopyWeekdays, CopyTarget.weekdays),
              copyPill(strings.mpHoursCopyAll, CopyTarget.everyDay),
            ],
          ),
          RowsCard(
            margin: const EdgeInsets.only(top: 8),
            rows: [
              for (final day in weekDays)
                DaySection(
                  kind: kind,
                  dayOfWeek: day,
                  day: days[day - 1],
                  problems: problems,
                  keyOf: keyOf,
                  onChanged: (changed) => onDayChanged(day, changed),
                ),
            ],
          ),
        ],
      ),
    );
  }
}

/// 02 SCR-MP-04's emergency availability switch: on adds the section with every day closed, off
/// removes it, and a save then deletes its hours (PO AC-m2.4).
class EmergencySwitch extends StatelessWidget {
  const EmergencySwitch({super.key, required this.hasEmergency, required this.onChanged});

  final bool hasEmergency;
  final ValueChanged<bool> onChanged;

  @override
  Widget build(BuildContext context) => RowsCard(
    rows: [
      SwitchListTile(
        title: Text(AppLocalizations.of(context).mpHoursEmergency),
        value: hasEmergency,
        onChanged: onChanged,
      ),
    ],
  );
}

/// The Common table's 412 row: the edits stay, and "Reload the latest" says it drops them.
class ConflictBanner extends StatelessWidget {
  const ConflictBanner({super.key, required this.onReload});

  final VoidCallback onReload;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Semantics(
      container: true,
      liveRegion: true,
      child: Card(
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(strings.mpCommonChangedElsewhere),
              TextButton(onPressed: onReload, child: Text(strings.mpCommonReloadLatest)),
            ],
          ),
        ),
      ),
    );
  }
}

/// "Your changes weren't saved. Fix 2 fields:", which takes focus, with a link to each range.
class HoursErrorSummary extends StatelessWidget {
  const HoursErrorSummary({
    super.key,
    required this.focusNode,
    required this.problems,
    required this.onOpen,
  });

  final FocusNode focusNode;
  final Map<RangeKey, RangeProblem> problems;
  final ValueChanged<RangeKey> onOpen;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Focus(
      focusNode: focusNode,
      child: Card(
        color: Theme.of(context).colorScheme.errorContainer,
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Semantics(liveRegion: true, child: Text(strings.mpHoursErrSummary(problems.length))),
              for (final key in problems.keys)
                TextButton(onPressed: () => onOpen(key), child: Text(rangeNameOf(strings, key))),
            ],
          ),
        ),
      ),
    );
  }
}
