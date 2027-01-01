import type { Claim, ClaimEvidence } from "@/lib/claims-api";
import { isProviderCopyKey, tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { WORK_PHOTO } from "@/lib/evidence-upload";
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

/** One submission holds at most this many files: a draft, a reply or an appeal (DEC-066). */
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

/** True when a photo of their work will do, as the business has no shop on record (ST-120). */
export function takesWorkPhoto(claim: Pick<Claim, "requiredEvidence">): boolean {
  return attachableTypes(claim).includes(WORK_PHOTO);
}

/** The missing photo's line; a work photo that counts no more says why (ST-120). */
function photoNeedOf(claim: Pick<Claim, "requiredEvidence">, attached: ReadonlySet<string>) {
  if (takesWorkPhoto(claim)) return "wp.claim.needPhotoOrWork";
  return attached.has(WORK_PHOTO) ? "wp.claim.needPhotoNotWork" : "wp.claim.needPhoto";
}

/** Whether our staff deleted the file (DEC-128). */
export const isDeleted = (item: Pick<ClaimEvidence, "deletedReason">): boolean =>
  typeof item.deletedReason === "string";

/** What a submission still needs (U37): a missing group's line, in the API's order. */
export function missingEvidence(
  claim: Pick<Claim, "requiredEvidence" | "evidence">,
): ProviderCopyKey[] {
  const attached = new Set(
    claim.evidence.filter((item) => !isDeleted(item)).map((item) => item.evidenceType),
  );
  return claim.requiredEvidence
    .filter((group) => !group.anyOf.some((type) => attached.has(type)))
    .map((group) =>
      group.kind === "PRESENCE" ? photoNeedOf(claim, attached) : "wp.claim.needDocument",
    );
}

/** The document types a claim takes, then the photos: the upload's radios (U33). */
export function attachableTypes(claim: Pick<Claim, "requiredEvidence">): string[] {
  return claim.requiredEvidence.flatMap((group) => group.anyOf);
}

type RoundClaim = Pick<Claim, "status" | "history" | "appealable">;

/**
 * When the claim's open round of files began (API-40.19, DEC-066; as the API's
 * `EvidenceRules.RoundStartedAtSql`): a DRAFT's round holds every file, a reply's the files since
 * the latest information request, an appeal's those since the rejection while the claim is
 * `appealable`. Null when the claim takes no files. A state with no history line counts every
 * file, as the API falls back to the claim's creation.
 */
export function roundStartedAt(claim: RoundClaim): number | null {
  if (claim.status === "DRAFT") return Number.NEGATIVE_INFINITY;
  const isOpen =
    claim.status === "INFO_REQUESTED" || (claim.status === "REJECTED" && claim.appealable);
  if (!isOpen) return null;
  return claim.history
    .filter((entry) => entry.status === claim.status)
    .reduce((last, entry) => Math.max(last, Date.parse(entry.at)), 0);
}

/** Whether files can be added now (API-40.19): a draft, a reply, or an appeal not yet sent. */
export function takesFiles(claim: RoundClaim): boolean {
  return roundStartedAt(claim) !== null;
}

/**
 * Whether a file is in the open round: it counts towards its 5 and can be removed (API-40.19b).
 * One that our staff deleted is in no round.
 */
export function isInRound(
  claim: RoundClaim,
  item: Pick<ClaimEvidence, "createdAt" | "deletedReason">,
): boolean {
  const startedAt = roundStartedAt(claim);
  return startedAt !== null && !isDeleted(item) && Date.parse(item.createdAt) > startedAt;
}

/** The open round's files: what a reply or an appeal sends, and what its "n of 5" counts. */
export function roundFiles(claim: RoundClaim & Pick<Claim, "evidence">): ClaimEvidence[] {
  return claim.evidence.filter((item) => isInRound(claim, item));
}

/** The ids an appeal names, sorted, so the same files are always the same body (design §4.7). */
export function appealFileIds(claim: RoundClaim & Pick<Claim, "evidence">): string[] {
  return roundFiles(claim)
    .map((item) => item.id)
    .sort();
}
