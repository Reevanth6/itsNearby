import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_text.dart';
import 'day_card.dart';
import 'hours_checks.dart';
import 'hours_draft.dart';
import 'hours_editor_text.dart';

// The parts of the hours editor around the day cards (UX SCR-MP-04 Hours, Q6 and the Common
// table's 412 row).

/// One kind's header, its hint, the two copy buttons and its seven days.
class KindSection extends StatelessWidget {
  const KindSection({
    super.key,
    required this.kind,
    required this.days,
    required this.problems,
    required this.keyOf,
    required this.onDayChanged,
    required this.onCopy,
  });

  final String kind;
  final List<DayDraft> days;
  final Map<RangeKey, RangeProblem> problems;
  final GlobalKey Function(RangeKey key) keyOf;
  final void Function(int dayOfWeek, DayDraft day) onDayChanged;
  final ValueChanged<CopyTarget> onCopy;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsets.only(top: 16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Semantics(
            header: true,
            child: Text(kindTitleOf(strings, kind), style: Theme.of(context).textTheme.titleMedium),
          ),
          if (kind == emergencyKind) Text(strings.mpHoursEmergencyHint),
          TextButton(
            onPressed: () => onCopy(CopyTarget.weekdays),
            child: Text(strings.mpHoursCopyWeekdays),
          ),
          TextButton(
            onPressed: () => onCopy(CopyTarget.everyDay),
            child: Text(strings.mpHoursCopyAll),
          ),
          for (final day in weekDays)
            DayCard(
              kind: kind,
              dayOfWeek: day,
              day: days[day - 1],
              problems: problems,
              keyOf: keyOf,
              onChanged: (changed) => onDayChanged(day, changed),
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
  Widget build(BuildContext context) => SwitchListTile(
    contentPadding: EdgeInsets.zero,
    title: Text(AppLocalizations.of(context).mpHoursEmergency),
    value: hasEmergency,
    onChanged: onChanged,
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

/// The sticky Save, the result line above it, and offline, why it is off (UX Q6).
class SaveBar extends StatelessWidget {
  const SaveBar({super.key, required this.result, required this.isOffline, required this.onSave});

  final String result;
  final bool isOffline;
  final VoidCallback? onSave;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Semantics(container: true, liveRegion: true, child: Text(result)),
            FilledButton(
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
              onPressed: onSave,
              child: Text(strings.mpCommonSave),
            ),
            if (isOffline) Text(strings.mpCommonNeedsConnection),
          ],
        ),
      ),
    );
  }
}

/// A schedule read that failed: why, and Try again.
class LoadFailed extends StatelessWidget {
  const LoadFailed({super.key, required this.problem, required this.onRetry, this.noAccessText});

  final Object? problem;
  final VoidCallback onRetry;

  /// What a 403 or 404 says, when the screen's thing isn't a branch (a claim).
  final String? noAccessText;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final problem = this.problem;
    return Center(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(
            problem is ApiProblem && isNoAccess(problem)
                ? noAccessText ?? strings.mpCommonNoAccess
                : strings.mpCommonLoadFailed,
          ),
          TextButton(onPressed: onRetry, child: Text(strings.tryAgain)),
        ],
      ),
    );
  }
}
