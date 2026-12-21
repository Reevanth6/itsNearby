import 'package:material_ui/material_ui.dart';

import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_rules.dart';
import '../today/today_text.dart';

/// The three statuses, each with an icon and text: colour is never the only cue (UX SCR-MP-01).
const liveStatuses = [
  (code: 'AVAILABLE', icon: Icons.check_circle_outline),
  (code: 'BUSY', icon: Icons.hourglass_empty),
  (code: 'UNAVAILABLE', icon: Icons.do_not_disturb_on_outlined),
];

/// Whether [status] is the one set now: as the server read it, and before it ends (INV-06). A
/// waiting change never is (UX B2).
bool isCurrentStatus(BranchLiveStatus? live, String status, DateTime now) =>
    live != null && live.status == status && isLiveNow(live, now);

/// "Busy until 6:30 PM", the expired treatment, or "No status set" (UX SCR-MP-04).
String currentLineOf(AppLocalizations strings, BranchLiveStatus? live, DateTime now) {
  if (live == null) return strings.mpStatusNone;
  final status = statusLabel(strings, live.status);
  final time = clockTimeOf(strings, live.expiresAt);
  return isLiveNow(live, now)
      ? strings.mpStatusUntil(status, time)
      : strings.mpStatusExpired(status, time);
}

/// Why the buttons are off: the business or the branch can't show a status (UX SCR-MP-01).
String blockTextOf(AppLocalizations strings, LiveStatusBlock block) => switch (block) {
  LiveStatusBlock.suspended => strings.mpTodaySuspended,
  LiveStatusBlock.closedBusiness => strings.mpStatusClosedBusiness,
  LiveStatusBlock.draftBranch => strings.mpStatusDraftBranch,
};

/// One status button, at least 48 dp, filled when it is the current status. The tapped status of
/// a waiting change carries the "Waiting to send" badge and is not selected (UX B2). TalkBack
/// reads [choice]: "Busy. Set for 2 hours – until 6:30 PM", and "Current status" on the current
/// one (UX SCR-MP-04).
class StatusButton extends StatelessWidget {
  const StatusButton({
    super.key,
    required this.status,
    required this.icon,
    required this.choice,
    required this.isCurrent,
    required this.isWaiting,
    required this.isSending,
    required this.onPressed,
  });

  final String status;
  final IconData icon;
  final String choice;
  final bool isCurrent;
  final bool isWaiting;
  final bool isSending;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final label = statusLabel(strings, status);
    final spoken = switch ((isCurrent, isWaiting)) {
      (true, _) => strings.mpA11yCurrentStatus(strings.mpA11yStatusSetFor(label, choice)),
      (false, true) => strings.mpA11yStatusWaiting(label),
      (false, false) => strings.mpA11yStatusSetFor(label, choice),
    };
    final iconWidget = isSending
        ? const SizedBox.square(dimension: 18, child: CircularProgressIndicator(strokeWidth: 2))
        : Icon(icon);
    final text = Text(isWaiting ? '$label · ${strings.mpStatusWaitingBadge}' : label);
    const minimumSize = Size(48, 48);
    return Semantics(
      container: true,
      button: true,
      selected: isCurrent,
      enabled: onPressed != null,
      label: spoken,
      // The button's own node is left out for this label, so its tap is given here.
      onTap: onPressed,
      excludeSemantics: true,
      child: isCurrent
          ? FilledButton.icon(
              style: FilledButton.styleFrom(minimumSize: minimumSize),
              onPressed: onPressed,
              icon: iconWidget,
              label: text,
            )
          : OutlinedButton.icon(
              style: OutlinedButton.styleFrom(minimumSize: minimumSize),
              onPressed: onPressed,
              icon: iconWidget,
              label: text,
            ),
    );
  }
}
