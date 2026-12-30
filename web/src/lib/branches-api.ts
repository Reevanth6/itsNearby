import {
  ApiError,
  type CallGuard,
  type FieldProblem,
  getWithSession,
  sendWithSession,
} from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { CONSENTS_FIRST, isConsentRequired } from "@/lib/missing-consents";
import { isNumber, isObject, isText, isTextOrNull } from "@/lib/shape";

// A branch's reads and writes for the provider pages (ST-053 slice c1; design §33.2, §33.10;
// API-40.6, API-40.6a, API-40.7). Every call takes the page's guard, so nothing is read or sent
// for a person who has signed out (security S-56). The API decides every rule; these calls only
// say what an answer means, keeping a refusal's code for the page to explain.

const BRANCHES = "/v1/provider/branches";
const GEOCODE_PATH = "/v1/provider/geo/geocode-address";

export const STOREFRONT = "STOREFRONT";
/** A branch that was never published. */
export const DRAFT = "DRAFT";
export const PUBLISHED = "PUBLISHED";
export const HIDDEN = "HIDDEN";
/** What its owner can publish: customers don't find it until then. */
export const PUBLISHABLE_STATUSES: ReadonlySet<string> = new Set([DRAFT, HIDDEN]);
export const SERVICE_AREA_ONLY = "SERVICE_AREA_ONLY";
export const HYBRID = "HYBRID";
export const LOCATION_TYPES = [STOREFRONT, SERVICE_AREA_ONLY, HYBRID] as const;

export const OWNER_GPS = "OWNER_GPS";
export const GEOCODED_ADDRESS = "GEOCODED_ADDRESS";

/** The permission API-40.6 needs to add a branch; the web shows "Add branch" by it (S-57, m4). */
export const CREATE_BRANCH_PERMISSION = "business.profile.edit";

/** A shop's public point and its address text (a storefront or hybrid branch only, LOC-05). */
export type BranchLocation = { lat: number; lon: number; addressText: string | null };

/** A locality by id with its names (§33.8 M2), so a saved choice can be shown. */
export type LocalityName = { id: string; name: string; nameKn: string | null };

/** A location waiting for staff, and why (AC-c10); customers see the previous one meanwhile. */
export type LocationReview = {
  reason: string;
  pending: { addressText: string | null } | null;
};

/** A service-area provider's own address: shown only to its editors, never public (LOC-05). */
export type PrivateAddress = {
  line1: string;
  line2: string | null;
  landmark: string | null;
  pincode: string;
};

/**
 * An area a branch serves, as API-40.7 and 40.8 read it back: never a centre or a shape (LOC-05).
 * A radius names the locality it is drawn around; a drawn POLYGON has neither (§33.8 M1).
 */
export type ServiceArea = {
  kind: string;
  radiusKm: number | null;
  localityIds: string[] | null;
  aroundLocalityId: string | null;
  localities?: LocalityName[] | null;
  aroundLocality?: LocalityName | null;
};

/** A contact as its owner reads it back, with whether customers see it (ST-041 S-5). */
export type BranchContact = { kind: string; value: string; isPrimary: boolean; isPublic: boolean };

/** API-40.7: a branch as the people who run it see it; only the fields these pages use. */
export type ProviderBranch = {
  id: string;
  businessId: string;
  name: string;
  nameKn: string | null;
  locationType: string;
  status: string;
  publicLocation: BranchLocation | null;
  localityId: string | null;
  /** Missing from the previous API (§33.10 item 1): no locality line rather than an id. */
  locality?: LocalityName | null;
  pincode: string | null;
  locationSource: string | null;
  locationAccuracyM: number | null;
  isLocationApproximate: boolean;
  locationReview: LocationReview | null;
  privateAddress: PrivateAddress | null;
  serviceAreas: ServiceArea[];
  contacts: BranchContact[];
  version: number;
};

/** A shop's location as the owner gives it: the phone's point, or the address for the server. */
export type ShopLocationInput =
  | { source: typeof OWNER_GPS; addressText: string; lat: number; lon: number; accuracyM: number }
  | { source: typeof GEOCODED_ADDRESS; addressText: string };

