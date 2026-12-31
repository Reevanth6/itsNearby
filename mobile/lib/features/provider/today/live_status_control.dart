import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/faults/fault_words.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../status/live_status_changes.dart';
import '../status/live_status_screen.dart';
import '../status/status_buttons.dart';
import '../status/status_panels.dart';
import '../status/status_text.dart';
import 'today_providers.dart';
import 'today_rules.dart';
import 'today_text.dart';

/// SCR-MP-01's live-status quick control (UX SCR-MP-01, M2, B2): the current line, three buttons
/// that set the status for the default duration, a waiting change and the result, and "Change",
/// which opens SCR-MP-04. A tap offline is queued (AC-m2.8). Shown only to a role that may set it
/// (`maySetLiveStatus`).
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

  /// The moment the screen was built for, on the server's clock; Today builds again when a status
  /// ends.
  final DateTime now;

  /// The branch is gone or no longer the caller's (AC-m1.8).
  final VoidCallback onNoAccess;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final changes = ref.watch(
      liveStatusChangesProvider.select((all) => all[branch.id] ?? const BranchChanges()),
    );
    final options = ref.watch(liveStatusOptionsProvider);
    ref.listen(liveStatusChangesProvider.select((all) => all[branch.id]?.result), (_, next) {
      if (next is ChangeFailed && isNoAccess(next.problem)) onNoAccess();
    });
    final block = liveStatusBlockOf(business, branch);
    final branchName = branch.nameIn(Localizations.localeOf(context).languageCode);
    final result = changes.result;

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
            if (changes.notice case final notice?)
              DropNoticeBanner(branchId: branch.id, branchName: branchName, notice: notice),
            const SizedBox(height: 8),
            Text(currentLineOf(strings, branch.liveStatus, now)),
            if (changes.waiting case final waiting?)
              PendingChangeRow(waiting: waiting, isSending: changes.isSending),
            const SizedBox(height: 8),
            if (block != null)
              Text(blockTextOf(strings, block))
            else ...[
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final status in liveStatuses)
                    StatusButton(
                      status: status.code,
                      icon: status.icon,
                      choice: _choiceOf(strings, options.value),
                      isCurrent:
                          changes.waiting == null &&
                          isCurrentStatus(branch.liveStatus, status.code, now),
                      isWaiting: changes.waiting?.status == status.code,
                      isSending: result is ChangeSending && result.status == status.code,
                      onPressed: switch (options.value) {
                        final value? when !changes.isSending =>
                          () => ref.read(liveStatusChangesProvider.notifier).tap((
                            branchId: branch.id,
                            status: status.code,
                            hours: value.defaultHours,
                            liveStatusTag: branch.liveStatusTag,
                            askAfterMinutes: value.askAfterMinutes,
                          )),
                        _ => null,
                      },
                    ),
                ],
              ),
              const SizedBox(height: 8),
              _DurationLine(
                options: options,
                now: now,
                onChange: (value) => _openScreen(context, value),
              ),
            ],
            Semantics(
              container: true,
              liveRegion: true,
              child: Text(resultTextOf(strings, result, now)),
            ),
          ],
        ),
      ),
    );
  }

  String _choiceOf(AppLocalizations strings, LiveStatusOptions? options) => switch (options) {
    final value? => strings.mpStatusHours(
      value.defaultHours,
      endTimeOf(strings, now.add(Duration(hours: value.defaultHours)), now),
    ),
    null => '',
  };

  void _openScreen(BuildContext context, LiveStatusOptions options) => Navigator.of(context).push(
    MaterialPageRoute<void>(
      settings: const RouteSettings(name: AppScreens.liveStatus),
      builder: (_) => LiveStatusScreen(branch: branch, options: options),
    ),
  );
}

/// What a tap sets: "2 hours – until 6:30 PM · Change", an estimate from the server's clock as
/// the phone knows it, until the server answers (UX SCR-MP-01).
class _DurationLine extends ConsumerWidget {
  const _DurationLine({required this.options, required this.now, required this.onChange});

  final AsyncValue<LiveStatusOptions> options;
  final DateTime now;
  final void Function(LiveStatusOptions options) onChange;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    return switch (options) {
      AsyncData(:final value) => Wrap(
        crossAxisAlignment: WrapCrossAlignment.center,
        children: [
          Text(
            strings.mpStatusHours(
              value.defaultHours,
              endTimeOf(strings, now.add(Duration(hours: value.defaultHours)), now),
            ),
          ),
          TextButton(
            style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
            onPressed: () => onChange(value),
            child: Text(strings.mpStatusChange),
          ),
        ],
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
