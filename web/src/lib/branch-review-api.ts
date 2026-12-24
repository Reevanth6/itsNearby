import { ApiError, getWithSession, sendWithSession } from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { FACTOR_REQUIRED } from "@/lib/staff-factor";

// The staff checks of flagged branches (ST-051 slice 5; design §26.3, §26.4, §31; security S-16,
// S-17). The API enforces the staff roles, the staff factor and every rule; these calls only say
// what an answer means.

/** The role the person who made a change holds on the business now (S-17), never who they are. */
export type ActorRole = "OWNER" | "BRANCH_MANAGER" | "NONE";

/** A public point and its texts: what customers see, or what the owner proposed for them. */
export type BranchPoint = {
  lat: number;
  lon: number;
  addressText: string | null;
  localityName: string | null;
  pincode: string | null;
  /** Null for a point placed before sources were recorded (0051). */
  source: string | null;
};

export type ProposedPoint = BranchPoint & { accuracyM: number | null };

export type LocationChange = {
  occurredAt: string;
  source: string;
  movedMetres: number | null;
  reason: string | null;
  actorRole: ActorRole;
};

/** One flagged location (§26.3): the current public point and the proposed one. */
export type LocationItem = {
  branchId: string;
  branchName: string;
  businessId: string;
  businessName: string;
  status: string;
  locationType: string;
  version: number;
  reason: string;
  flaggedSince: string;
  current: BranchPoint | null;
  proposed: ProposedPoint | null;
  distanceMetres: number | null;
  recentChanges: LocationChange[];
  changesIn30Days: number;
};

export type ContactChange = { occurredAt: string; previousPhones: string[]; actorRole: ActorRole };

/** One flagged phone change (§26.3): the phones are public already (01 §4.5). */
export type ContactItem = {
  branchId: string;
  branchName: string;
  businessId: string;
  businessName: string;
  status: string;
  locationType: string;
  version: number;
  reason: string;
  flaggedSince: string;
  phones: string[];
  recentChanges: ContactChange[];
  changesIn30Days: number;
};

export type ReviewPage<T> = { items: T[]; nextCursor: string | null };

/** A staff decision (§31, S-16): the staff member's own reason code, and a note for the audit. */
export type BranchDecision = { decision: "CLEAR" | "REJECT"; reasonCode: string; note: string };

/** The answer to a decision (§31, F9). */
export type DecisionSaved = { branchId: string; version: number };

/** Why a call did nothing, in the words the branch pages explain (UX §29). */
export type BranchRefusal =
  | "signed-out"
  | "forbidden"
  | "factor-required"
  | "consent-required"
  | "conflict-of-interest"
  | "not-found"
  | "changed"
  | "invalid"
  | "unavailable";

export type BranchOutcome<T> =
  { status: "done"; value: T } | { status: "refused"; refusal: BranchRefusal };

/** Which list a call reads or decides on. */
export type ReviewKind = "locations" | "contacts";

const PATHS: Readonly<Record<ReviewKind, string>> = {
  locations: "/v1/admin/branch-locations",
  contacts: "/v1/admin/branch-contacts",
};

export function listLocations(
  cursor: string | null,
): Promise<BranchOutcome<ReviewPage<LocationItem>>> {
  return attempt(() => readPage("locations", cursor, isLocationItem));
}

export function listContacts(
  cursor: string | null,
): Promise<BranchOutcome<ReviewPage<ContactItem>>> {
  return attempt(() => readPage("contacts", cursor, isContactItem));
}

/** The flagged location of one branch, as its list item (404 when it isn't flagged now). */
export function findLocation(branchId: string): Promise<BranchOutcome<LocationItem>> {
  return attempt(() => readItem("locations", branchId, isLocationItem));
}

/** The flagged phone change of one branch, as its list item (404 when it isn't flagged now). */
export function findContact(branchId: string): Promise<BranchOutcome<ContactItem>> {
  return attempt(() => readItem("contacts", branchId, isContactItem));
}

/**
 * §26.4 and §31: naming the branch version read (If-Match), so an owner's change in between is
 * refused (412). `idempotencyKey` is one per opened version of the item (F9): a retry of the same
 * decision replays the stored answer, and a reload of a changed branch makes a new one.
 */
export function decide(
  kind: ReviewKind,
  branchId: string,
  version: number,
  idempotencyKey: string,
  decision: BranchDecision,
): Promise<BranchOutcome<DecisionSaved>> {
  return attempt(async () => {
    const note = decision.note.trim();
    const response = await sendWithSession(
      `${PATHS[kind]}/${encodeURIComponent(branchId)}/decision`,
      "POST",
      {
        decision: decision.decision,
        reasonCode: decision.reasonCode,
        note: note === "" ? null : note,
      },
      { "Idempotency-Key": idempotencyKey, "If-Match": `"${version}"` },
    );
    return shaped(await response.json(), isDecisionSaved);
  });
}

