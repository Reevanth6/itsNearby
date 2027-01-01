import { ApiError, getWithSession, sendWithSession } from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { FACTOR_REQUIRED } from "@/lib/staff-factor";

// The staff verification queue (ST-052 slice 3; API-90.1–90.4, AD-01..03, UX-AD-03/04). The API
// enforces the staff roles, the staff factor and every rule; these calls only say what an answer
// means.

export type SlaState = "ON_TRACK" | "DUE_SOON" | "BREACHED";

export type Assignee = { id: string; isMe: boolean };

/** One case in the queue (API-90.1): no claimant phone or name (UX-AD-05). */
export type CaseSummary = {
  caseId: string;
  claimId: string;
  queue: string;
  status: string;
  priority: number;
  slaDueAt: string;
  slaState: SlaState;
  businessName: string;
  claimType: string;
  submittedAt: string;
  assignee: Assignee | null;
  evidenceCount: number;
  hasConflict: boolean;
};

export type CasePage = { items: CaseSummary[]; nextCursor: string | null };

/** AD-01: open cases per queue and per SLA state. */
export type QueueCount = {
  queue: string;
  onTrack: number;
  dueSoon: number;
  breached: number;
  unassigned: number;
};

export type QueueSummary = { queues: QueueCount[] };

export type CaseEvidence = {
  id: string;
  evidenceType: string;
  status: string;
  hasFile: boolean;
  hasReference: boolean;
  isPurged: boolean;
  uploadedAt: string;
  /** A storefront photo's distance band as the photo records it; editable by its uploader (S-8). */
  geotagBand: string | null;
  /** Why staff deleted it (DEC-128); null when its time was over, absent on an older replica. */
  purgeReason?: string | null;
};

/** The one reason staff may delete a file for (API-90.2b, DEC-128). */
export const SHOWS_AADHAAR = "SHOWS_AADHAAR";

/** API-90.2: one case as staff see it. Risk signals are codes, for staff only (S-5). */
export type VerificationCase = {
  case: {
    id: string;
    queue: string;
    status: string;
    slaDueAt: string;
    slaState: SlaState;
    assignee: Assignee | null;
    /** AD-03 Escalate (API-90.4a): staff only, never the claimant (S-5). */
    escalation: { reasonCode: string; at: string } | null;
    linkedAt: string | null;
    /** A code for why the caller can't take or decide it (BUG-040), also a new one; or absent. */
    decisionBar?: string | null;
  };
  claim: {
    id: string;
    claimType: string;
    relationship: string;
    status: string;
    note: string | null;
    submittedAt: string | null;
    decidedAt: string | null;
    decisionReasonCode: string | null;
    decisionNote: string | null;
    /** When the claim's words were deleted (DEC-099): its notes and reasons are null then.
     * Absent on an older replica. */
    wordsDeletedAt?: string | null;
    version: number;
  };
  claimant: {
    id: string;
    maskedPhone: string;
    accountStatus: string;
    accountCreatedAt: string;
    otherClaims: { claimId: string; businessName: string; status: string; createdAt: string }[];
  };
  business: {
    id: string;
    name: string;
    verificationStatus: string;
    publicationStatus: string;
    managementStatus: string;
    isClaimantsDraft: boolean;
    duplicateAcknowledgedAt: string | null;
  };
  evidence: CaseEvidence[];
  conflicts: { claimId: string; maskedPhone: string; status: string; submittedAt: string | null }[];
  history: {
    moves: {
      from: string | null;
      to: string;
      reasonCode: string | null;
      isByStaff: boolean;
      at: string;
    }[];
    responses: { note: string | null; evidenceCount: number; at: string }[];
    /** `evidenceIds`: the files the appeal sent (ST-093, API-90.2); absent on an older replica. */
    appeals: {
      reason: string | null;
      status: string;
      at: string;
      evidenceIds?: readonly string[];
    }[];
    /** Internal notes: a decision's, an escalation's or a link's. Staff only (S-5). */
    staffNotes: { note: string | null; authorId: string; at: string }[];
  };
  riskSignals: string[];
  /** Where the claim may be linked (API-90.4b): only an open case on the claimant's draft. */
  linkCandidates: LinkCandidate[];
};

export type LinkCandidate = {
  businessId: string;
  name: string;
  localityName: string | null;
  matchScore: string;
  claimable: boolean;
};

/** Filters of API-90.1; empty means the API's default. */
export type CaseFilter = { queue: string; assignee: "" | "me" | "none" | "any" };

/** The decision of API-90.4 (design §6). The claimant reads `note`, never `internalNote`. */
export type Decision = {
  decision: string;
  reasonCode: string;
  note: string;
  internalNote: string;
  evidenceDecisions: { evidenceId: string; status: string }[];
};

