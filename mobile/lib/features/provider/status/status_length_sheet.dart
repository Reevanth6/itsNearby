import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/rebuild_at.dart';
import '../today/today_providers.dart';
import '../today/today_rules.dart';
import '../today/today_text.dart';
import 'live_status_changes.dart';
import 'status_length.dart';
import 'status_text.dart';

/// SCR-MP-04's "For how long?" (ST-054 m2; PO AC-m2.1 to AC-m2.3; ST-097, drawing 11), a sheet over
/// Today: how long a status lasts, and "Clear status". The length chosen is kept for the next
/// status set on Today too (owner, 2027-01-01). Today opens it only where its buttons work, and
/// says what came of a change.
Future<void> showStatusLengthSheet(
  BuildContext context,
  BranchSummary branch,
  LiveStatusOptions options,
) => showModalBottomSheet<void>(
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  showDragHandle: true,
  routeSettings: const RouteSettings(name: AppScreens.liveStatus),
  builder: (_) => _StatusLengthSheet(branch: branch, options: options),
);

/// What the button sets while no status holds.
const _firstStatus = 'AVAILABLE';

class _StatusLengthSheet extends ConsumerStatefulWidget {
  const _StatusLengthSheet({required this.branch, required this.options});

  final BranchSummary branch;
  final LiveStatusOptions options;

  @override
  ConsumerState<_StatusLengthSheet> createState() => _StatusLengthSheetState();
}

class _StatusLengthSheetState extends ConsumerState<_StatusLengthSheet> {
  late final AppLifecycleListener _lifecycle;

  @override
  void initState() {
    super.initState();
    // AC-m2.3: back in the foreground, the status is read again.
    _lifecycle = AppLifecycleListener(onResume: _readAgain);
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  void _readAgain() => ref.invalidate(branchScheduleProvider(widget.branch.id));

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final schedule = ref.watch(branchScheduleProvider(widget.branch.id));
    return SafeArea(
      top: false,
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: 12,
          children: [
            Semantics(
              header: true,
              namesRoute: true,
              child: Text(strings.mpStatusHowLong, style: Theme.of(context).textTheme.titleMedium),
            ),
            switch (schedule) {
              AsyncData(:final value) => _withSchedule(value),
              AsyncError(:final error) => _LoadFailed(
                isNoAccess: error is ApiProblem && isNoAccess(error),
                onRetry: _readAgain,
              ),
              _ => const Center(child: CircularProgressIndicator()),
            },
          ],
        ),
      ),
    );
  }

  Widget _withSchedule(BranchSchedule schedule) {
    final chosen = ref.watch(chosenStatusLengthProvider(widget.branch.id));
    // Watched here, in the state's build: the builder below runs in a child's.
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    final closesAt = schedule.untilClosingEndsAt;
    return RebuildAt(
      clock: ref.watch(serverClockProvider),
      nextOf: (now) => _nextChangeOf(schedule.liveStatus, closesAt, now),
      builder: (context, now) => _LengthChoice(
        options: widget.options,
        schedule: schedule,
        length: lengthNow(chosen, widget.options, now, isOffline: isOffline),
        now: now,
        isOffline: isOffline,
        onChosen: ref.read(chosenStatusLengthProvider(widget.branch.id).notifier).choose,
        onSet: (status, length) => _setAndClose(
          (changes) => changes.tap((
            branchId: widget.branch.id,
            status: status,
            hours: length.hours,
            liveStatusTag: schedule.liveStatusTag,
            askAfterMinutes: widget.options.askAfterMinutes,
          )),
        ),
        onClear: () => _setAndClose((changes) => changes.clear(widget.branch.id)),
      ),
    );
  }

  /// Today's card says what comes of it.
  void _setAndClose(void Function(LiveStatusChangesNotifier changes) change) {
    change(ref.read(liveStatusChangesProvider.notifier));
    Navigator.pop(context);
  }

  /// The next moment the sheet changes on its own: the status ends (AC-m2.3) or the branch closes.
  static DateTime? _nextChangeOf(BranchLiveStatus? live, DateTime? closesAt, DateTime now) => [
    if (live != null && isLiveNow(live, now)) live.expiresAt,
    if (closesAt != null && closesAt.isAfter(now)) closesAt,
  ].fold(null, (first, next) => first == null || next.isBefore(first) ? next : first);
}

