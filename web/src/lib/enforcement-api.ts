import { ApiError, getWithSession, sendWithSession } from "@/lib/auth";
import { isStaffWebsite, type StaffWebsite } from "@/lib/business-website-api";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { FACTOR_REQUIRED } from "@/lib/staff-factor";

// Finding, suspending and locking (ST-081 slice 3; design §2 to §7; API-90.14, 90.15, 90.25,
// 90.26). The API enforces every role and rule; these calls only say what an answer means.

const ADMIN = "/v1/admin";

export type BusinessStatuses = {
  verification: string;
  publication: string;
  operational: string;
  management: string;
  isArchived: boolean;
};

export type FoundBusiness = {
  id: string;
  name: string;
  localityName: string | null;
  statuses: BusinessStatuses;
};

/** Why staff suspended or locked, and when: staff alone read it (D-12). */
export type StaffReason = { reasonCode: string | null; note: string | null; at: string };

export type BusinessPerson = {
  userId: string;
  maskedPhone: string;
  accountStatus: string;
  isOwner: boolean;
  isCreator: boolean;
};

export type StaffBranch = {
  id: string;
  name: string;
  status: string;
  locationType: string;
  localityName: string | null;
  version: number;
  openFlags: string[];
  suspension: StaffReason | null;
};

export type StatusMove = {
  dimension: string;
  from: string | null;
  to: string;
  reasonCode: string;
  at: string;
};

export type StaffBusiness = {
  id: string;
  name: string;
  previousNames: { displayName: string; replacedAt: string } | null;
  statuses: BusinessStatuses;
  suspension: StaffReason | null;
  hasRenameWaiting: boolean;
  website: StaffWebsite;
  version: number;
  people: BusinessPerson[];
  branches: StaffBranch[];
  history: StatusMove[];
};

export type StaffUserBusiness = {
  id: string;
  name: string;
  operationalStatus: string;
  roles: string[];
  isCreator: boolean;
  claimStatus: string | null;
  isOwnerRoleMissing: boolean;
};

export type StaffUser = {
  id: string;
  maskedPhone: string;
  status: string;
  isStaff: boolean;
  createdAt: string;
  lock: StaffReason | null;
  businesses: StaffUserBusiness[];
};

/** What an admin does to what. Only lifting a suspension names the version it was read at. */
export type EnforcementChange =
  | { kind: "businesses" | "branches"; id: string; action: "suspend" }
  | { kind: "businesses" | "branches"; id: string; action: "reinstate"; version: number }
  | { kind: "users"; id: string; action: "lock" }
  // Why it was locked decides how it opens (ST-122).
  | { kind: "users"; id: string; action: "unlock"; lockReason: string | null };

/** `proofs` go with OWNER_CONFIRMED alone: what showed whose the account is. */
export type EnforcementReason = { reasonCode: string; note: string; proofs?: string[] };

export type EnforcementRefusal =
  | "signed-out"
  | "forbidden"
  | "factor-required"
  | "consent-required"
  | "conflict-of-interest"
  | "not-found"
  | "changed"
  | "invalid"
  | "code-invalid"
  | "code-locked"
  | "code-again"
  | "proofs-required"
  | "rate-limited"
  | "unavailable";

export type EnforcementOutcome<T> =
  { status: "done"; value: T } | { status: "refused"; refusal: EnforcementRefusal };

/** API-90.26: by a name of 3 characters or more, or an id. Never a phone number (`isPhoneLike`). */
export function findBusinesses(text: string): Promise<EnforcementOutcome<FoundBusiness[]>> {
  return attempt(async () => {
    const query = new URLSearchParams({ q: text });
    const body: unknown = await (await getWithSession(`${ADMIN}/businesses?${query}`)).json();
    return shaped(body, isFoundList).items;
  });
}

export function readStaffBusiness(id: string): Promise<EnforcementOutcome<StaffBusiness>> {
  return attempt(async () => {
    const path = `${ADMIN}/businesses/${encodeURIComponent(id)}`;
    return shaped(await (await getWithSession(path)).json(), isStaffBusiness);
  });
}

