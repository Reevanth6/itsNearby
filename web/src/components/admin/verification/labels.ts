import type { Refusal } from "@/lib/verification-api";

// Console copy for the verification queue (ST-052 slice 3). English-first in R0, as the rest of the
// console. TODO(R0, ST-053): through t().

/** Why this member of staff can't decide a case that others can (BUG-040, OPS-01.4). */
const DECISION_BARS: Readonly<Record<string, string>> = {
  DECIDED_BEFORE: "You decided this claim, so another Platform Admin reviews its appeal.",
  LINKED: "You linked this claim to its listing, so another reviewer decides it.",
};

/** The bar in words, also one this page doesn't know; null when they may decide. */
export function decisionBarText(bar: string | null | undefined): string | null {
  if (bar === null || bar === undefined) return null;
  return DECISION_BARS[bar] ?? "Another reviewer decides this case.";
}

export const QUEUE_LABELS: Readonly<Record<string, string>> = {
  STANDARD: "Standard",
  CONFLICT: "Conflict",
  HIGH_RISK: "High risk",
  APPEAL: "Appeal",
  REVERIFICATION: "Re-verification",
};

export const CASE_STATUS_LABELS: Readonly<Record<string, string>> = {
  OPEN: "Open",
  ASSIGNED: "Assigned",
  WAITING_ON_CLAIMANT: "Waiting on claimant",
  DECIDED: "Decided",
  CLOSED: "Closed",
};

export const SLA_LABELS: Readonly<Record<string, string>> = {
  ON_TRACK: "On track",
  DUE_SOON: "Due soon",
  BREACHED: "Overdue",
};

export const CLAIM_TYPE_LABELS: Readonly<Record<string, string>> = {
  NEW_BUSINESS_VERIFICATION: "New business",
  RECLAIM_UNMANAGED: "Reclaim unmanaged listing",
  CLAIM_EXISTING: "Claim existing listing",
};

export const EVIDENCE_TYPE_LABELS: Readonly<Record<string, string>> = {
  GST_CERTIFICATE: "GST certificate",
  SHOP_ESTABLISHMENT_LICENSE: "Shop and establishment licence",
  UTILITY_BILL: "Utility bill",
  TRADE_LICENSE: "Trade licence",
  UDYAM_REGISTRATION: "Udyam registration",
  STOREFRONT_PHOTO: "Storefront photo",
  WORK_PHOTO: "Work photo (the claimant said they have no shop)",
  BUSINESS_PHONE_OTP: "Business phone code",
  OTHER: "Other",
};

/** Risk signals (design §4): for staff only, never shown to the claimant (S-5). */
export const RISK_LABELS: Readonly<Record<string, string>> = {
  DRAFT_CREATED_JUST_BEFORE_SUBMIT: "Listing made just before the claim",
  NEW_ACCOUNT: "New account",
  NO_PHONE_MATCH: "No business phone match",
  DUPLICATE_DISMISSED: "Duplicate warning dismissed",
  EARLIER_REJECTION: "An earlier claim was rejected",
  GEOTAG_FAR: "Storefront photo taken over 1 km away",
  SHOP_WITHOUT_PHOTO: "Customers can visit this business, but no photo of its front was sent",
};

/**
 * A storefront photo's geotag band (ST-052 slice 4). The location is what the photo records,
 * which its uploader can edit: a signal, never proof (security review S-8).
 */
export const GEOTAG_LABELS: Readonly<Record<string, string>> = {
  WITHIN_100_M: "within 100 m of the storefront",
  WITHIN_1_KM: "within 1 km of the storefront",
  OVER_1_KM: "over 1 km from the storefront",
  NO_GPS: "no location in the photo",
  NO_STOREFRONT: "the listing has no storefront location to compare",
  NOT_MEASURED: "not measured",
};

/** A code without its own label, in plain words: UNDER_REVIEW → under review. */
export function plainOf(code: string): string {
  return code.toLowerCase().replaceAll("_", " ");
}

/** "1 file", "2 files". */
export function countOf(count: number, one: string, many: string): string {
  return `${count} ${count === 1 ? one : many}`;
}

/** A code with no label shows as itself, so a new API value is never hidden. */
export function labelOf(labels: Readonly<Record<string, string>>, code: string): string {
  return labels[code] ?? code;
}

/** What each refusal means to the staff member, and what they can do. */
export const REFUSAL_TEXT: Readonly<Record<Refusal, string>> = {
  "signed-out": "Sign in to continue.",
  forbidden: "You don't have the role for this. Ask a Platform Admin.",
  "factor-required": "Enter your authenticator code to continue.",
  "consent-required": "Accept the current terms to continue.",
  "conflict-of-interest":
    "You are part of this claim or hold a role on the business, so you can't review it.",
  "not-found": "This case doesn't exist, or was removed.",
  taken: "Another staff member has this case.",
  changed: "The claim changed since you opened it. Reload the case and decide again.",
  invalid: "Something in the form isn't valid. Check the reason and the note.",
  "not-now": "The claim can't take that decision in its current state.",
  "too-many": "You've opened a lot of evidence in the last hour. Wait a while, then try again.",
  purged: "This evidence was deleted.",
  "not-opened": "Open the file first, then delete it if it shows an Aadhaar number.",
  "evidence-deleted":
    "A file this claim needs was deleted. Choose “Ask for more information” and ask for another " +
    "paper, then approve the claim once it arrives.",
  "listing-verified":
    "That listing already has a verified owner. Reject this claim; the claimant can ask for a " +
    "transfer.",
  "not-a-match": "That listing isn't a match for this business any more. Reload the case.",
  "already-claimed":
    "The claimant already has an open claim on that listing. Reject this one instead.",
  "closed-category":
    "This business is in a category we can't list yet, such as a clinic or a spa. Reject the claim, " +
    "and say that we can't list this kind of business yet.",
  unavailable: "The service isn't answering. Try again in a moment.",
};

/** AD-03 Escalate's reasons (API-90.4a); the API holds the same list. */
export const ESCALATION_LABELS: Readonly<Record<string, string>> = {
  SUSPECTED_FRAUD: "Suspected fraud",
  EVIDENCE_UNCLEAR: "Evidence unclear",
  POLICY_QUESTION: "Policy question",
  OTHER: "Other",
};