class _LengthChoice extends StatelessWidget {
  const _LengthChoice({
    required this.options,
    required this.schedule,
    required this.length,
    required this.now,
    required this.isOffline,
    required this.onChosen,
    required this.onSet,
    required this.onClear,
  });

  final LiveStatusOptions options;
  final BranchSchedule schedule;
  final StatusLength length;
  final DateTime now;
  final bool isOffline;
  final void Function(StatusLength length) onChosen;
  final void Function(String status, StatusLength length) onSet;
  final VoidCallback onClear;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final live = schedule.liveStatus;
    final isLive = live != null && isLiveNow(live, now);
    final status = isLive ? live.status : _firstStatus;
    final statusName = statusLabel(strings, status);
    final end = endTimeOf(strings, length.endFrom(now), now);
    final whyNotClosing = _whyNotUntilClosing(strings);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      spacing: 12,
      children: [
        Wrap(spacing: 8, children: _chips(strings, canEndAtClosing: whyNotClosing == null)),
        if (whyNotClosing != null) Text(whyNotClosing),
        Text(
          strings.mpStatusWillEnd(statusName, end),
          style: TextStyle(color: BrandColors.of(context).mutedInk),
        ),
        FilledButton(
          onPressed: () => onSet(status, length),
          child: Text(switch (length.hours) {
            final hours? => strings.mpStatusSetFor(statusName, hours),
            null => strings.mpStatusSetUntil(statusName, end),
          }, textAlign: TextAlign.center),
        ),
        if (isLive) OutlinedButton(onPressed: onClear, child: Text(strings.mpStatusClear)),
      ],
    );
  }

  List<Widget> _chips(AppLocalizations strings, {required bool canEndAtClosing}) => [
    // Shown only while the branch is open now (UX M3); offline it can't be chosen.
    if (schedule.untilClosingEndsAt case final closesAt? when closesAt.isAfter(now))
      _DurationChip(
        label: strings.mpStatusUntilClosing(endTimeOf(strings, closesAt, now)),
        isSelected: length.closesAt != null,
        onSelected: canEndAtClosing ? () => onChosen(StatusLength.untilClosing(closesAt)) : null,
      ),
    for (final hours in options.durationsHours)
      _DurationChip(
        label: strings.mpStatusLength(hours),
        semanticsLabel: lengthTextOf(strings, StatusLength.ofHours(hours), now),
        isSelected: length.hours == hours,
        onSelected: () => onChosen(StatusLength.ofHours(hours)),
      ),
  ];

  /// Why "Until closing" can't be taken, or null when it can.
  String? _whyNotUntilClosing(AppLocalizations strings) {
    if (isOffline) return strings.mpCommonNeedsConnection;
    if (schedule.untilClosingEndsAt?.isAfter(now) ?? false) return null;
    // AC-m2.2: no hours at all, or closed now.
    return schedule.isOpenNow == null
        ? strings.mpStatusNoHoursForClosing
        : strings.mpStatusClosedNow;
  }
}

class _DurationChip extends StatelessWidget {
  const _DurationChip({
    required this.label,
    required this.isSelected,
    required this.onSelected,
    this.semanticsLabel,
  });

  final String label;
  final String? semanticsLabel;
  final bool isSelected;
  final VoidCallback? onSelected;

  @override
  Widget build(BuildContext context) => ChoiceChip(
    label: Text(label, semanticsLabel: semanticsLabel),
    selected: isSelected,
    materialTapTargetSize: MaterialTapTargetSize.padded,
    onSelected: onSelected == null ? null : (_) => onSelected!(),
  );
}

class _LoadFailed extends StatelessWidget {
  const _LoadFailed({required this.isNoAccess, required this.onRetry});

  final bool isNoAccess;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      children: [
        Text(isNoAccess ? strings.mpCommonNoAccess : strings.mpCommonLoadFailed),
        TextButton(onPressed: onRetry, child: Text(strings.tryAgain)),
      ],
    );
  }
}