/** API-90.15: the account of exactly that number, or null. In the body, so in no address or log. */
export function findUser(phone: string): Promise<EnforcementOutcome<StaffUser | null>> {
  return attempt(async () => {
    const response = await sendWithSession(`${ADMIN}/users/search`, "POST", { phone });
    return shaped(await response.json(), isFoundUser).user;
  });
}

export function readStaffUser(id: string): Promise<EnforcementOutcome<StaffUser>> {
  return attempt(async () => {
    const path = `${ADMIN}/users/${encodeURIComponent(id)}`;
    return shaped(await (await getWithSession(path)).json(), isStaffUser);
  });
}

/** API-90.25: a new authenticator code for one grant, which one change spends. */
export function buyGrant(code: string): Promise<EnforcementOutcome<string>> {
  return attempt(async () => {
    const response = await sendWithSession(`${ADMIN}/auth/totp/step-up`, "POST", { code });
    return shaped(await response.json(), isGrant).stepUpToken;
  });
}

/** API-90.14, API-90.15. The same key and grant on a retry replay the stored answer. */
export function enforce(
  change: EnforcementChange,
  reason: EnforcementReason,
  sent: { grant: string; idempotencyKey: string },
): Promise<EnforcementOutcome<string>> {
  return attempt(async () => {
    const response = await sendWithSession(
      `${ADMIN}/${change.kind}/${encodeURIComponent(change.id)}/${change.action}`,
      "POST",
      { ...reason, note: reason.note.trim() },
      {
        "Idempotency-Key": sent.idempotencyKey,
        "X-Step-Up-Token": sent.grant,
        ...(change.action === "reinstate" ? { "If-Match": `"${change.version}"` } : {}),
      },
    );
    return shaped(await response.json(), isChanged).status;
  });
}

/**
 * Whether to offer a platform admin's actions (UX-AD-02, API-90.4). Only a clear "no" hides them:
 * when the roles can't be read they show, and the API decides.
 */
export async function mayActAsPlatformAdmin(): Promise<boolean> {
  try {
    const body: unknown = await (await getWithSession("/v1/me")).json();
    if (!isObject(body) || !Array.isArray(body.roles)) return true;
    return body.roles.some((role) => isObject(role) && role.role === "PLATFORM_ADMIN");
  } catch {
    return true;
  }
}

/** Eight digits or more in a row, whatever spaces, dots, dashes or brackets stand between them. */
const PHONE_RUN = /\d(?:[\s().+-]*\d){7}/;
const ID = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

/**
 * Text that holds a phone number: refused before it is sent, as a search text is part of an
 * address, which stays in logs (security S-13). A short number in a name passes, and so does an id.
 */
export function isPhoneLike(text: string): boolean {
  return !ID.test(text) && PHONE_RUN.test(text.normalize("NFKC"));
}

async function attempt<T>(call: () => Promise<T>): Promise<EnforcementOutcome<T>> {
  try {
    return { status: "done", value: await call() };
  } catch (error) {
    return { status: "refused", refusal: enforcementRefusalOf(error) };
  }
}

const CODE_REFUSALS: Readonly<Record<string, EnforcementRefusal>> = {
  [FACTOR_REQUIRED]: "factor-required",
  staff_factor_not_enrolled: "factor-required",
  consent_required: "consent-required",
  conflict_of_interest: "conflict-of-interest",
  step_up_required: "code-again",
  totp_invalid: "code-invalid",
  totp_locked: "code-locked",
  proofs_required: "proofs-required",
};

const STATUS_REFUSALS: Readonly<Record<number, EnforcementRefusal>> = {
  400: "invalid",
  401: "signed-out",
  403: "forbidden",
  404: "not-found",
  // 412: another version; 422: another state. Both mean that someone acted since it was read.
  412: "changed",
  422: "changed",
  429: "rate-limited",
};

