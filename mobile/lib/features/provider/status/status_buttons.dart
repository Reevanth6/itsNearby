import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_colors.dart';
import '../../../core/look/fitting_row.dart';
import '../../../core/look/state_label.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_rules.dart';
import '../today/today_text.dart';

/// The three statuses, with the colours of the one that is set.
const liveStatuses = [
  (code: 'AVAILABLE', tone: LabelTone.good),
  (code: 'BUSY', tone: LabelTone.careful),
  (code: 'UNAVAILABLE', tone: LabelTone.bad),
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

/// The buttons as [FittingRow] lays them out.
class StatusButtonRow extends StatelessWidget {
  const StatusButtonRow({super.key, required this.buttons});

  final List<StatusButton> buttons;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final marks = buttons.where((button) => button._hasMark).length;
    return FittingRow(
      style: Theme.of(context).textTheme.labelLarge,
      // Two marks at most, the current one's tick and the sent one's ring: a tap never turns the
      // line into a list.
      spare: StatusButton._markWidth * (2 - marks),
      items: [
        for (final button in buttons)
          (
            words: statusLabel(strings, button.status),
            besides:
                StatusButton._sidePadding * 2 + (button._hasMark ? StatusButton._markWidth : 0),
            child: button,
          ),
      ],
    );
  }
}

/// One status button, at least 48 dp. The current one has a tick and the status's colours: colour
/// is never the only cue (UX SCR-MP-01). The tapped status of a waiting change says "Waiting to
/// send" and is not selected (UX B2). TalkBack reads [choice]: "Busy. Set for 2 hours – until 6:30
/// PM", and "Current status" on the current one (UX SCR-MP-04).
class StatusButton extends StatelessWidget {
  const StatusButton({
    super.key,
    required this.status,
    required this.tone,
    required this.choice,
    required this.isCurrent,
    required this.isWaiting,
    required this.isSending,
    required this.onPressed,
  });

  final String status;
  final LabelTone tone;
  final String choice;
  final bool isCurrent;
  final bool isWaiting;
  final bool isSending;
  final VoidCallback? onPressed;

  static const _sidePadding = 4.0;
  static const _markSize = 16.0;
  static const _markGap = 4.0;
  static const _markWidth = _markSize + _markGap;

  bool get _hasMark => isCurrent || isSending;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final label = statusLabel(strings, status);
    final spoken = switch ((isCurrent, isWaiting)) {
      (true, _) => strings.mpA11yCurrentStatus(strings.mpA11yStatusSetFor(label, choice)),
      (false, true) => strings.mpA11yStatusWaiting(label),
      (false, false) => strings.mpA11yStatusSetFor(label, choice),
    };
    return Semantics(
      container: true,
      button: true,
      selected: isCurrent,
      enabled: onPressed != null,
      label: spoken,
      // The button's own node is left out for this label, so its tap is given here.
      onTap: onPressed,
      excludeSemantics: true,
      child: OutlinedButton(
        style: _styleIn(BrandColors.of(context)),
        onPressed: onPressed,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Row(
              mainAxisSize: MainAxisSize.min,
              spacing: _markGap,
              children: [
                if (isSending)
                  const SizedBox.square(
                    dimension: _markSize,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                else if (isCurrent)
                  const Icon(Icons.check, size: _markSize),
                Flexible(child: Text(label, textAlign: TextAlign.center)),
              ],
            ),
            if (isWaiting)
              Text(
                strings.mpStatusWaitingBadge,
                textAlign: TextAlign.center,
                style: Theme.of(context).textTheme.bodySmall,
              ),
          ],
        ),
      ),
    );
  }

  ButtonStyle _styleIn(BrandColors colors) {
    const narrow = EdgeInsets.symmetric(horizontal: _sidePadding, vertical: 8);
    const size = Size(48, 48);
    if (!isCurrent) return OutlinedButton.styleFrom(minimumSize: size, padding: narrow);
    final (:words, :ground) = tone.inColors(colors);
    return OutlinedButton.styleFrom(
      minimumSize: size,
      padding: narrow,
      foregroundColor: words,
      // While another is being set, it stays the current one.
      disabledForegroundColor: words,
      backgroundColor: ground,
      side: BorderSide(color: words, width: 2),
    );
  }
}
