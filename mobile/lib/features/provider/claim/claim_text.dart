import 'package:intl/intl.dart';

import '../../../core/api_problem.dart';
import '../../../core/look/state_label.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart';
import '../today/today_text.dart';

// What a claim's codes say on SCR-MP-03 (ST-054 m3; UX SCR-MP-03; the web's claim-text.ts, whose
// words these are). A code the app doesn't know is shown as sent, or as "see the team's note".

/// SM-02's withdrawals by the claimant: before a decision, and never during an appeal.
const withdrawableStatuses = {'DRAFT', 'SUBMITTED', 'IN_REVIEW', 'INFO_REQUESTED'};

/// PROV-03.2's appeal reason, after trimming (ClaimAppeals).
const appealMinLength = 20;
const appealMaxLength = 2000;

const _tooManyRequestsStatus = 429;

String claimStatusText(AppLocalizations strings, String status) => switch (status) {
  'DRAFT' => strings.mpClaimStatusDraft,
  'SUBMITTED' => strings.mpClaimStatusSubmitted,
  'IN_REVIEW' => strings.mpClaimStatusInReview,
  'INFO_REQUESTED' => strings.mpClaimStatusInfoRequested,
  'APPROVED' => strings.mpClaimStatusApproved,
  'REJECTED' => strings.mpClaimStatusRejected,
  'APPEALED' => strings.mpClaimStatusAppealed,
  'WITHDRAWN' => strings.mpClaimStatusWithdrawn,
  'EXPIRED' => strings.mpClaimStatusExpired,
  'REVOKED' => strings.mpClaimStatusRevoked,
  _ => status,
};

/// The colour of a status's label: what waits on the claimant, what went well and what didn't.
LabelTone claimToneOf(String status) => switch (status) {
  'INFO_REQUESTED' => LabelTone.careful,
  'APPROVED' => LabelTone.good,
  'REJECTED' || 'REVOKED' => LabelTone.bad,
  _ => LabelTone.plain,
};

/// UX U30: every reason code has its line; an unknown one points at the team's note.
String reasonText(AppLocalizations strings, String code) => switch (code) {
  'INSUFFICIENT_EVIDENCE' => strings.mpClaimReasonInsufficientEvidence,
  'MISMATCH' => strings.mpClaimReasonMismatch,
  'SUSPECTED_FRAUD' => strings.mpClaimReasonSuspectedFraud,
  'DUPLICATE' => strings.mpClaimReasonDuplicate(strings.appName),
  'OTHER' => strings.mpClaimReasonOther,
  'CONFLICT_RESOLVED' => strings.mpClaimReasonConflictResolved,
  'MORE_EVIDENCE_NEEDED' => strings.mpClaimReasonMoreEvidenceNeeded,
  'UNREADABLE_DOCUMENT' => strings.mpClaimReasonUnreadableDocument,
  'NAME_MISMATCH' => strings.mpClaimReasonNameMismatch,
  'NO_NEW_EVIDENCE' => strings.mpClaimReasonNoNewEvidence,
  'DECISION_CONFIRMED' => strings.mpClaimReasonDecisionConfirmed,
  _ => strings.mpClaimReasonUnknown,
};

String evidenceTypeText(AppLocalizations strings, String evidenceType) => switch (evidenceType) {
  'GST_CERTIFICATE' => strings.mpClaimEvidenceGstCertificate,
  'SHOP_ESTABLISHMENT_LICENSE' => strings.mpClaimEvidenceShopEstablishmentLicense,
  'UTILITY_BILL' => strings.mpClaimEvidenceUtilityBill,
  'TRADE_LICENSE' => strings.mpClaimEvidenceTradeLicense,
  'UDYAM_REGISTRATION' => strings.mpClaimEvidenceUdyamRegistration,
  'STOREFRONT_PHOTO' => strings.mpClaimEvidenceStorefrontPhoto,
  'WORK_PHOTO' => strings.mpClaimEvidenceWorkPhoto,
  _ => evidenceType,
};

String evidenceStatusText(AppLocalizations strings, String status) => switch (status) {
  'SUBMITTED' => strings.mpClaimEvidenceStatusSubmitted,
  'ACCEPTED' => strings.mpClaimEvidenceStatusAccepted,
  'INSUFFICIENT' => strings.mpClaimEvidenceStatusInsufficient,
  'REJECTED' => strings.mpClaimEvidenceStatusRejected,
  _ => status,
};

String relationshipText(AppLocalizations strings, String relationship) =>
    relationship == 'OWNER' ? strings.mpClaimRelOwner : strings.mpClaimRelRepresentative;

/// "21 Dec 2026", as Bengaluru reads the moment.
String claimDateText(AppLocalizations strings, DateTime moment) =>
    DateFormat('d MMM y', strings.localeName).format(inIndia(moment));

/// What a refused claim action says when the claim didn't change (AC-m3.6).
String claimFailureTextOf(AppLocalizations strings, ApiProblem problem) {
  if (isNoAccess(problem)) return strings.mpClaimNoAccess;
  if (problem == ApiProblem.network) return strings.mpCommonNetwork;
  if (problem.status == _tooManyRequestsStatus) return strings.mpCommonTryLater;
  return strings.genericError;
}
