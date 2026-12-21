import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_reach.dart';
import '../../../core/clock.dart';
import '../../../core/provider/live_status_queue.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/rebuild_at.dart';
import '../today/today_text.dart';
import 'live_status_changes.dart';
import 'status_text.dart';

// The parts Today and SCR-MP-04 share around the live-status buttons (UX B2, M5 and Q6).

/// A change waiting to be sent, under the current line, never as the current status (UX B2): what
/// it will set, "Pending – will send when online", and "Send now" and "Cancel". Once it is older
/// than the configured minutes it asks before it goes (DEC-060 item 4).
class PendingChangeRow extends ConsumerWidget {
  const PendingChangeRow({super.key, required this.waiting, required this.isSending});

  final QueuedLiveStatus waiting;
  final bool isSending;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final changes = ref.read(liveStatusChangesProvider.notifier);
    final askFrom = waiting.queuedAt.add(Duration(minutes: waiting.askAfterMinutes));
    return RebuildAt(
      clock: ref.watch(clockProvider),
      nextOf: (now) => now.isBefore(askFrom) ? askFrom.add(const Duration(seconds: 1)) : null,
      builder: (context, now) => Card(
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Semantics(
                container: true,
                child: Row(
                  children: [
                    const Icon(Icons.cloud_upload_outlined),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text(
                        changes.needsAsking(waiting)
                            ? strings.mpStatusAskOld(clockTimeOf(strings, waiting.queuedAt))
                            : '${pendingTextOf(strings, waiting)}. ${strings.mpStatusPendingLabel}',
                      ),
                    ),
                  ],
                ),
              ),
              Wrap(
                spacing: 8,
                children: [
                  TextButton(
                    style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
                    onPressed: isSending ? null : () => changes.sendNow(waiting.branchId),
                    child: Text(strings.mpStatusSendNow),
                  ),
                  TextButton(
                    style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
                    onPressed: isSending ? null : () => changes.cancelWaiting(waiting.branchId),
                    child: Text(strings.cancel),
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// UX M5: why a waiting change was dropped, until it is dismissed (not only a SnackBar).
class DropNoticeBanner extends ConsumerWidget {
  const DropNoticeBanner({
    super.key,
    required this.branchId,
    required this.branchName,
    required this.notice,
  });

  final String branchId;
  final String branchName;
  final DropNotice notice;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    return Semantics(
      container: true,
      liveRegion: true,
      child: Card(
        color: Theme.of(context).colorScheme.errorContainer,
        child: ListTile(
          leading: const Icon(Icons.info_outline),
          title: Text(noticeTextOf(strings, notice, branchName)),
          trailing: IconButton(
            tooltip: strings.mpCommonDismiss,
            icon: const Icon(Icons.close),
            onPressed: () => ref.read(liveStatusChangesProvider.notifier).dismissNotice(branchId),
          ),
        ),
      ),
    );
  }
}

/// UX Q6: shown while the last call couldn't reach the API, with when it last answered.
class OfflineBanner extends ConsumerWidget {
  const OfflineBanner({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final reach = ref.watch(apiReachProvider);
    if (!reach.isOffline) return const SizedBox.shrink();
    final lastAnsweredAt = reach.lastAnsweredAt;
    return Semantics(
      container: true,
      liveRegion: true,
      child: Card(
        child: ListTile(
          leading: const Icon(Icons.cloud_off_outlined),
          title: Text(strings.mpCommonOffline),
          subtitle: lastAnsweredAt == null
              ? null
              : Text(strings.mpCommonLastLoaded(clockTimeOf(strings, lastAnsweredAt))),
        ),
      ),
    );
  }
}
