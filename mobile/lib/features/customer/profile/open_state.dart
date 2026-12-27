import '../../../core/look/state_label.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'hours_text.dart';

/// Open or closed, and until when; then the status the provider set for a while (PROV-06), each in
/// words with its colour. Green only for open and neither busy nor away, as on the web.
typedef OpenState = ({String open, LabelTone openTone, String? live, LabelTone liveTone});

/// [branch]'s state at [now], from the API's own open now (design ST-043 §3).
OpenState openStateOf(AppLocalizations strings, PublicBranch branch, DateTime now) {
  // V2-LIF-03.1: an unmanaged listing shows no live status, whatever the API sends.
  final live = branch.isUnmanaged ? null : branch.liveStatus;
  final isCurrent = live != null && live.isCurrent && now.isBefore(live.expiresAt);
  final isAway = isCurrent && live.status != LiveStatusValue.available;
  return (
    open: openNowText(strings, strings.localeName, branch.hours, now),
    openTone: switch (branch.hours.openNow) {
      true => isAway ? LabelTone.careful : LabelTone.good,
      false => LabelTone.bad,
      null => LabelTone.plain,
    },
    live: switch (live) {
      null => null,
      // PROV-06.1: an expired status is never shown as the status it was.
      _ when !isCurrent => strings.trustNotRecentlyConfirmed,
      LiveStatus(:final status, :final setAt) => [
        switch (status) {
          LiveStatusValue.available => strings.liveAvailable,
          LiveStatusValue.busy => strings.liveBusy,
          LiveStatusValue.unavailable => strings.liveUnavailable,
        },
        if (setAt != null) _updatedText(strings, now.difference(setAt)),
      ].join(' · '),
    },
    liveTone: !isCurrent
        ? LabelTone.plain
        : isAway
        ? LabelTone.careful
        : LabelTone.good,
  );
}

/// "Updated 2 hours ago": whole days from one day on, else whole hours.
String _updatedText(AppLocalizations strings, Duration age) {
  if (age.inDays >= 1) return strings.liveUpdatedDaysAgo(age.inDays);
  if (age.inHours >= 1) return strings.liveUpdatedHoursAgo(age.inHours);
  return strings.liveUpdatedNow;
}
