import { ApiError, type FieldProblem, getWithSession, sendWithSession } from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";
import type { Locale } from "@/lib/i18n";
import { CONSENTS_FIRST, isConsentRequired } from "@/lib/missing-consents";

// The provider dashboard's reads and writes (ST-053 slice b; design §17.3, §21.4; API-40.1,
// API-40.4, API-40.6b, API-40.15, API-10.8). The API enforces every role and rule; these calls
// only say what an answer means. 403 and 404 are one refusal (design §12: one message).

const PROVIDER = "/v1/provider";

/** API-40.1: a business the caller works on. */
export type MyBusiness = {
  id: string;
  name: string;
  /** The Kannada name, for a Kannada page (AC-b10, UX §26 U23). */
  nameKn: string | null;
  roles: string[];
  verificationStatus: string;
  publicationStatus: string;
  managementStatus: string;
  operationalStatus: string;
  branchCount: number;
};

/** DEC-055: the names waiting for staff review, sent only to an editor. */
export type PendingName = {
  displayName: string;
  displayNameKn: string | null;
  requestedAt: string;
};

/**
 * ST-121 (DEC-107): the business's `website` waits for staff, sent only to an editor. `approved` is
 * what customers see meanwhile, null for none.
 */
export type WebsiteReview = { approved: string | null };

/**
 * DEC-105: what the owner wrote while their claim was checked, sent only to them. Null words are
 * ones they wrote none of, not ones to take off the listing.
 */
export type ClaimDraft = {
  claimId: string;
  displayName: string;
  description: string | null;
  website: string | null;
  keptAt: string;
};

/** API-40.4: the business as the people who run it see it. */
export type ProviderBusiness = {
  id: string;
  displayName: string;
  displayNameKn: string | null;
  primaryCategoryId: string;
  categoryIds: string[];
  description: string | null;
  website: string | null;
  verificationStatus: string;
  publicationStatus: string;
  managementStatus: string;
  operationalStatus: string;
  operationalReasonCode: string | null;
  reopensOn: string | null;
  branchCount: number;
  /** The branches customers can see: what a permanent closure changes for them (UX §26 U13). */
  publishedBranchCount: number;
  roles: string[];
  permissions: string[];
  pendingName?: PendingName;
  websiteReview?: WebsiteReview;
  claimDraft?: ClaimDraft;
  version: number;
};

/** API-40.6b: a branch in its business's list; no address and no point (LOC-05). */
export type BranchSummary = {
  id: string;
  name: string;
  nameKn: string | null;
  status: string;
  locationType: string;
  /** The locality's name in the page's language; never an address (LOC-05). */
  localityName: string | null;
  version: number;
  publishBlockers: string[];
  hasHours: boolean;
  locationReview: { reason: string } | null;
  liveStatus: { status: string; expiresAt: string; isCurrent: boolean } | null;
  /** Its place came from the typed address (ADR-13 safeguard 3). The previous API sends none. */
  isLocationApproximate?: boolean;
};

/** The fields an API-40.4 PATCH may change from the web (categories stay read-only, §20 U5). */
export type BusinessChanges = Partial<
  Pick<ProviderBusiness, "displayName" | "displayNameKn" | "description" | "website">
>;

/** An API-40.15 change: the status, its reason code, and an optional reopening date. */
export type OperationalChange = { status: string; reasonCode: string; reopensOn: string | null };

export type OperationalSaved = {
  operationalStatus: string;
  reasonCode: string;
  reopensOn: string | null;
  version: number;
};

/** What a call came to, in the words the provider pages explain (design §12). */
export type ProviderOutcome<T> =
  | { status: "found"; value: T }
  | { status: "signed-out" }
  | { status: "not-found" }
  | { status: "conflict" }
  | { status: "invalid"; fields: readonly FieldProblem[] }
  | { status: "not-allowed" }
  | { status: "rate-limited"; retryAfterSeconds: number | null }
  | { status: "unavailable" };

export type ProviderRefusal = Exclude<ProviderOutcome<never>, { status: "found" }>;

export function readMyBusinesses(): Promise<ProviderOutcome<MyBusiness[]>> {
  return attempt(async () => {
    const body: unknown = await (await getWithSession(`${PROVIDER}/businesses`)).json();
    return shaped(body, isBusinessList).items;
  });
}

export function readBusiness(businessId: string): Promise<ProviderOutcome<ProviderBusiness>> {
  return attempt(async () => {
    const response = await getWithSession(businessPath(businessId));
    return shaped(await response.json(), isProviderBusiness);
  });
}

/** API-40.6b, with names in the page's language. */
export function readBusinessBranches(
  businessId: string,
  locale: Locale,
): Promise<ProviderOutcome<BranchSummary[]>> {
  return attempt(async () => {
    const path = `${businessPath(businessId)}/branches?${new URLSearchParams({ lang: locale })}`;
    return shaped(await (await getWithSession(path)).json(), isBranchList).items;
  });
}

/** API-40.4, at the version read: someone else's save in between is refused (412). */
export function updateBusiness(
  business: Pick<ProviderBusiness, "id" | "version">,
  changes: BusinessChanges,
): Promise<ProviderOutcome<ProviderBusiness>> {
  return attempt(async () => {
    const response = await sendWithSession(businessPath(business.id), "PATCH", changes, {
      "If-Match": `"${business.version}"`,
    });
    return shaped(await response.json(), isProviderBusiness);
  });
}

