import {
  ApiError,
  type CallGuard,
  type FieldProblem,
  getWithSession,
  sendWithSession,
} from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { CONSENTS_FIRST, isConsentRequired } from "@/lib/missing-consents";

// The calls of onboarding and the claim page (ST-053 slice f; design §27.1, §28.1 A7, §30 item 3):
// API-40.2, API-40.3, API-40.18 to API-40.23. Their refusals keep the API's code, and a create's
// 409 keeps its candidates, because each one is explained differently. The API enforces every
// rule; these calls only say what an answer means.

const PROVIDER = "/v1/provider";

/** API-40.21 reads one page of this size: the most a person has (3 open, the rest closed). */
export const CLAIM_LIST_LIMIT = 50;

/** API-40.2: a business the person may mean. Never its score or area on the page (UX §28.3 U32). */
export type DuplicateCandidate = { businessId: string; name: string; claimable: boolean };

/** API-40.3's answer, as far as onboarding uses it. */
export type CreatedBusiness = { id: string; displayName: string };

export type NewBusiness = {
  displayName: string;
  displayNameKn: string | null;
  primaryCategoryId: string;
  categoryIds: string[];
  description: string | null;
};

export type ClaimTarget = { businessId: string; name: string };

export type ClaimEvidence = {
  id: string;
  evidenceType: string;
  status: string;
  hasReference: boolean;
  createdAt: string;
};

/** API-40.21 ClaimDto: never a file, a reviewer or another claimant. */
export type Claim = {
  id: string;
  status: string;
  claimType: string;
  relationship: string;
  target: ClaimTarget;
  requiredEvidence: { kind: string; anyOf: string[] }[];
  evidence: ClaimEvidence[];
  decisionReasonCode: string | null;
  decisionNote: string | null;
  infoRequested: string | null;
  appealable: boolean;
  /** While a DRAFT: closed after it, files and note deleted (DEC-099). An older API has none. */
  submitBy?: string | null;
  respondBy: string | null;
  appealBy: string | null;
  appealClosedReason: string | null;
  history: { status: string; at: string }[];
  createdAt: string;
};

/** API-40.21's item; `appealable` from the read's own rule (§33.1), false from the previous API. */
export type ClaimSummary = Pick<
  Claim,
  "id" | "status" | "claimType" | "target" | "createdAt" | "appealable"
>;

export type NewClaim = { businessId: string; relationship: string; note: string | null };

export type NewEvidence = { evidenceType: string; mediaAssetId: string; reference: string | null };

/** What a call came to. `refused` keeps a 409's or 422's code; the page says what each means. */
export type ClaimsOutcome<T> =
  | { status: "found"; value: T }
  | { status: "signed-out" }
  | { status: "not-found" }
  | { status: "refused"; code: string }
  | { status: "invalid"; fields: readonly FieldProblem[] }
  | { status: "duplicates"; candidates: DuplicateCandidate[] }
  | { status: "rate-limited"; retryAfterSeconds: number | null }
  | { status: "too-large" }
  | { status: "wrong-type" }
  | { status: "offline" }
  | { status: "unavailable" };

export type ClaimsRefusal = Exclude<ClaimsOutcome<never>, { status: "found" }>;

/** API-40.2, from the Search button only (U32). The phone is optional. */
export function checkDuplicates(
  name: string,
  phone: string | null,
  guard: CallGuard,
): Promise<ClaimsOutcome<DuplicateCandidate[]>> {
  return attempt(async () => {
    const body = phone === null ? { name } : { name, phone };
    const path = `${PROVIDER}/businesses/duplicate-check`;
    const response = await sendWithSession(path, "POST", body, undefined, guard);
    return shaped(await response.json(), isCandidateList).candidates.map(candidateOf);
  });
}

