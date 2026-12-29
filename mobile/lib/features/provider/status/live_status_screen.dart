import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/rebuild_at.dart';
import '../today/today_providers.dart';
import '../today/today_rules.dart';
import '../today/today_text.dart';
import 'live_status_changes.dart';
import 'status_buttons.dart';
import 'status_panels.dart';
import 'status_text.dart';

/// SCR-MP-04's live status (ST-054 m2; UX SCR-MP-04, B2, M3 and M5; PO AC-m2.1 to AC-m2.3,
/// AC-m2.8, AC-m2.9 and AC-m2.11): the current line, "For how long?", the three buttons and
/// "Clear status", for the branch Today chose. Today opens it only where the buttons work (not for
/// a closed business or an unpublished branch), and a change since is the API's 422. It reads the
/// branch again on resume, and stops reading an ended status as current while it is open, on the
/// server's clock (UX N3).
class LiveStatusScreen extends ConsumerStatefulWidget {
  const LiveStatusScreen({super.key, required this.branch, required this.options});

  final BranchSummary branch;

  /// The durations Today loaded before it offered "Change".
  final LiveStatusOptions options;

  @override
  ConsumerState<LiveStatusScreen> createState() => _LiveStatusScreenState();
}

class _LiveStatusScreenState extends ConsumerState<LiveStatusScreen> {
  late final AppLifecycleListener _lifecycle;

  /// The duration chosen on this screen; null is "Until closing". Until one is chosen, the
  /// options' default (2 h, UX M6).
  int? _chosenHours;
  bool _hasChosen = false;

  @override
  void initState() {
    super.initState();
    // AC-m2.3: back in the foreground, the status is read again.
    _lifecycle = AppLifecycleListener(
      onResume: () => ref.invalidate(branchScheduleProvider(widget.branch.id)),
    );
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final schedule = ref.watch(branchScheduleProvider(widget.branch.id));
    final branchName = schedule.value?.nameIn(languageCode) ?? widget.branch.nameIn(languageCode);
    return Scaffold(
      appBar: AppBar(title: Text(strings.mpStatusForBranch(branchName))),
      body: switch (schedule) {
        AsyncData(:final value) => _withSchedule(value, branchName),
        AsyncError(:final error) => _LoadFailed(
          isNoAccess: error is ApiProblem && isNoAccess(error),
          onRetry: () => ref.invalidate(branchScheduleProvider(widget.branch.id)),
        ),
        _ => const Center(child: CircularProgressIndicator()),
      },
    );
  }