async function readPage<T>(
  kind: ReviewKind,
  cursor: string | null,
  isItem: (value: unknown) => value is T,
): Promise<ReviewPage<T>> {
  const query = cursor === null ? "" : `?${new URLSearchParams({ cursor })}`;
  const body: unknown = await (await getWithSession(`${PATHS[kind]}${query}`)).json();
  return shaped(body, (value): value is ReviewPage<T> => isPage(value, isItem));
}

async function readItem<T>(
  kind: ReviewKind,
  branchId: string,
  isItem: (value: unknown) => value is T,
): Promise<T> {
  const path = `${PATHS[kind]}/${encodeURIComponent(branchId)}`;
  return shaped(await (await getWithSession(path)).json(), isItem);
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
class UnexpectedAnswer extends Error {}

function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Branch review answer could not be read");
  reportUnreadable("admin");
  throw new UnexpectedAnswer();
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isNumber(value: unknown): value is number {
  return typeof value === "number" && Number.isFinite(value);
}

function isText(value: unknown): value is string {
  return typeof value === "string";
}

function isTextOrNull(value: unknown): boolean {
  return value === null || isText(value);
}

function isNumberOrNull(value: unknown): boolean {
  return value === null || isNumber(value);
}

function isPage<T>(value: unknown, isItem: (item: unknown) => item is T): value is ReviewPage<T> {
  return (
    isObject(value) &&
    Array.isArray(value.items) &&
    value.items.every(isItem) &&
    isTextOrNull(value.nextCursor)
  );
}

function hasBranchFields(value: Record<string, unknown>): boolean {
  return (
    isText(value.branchId) &&
    isText(value.branchName) &&
    isText(value.businessId) &&
    isText(value.businessName) &&
    isText(value.status) &&
    isText(value.locationType) &&
    isNumber(value.version) &&
    isText(value.reason) &&
    isText(value.flaggedSince) &&
    Array.isArray(value.recentChanges) &&
    isNumber(value.changesIn30Days)
  );
}

function isPoint(value: unknown): value is BranchPoint {
  return (
    isObject(value) &&
    isNumber(value.lat) &&
    isNumber(value.lon) &&
    isTextOrNull(value.addressText) &&
    isTextOrNull(value.localityName) &&
    isTextOrNull(value.pincode) &&
    isTextOrNull(value.source)
  );
}

function isProposedPoint(value: unknown): value is ProposedPoint {
  return isPoint(value) && isNumberOrNull((value as Record<string, unknown>).accuracyM);
}

function isLocationChange(value: unknown): value is LocationChange {
  return (
    isObject(value) &&
    isText(value.occurredAt) &&
    isText(value.source) &&
    isNumberOrNull(value.movedMetres) &&
    isTextOrNull(value.reason) &&
    isText(value.actorRole)
  );
}

function isLocationItem(value: unknown): value is LocationItem {
  return (
    isObject(value) &&
    hasBranchFields(value) &&
    (value.current === null || isPoint(value.current)) &&
    (value.proposed === null || isProposedPoint(value.proposed)) &&
    isNumberOrNull(value.distanceMetres) &&
    (value.recentChanges as unknown[]).every(isLocationChange)
  );
}

function isTextList(value: unknown): value is string[] {
  return Array.isArray(value) && value.every(isText);
}

function isContactChange(value: unknown): value is ContactChange {
  return (
    isObject(value) &&
    isText(value.occurredAt) &&
    isTextList(value.previousPhones) &&
    isText(value.actorRole)
  );
}

function isContactItem(value: unknown): value is ContactItem {
  return (
    isObject(value) &&
    hasBranchFields(value) &&
    isTextList(value.phones) &&
    (value.recentChanges as unknown[]).every(isContactChange)
  );
}

function isDecisionSaved(value: unknown): value is DecisionSaved {
  return isObject(value) && isText(value.branchId) && isNumber(value.version);
}

async function attempt<T>(call: () => Promise<T>): Promise<BranchOutcome<T>> {
  try {
    return { status: "done", value: await call() };
  } catch (error) {
    return { status: "refused", refusal: branchRefusalOf(error) };
  }
}

/** The API's problem (03 §4.2), as a refusal the branch pages explain; else unavailable. */
export function branchRefusalOf(error: unknown): BranchRefusal {
  if (!(error instanceof ApiError)) return "unavailable";
  switch (error.status) {
    case 400:
    case 422:
      return "invalid";
    case 401:
      return "signed-out";
    case 403:
      if (error.code === FACTOR_REQUIRED) return "factor-required";
      if (error.code === "consent_required") return "consent-required";
      return error.code === "conflict_of_interest" ? "conflict-of-interest" : "forbidden";
    case 404:
      return "not-found";
    case 412:
      return "changed";
    case 428:
      // A missing If-Match is the page's fault, not something staff can fix (UX §29).
      console.warn("Branch decision sent without If-Match");
      return "unavailable";
    default:
      return "unavailable";
  }
}
