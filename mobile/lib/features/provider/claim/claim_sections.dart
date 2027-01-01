import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/look/info_card.dart';
import '../../../core/look/state_label.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_providers.dart';
import 'claim_text.dart';

// The parts of SCR-MP-03 that show the claim (ST-054 m3; UX SCR-MP-03; PO AC-m3.1, AC-m3.3; the
// web's ClaimPanels): who claims what, where it stands, the team's note, the files and the
// timeline. The reviewer is never named: the claim read has no field that could name them.

/// The business, and the claimant's role in it.
class ClaimHeader extends StatelessWidget {
  const ClaimHeader({super.key, required this.claim});

  final ProviderClaim claim;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        PageTitle(claim.businessName),
        Text(
          strings.mpClaimRelationship(relationshipText(strings, claim.relationship)),
          style: TextStyle(color: BrandColors.of(context).mutedInk),
        ),
      ],
    );
  }
}

/// UX U35: where the claim stands, on top of what matters now; on a tint when it waits on the
/// claimant or was turned down (ST-097). TalkBack reads "Status: …".
class ClaimDetails extends StatelessWidget {
  const ClaimDetails({super.key, required this.claim});

  final ProviderClaim claim;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final status = claimStatusText(strings, claim.status);
    final tone = claimToneOf(claim.status);
    final tint = switch (tone) {
      LabelTone.careful => CardTint.attention,
      LabelTone.bad => CardTint.bad,
      _ => null,
    };
    return InfoCard(
      tint: tint,
      children: [
        Align(
          alignment: AlignmentDirectional.centerStart,
          child: Semantics(
            // Read on its own, before the lines under it.
            container: true,
            label: strings.mpClaimStatusLine(status),
            excludeSemantics: true,
            child: StateLabel(status, tone: tone, isOnTint: tint == CardTint.bad),
          ),
        ),
        for (final line in summaryLinesOf(strings, claim)) Text(line),
        if (claim.status == 'APPROVED' && claim.claimType == 'NEW_BUSINESS_VERIFICATION')
          _WhatToPublish(businessId: claim.businessId),
      ],
    );
  }
}

/// DEC-059 item 3: a business created here isn't found until its owner publishes a branch. The
/// claim can be opened long after that, so its branches say whether it still holds (BUG-083);
/// until they are read, or when they can't be, nothing is said that may be wrong.
class _WhatToPublish extends ConsumerWidget {
  const _WhatToPublish({required this.businessId});

  final String businessId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final languageCode = Localizations.localeOf(context).languageCode;
    final branches = ref.watch(
      claimedBranchesProvider((businessId: businessId, languageCode: languageCode)),
    );
    return switch (branches) {
      AsyncData(:final value) when value.every((branch) => branch.isPublishable) => Text(
        AppLocalizations.of(context).mpClaimApprovedUnpublished,
      ),
      _ => const SizedBox.shrink(),
    };
  }
}

/// What each status says under its name, as the web's SummaryLine and RejectedLines.
List<String> summaryLinesOf(AppLocalizations strings, ProviderClaim claim) {
  final reason = switch (claim.decisionReasonCode) {
    final String code => reasonText(strings, code),
    null => null,
  };
  return switch (claim.status) {
    'DRAFT' => [
      if (claim.submitBy case final DateTime submitBy)
        strings.mpClaimSubmitBy(claimDateText(strings, submitBy)),
    ],
    'INFO_REQUESTED' => [
      ?reason,
      if (claim.respondBy case final DateTime respondBy)
        strings.mpClaimReplyBy(claimDateText(strings, respondBy)),
    ],
    'SUBMITTED' || 'IN_REVIEW' || 'APPEALED' => [strings.mpClaimReviewTime],
    'REJECTED' => [?reason, ?_appealLineOf(strings, claim)],
    'APPROVED' => [strings.mpClaimApproved],
    _ => const [],
  };
}

/// DEC-059 item 2: until when an appeal can go, or why it can't.
String? _appealLineOf(AppLocalizations strings, ProviderClaim claim) {
  if (claim.appealBy case final DateTime appealBy) {
    return strings.mpClaimAppealBy(claimDateText(strings, appealBy));
  }
  return switch (claim.appealClosedReason) {
    'APPEALED' => strings.mpClaimAppealUsed,
    'WINDOW_PASSED' => strings.mpClaimAppealExpired,
    'BUSINESS_VERIFIED' => strings.mpClaimAppealVerified,
    _ => null,
  };
}

/// The team's note with a request or a decision (PROV-03.1, UX-AD-03). Plain text, never a link
/// (security ST-053 S-38).
class TeamNote extends StatelessWidget {
  const TeamNote({super.key, required this.note});

  final String note;

  @override
  Widget build(BuildContext context) =>
      InfoCard(title: AppLocalizations.of(context).mpClaimTeamMessage, children: [Text(note)]);
}

/// The note to show: the request's or the decision's. The API sends one only while it stands, so no
/// status is asked for here (BUG-045).
String? teamNoteOf(ProviderClaim claim) {
  final note = claim.infoRequested ?? claim.decisionNote;
  return note == null || note.trim().isEmpty ? null : note;
}

/// UX SCR-MP-03: what happened, in order; the last step is where the claim stands.
class ClaimTimeline extends StatelessWidget {
  const ClaimTimeline({super.key, required this.history});

  final List<ClaimStep> history;

  @override
  Widget build(BuildContext context) => InfoCard(
    title: AppLocalizations.of(context).mpClaimHistory,
    children: [
      for (final (index, step) in history.indexed)
        _TimelineStep(step: step, isCurrent: index == history.length - 1),
    ],
  );
}

class _TimelineStep extends StatelessWidget {
  const _TimelineStep({required this.step, required this.isCurrent});

  final ClaimStep step;
  final bool isCurrent;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final text = Theme.of(context).textTheme;
    // Done, or what the claim's own label says of it.
    final tone = isCurrent ? claimToneOf(step.status) : LabelTone.good;
    return Semantics(
      container: true,
      selected: isCurrent,
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        spacing: 12,
        children: [
          Padding(
            padding: const EdgeInsets.only(top: 5),
            child: Icon(
              Icons.circle,
              size: 12,
              color: tone.inColors(BrandColors.of(context)).words,
            ),
          ),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(claimStatusText(strings, step.status), style: text.labelLarge),
                Text(claimDateText(strings, step.at), style: text.bodySmall),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
