import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_providers.dart';
import 'claim_text.dart';

// The parts of SCR-MP-03 that show the claim (ST-054 m3; UX SCR-MP-03; PO AC-m3.1, AC-m3.3; the
// web's ClaimPanels): who claims what, where it stands, the team's note, the files and the
// timeline. The reviewer is never named: the claim read has no field that could name them.

/// The business, the claim's type and the claimant's relationship (UX SCR-MP-03 header).
class ClaimHeader extends StatelessWidget {
  const ClaimHeader({super.key, required this.claim});

  final ProviderClaim claim;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final textTheme = Theme.of(context).textTheme;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(
          header: true,
          child: Text(strings.mpClaimTitle(claim.businessName), style: textTheme.titleLarge),
        ),
        Text(claimTypeText(strings, claim.claimType)),
        Text(strings.mpClaimRelationship(relationshipText(strings, claim.relationship))),
      ],
    );
  }
}

/// UX U35: "Status: …" and the lines that matter now.
class ClaimDetails extends StatelessWidget {
  const ClaimDetails({super.key, required this.claim});

  final ProviderClaim claim;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          strings.mpClaimStatusLine(claimStatusText(strings, claim.status)),
          style: const TextStyle(fontWeight: FontWeight.bold),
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

  /// What an owner can publish; a suspended branch is for our team to open again.
  static const _publishableStatuses = {'DRAFT', 'HIDDEN'};

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final languageCode = Localizations.localeOf(context).languageCode;
    final branches = ref.watch(
      claimedBranchesProvider((businessId: businessId, languageCode: languageCode)),
    );
    return switch (branches) {
      AsyncData(:final value)
          when value.every((branch) => _publishableStatuses.contains(branch.status)) =>
        Text(AppLocalizations.of(context).mpClaimApprovedUnpublished),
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

/// The team's note: an information request's, or a rejection's (PROV-03.1). Plain text, never a
/// link (security ST-053 S-38).
class TeamNote extends StatelessWidget {
  const TeamNote({super.key, required this.note});

  final String note;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(
          header: true,
          child: Text(strings.mpClaimTeamMessage, style: Theme.of(context).textTheme.titleSmall),
        ),
        Text(note),
      ],
    );
  }
}

/// The note a status shows: the request's while INFO_REQUESTED, the decision's while REJECTED.
String? teamNoteOf(ProviderClaim claim) {
  final note = switch (claim.status) {
    'INFO_REQUESTED' => claim.infoRequested,
    'REJECTED' => claim.decisionNote,
    _ => null,
  };
  return note == null || note.trim().isEmpty ? null : note;
}

/// UX SCR-MP-03: what happened, newest first, the current status marked.
class ClaimTimeline extends StatelessWidget {
  const ClaimTimeline({super.key, required this.history});

  final List<ClaimStep> history;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final newestFirst = history.reversed.toList();
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(
          header: true,
          child: Text(strings.mpClaimHistory, style: Theme.of(context).textTheme.titleSmall),
        ),
        for (final (index, step) in newestFirst.indexed)
          // ListTile's selected is what TalkBack reads as the current step.
          ListTile(
            selected: index == 0,
            contentPadding: EdgeInsets.zero,
            leading: Icon(index == 0 ? Icons.radio_button_checked : Icons.circle_outlined),
            title: Text(
              claimStatusText(strings, step.status),
              style: index == 0 ? const TextStyle(fontWeight: FontWeight.bold) : null,
            ),
            subtitle: Text(claimDateTimeText(strings, step.at)),
          ),
      ],
    );
  }
}