/** API-40.15, at the version read. */
export function setOperationalStatus(
  business: Pick<ProviderBusiness, "id" | "version">,
  change: OperationalChange,
): Promise<ProviderOutcome<OperationalSaved>> {
  return attempt(async () => {
    const response = await sendWithSession(
      `${businessPath(business.id)}/operational-status`,
      "POST",
      change,
      { "If-Match": `"${business.version}"` },
    );
    return shaped(await response.json(), isOperationalSaved);
  });
}

/** API-10.8: the account's language. Whether it was saved; the page switches either way. */
export async function saveLanguage(locale: Locale): Promise<boolean> {
  try {
    await sendWithSession("/v1/me", "PATCH", { preferredLocale: locale });
    return true;
  } catch {
    return false;
  }
}

/** The API's problem (03 §4.2) as a provider refusal; anything else is unavailable. */
export function providerRefusalOf(error: unknown): ProviderRefusal {
  if (!(error instanceof ApiError)) return { status: "unavailable" };
  switch (error.status) {
    case 400:
      return { status: "invalid", fields: error.fieldErrors };
    case 401:
      return { status: "signed-out" };
    case 403:
      return isConsentRequired(error) ? CONSENTS_FIRST : { status: "not-found" };
    case 404:
      return { status: "not-found" };
    case 412:
      return { status: "conflict" };
    case 422:
      return error.code === "invalid_state_transition"
        ? { status: "not-allowed" }
        : { status: "invalid", fields: error.fieldErrors };
    case 429:
      return { status: "rate-limited", retryAfterSeconds: error.retryAfterSeconds };
    default:
      return { status: "unavailable" };
  }
}

function businessPath(businessId: string): string {
  return `${PROVIDER}/businesses/${encodeURIComponent(businessId)}`;
}

async function attempt<T>(call: () => Promise<T>): Promise<ProviderOutcome<T>> {
  try {
    return { status: "found", value: await call() };
  } catch (error) {
    return providerRefusalOf(error);
  }
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Provider answer could not be read");
  reportUnreadable("provider");
  throw new Error("Unexpected provider answer");
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

const isText = (value: unknown): value is string => typeof value === "string";
const isTextOrNull = (value: unknown): boolean => value === null || isText(value);
const isTexts = (value: unknown): value is string[] => Array.isArray(value) && value.every(isText);

function hasTexts(value: Record<string, unknown>, keys: readonly string[]): boolean {
  return keys.every((key) => isText(value[key]));
}

function isMyBusiness(value: unknown): value is MyBusiness {
  return (
    isObject(value) &&
    hasTexts(value, ["id", "name", "verificationStatus", "publicationStatus"]) &&
    hasTexts(value, ["managementStatus", "operationalStatus"]) &&
    isTextOrNull(value.nameKn) &&
    isTexts(value.roles) &&
    typeof value.branchCount === "number"
  );
}

function isBusinessList(value: unknown): value is { items: MyBusiness[] } {
  return isObject(value) && Array.isArray(value.items) && value.items.every(isMyBusiness);
}

function isPendingName(value: unknown): boolean {
  return (
    value === undefined ||
    (isObject(value) &&
      hasTexts(value, ["displayName", "requestedAt"]) &&
      isTextOrNull(value.displayNameKn))
  );
}

function isWebsiteReview(value: unknown): boolean {
  return value === undefined || (isObject(value) && isTextOrNull(value.approved));
}

function isClaimDraft(value: unknown): boolean {
  return (
    value === undefined ||
    (isObject(value) &&
      hasTexts(value, ["claimId", "displayName", "keptAt"]) &&
      isTextOrNull(value.description) &&
      isTextOrNull(value.website))
  );
}

function isProviderBusiness(value: unknown): value is ProviderBusiness {
  return (
    isObject(value) &&
    hasTexts(value, ["id", "displayName", "primaryCategoryId", "verificationStatus"]) &&
    hasTexts(value, ["publicationStatus", "managementStatus", "operationalStatus"]) &&
    ["displayNameKn", "description", "website"].every((key) => isTextOrNull(value[key])) &&
    ["operationalReasonCode", "reopensOn"].every((key) => isTextOrNull(value[key])) &&
    [value.categoryIds, value.roles, value.permissions].every(isTexts) &&
    typeof value.branchCount === "number" &&
    typeof value.publishedBranchCount === "number" &&
    typeof value.version === "number" &&
    isPendingName(value.pendingName) &&
    isWebsiteReview(value.websiteReview) &&
    isClaimDraft(value.claimDraft)
  );
}

function isLiveStatus(value: unknown): boolean {
  return (
    value === null ||
    (isObject(value) &&
      hasTexts(value, ["status", "expiresAt"]) &&
      typeof value.isCurrent === "boolean")
  );
}

function isBranchSummary(value: unknown): value is BranchSummary {
  return (
    isObject(value) &&
    hasTexts(value, ["id", "name", "status", "locationType"]) &&
    isTextOrNull(value.nameKn) &&
    isTextOrNull(value.localityName) &&
    typeof value.version === "number" &&
    isTexts(value.publishBlockers) &&
    typeof value.hasHours === "boolean" &&
    (value.locationReview === null ||
      (isObject(value.locationReview) && isText(value.locationReview.reason))) &&
    isLiveStatus(value.liveStatus) &&
    ["undefined", "boolean"].includes(typeof value.isLocationApproximate)
  );
}

function isBranchList(value: unknown): value is { items: BranchSummary[] } {
  return isObject(value) && Array.isArray(value.items) && value.items.every(isBranchSummary);
}

function isOperationalSaved(value: unknown): value is OperationalSaved {
  return (
    isObject(value) &&
    hasTexts(value, ["operationalStatus", "reasonCode"]) &&
    isTextOrNull(value.reopensOn) &&
    typeof value.version === "number"
  );
}
