import 'package:material_ui/material_ui.dart';

import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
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
      ],
    );
  }
}

/// What each status says under its name, as the web's SummaryLine and RejectedLines.
List<String> summaryLinesOf(AppLocalizations strings, ProviderClaim claim) {
  final reason = switch (claim.decisionReasonCode) {
    final String code => reasonText(strings, code),
    null => null,
  };
  return switch (claim.status) {
    'INFO_REQUESTED' => [
      ?reason,
      if (claim.respondBy case final DateTime respondBy)
        strings.mpClaimReplyBy(claimDateText(strings, respondBy)),
    ],
    'SUBMITTED' || 'IN_REVIEW' || 'APPEALED' => [strings.mpClaimReviewTime],
    'REJECTED' => [?reason, ?_appealLineOf(strings, claim)],
    'APPROVED' => [
      strings.mpClaimApproved,
      if (claim.claimType == 'NEW_BUSINESS_VERIFICATION') strings.mpClaimApprovedNoShop,
    ],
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

/// Each file's type and the review's word on it; never the file or its reference (UX, S-4).
class EvidenceList extends StatelessWidget {
  const EvidenceList({super.key, required this.evidence});

  final List<ClaimEvidence> evidence;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(
          header: true,
          child: Text(strings.mpClaimEvidenceTitle, style: Theme.of(context).textTheme.titleSmall),
        ),
        if (evidence.isEmpty) Text(strings.mpClaimEvidenceNone),
        for (final item in evidence)
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.description_outlined),
            title: Text(evidenceTypeText(strings, item.evidenceType)),
            subtitle: Text(
              [
                evidenceStatusText(strings, item.status),
                if (item.hasReference) strings.mpClaimGstinAdded,
              ].join(' · '),
            ),
          ),
      ],
    );
  }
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