export function enforcementRefusalOf(error: unknown): EnforcementRefusal {
  if (!(error instanceof ApiError)) return "unavailable";
  return CODE_REFUSALS[error.code] ?? STATUS_REFUSALS[error.status] ?? "unavailable";
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Enforcement answer could not be read");
  reportUnreadable("admin");
  throw new Error("Unexpected enforcement answer");
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

const isText = (value: unknown): value is string => typeof value === "string";
const isTextOrNull = (value: unknown) => value === null || isText(value);

function has(
  value: Record<string, unknown>,
  keys: readonly string[],
  isRight: (field: unknown) => boolean,
): boolean {
  return keys.every((key) => isRight(value[key]));
}

const isFlag = (value: unknown) => typeof value === "boolean";
const isListOf = (value: unknown, isItem: (item: unknown) => boolean) =>
  Array.isArray(value) && value.every(isItem);

function isStatuses(value: unknown): boolean {
  return (
    isObject(value) &&
    has(value, ["verification", "publication", "operational", "management"], isText) &&
    isFlag(value.isArchived)
  );
}

function isReasonOrNull(value: unknown): boolean {
  if (value === null) return true;
  return isObject(value) && isText(value.at) && has(value, ["reasonCode", "note"], isTextOrNull);
}

function isFoundList(value: unknown): value is { items: FoundBusiness[] } {
  return (
    isObject(value) &&
    isListOf(
      value.items,
      (item) =>
        isObject(item) &&
        has(item, ["id", "name"], isText) &&
        isTextOrNull(item.localityName) &&
        isStatuses(item.statuses),
    )
  );
}

function isPerson(value: unknown): boolean {
  return (
    isObject(value) &&
    has(value, ["userId", "maskedPhone", "accountStatus"], isText) &&
    has(value, ["isOwner", "isCreator"], isFlag)
  );
}

function isBranch(value: unknown): boolean {
  return (
    isObject(value) &&
    has(value, ["id", "name", "status", "locationType"], isText) &&
    isTextOrNull(value.localityName) &&
    typeof value.version === "number" &&
    isListOf(value.openFlags, isText) &&
    isReasonOrNull(value.suspension)
  );
}

function isMove(value: unknown): boolean {
  return (
    isObject(value) &&
    has(value, ["dimension", "to", "reasonCode", "at"], isText) &&
    isTextOrNull(value.from)
  );
}

function isPreviousOrNull(value: unknown): boolean {
  return value === null || (isObject(value) && has(value, ["displayName", "replacedAt"], isText));
}

function isStaffBusiness(value: unknown): value is StaffBusiness {
  return (
    isObject(value) &&
    has(value, ["id", "name"], isText) &&
    isPreviousOrNull(value.previousNames) &&
    isStatuses(value.statuses) &&
    isReasonOrNull(value.suspension) &&
    isFlag(value.hasRenameWaiting) &&
    isStaffWebsite(value.website) &&
    typeof value.version === "number" &&
    isListOf(value.people, isPerson) &&
    isListOf(value.branches, isBranch) &&
    isListOf(value.history, isMove)
  );
}

function isUserBusiness(value: unknown): boolean {
  return (
    isObject(value) &&
    has(value, ["id", "name", "operationalStatus"], isText) &&
    isListOf(value.roles, isText) &&
    has(value, ["isCreator", "isOwnerRoleMissing"], isFlag) &&
    isTextOrNull(value.claimStatus)
  );
}

function isStaffUser(value: unknown): value is StaffUser {
  return (
    isObject(value) &&
    has(value, ["id", "maskedPhone", "status", "createdAt"], isText) &&
    isFlag(value.isStaff) &&
    isReasonOrNull(value.lock) &&
    isListOf(value.businesses, isUserBusiness)
  );
}

function isFoundUser(value: unknown): value is { user: StaffUser | null } {
  return isObject(value) && (value.user === null || isStaffUser(value.user));
}

function isGrant(value: unknown): value is { stepUpToken: string } {
  return isObject(value) && isText(value.stepUpToken);
}

function isChanged(value: unknown): value is { status: string } {
  return isObject(value) && isText(value.status);
}
