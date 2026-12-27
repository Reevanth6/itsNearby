import { ApiError, getWithSession, sendWithSession } from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { isConsentRequired } from "@/lib/missing-consents";
import { randomId } from "@/lib/random-id";
import { FACTOR_REQUIRED } from "@/lib/staff-factor";

// The staff grievance queue (ST-080 slice 3b; API-90.21, OPS-01.7, LEG-01). The API enforces the
// staff roles, the staff factor, conflicts of interest and every rule; these calls only say what an
// answer means.

export type GrievanceSla = "ON_TRACK" | "DUE_SOON" | "BREACHED" | "MET";

/** A ticket in the queue: no text and no contact (security S-8). */
export type GrievanceSummary = {
  id: string;
  ticketNumber: string;
  category: string;
  status: string;
  createdAt: string;
  acknowledgeBy: string;
  resolveBy: string;
  /** Null once acknowledged. */
  acknowledgeSla: GrievanceSla | null;
  resolveSla: GrievanceSla;
  assignedTo: string | null;
  version: number;
};

export type GrievancePage = { items: GrievanceSummary[]; nextCursor: string | null };

export type GrievanceHistory = {
  fromStatus: string | null;
  toStatus: string;
  actorUserId: string | null;
  at: string;
};

/** One ticket for staff: its text, its contacts masked, its target as given (S-10). */
export type StaffGrievance = {
  summary: GrievanceSummary;
  targetType: string | null;
  targetId: string | null;
  description: string | null;
  maskedEmail: string | null;
  maskedPhone: string | null;
  isRaisedBySignedInUser: boolean;
  reasonCode: string | null;
  outcomeNote: string | null;
  linkedModerationCaseId: string | null;
  isPersonalDataRemoved: boolean;
  history: GrievanceHistory[];
};

export type GrievanceContact = { email: string | null; phone: string | null };

export type GrievanceFilter = { status: string; isBreachedOnly: boolean };

export type GrievanceDecision = {
  outcome: "RESOLVED" | "REJECTED";
  reasonCode: string;
  note: string;
  linkedModerationCaseId: string;
};

/** Why a call did nothing, in the words the pages explain. */
export type GrievanceRefusal =
  | "signed-out"
  | "forbidden"
  | "factor-required"
  | "conflict-of-interest"
  | "not-found"
  | "held-by-other"
  | "take-first"
  | "not-now"
  | "changed"
  | "not-staff"
  | "invalid"
  | "removed"
  | "too-many"
  | "unavailable";

export type GrievanceOutcome<T> =
  { status: "done"; value: T } | { status: "refused"; refusal: GrievanceRefusal };

/** The reason codes each outcome takes (`GrievanceReasons.ByOutcome`). */
export const REASONS_BY_OUTCOME: Readonly<Record<GrievanceDecision["outcome"], readonly string[]>> =
  {
    RESOLVED: [
      "CONTENT_REMOVED",
      "CONTENT_CORRECTED",
      "ACCOUNT_ACTION",
      "DATA_REQUEST_FULFILLED",
      "OTHER_RESOLVED",
    ],
    REJECTED: ["NOT_A_VIOLATION", "INSUFFICIENT_INFORMATION", "DUPLICATE", "OUT_OF_SCOPE"],
  };

const BASE = "/v1/admin/grievances";

export function listGrievances(
  filter: GrievanceFilter,
  cursor: string | null,
): Promise<GrievanceOutcome<GrievancePage>> {
  const query = new URLSearchParams();
  if (filter.status !== "") query.set("status", filter.status);
  if (filter.isBreachedOnly) query.set("slaBreach", "true");
  if (cursor !== null) query.set("cursor", cursor);
  return attempt(async () =>
    shaped(await (await getWithSession(`${BASE}?${query}`)).json(), isPage),
  );
}

export function readGrievance(id: string): Promise<GrievanceOutcome<StaffGrievance>> {
  return attempt(async () =>
    shaped(await (await getWithSession(`${BASE}/${encodeURIComponent(id)}`)).json(), isGrievance),
  );
}

