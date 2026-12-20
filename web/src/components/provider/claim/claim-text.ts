import type { Claim, ClaimEvidence } from "@/lib/claims-api";
import { isProviderCopyKey, tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";

// What a claim's codes say, and what it still needs (ST-053 slice f; design §28.5, UX U30, U37).

/** SM-02's open states (PROV-01.3): the ones "Your claims" lists (§28.1). */
export const OPEN_STATUSES: ReadonlySet<string> = new Set([
  "DRAFT",
  "SUBMITTED",
  "IN_REVIEW",
  "INFO_REQUESTED",
  "APPEALED",
]);

/** SM-02's withdrawals by the claimant: before a decision, and never during an appeal. */
export const WITHDRAWABLE_STATUSES: ReadonlySet<string> = new Set([
  "DRAFT",
  "SUBMITTED",
  "IN_REVIEW",
  "INFO_REQUESTED",
]);

/** The states in which files can be added: API-40.19. */
export const EDITABLE_STATUSES: ReadonlySet<string> = new Set(["DRAFT", "INFO_REQUESTED"]);

/** A claim holds at most this many files (design §6). */
export const MAX_EVIDENCE = 5;

/** A key built from an API code, or the fallback when the copy has no line for it. */
function coded(prefix: string, code: string, fallback: ProviderCopyKey): ProviderCopyKey {
  const key = `${prefix}${code}`;
  return isProviderCopyKey(key) ? key : fallback;
}

export function statusText(status: string, locale: Locale): string {
  const key = `wp.claim.status.${status}`;
  return isProviderCopyKey(key) ? tp(locale, key) : status;
}

/** U30: every reason code has its line, and an unknown one points at the team's note. */
export function reasonText(code: string, locale: Locale): string {
  return tp(locale, coded("wp.claim.reason.", code, "wp.claim.reason.unknown"));
}

export function evidenceTypeText(evidenceType: string, locale: Locale): string {
  const key = `wp.claim.evidence.${evidenceType}`;
  return isProviderCopyKey(key) ? tp(locale, key) : evidenceType;
}

export function evidenceStatusText(status: string, locale: Locale): string {
  const key = `wp.claim.evidenceStatus.${status}`;
  return isProviderCopyKey(key) ? tp(locale, key) : status;
}

/** A date in the page's language, as Bengaluru reads it. */
export function dateText(instant: string, locale: Locale): string {
  return new Intl.DateTimeFormat(`${locale}-IN`, {
    dateStyle: "medium",
    timeZone: "Asia/Kolkata",
  }).format(new Date(instant));
}

/** A date and time in the page's language, for the timeline. */
export function dateTimeText(instant: string, locale: Locale): string {
  return new Intl.DateTimeFormat(`${locale}-IN`, {
    dateStyle: "medium",
    timeStyle: "short",
    timeZone: "Asia/Kolkata",
  }).format(new Date(instant));
}

/** What a submission still needs (U37): a missing group's line, in the API's order. */
export function missingEvidence(
  claim: Pick<Claim, "requiredEvidence" | "evidence">,
): ProviderCopyKey[] {
  const attached = new Set(claim.evidence.map((item) => item.evidenceType));
  return claim.requiredEvidence
    .filter((group) => !group.anyOf.some((type) => attached.has(type)))
    .map((group) => (group.kind === "PRESENCE" ? "wp.claim.needPhoto" : "wp.claim.needDocument"));
}

/** The document types a claim takes, then the photo: the upload's radios (U33). */
export function attachableTypes(claim: Pick<Claim, "requiredEvidence">): string[] {
  return claim.requiredEvidence.flatMap((group) => group.anyOf);
}

/**
 * Whether the person may remove an item (API-40.19b): any while DRAFT; while INFO_REQUESTED only
 * those added after the latest request. The API decides again.
 */
export function isRemovable(
  claim: Pick<Claim, "status" | "history">,
  item: ClaimEvidence,
): boolean {
  if (claim.status === "DRAFT") return true;
  if (claim.status !== "INFO_REQUESTED") return false;
  const requests = claim.history.filter((entry) => entry.status === "INFO_REQUESTED");
  const latest = requests.reduce((last, entry) => Math.max(last, Date.parse(entry.at)), 0);
  return Date.parse(item.createdAt) > latest;
}