/** API-40.3. Unacknowledged, a name match since the check is a 409 with its candidates. */
export function createBusiness(
  business: NewBusiness,
  acknowledgeDuplicates: boolean,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<ClaimsOutcome<CreatedBusiness>> {
  return attempt(async () => {
    const response = await sendWithSession(
      `${PROVIDER}/businesses`,
      "POST",
      { ...business, acknowledgeDuplicates },
      { "Idempotency-Key": idempotencyKey },
      guard,
    );
    return shaped(await response.json(), isCreatedBusiness);
  });
}

/** API-40.18: the server decides the claim's type (f0, design §29 item 1). */
export function createClaim(
  claim: NewClaim,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<ClaimsOutcome<Claim>> {
  return claimCall(`${PROVIDER}/claims`, { body: claim, idempotencyKey }, guard);
}

/** API-40.21, the first page, newest first. */
export function listClaims(): Promise<ClaimsOutcome<ClaimSummary[]>> {
  return attempt(async () => {
    const path = `${PROVIDER}/claims?${new URLSearchParams({ limit: String(CLAIM_LIST_LIMIT) })}`;
    const items = shaped(await (await getWithSession(path)).json(), isClaimList).items;
    return items.map((item) => ({ ...item, appealable: item.appealable === true }));
  });
}

export function readClaim(claimId: string): Promise<ClaimsOutcome<Claim>> {
  return attempt(async () =>
    shaped(await (await getWithSession(claimPath(claimId))).json(), isClaim),
  );
}

export function withdrawClaim(
  claimId: string,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<ClaimsOutcome<Claim>> {
  return claimCall(`${claimPath(claimId)}/withdraw`, { idempotencyKey }, guard);
}

export function submitClaim(
  claimId: string,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<ClaimsOutcome<Claim>> {
  return claimCall(`${claimPath(claimId)}/submit`, { idempotencyKey }, guard);
}

/** API-40.23's body: the reason and the files added since the rejection, sorted (DEC-066). */
export type AppealBody = { reason: string; evidenceIds: readonly string[] };

export function appealClaim(
  claimId: string,
  appeal: AppealBody,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<ClaimsOutcome<Claim>> {
  const body = { reason: appeal.reason, evidenceIds: appeal.evidenceIds };
  return claimCall(`${claimPath(claimId)}/appeals`, { body, idempotencyKey }, guard);
}

/**
 * API-40.22, naming the files added since the request. It takes no key: after a lost answer the
 * page reads the claim again (§28.1).
 */
export function respondToClaim(
  claimId: string,
  note: string,
  evidenceIds: readonly string[],
  guard: CallGuard,
): Promise<ClaimsOutcome<Claim>> {
  return claimCall(`${claimPath(claimId)}/respond`, { body: { note, evidenceIds } }, guard);
}

/** API-40.19. The reference (a GSTIN) goes only with a GST certificate. */
export function attachEvidence(
  claimId: string,
  evidence: NewEvidence,
  guard: CallGuard,
): Promise<ClaimsOutcome<ClaimEvidence>> {
  return attempt(async () => {
    const body =
      evidence.reference === null
        ? { evidenceType: evidence.evidenceType, mediaAssetId: evidence.mediaAssetId }
        : evidence;
    const path = `${claimPath(claimId)}/evidence`;
    const response = await sendWithSession(path, "POST", body, undefined, guard);
    return shaped(await response.json(), isEvidence);
  });
}

/** API-40.19b: 204, so there is nothing to read back. */
export function removeEvidence(
  claimId: string,
  evidenceId: string,
  guard: CallGuard,
): Promise<ClaimsOutcome<true>> {
  return attempt(async () => {
    try {
      const path = `${claimPath(claimId)}/evidence/${encodeURIComponent(evidenceId)}`;
      await sendWithSession(path, "DELETE", undefined, undefined, guard);
    } catch (error) {
      // A repeat after a lost answer is 404: the file is gone either way (§28.1). Only 204 and
      // 404 count as removed; a 403 is a refusal (security S-49).
      if (!(error instanceof ApiError && error.status === 404)) throw error;
    }
    return true as const;
  });
}

/** The API's problem (03 §4.2) as what the page explains; anything else is unavailable. */
export function claimsRefusalOf(error: unknown): ClaimsRefusal {
  if (!(error instanceof ApiError)) return { status: "unavailable" };
  switch (error.status) {
    case 0:
      return { status: "offline" };
    case 400:
      return { status: "invalid", fields: error.fieldErrors };
    case 401:
      return { status: "signed-out" };
    case 403:
      return isConsentRequired(error) ? CONSENTS_FIRST : { status: "not-found" };
    case 404:
      return { status: "not-found" };
    case 409:
      return conflictOf(error);
    case 413:
      return { status: "too-large" };
    case 415:
      return { status: "wrong-type" };
    case 422:
      return error.fieldErrors.length > 0
        ? { status: "invalid", fields: error.fieldErrors }
        : { status: "refused", code: error.code };
    case 429:
      return { status: "rate-limited", retryAfterSeconds: error.retryAfterSeconds };
    default:
      return { status: "unavailable" };
  }
}

const DUPLICATE_SUSPECTED = "duplicate_business_suspected";

function conflictOf(error: ApiError): ClaimsRefusal {
  if (error.code !== DUPLICATE_SUSPECTED) return { status: "refused", code: error.code };
  if (!isCandidates(error.candidates)) {
    console.warn("Provider answer could not be read");
    reportUnreadable("claims");
    return { status: "unavailable" };
  }
  return { status: "duplicates", candidates: error.candidates.map(candidateOf) };
}

function claimPath(claimId: string): string {
  return `${PROVIDER}/claims/${encodeURIComponent(claimId)}`;
}

/** A claim write (POST) answering the claim. Every write names its person (security S-48). */
function claimCall(
  path: string,
  request: { body?: unknown; idempotencyKey?: string },
  guard: CallGuard,
): Promise<ClaimsOutcome<Claim>> {
  return attempt(async () => {
    const headers =
      request.idempotencyKey === undefined
        ? undefined
        : { "Idempotency-Key": request.idempotencyKey };
    const response = await sendWithSession(path, "POST", request.body, headers, guard);
    return shaped(await response.json(), isClaim);
  });
}

/** A call's answer, or its refusal as `claimsRefusalOf` reads it; shared with the media calls. */
export async function attempt<T>(call: () => Promise<T>): Promise<ClaimsOutcome<T>> {
  try {
    return { status: "found", value: await call() };
  } catch (error) {
    return claimsRefusalOf(error);
  }
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
export function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Provider answer could not be read");
  reportUnreadable("claims");
  throw new Error("Unexpected provider answer");
}

// Only the fields the page shows leave this file: never a score or a locality (U32).
function candidateOf(candidate: DuplicateCandidate): DuplicateCandidate {
  return { businessId: candidate.businessId, name: candidate.name, claimable: candidate.claimable };
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

const isText = (value: unknown): value is string => typeof value === "string";
const isTextOrNull = (value: unknown): boolean => value === null || isText(value);
const isTexts = (value: unknown): value is string[] => Array.isArray(value) && value.every(isText);
const isListOf = (value: unknown, isItem: (item: unknown) => boolean): boolean =>
  Array.isArray(value) && value.every(isItem);

function hasTexts(value: Record<string, unknown>, keys: readonly string[]): boolean {
  return keys.every((key) => isText(value[key]));
}

function isCandidate(value: unknown): value is DuplicateCandidate {
  return (
    isObject(value) &&
    hasTexts(value, ["businessId", "name"]) &&
    typeof value.claimable === "boolean"
  );
}

function isCandidates(value: unknown): value is DuplicateCandidate[] {
  return isListOf(value, isCandidate);
}

function isCandidateList(value: unknown): value is { candidates: DuplicateCandidate[] } {
  return isObject(value) && isCandidates(value.candidates);
}

function isCreatedBusiness(value: unknown): value is CreatedBusiness {
  return isObject(value) && hasTexts(value, ["id", "displayName"]);
}

function isTarget(value: unknown): boolean {
  return isObject(value) && hasTexts(value, ["businessId", "name"]);
}

function isEvidence(value: unknown): value is ClaimEvidence {
  return (
    isObject(value) &&
    hasTexts(value, ["id", "evidenceType", "status", "createdAt"]) &&
    typeof value.hasReference === "boolean"
  );
}

function isRequirement(value: unknown): boolean {
  return isObject(value) && isText(value.kind) && isTexts(value.anyOf);
}

function isHistoryItem(value: unknown): boolean {
  return isObject(value) && hasTexts(value, ["status", "at"]);
}

function isSummary(value: unknown): value is ClaimSummary {
  return (
    isObject(value) &&
    hasTexts(value, ["id", "status", "claimType", "createdAt"]) &&
    isTarget(value.target) &&
    (value.appealable === undefined || typeof value.appealable === "boolean")
  );
}

function isClaimList(value: unknown): value is { items: ClaimSummary[] } {
  return isObject(value) && isListOf(value.items, isSummary);
}

const OPTIONAL_CLAIM_TEXTS = [
  "decisionReasonCode",
  "decisionNote",
  "infoRequested",
  "respondBy",
  "appealBy",
  "appealClosedReason",
] as const;

function isClaim(value: unknown): value is Claim {
  return (
    isSummary(value) &&
    isText((value as Record<string, unknown>).relationship) &&
    isClaimDetail(value as Record<string, unknown>)
  );
}

function isClaimDetail(value: Record<string, unknown>): boolean {
  return (
    isListOf(value.requiredEvidence, isRequirement) &&
    isListOf(value.evidence, isEvidence) &&
    isListOf(value.history, isHistoryItem) &&
    OPTIONAL_CLAIM_TEXTS.every((key) => isTextOrNull(value[key])) &&
    (value.submitBy === undefined || isTextOrNull(value.submitBy)) &&
    typeof value.appealable === "boolean"
  );
}