/** Take the ticket; `reassign` takes it from a colleague who holds it. */
export function takeGrievance(
  id: string,
  version: number,
  reassign: boolean,
): Promise<GrievanceOutcome<StaffGrievance>> {
  return act(id, "assign", version, { reassign });
}

export function acknowledgeGrievance(
  id: string,
  version: number,
): Promise<GrievanceOutcome<StaffGrievance>> {
  return act(id, "acknowledge", version, {});
}

/** The note goes to the complainant (OPS-01.3); the API stores it encrypted. */
export function decideGrievance(
  id: string,
  version: number,
  decision: GrievanceDecision,
): Promise<GrievanceOutcome<StaffGrievance>> {
  const linked = decision.linkedModerationCaseId.trim();
  return act(id, "decision", version, {
    outcome: decision.outcome,
    reasonCode: decision.reasonCode,
    note: decision.note.trim(),
    linkedModerationCaseId: linked === "" ? null : linked,
  });
}

/** The unmasked contacts, for this once and only for the ticket's holder (DEC-048); the API audits the reveal. */
export function revealContact(
  id: string,
  reason: string,
): Promise<GrievanceOutcome<GrievanceContact>> {
  return attempt(async () => {
    const response = await sendWithSession(
      `${BASE}/${encodeURIComponent(id)}/reveal-contact`,
      "POST",
      { reason: reason.trim() },
    );
    return shaped(await response.json(), isContact);
  });
}

function act(
  id: string,
  action: "assign" | "acknowledge" | "decision",
  version: number,
  body: Record<string, unknown>,
): Promise<GrievanceOutcome<StaffGrievance>> {
  return attempt(async () => {
    // A fresh key per click: nothing here retries. A retry must reuse its key, not make a new one.
    const response = await sendWithSession(
      `${BASE}/${encodeURIComponent(id)}/${action}`,
      "POST",
      body,
      { "Idempotency-Key": randomId(), "If-Match": `"${version}"` },
    );
    return shaped(await response.json(), isGrievance);
  });
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
class UnexpectedAnswer extends Error {}

function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Grievance answer could not be read");
  reportUnreadable("admin");
  throw new UnexpectedAnswer();
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isSummary(value: unknown): value is GrievanceSummary {
  return (
    isObject(value) &&
    typeof value.id === "string" &&
    typeof value.ticketNumber === "string" &&
    typeof value.version === "number"
  );
}

function isPage(value: unknown): value is GrievancePage {
  return isObject(value) && Array.isArray(value.items) && value.items.every(isSummary);
}

function isGrievance(value: unknown): value is StaffGrievance {
  return isObject(value) && isSummary(value.summary) && Array.isArray(value.history);
}

function isContact(value: unknown): value is GrievanceContact {
  return isObject(value) && isTextOrNull(value.email) && isTextOrNull(value.phone);
}

function isTextOrNull(value: unknown): boolean {
  return typeof value === "string" || value === null;
}

async function attempt<T>(call: () => Promise<T>): Promise<GrievanceOutcome<T>> {
  try {
    return { status: "done", value: await call() };
  } catch (error) {
    return { status: "refused", refusal: grievanceRefusalOf(error) };
  }
}

/** The API's problem (03 §4.2), as a refusal a page explains; anything else is unavailable. */
export function grievanceRefusalOf(error: unknown): GrievanceRefusal {
  if (!(error instanceof ApiError)) return "unavailable";
  switch (error.status) {
    case 400:
      return "invalid";
    case 401:
      return "signed-out";
    case 403:
      if (error.code === FACTOR_REQUIRED) return "factor-required";
      // The sheet asks for the consents (ConsentsSheetHost); after it, trying again works.
      if (isConsentRequired(error)) return "unavailable";
      return error.code === "conflict_of_interest" ? "conflict-of-interest" : "forbidden";
    case 404:
      return "not-found";
    case 409:
      if (error.code === "grievance_not_held") return "take-first";
      return error.code === "grievance_assigned_to_other" ? "held-by-other" : "not-now";
    case 410:
      return "removed";
    case 412:
      return "changed";
    case 422:
      return "not-staff";
    case 429:
      return "too-many";
    default:
      return "unavailable";
  }
}
