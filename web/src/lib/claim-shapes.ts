import type {
  Claim,
  ClaimEvidence,
  ClaimSummary,
  CreatedBusiness,
  DuplicateCandidate,
  ListingDraft,
} from "./claims-api";

// Whether an answer of onboarding's and the claim page's calls has the shape they read (CS-17).
// `claims-api.ts` warns of an answer of another shape and shows it as unavailable.

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

const isText = (value: unknown): value is string => typeof value === "string";
const isTextOrNull = (value: unknown): boolean => value === null || isText(value);
/** A flag that the previous API doesn't send. */
const isFlagOrMissing = (value: unknown): boolean =>
  value === undefined || typeof value === "boolean";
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

export function isCandidates(value: unknown): value is DuplicateCandidate[] {
  return isListOf(value, isCandidate);
}

export function isCandidateList(value: unknown): value is { candidates: DuplicateCandidate[] } {
  return isObject(value) && isCandidates(value.candidates);
}

export function isCreatedBusiness(value: unknown): value is CreatedBusiness {
  return isObject(value) && hasTexts(value, ["id", "displayName"]);
}

function isTarget(value: unknown): boolean {
  return isObject(value) && hasTexts(value, ["businessId", "name"]);
}

export function isEvidence(value: unknown): value is ClaimEvidence {
  return (
    isObject(value) &&
    hasTexts(value, ["id", "evidenceType", "status", "createdAt"]) &&
    (value.deletedReason === undefined || isTextOrNull(value.deletedReason)) &&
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
    isFlagOrMissing(value.appealable) &&
    isFlagOrMissing(value.hasMessage)
  );
}

export function isClaimList(value: unknown): value is { items: ClaimSummary[] } {
  return isObject(value) && isListOf(value.items, isSummary);
}

export function isListingDraft(value: unknown): value is ListingDraft {
  return (
    isObject(value) &&
    isText(value.displayName) &&
    isTextOrNull(value.description) &&
    isTextOrNull(value.website) &&
    ["undefined", "string"].includes(typeof value.keptAt) &&
    ["undefined", "number"].includes(typeof value.version)
  );
}

const OPTIONAL_CLAIM_TEXTS = [
  "decisionReasonCode",
  "decisionNote",
  "infoRequested",
  "respondBy",
  "appealBy",
  "appealClosedReason",
] as const;

export function isClaim(value: unknown): value is Claim {
  return isObject(value) && isText(value.relationship) && isClaimDetail(value) && isSummary(value);
}

function isClaimDetail(value: Record<string, unknown>): boolean {
  return (
    isListOf(value.requiredEvidence, isRequirement) &&
    isListOf(value.evidence, isEvidence) &&
    isListOf(value.history, isHistoryItem) &&
    OPTIONAL_CLAIM_TEXTS.every((key) => isTextOrNull(value[key])) &&
    (value.submitBy === undefined || isTextOrNull(value.submitBy)) &&
    (value.listingDraft === undefined || isListingDraft(value.listingDraft)) &&
    typeof value.appealable === "boolean"
  );
}
