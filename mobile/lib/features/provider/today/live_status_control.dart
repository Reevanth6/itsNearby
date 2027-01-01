import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_reach.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/look/info_card.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../status/live_status_changes.dart';
import '../status/status_buttons.dart';
import '../status/status_length.dart';
import '../status/status_length_sheet.dart';
import '../status/status_panels.dart';
import '../status/status_text.dart';
import 'rebuild_at.dart';
import 'today_providers.dart';
import 'today_rules.dart';
import 'today_text.dart';

/// SCR-MP-01's live status (UX SCR-MP-01, M2, B2; ST-097, UX-57): until when it holds, three
/// buttons that set it, a waiting change and the result, and how long a new one lasts with
/// "Change". A tap offline is queued (AC-m2.8). Shown only to a role that may set it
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
    ref.listen(liveStatusChangesProvider.select((all) => all[branch.id]?.result), (_, next) {
      if (next is ChangeFailed && isNoAccess(next.problem)) onNoAccess();
    });
    final block = liveStatusBlockOf(business, branch);
    final branchName = branch.nameIn(Localizations.localeOf(context).languageCode);
    final live = branch.liveStatus;

    return InfoCard(
      children: [
        _Heading(branchName: branchName, live: live, now: now),
        if (live != null && !isLiveNow(live, now))
          ExcludeSemantics(child: Text(currentLineOf(strings, live, now))),
        if (changes.notice case final notice?)
          DropNoticeBanner(branchId: branch.id, branchName: branchName, notice: notice),
        if (changes.waiting case final waiting?)
          PendingChangeRow(waiting: waiting, isSending: changes.isSending),
        if (block != null)
          Text(blockTextOf(strings, block))
        else
          _Controls(branch: branch, changes: changes),
      ],
    );
  }
}

/// "Live status", and until when it holds, read as one: "Status for Indiranagar: Busy until
/// 6:30 PM".
class _Heading extends StatelessWidget {
  const _Heading({required this.branchName, required this.live, required this.now});

  final String branchName;
  final BranchLiveStatus? live;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final beside = switch (live) {
      null => strings.mpStatusNotSet,
      final live when isLiveNow(live, now) => strings.mpStatusEnds(
        endTimeOf(strings, live.expiresAt, now),
      ),
      // An ended one is told on a line of its own.
      _ => null,
    };
    return Semantics(
      container: true,
      header: true,
      label: strings.mpStatusLineForBranch(branchName, currentLineOf(strings, live, now)),
      excludeSemantics: true,
      child: Wrap(
        alignment: WrapAlignment.spaceBetween,
        crossAxisAlignment: WrapCrossAlignment.center,
        spacing: 12,
        children: [
          Text(strings.mpStatusTitle, style: Theme.of(context).textTheme.titleMedium),
          if (beside != null)
            Text(beside, style: TextStyle(color: BrandColors.of(context).mutedInk)),
        ],
      ),
    );
  }
}

/// The three buttons, the result of a tap, and the length of the next one.
class _Controls extends ConsumerWidget {
  const _Controls({required this.branch, required this.changes});

  final BranchSummary branch;
  final BranchChanges changes;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final options = ref.watch(liveStatusOptionsProvider);
    final chosen = ref.watch(chosenStatusLengthProvider(branch.id));
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    final result = changes.result;
    return RebuildAt(
      clock: ref.watch(serverClockProvider),
      nextOf: (now) => _nextChangeOf(result, chosen, now),
      builder: (context, now) {
        final isLocked = changes.isSending || isWaitingOut(result, now);
        final length = switch (options.value) {
          final value? => lengthNow(chosen, value, now, isOffline: isOffline),
          null => null,
        };
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: 8,
          children: [
            StatusButtonRow(
              buttons: [
                for (final (code: status, :tone) in liveStatuses)
                  StatusButton(
                    status: status,
                    tone: tone,
                    choice: length == null ? '' : lengthTextOf(strings, length, now),
                    isCurrent:
                        changes.waiting == null && isCurrentStatus(branch.liveStatus, status, now),
                    isWaiting: changes.waiting?.status == status,
                    isSending: result is ChangeSending && result.status == status,
                    onPressed: length == null || isLocked
                        ? null
                        : () => ref.read(liveStatusChangesProvider.notifier).tap((
                            branchId: branch.id,
                            status: status,
                            hours: length.hours,
                            liveStatusTag: branch.liveStatusTag,
                            askAfterMinutes: options.value!.askAfterMinutes,
                          )),
                  ),
              ],
            ),
            if (resultTextOf(strings, result, now) case final text when text.isNotEmpty)
              Semantics(container: true, liveRegion: true, child: Text(text)),
            if (length != null)
              _LengthLine(
                text: lengthLineOf(strings, length, now),
                onChange: isLocked
                    ? null
                    : () => showStatusLengthSheet(context, branch, options.value!),
              )
            else if (options.hasError)
              _OptionsFailed(onRetry: () => ref.invalidate(liveStatusOptionsProvider)),
          ],
        );
      },
    );
  }

  /// The next moment the card changes on its own: a 429's countdown ticks, or the branch closes.
  static DateTime? _nextChangeOf(ChangeResult result, StatusLength? chosen, DateTime now) {
    if (isWaitingOut(result, now)) return now.add(const Duration(seconds: 1));
    final closesAt = chosen?.closesAt;
    return closesAt != null && closesAt.isAfter(now) ? closesAt : null;
  }
}

/// "A new status lasts 4 hours." and "Change".
class _LengthLine extends StatelessWidget {
  const _LengthLine({required this.text, required this.onChange});

  final String text;
  final VoidCallback? onChange;

  @override
  Widget build(BuildContext context) => Row(
    children: [
      Expanded(
        child: Text(text, style: TextStyle(color: BrandColors.of(context).mutedInk)),
      ),
      TextButton(
        style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
        onPressed: onChange,
        child: Text(AppLocalizations.of(context).mpStatusChange),
      ),
    ],
  );
}

class _OptionsFailed extends StatelessWidget {
  const _OptionsFailed({required this.onRetry});

  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Row(
      children: [
        Expanded(child: Text(strings.mpCommonLoadFailed)),
        TextButton(onPressed: onRetry, child: Text(strings.tryAgain)),
      ],
    );
  }
}