  Widget _withSchedule(BranchSchedule schedule, String branchName) {
    final changes = ref.watch(
      liveStatusChangesProvider.select((all) => all[widget.branch.id] ?? const BranchChanges()),
    );
    // Watched here, in the state's build: the builder below runs in a child's.
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    return RebuildAt(
      clock: ref.watch(serverClockProvider),
      nextOf: (now) => _nextChangeOf(schedule.liveStatus, changes.result, now),
      builder: (context, now) => ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const OfflineBanner(),
          if (changes.notice case final notice?)
            DropNoticeBanner(branchId: widget.branch.id, branchName: branchName, notice: notice),
          _CurrentLine(branchName: branchName, live: schedule.liveStatus, now: now),
          if (changes.waiting case final waiting?)
            PendingChangeRow(waiting: waiting, isSending: changes.isSending),
          const SizedBox(height: 8),
          ..._controls(schedule, changes, now, isOffline: isOffline),
          Semantics(
            container: true,
            liveRegion: true,
            child: Text(resultTextOf(AppLocalizations.of(context), changes.result, now)),
          ),
        ],
      ),
    );
  }

  List<Widget> _controls(
    BranchSchedule schedule,
    BranchChanges changes,
    DateTime now, {
    required bool isOffline,
  }) {
    final strings = AppLocalizations.of(context);
    final value = widget.options;
    final canEndAtClosing = schedule.untilClosingEndsAt != null && !isOffline;
    // "Until closing" stops being a choice once it can't be taken: the default comes back.
    final hours = !_hasChosen || (_chosenHours == null && !canEndAtClosing)
        ? value.defaultHours
        : _chosenHours;
    final result = changes.result;
    final isWaitingOut = result is ChangeFailed && (result.tryAgainAt?.isAfter(now) ?? false);
    final isLocked = changes.isSending || isWaitingOut;
    final choice = hours == null
        ? strings.mpStatusUntilClosing(endTimeOf(strings, schedule.untilClosingEndsAt!, now))
        : strings.mpStatusHours(hours, endTimeOf(strings, now.add(Duration(hours: hours)), now));
    return [
      Wrap(
        spacing: 8,
        children: [
          Semantics(header: true, child: Text(strings.mpStatusHowLong)),
          if (hours != null)
            ExcludeSemantics(child: Text(choice, style: Theme.of(context).textTheme.titleSmall)),
        ],
      ),
      Wrap(
        spacing: 8,
        children: [
          for (final option in value.durationsHours)
            // Short, so that six of them leave the buttons in view; the heading says until when.
            _DurationChip(
              label: strings.mpStatusLength(option),
              semanticsLabel: strings.mpStatusHours(
                option,
                endTimeOf(strings, now.add(Duration(hours: option)), now),
              ),
              isSelected: hours == option,
              onSelected: () => _choose(option),
            ),
          // Shown only while the branch is open now (UX M3); offline it can't be chosen.
          if (schedule.untilClosingEndsAt case final end?)
            _DurationChip(
              label: strings.mpStatusUntilClosing(endTimeOf(strings, end, now)),
              isSelected: hours == null,
              onSelected: canEndAtClosing ? () => _choose(null) : null,
            ),
        ],
      ),
      if (!canEndAtClosing) Text(_whyNotUntilClosing(strings, schedule, isOffline)),
      const SizedBox(height: 8),
      for (final status in liveStatuses)
        Padding(
          padding: const EdgeInsets.only(bottom: 8),
          child: StatusButton(
            status: status.code,
            icon: status.icon,
            choice: choice,
            isCurrent:
                changes.waiting == null && isCurrentStatus(schedule.liveStatus, status.code, now),
            isWaiting: changes.waiting?.status == status.code,
            isSending: result is ChangeSending && result.status == status.code,
            onPressed: isLocked
                ? null
                : () => ref.read(liveStatusChangesProvider.notifier).tap((
                    branchId: widget.branch.id,
                    status: status.code,
                    hours: hours,
                    liveStatusTag: schedule.liveStatusTag,
                    askAfterMinutes: value.askAfterMinutes,
                  )),
          ),
        ),
      if (schedule.liveStatus case final live? when isLiveNow(live, now))
        OutlinedButton(
          style: OutlinedButton.styleFrom(minimumSize: const Size(48, 48)),
          onPressed: isLocked
              ? null
              : () => ref.read(liveStatusChangesProvider.notifier).clear(widget.branch.id),
          child: Text(strings.mpStatusClear),
        ),
    ];
  }

  void _choose(int? hours) => setState(() {
    _chosenHours = hours;
    _hasChosen = true;
  });

  static String _whyNotUntilClosing(
    AppLocalizations strings,
    BranchSchedule schedule,
    bool isOffline,
  ) {
    if (isOffline) return strings.mpCommonNeedsConnection;
    // AC-m2.2: no hours at all, or closed now.
    return schedule.isOpenNow == null
        ? strings.mpStatusNoHoursForClosing
        : strings.mpStatusClosedNow;
  }

  /// The next moment the screen changes on its own: the status ends (AC-m2.3), or a 429's
  /// countdown ticks.
  static DateTime? _nextChangeOf(BranchLiveStatus? live, ChangeResult result, DateTime now) {
    if (result is ChangeFailed) {
      final tryAgainAt = result.tryAgainAt;
      if (tryAgainAt != null && tryAgainAt.isAfter(now)) return now.add(const Duration(seconds: 1));
    }
    if (live != null && isLiveNow(live, now)) return live.expiresAt;
    return null;
  }
}

/// "Status for Indiranagar: Busy until 6:30 PM", one node for TalkBack (UX SCR-MP-04).
class _CurrentLine extends StatelessWidget {
  const _CurrentLine({required this.branchName, required this.live, required this.now});

  final String branchName;
  final BranchLiveStatus? live;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final line = currentLineOf(strings, live, now);
    final isEnded = live != null && !isLiveNow(live!, now);
    return Semantics(
      container: true,
      label: strings.mpStatusLineForBranch(branchName, line),
      excludeSemantics: true,
      child: ListTile(
        contentPadding: EdgeInsets.zero,
        // An ended status has a clock icon and words, never colour alone (UX SCR-MP-04).
        leading: Icon(isEnded ? Icons.schedule : Icons.radio_button_checked),
        title: Text(line),
      ),
    );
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
    return Center(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(isNoAccess ? strings.mpCommonNoAccess : strings.mpCommonLoadFailed),
          TextButton(onPressed: onRetry, child: Text(strings.tryAgain)),
        ],
      ),
    );
  }
}
