import '../../../core/provider/provider_models.dart';

// What SCR-MP-01 Today shows, from API-40.1, API-40.6b and API-40.21 alone (ST-054 m1; design
// §9.4, UX review M1 and the Today spec, PO AC-m1.4 to AC-m1.7). No logic here reads a clock other
// than the one passed in, so each rule is tested at a fixed moment.

/// §12 N6 (DEC-054): an ended live status is mentioned for a day, then it is just history.
const recentlyEndedFor = Duration(hours: 24);

const _openClaimStatuses = {'SUBMITTED', 'IN_REVIEW', 'APPEALED'};

/// The verification card's state (UX M1): the business's dimension (SM-03), overridden by the
/// caller's own claim on it, and by a suspension.
sealed class Verification {
  const Verification();
}

/// UNVERIFIED with no claim under way: "Finish on web".
final class NotSubmitted extends Verification {
  const NotSubmitted();
}

/// Sent and waiting on the team; [claimId] is the caller's open claim, which they can open to
/// follow or withdraw (AC-m3.4), or null when the business is pending without one.
final class BeingChecked extends Verification {
  const BeingChecked({this.claimId, this.hasMessage = false});

  final String? claimId;

  /// Our team wrote something with an upheld appeal, and the claim's screen has it (BUG-045).
  final bool hasMessage;
}

/// The caller's claim waits on their answer: "Reply" (SM-02 INFO_REQUESTED).
final class NeedsInformation extends Verification {
  const NeedsInformation(this.claimId);

  final String claimId;
}

/// Not approved; [claimId] is the caller's claim when it is theirs, for "See details".
final class NotApproved extends Verification {
  const NotApproved(this.claimId);

  final String? claimId;
}

final class Verified extends Verification {
  const Verified({this.messageClaimId});

  /// The caller's approved claim, when our team wrote something with the approval (BUG-045).
  final String? messageClaimId;
}

final class Revoked extends Verification {
  const Revoked();
}

/// SUSPENDED: every control is read-only and the card says to contact support (UX M1).
final class Suspended extends Verification {
  const Suspended();
}

/// A verification status the app doesn't know, shown as sent, never dropped.
final class OtherVerification extends Verification {
  const OtherVerification(this.status);

  final String status;
}

/// The newest of the caller's claims on [business] (API-40.21 lists newest first).
ClaimSummary? claimOn(MyBusiness business, List<ClaimSummary> claims) =>
    claims.where((claim) => claim.businessId == business.id).firstOrNull;

Verification verificationOf(MyBusiness business, ClaimSummary? claim) {
  if (business.operationalStatus == 'SUSPENDED') return const Suspended();
  final status = business.verificationStatus;
  if (status != 'VERIFIED') {
    switch (claim?.status) {
      case 'INFO_REQUESTED':
        return NeedsInformation(claim!.id);
      case 'REJECTED':
        return NotApproved(claim!.id);
      case final claimStatus when _openClaimStatuses.contains(claimStatus):
        return BeingChecked(claimId: claim!.id, hasMessage: claim.hasMessage);
    }
  }
  return switch (status) {
    'UNVERIFIED' => const NotSubmitted(),
    'PENDING' => const BeingChecked(),
    'VERIFIED' => Verified(
      messageClaimId: claim?.status == 'APPROVED' && claim!.hasMessage ? claim.id : null,
    ),
    // A rejected claim of the caller's was taken above; this one was someone else's.
    'REJECTED' => const NotApproved(null),
    'REVOKED' => const Revoked(),
    _ => OtherVerification(status),
  };
}

/// DEC-059 item 3, as the web's overview says it: a verified business that customers can't find, as
/// none of its [branches] is published (BUG-086). Its owner only: a branch manager sees their own
/// branches, and another may be published. Not of a branch staff suspended, which isn't its owner's
/// to publish. False until the branches are read (null).
bool isNotFindable(MyBusiness business, Verification verification, List<BranchSummary>? branches) =>
    verification is Verified &&
    business.isOwner &&
    branches != null &&
    branches.every((branch) => branch.isPublishable);

/// 02 PROV-02 (AC-m1.5): while a business isn't verified, the provider's changes are theirs only.
bool isPrivateUntilVerified(MyBusiness business) => business.verificationStatus != 'VERIFIED';

