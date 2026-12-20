import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'today_providers.dart';
import 'today_rules.dart';
import 'today_text.dart';

const _statuses = [
  (code: 'AVAILABLE', icon: Icons.check_circle_outline),
  (code: 'BUSY', icon: Icons.hourglass_empty),
  (code: 'UNAVAILABLE', icon: Icons.do_not_disturb_on_outlined),
];

/// SCR-MP-01's live-status quick control (UX M2): the current line, three buttons that set the
/// status for the default duration, and the result. Online only in m1; the queue and the full
/// screen (SCR-MP-04) are m2. Shown only to a role that may set it (`maySetLiveStatus`).
class LiveStatusControl extends ConsumerWidget {
  const LiveStatusControl({
    super.key,
    required this.business,
    required this.branch,
    required this.now,
    required this.onNoAccess,
  });

  final MyBusiness business;
  final BranchSummary branch;

  /// The moment the screen was built for; Today builds again when a status ends.
  final DateTime now;

  /// The branch is gone or no longer the caller's (AC-m1.8).
  final VoidCallback onNoAccess;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final quick = ref.watch(quickStatusProvider(branch.id));
    final options = ref.watch(liveStatusOptionsProvider);
    ref.listen(quickStatusProvider(branch.id), (_, next) {
      if (next is QuickStatusFailed && isNoAccess(next.problem)) onNoAccess();
    });
    final block = liveStatusBlockOf(business, branch);
    final defaultHours = options.value?.defaultHours;
    final branchName = branch.nameIn(Localizations.localeOf(context).languageCode);

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Semantics(
              header: true,
              child: Text(
                strings.mpStatusForBranch(branchName),
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
            const SizedBox(height: 8),
            Text(_currentLine(strings, branch.liveStatus, now)),
            const SizedBox(height: 8),
            if (block != null)
              Text(_blockText(strings, block))
            else ...[
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final status in _statuses)
                    _StatusButton(
                      label: statusLabel(strings, status.code),
                      icon: status.icon,
                      isSelected: _isCurrent(branch.liveStatus, status.code, now),
                      isSending: quick is QuickStatusSending && quick.status == status.code,
                      onPressed: defaultHours == null || quick is QuickStatusSending
                          ? null
                          : () => ref
                                .read(quickStatusProvider(branch.id).notifier)
                                .set(status.code, defaultHours),
                    ),
                ],
              ),
              const SizedBox(height: 8),
              _DurationLine(options: options, now: now),
            ],
            Semantics(container: true, liveRegion: true, child: Text(_resultLine(strings, quick))),
          ],
        ),
      ),
    );
  }

  static bool _isCurrent(BranchLiveStatus? live, String status, DateTime now) =>
      live != null && live.status == status && isLiveNow(live, now);

  static String _currentLine(AppLocalizations strings, BranchLiveStatus? live, DateTime now) {
    if (live == null) return strings.mpStatusNone;
    final status = statusLabel(strings, live.status);
    final time = clockTimeOf(strings, live.expiresAt);
    // INV-06: an ended status is never read as current.
    return isLiveNow(live, now)
        ? strings.mpStatusUntil(status, time)
        : strings.mpStatusExpired(status, time);
  }

  static String _blockText(AppLocalizations strings, LiveStatusBlock block) => switch (block) {
    LiveStatusBlock.suspended => strings.mpTodaySuspended,
    LiveStatusBlock.closedBusiness => strings.mpStatusClosedBusiness,
    LiveStatusBlock.draftBranch => strings.mpStatusDraftBranch,
  };

  static String _resultLine(AppLocalizations strings, QuickStatus quick) => switch (quick) {
    QuickStatusIdle() => '',
    QuickStatusSending() => strings.mpStatusSetting,
    // After the tap every line uses the server's end time (UX SCR-MP-04).
    QuickStatusSaved(:final saved) => strings.mpStatusSet(
      statusLabel(strings, saved.status),
      clockTimeOf(strings, saved.expiresAt),
    ),
    QuickStatusFailed(:final problem) => changeProblemText(strings, problem),
  };
}

/// What a tap sets: "2 hours – until 6:30 PM", an estimate from the phone's clock until the server
/// answers.
class _DurationLine extends ConsumerWidget {
  const _DurationLine({required this.options, required this.now});

  final AsyncValue<LiveStatusOptions> options;
  final DateTime now;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    return switch (options) {
      AsyncData(:final value) => Text(
        strings.mpStatusHours(
          value.defaultHours,
          clockTimeOf(strings, now.add(Duration(hours: value.defaultHours))),
        ),
      ),
      AsyncError() => Row(
        children: [
          Expanded(child: Text(strings.mpCommonLoadFailed)),
          TextButton(
            onPressed: () => ref.invalidate(liveStatusOptionsProvider),
            child: Text(strings.tryAgain),
          ),
        ],
      ),
      _ => const SizedBox.shrink(),
    };
  }
}

class _StatusButton extends StatelessWidget {
  const _StatusButton({
    required this.label,
    required this.icon,
    required this.isSelected,
    required this.isSending,
    required this.onPressed,
  });

  final String label;
  final IconData icon;
  final bool isSelected;
  final bool isSending;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    final iconWidget = isSending
        ? const SizedBox.square(dimension: 18, child: CircularProgressIndicator(strokeWidth: 2))
        : Icon(icon);
    const minimumSize = Size(48, 48);
    // One node: TalkBack reads the button and whether it is the current status.
    return MergeSemantics(
      child: Semantics(
        selected: isSelected,
        child: isSelected
            ? FilledButton.icon(
                style: FilledButton.styleFrom(minimumSize: minimumSize),
                onPressed: onPressed,
                icon: iconWidget,
                label: Text(label),
              )
            : OutlinedButton.icon(
                style: OutlinedButton.styleFrom(minimumSize: minimumSize),
                onPressed: onPressed,
                icon: iconWidget,
                label: Text(label),
              ),
      ),
    );
  }
}