/** A service-area provider's address: no point (S-58), the locality chosen by name. */
export type PrivateAddressInput = {
  line1: string;
  line2: string | null;
  landmark: string | null;
  pincode: string;
};

/** Where a branch is: a shop's location with its locality and pincode, or a private address. */
export type PlaceInput =
  | { publicLocation: ShopLocationInput; localityId: string; pincode: string }
  | { privateAddress: PrivateAddressInput; localityId: string };

export type NewBranch = {
  businessId: string;
  name: string;
  nameKn: string | null;
  locationType: string;
} & PlaceInput;

export type BranchChanges = Partial<{ name: string; nameKn: string | null } & PlaceInput>;

/** API-40.6a's question: the address of a shop, never a private one (S-58). */
export type AddressQuestion = {
  line1: string;
  landmark: string | null;
  localityId: string;
  pincode: string;
};

/** API-40.6a's answer; `lookupsLeft` is null when the API doesn't send it (one release). */
export type GeocodedAddress = {
  point: { lat: number; lon: number };
  confidence: number;
  lookupsLeft: number | null;
};

/** What a call came to. `refused` keeps a 409's or 422's code; `lookup-down` is the geocoder. */
export type BranchOutcome<T> =
  | { status: "found"; value: T }
  | { status: "signed-out" }
  | { status: "not-found" }
  | { status: "conflict" }
  | { status: "refused"; code: string }
  | { status: "invalid"; fields: readonly FieldProblem[] }
  | { status: "rate-limited"; retryAfterSeconds: number | null }
  | { status: "lookup-down" }
  | { status: "offline" }
  | { status: "unavailable" };

export type BranchRefusal = Exclude<BranchOutcome<never>, { status: "found" }>;

const DEPENDENCY_UNAVAILABLE = "dependency_unavailable";

/** API-40.7 GET: the branch, with its private address for an editor (S-56: guarded). */
export function readBranch(
  branchId: string,
  guard: CallGuard,
): Promise<BranchOutcome<ProviderBranch>> {
  return attempt(async () => {
    const response = await getWithSession(branchPath(branchId), guard);
    return shaped(await response.json(), isProviderBranch);
  });
}

/** API-40.6: a new draft branch; one Idempotency-Key per attempt, so a lost answer adds none. */
export function createBranch(
  branch: NewBranch,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<BranchOutcome<ProviderBranch>> {
  return attempt(async () => {
    const headers = { "Idempotency-Key": idempotencyKey };
    const response = await sendWithSession(BRANCHES, "POST", branch, headers, guard);
    return shaped(await response.json(), isProviderBranch);
  });
}

/** API-40.7 PATCH, at the version read: someone else's save in between is refused (412). */
export function updateBranch(
  branch: Pick<ProviderBranch, "id" | "version">,
  changes: BranchChanges,
  guard: CallGuard,
): Promise<BranchOutcome<ProviderBranch>> {
  return attempt(async () => {
    const headers = { "If-Match": `"${branch.version}"` };
    const response = await sendWithSession(branchPath(branch.id), "PATCH", changes, headers, guard);
    return shaped(await response.json(), isProviderBranch);
  });
}

/** API-40.6a: where a shop's address probably is, for the owner to confirm before saving. */
export function lookUpAddress(
  question: AddressQuestion,
  guard: CallGuard,
): Promise<BranchOutcome<GeocodedAddress>> {
  return attempt(async () => {
    const response = await sendWithSession(GEOCODE_PATH, "POST", question, undefined, guard);
    const body = shaped(await response.json(), isGeocodedAddress);
    const left = body.lookupsLeft;
    return {
      point: { lat: body.point.lat, lon: body.point.lon },
      confidence: body.confidence,
      lookupsLeft: typeof left === "number" ? left : null,
    };
  });
}

/** The API's problem (03 §4.2) as what the page explains; anything else is unavailable. */
export function branchRefusalOf(error: unknown): BranchRefusal {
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
      return { status: "refused", code: error.code };
    case 412:
      return { status: "conflict" };
    case 422:
      return error.fieldErrors.length > 0
        ? { status: "invalid", fields: error.fieldErrors }
        : { status: "refused", code: error.code };
    case 429:
      return { status: "rate-limited", retryAfterSeconds: error.retryAfterSeconds };
    case 503:
      return error.code === DEPENDENCY_UNAVAILABLE
        ? { status: "lookup-down" }
        : { status: "unavailable" };
    default:
      return { status: "unavailable" };
  }
}