/// One "Needs your attention" row (AC-m1.7), in the order the web lists them.
sealed class AttentionItem {
  const AttentionItem(this.branch);

  final BranchSummary branch;
}

final class NotPublishable extends AttentionItem {
  const NotPublishable(super.branch);

  int get missingCount => branch.publishBlockers.length;
}

final class LocationWaiting extends AttentionItem {
  const LocationWaiting(super.branch);
}

final class NoHours extends AttentionItem {
  const NoHours(super.branch);
}

/// Customers see distances from a place worked out from the typed address: its owner confirms it
/// at the shop with GPS (ADR-13 safeguard 3, ST-119 slice 5).
final class LocationToConfirm extends AttentionItem {
  const LocationToConfirm(super.branch);
}

/// How Today's pill names [branch]: by its area, or by its own name when it has none or another of
/// [branches] is in the same one.
String branchPlaceOf(BranchSummary branch, List<BranchSummary> branches, String languageCode) {
  final locality = branch.localityName;
  final isShared = branches.any((other) => other.id != branch.id && other.localityName == locality);
  return locality == null || isShared ? branch.nameIn(languageCode) : locality;
}

/// The rows that need doing, branch by branch, then the places to confirm: these are what the
/// heading counts.
List<AttentionItem> attentionOf(List<BranchSummary> branches) => [
  for (final branch in branches) ...[
    if (branch.publishBlockers.isNotEmpty) NotPublishable(branch),
    if (branch.isLocationWaiting) LocationWaiting(branch),
    if (!branch.hasHours) NoHours(branch),
  ],
  for (final branch in branches)
    if (_isLocationToConfirm(branch)) LocationToConfirm(branch),
];

/// Not while our staff check a new place, nor before customers see the branch.
bool _isLocationToConfirm(BranchSummary branch) =>
    branch.status == 'PUBLISHED' && branch.isLocationApproximate && !branch.isLocationWaiting;

/// Whether [live] is current at [now]: as the server read it, and before it ends (INV-06). Today
/// builds again at [nextEndOf], so a status that ends while the screen is open stops reading as
/// current.
bool isLiveNow(BranchLiveStatus live, DateTime now) =>
    live.isCurrent && live.expiresAt.isAfter(now);

/// When the first of [branches]' current live statuses ends, or null when none is current.
DateTime? nextEndOf(List<BranchSummary> branches, DateTime now) {
  DateTime? next;
  for (final branch in branches) {
    final live = branch.liveStatus;
    if (live == null || !isLiveNow(live, now)) continue;
    if (next == null || live.expiresAt.isBefore(next)) next = live.expiresAt;
  }
  return next;
}

/// The branches whose live status ended in the last day (web N6): information the heading
/// doesn't count, read as "Not recently confirmed", never as the status it was (AC-m1.6).
List<BranchSummary> recentlyEndedOf(List<BranchSummary> branches, DateTime now) => [
  for (final branch in branches)
    if (branch.liveStatus case final live?
        when !isLiveNow(live, now) && now.difference(live.expiresAt) <= recentlyEndedFor)
      branch,
];

/// Whether the caller may set a branch's live status (`branch.status.set`): an owner, a branch
/// manager on their branches (API-40.6b lists only those), and a draft's creator. A catalog
/// editor may not (UX: no dead controls).
bool maySetLiveStatus(MyBusiness business) =>
    business.roles.isEmpty ||
    business.isOwner ||
    business.roles.contains(BusinessRole.branchManager);

/// Why the live-status buttons are off for [branch] of [business], or null when they work: a
/// suspended or temporarily closed business, or a branch customers can't see yet.
enum LiveStatusBlock { suspended, closedBusiness, draftBranch }

LiveStatusBlock? liveStatusBlockOf(MyBusiness business, BranchSummary branch) =>
    switch (business.operationalStatus) {
      'SUSPENDED' => LiveStatusBlock.suspended,
      'TEMPORARILY_CLOSED' || 'PERMANENTLY_CLOSED' => LiveStatusBlock.closedBusiness,
      _ => branch.status == 'PUBLISHED' ? null : LiveStatusBlock.draftBranch,
    };