/** Why a call did nothing, in the words the pages explain. */
export type Refusal =
  | "signed-out"
  | "forbidden"
  | "factor-required"
  | "consent-required"
  | "conflict-of-interest"
  | "not-found"
  | "taken"
  | "changed"
  | "invalid"
  | "not-now"
  | "too-many"
  | "purged"
  | "not-opened"
  | "evidence-deleted"
  | "listing-verified"
  | "not-a-match"
  | "already-claimed"
  | "closed-category"
  | "unavailable";

export type Outcome<T> = { status: "done"; value: T } | { status: "refused"; refusal: Refusal };

/** An opened evidence: the revealed reference, or the file as a blob URL the page revokes. */
export type OpenedEvidence =
  | { kind: "reference"; reference: string }
  | { kind: "file"; url: string; mimeType: string }
  | { kind: "not-shown"; mimeType: string };

/**
 * The only types the viewer shows. A blob URL takes the console's origin, so a stored file of any
 * other type (HTML, SVG) could run script there; it is never given a URL (design §5, S-1).
 */
export const SHOWN_TYPES: ReadonlySet<string> = new Set([
  "application/pdf",
  "image/png",
  "image/jpeg",
  "image/webp",
]);

const BASE = "/v1/admin/verification";

export function readSummary(): Promise<Outcome<QueueSummary>> {
  return attempt(async () =>
    shaped(await (await getWithSession(`${BASE}/summary`)).json(), isSummary),
  );
}

export function listCases(filter: CaseFilter, cursor: string | null): Promise<Outcome<CasePage>> {
  const query = new URLSearchParams();
  if (filter.queue !== "") query.set("queue", filter.queue);
  if (filter.assignee !== "") query.set("assignee", filter.assignee);
  if (cursor !== null) query.set("cursor", cursor);
  return attempt(async () =>
    shaped(await (await getWithSession(`${BASE}/cases?${query}`)).json(), isPage),
  );
}

export function readCase(caseId: string): Promise<Outcome<VerificationCase>> {
  return attempt(async () =>
    shaped(
      await (await getWithSession(`${BASE}/cases/${encodeURIComponent(caseId)}`)).json(),
      isCase,
    ),
  );
}

/** API-90.3: take the case; `reassign` takes it from a colleague who holds it (design §8). */
export function takeCase(caseId: string, reassign: boolean): Promise<Outcome<CaseSummary>> {
  return attempt(async () => {
    const response = await sendWithSession(
      `${BASE}/${encodeURIComponent(caseId)}/assign`,
      "POST",
      { reassign },
      { "Idempotency-Key": crypto.randomUUID() },
    );
    return shaped(await response.json(), isSummaryItem);
  });
}

/**
 * The viewer (design §5, S-1): each opening is audited by the API. A file is streamed with the
 * session, never by a storage URL, and shown from a blob URL the caller must revoke.
 */
export function openEvidence(
  caseId: string,
  evidenceId: string,
  reveal: "file" | "reference",
): Promise<Outcome<OpenedEvidence>> {
  const casePath = `${BASE}/cases/${encodeURIComponent(caseId)}`;
  const path = `${casePath}/evidence/${encodeURIComponent(evidenceId)}`;
  return attempt(async (): Promise<OpenedEvidence> => {
    const viewed = (await (
      await sendWithSession(`${path}/view`, "POST", reveal === "reference" ? { reveal } : {})
    ).json()) as { reference: string | null; viewId: string | null };
    if (reveal === "reference") return { kind: "reference", reference: viewed.reference ?? "" };
    if (viewed.viewId === null) {
      console.warn("Verification answer could not be read");
      reportUnreadable("admin");
      throw new UnexpectedAnswer();
    }
    const content = await getWithSession(
      `${path}/content?view=${encodeURIComponent(viewed.viewId)}`,
    );
    const file = await content.blob();
    if (!SHOWN_TYPES.has(file.type)) return { kind: "not-shown", mimeType: file.type };
    return { kind: "file", url: URL.createObjectURL(file), mimeType: file.type };
  });
}

/** API-90.2b: deletes for good a file that shows an Aadhaar number, once the caller opened it. */
export function deleteEvidence(
  caseId: string,
  evidenceId: string,
): Promise<Outcome<VerificationCase>> {
  const casePath = `${BASE}/cases/${encodeURIComponent(caseId)}`;
  return attempt(async () => {
    const response = await sendWithSession(
      `${casePath}/evidence/${encodeURIComponent(evidenceId)}/delete`,
      "POST",
      { reasonCode: SHOWS_AADHAAR },
      { "Idempotency-Key": crypto.randomUUID() },
    );
    return shaped(await response.json(), isCase);
  });
}