export function branchPath(branchId: string): string {
  return `${BRANCHES}/${encodeURIComponent(branchId)}`;
}

export async function attempt<T>(call: () => Promise<T>): Promise<BranchOutcome<T>> {
  try {
    return { status: "found", value: await call() };
  } catch (error) {
    return branchRefusalOf(error);
  }
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
export function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Branch answer could not be read");
  reportUnreadable("provider");
  throw new Error("Unexpected branch answer");
}

export { isNumber, isObject, isText, isTextOrNull } from "@/lib/shape";

function isPoint(value: unknown): value is { lat: number; lon: number } {
  return isObject(value) && isNumber(value.lat) && isNumber(value.lon);
}

function isLocation(value: unknown): boolean {
  return value === null || (isPoint(value) && isTextOrNull((value as BranchLocation).addressText));
}

export function isLocality(value: unknown): boolean {
  return (
    value === null ||
    (isObject(value) && isText(value.id) && isText(value.name) && isTextOrNull(value.nameKn))
  );
}

function isReview(value: unknown): boolean {
  if (value === null) return true;
  if (!isObject(value) || !isText(value.reason)) return false;
  const pending = value.pending;
  return pending === null || (isObject(pending) && isTextOrNull(pending.addressText));
}

function isPrivateAddress(value: unknown): boolean {
  return (
    value === null ||
    (isObject(value) &&
      isText(value.line1) &&
      isText(value.pincode) &&
      isTextOrNull(value.line2) &&
      isTextOrNull(value.landmark))
  );
}

const isList = (value: unknown, isItem: (item: unknown) => boolean): boolean =>
  Array.isArray(value) && value.every(isItem);

function isServiceArea(value: unknown): boolean {
  return (
    isObject(value) &&
    isText(value.kind) &&
    (value.radiusKm === null || isNumber(value.radiusKm)) &&
    (value.localityIds === null || isList(value.localityIds, isText)) &&
    isTextOrNull(value.aroundLocalityId) &&
    (value.localities === undefined ||
      value.localities === null ||
      isList(value.localities, isLocality)) &&
    (value.aroundLocality === undefined || isLocality(value.aroundLocality))
  );
}

export function isContact(value: unknown): value is BranchContact {
  return (
    isObject(value) &&
    isText(value.kind) &&
    isText(value.value) &&
    typeof value.isPrimary === "boolean" &&
    typeof value.isPublic === "boolean"
  );
}

export function isServiceAreaList(value: unknown): value is ServiceArea[] {
  return isList(value, isServiceArea);
}

export function isProviderBranch(value: unknown): value is ProviderBranch {
  return (
    isObject(value) &&
    ["id", "businessId", "name", "locationType", "status"].every((key) => isText(value[key])) &&
    ["nameKn", "localityId", "pincode", "locationSource"].every((key) =>
      isTextOrNull(value[key]),
    ) &&
    (value.locationAccuracyM === null || isNumber(value.locationAccuracyM)) &&
    typeof value.isLocationApproximate === "boolean" &&
    isNumber(value.version) &&
    isLocation(value.publicLocation) &&
    (value.locality === undefined || isLocality(value.locality)) &&
    isReview(value.locationReview) &&
    isPrivateAddress(value.privateAddress) &&
    isServiceAreaList(value.serviceAreas) &&
    isList(value.contacts, isContact)
  );
}

function isGeocodedAddress(
  value: unknown,
): value is { point: { lat: number; lon: number }; confidence: number; lookupsLeft?: unknown } {
  return isObject(value) && isPoint(value.point) && isNumber(value.confidence);
}