/** API-90.4, naming the claim version read (If-Match), so a change in between is refused. */
export function decide(
  caseId: string,
  claimVersion: number,
  decision: Decision,
): Promise<Outcome<VerificationCase>> {
  return attempt(async () => {
    const response = await sendWithSession(
      `${BASE}/${encodeURIComponent(caseId)}/decision`,
      "POST",
      {
        decision: decision.decision,
        reasonCode: decision.reasonCode,
        note: decision.note.trim() === "" ? null : decision.note.trim(),
        internalNote: decision.internalNote.trim() === "" ? null : decision.internalNote.trim(),
        evidenceDecisions: decision.evidenceDecisions,
      },
      { "Idempotency-Key": crypto.randomUUID(), "If-Match": `"${claimVersion}"` },
    );
    return shaped(await response.json(), isCase);
  });
}

/** API-90.4a: the case goes to the platform admins; the note is internal (S-5). */
export function escalate(
  caseId: string,
  claimVersion: number,
  escalation: { reasonCode: string; note: string },
): Promise<Outcome<VerificationCase>> {
  return caseAction(caseId, "escalate", claimVersion, {
    reasonCode: escalation.reasonCode,
    note: escalation.note.trim(),
  });
}

/** API-90.4b: the claim moves from the claimant's draft to the listing it duplicates. */
export function linkClaim(
  caseId: string,
  claimVersion: number,
  link: { businessId: string; note: string },
): Promise<Outcome<VerificationCase>> {
  return caseAction(caseId, "link", claimVersion, {
    businessId: link.businessId,
    note: link.note.trim(),
  });
}

function caseAction(
  caseId: string,
  action: "escalate" | "link",
  claimVersion: number,
  body: Record<string, string>,
): Promise<Outcome<VerificationCase>> {
  return attempt(async () => {
    const response = await sendWithSession(
      `${BASE}/${encodeURIComponent(caseId)}/${action}`,
      "POST",
      body,
      { "Idempotency-Key": crypto.randomUUID(), "If-Match": `"${claimVersion}"` },
    );
    return shaped(await response.json(), isCase);
  });
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
class UnexpectedAnswer extends Error {}

function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Verification answer could not be read");
  reportUnreadable("admin");
  throw new UnexpectedAnswer();
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isSummary(value: unknown): value is QueueSummary {
  return isObject(value) && Array.isArray(value.queues);
}

function isSummaryItem(value: unknown): value is CaseSummary {
  return (
    isObject(value) && typeof value.caseId === "string" && typeof value.businessName === "string"
  );
}

function isPage(value: unknown): value is CasePage {
  return isObject(value) && Array.isArray(value.items) && value.items.every(isSummaryItem);
}

function isCase(value: unknown): value is VerificationCase {
  return (
    isObject(value) &&
    isObject(value.case) &&
    isObject(value.claim) &&
    typeof value.claim.version === "number" &&
    isObject(value.claimant) &&
    isObject(value.business) &&
    Array.isArray(value.evidence) &&
    Array.isArray(value.conflicts) &&
    isObject(value.history) &&
    Array.isArray(value.riskSignals)
  );
}

async function attempt<T>(call: () => Promise<T>): Promise<Outcome<T>> {
  try {
    return { status: "done", value: await call() };
  } catch (error) {
    return { status: "refused", refusal: refusalOf(error) };
  }
}

/** The API's problem (03 §4.2), as a refusal a page explains; anything else is unavailable. */
export function refusalOf(error: unknown): Refusal {
  if (!(error instanceof ApiError)) return "unavailable";
  switch (error.status) {
    case 400:
      return "invalid";
    case 401:
      return "signed-out";
    case 403:
      if (error.code === FACTOR_REQUIRED) return "factor-required";
      if (error.code === "consent_required") return "consent-required";
      return error.code === "conflict_of_interest" ? "conflict-of-interest" : "forbidden";
    case 404:
      return "not-found";
    case 409:
      if (error.code === "evidence_not_opened") return "not-opened";
      if (error.code === "evidence_deleted") return "evidence-deleted";
      return error.code === "ownership_transfer_required" ? "listing-verified" : "taken";
    case 410:
      return "purged";
    case 412:
      return "changed";
    case 422:
      if (error.code === "not_a_link_candidate") return "not-a-match";
      if (error.code === "category_closed") return "closed-category";
      return error.code === "link_target_not_claimable" ? "already-claimed" : "not-now";
    case 429:
      return "too-many";
    default:
      return "unavailable";
  }
}
