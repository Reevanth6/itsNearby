import { getWithSession, sendWithSession, type CallGuard } from "@/lib/auth";
import {
  attempt,
  branchPath,
  isNumber,
  isObject,
  isText,
  isTextOrNull,
  shaped,
  type BranchOutcome,
} from "@/lib/branches-api";

// A branch's hours, holidays and live status for its pages (ST-053 slice d; design §36, §36.8;
// API-40.10, 40.11, 40.12, the schedule read and the live-status options). Both pages read the
// schedule, which holds no address (S-69); a write's answer is copied to the hours only. Times are
// "HH:mm" in Asia/Kolkata, "24:00" only as a close. Every call takes the page's guard (S-56).

export const OPENING = "OPENING";
export const SERVICE = "SERVICE";
export const EMERGENCY = "EMERGENCY";
/** API-40.10's kinds, in the order the page shows them. */
export const SCHEDULE_KINDS = [OPENING, SERVICE, EMERGENCY] as const;

export const CLOSED = "CLOSED";
export const SPECIAL_HOURS = "SPECIAL_HOURS";
export const EMERGENCY_ONLY = "EMERGENCY_ONLY";
export const SPECIAL_KINDS = [CLOSED, SPECIAL_HOURS, EMERGENCY_ONLY] as const;

export const AVAILABLE = "AVAILABLE";
export const BUSY = "BUSY";
export const UNAVAILABLE = "UNAVAILABLE";
export const LIVE_STATUSES = [AVAILABLE, BUSY, UNAVAILABLE] as const;

/** The refusal codes these pages act on (03 §4.2). */
export const OVERLAP_CODE = "conflict";
export const NOT_ALLOWED_CODE = "invalid_state_transition";
export const IN_PROGRESS_CODE = "idempotency_in_progress";

/** One weekly range, as API-40.10 takes it and API-40.7 reads it back. */
export type RegularHours = {
  scheduleKind: string;
  dayOfWeek: number;
  opensAt: string;
  closesAt: string;
};

/** A holiday, closure or special hours from today on, with the id its delete names. */
export type SpecialHoursRow = {
  id: string;
  dateFrom: string;
  dateTo: string;
  kind: string;
  opensAt: string | null;
  closesAt: string | null;
  note: string | null;
};

export type NewSpecialHours = Omit<SpecialHoursRow, "id">;

/** An hours save's answer, copied to what the hours page keeps (S-69: no address). */
export type HoursAnswer = {
  version: number;
  regularHours: RegularHours[];
  specialHours: SpecialHoursRow[];
};

/** The branch's status as its editor reads it: current until `expiresAt` (01 §4.7). */
export type LiveStatus = { status: string; setAt: string; expiresAt: string; isCurrent: boolean };

/** The schedule read (ST-054 §9.2 item 4), as both pages use it. */
export type BranchSchedule = {
  branchId: string;
  name: string;
  nameKn: string | null;
  version: number;
  regularHours: RegularHours[];
  specialHours: SpecialHoursRow[];
  liveStatus: LiveStatus | null;
  liveStatusTag: string;
  isOpenNow: boolean | null;
  /** When "Until closing" would end; null when it can't be chosen (the branch isn't open now). */
  untilClosingEndsAt: string | null;
};

export type LiveStatusOptions = {
  durationsHours: number[];
  defaultHours: number;
  maxHours: number;
};

/** A choice of how long: a configured duration, or until the open period ends. */
export type LiveStatusLength = { durationHours: number } | { until: "CLOSING" };

/** API-40.12's answer: the server's times and the tag the next change names. */
export type LiveStatusAnswer = { status: string; setAt: string; expiresAt: string; tag: string };

type VersionRead = { id: string; version: number };
type TagRead = { branchId: string; liveStatusTag: string };

/** API-40.10: the whole weekly schedule, every kind, at the version the page read. */
export function setHours(
  branch: VersionRead,
  regular: RegularHours[],
  guard: CallGuard,
): Promise<BranchOutcome<HoursAnswer>> {
  return attempt(async () => {
    const headers = { "If-Match": `"${branch.version}"` };
    const path = `${branchPath(branch.id)}/hours`;
    const response = await sendWithSession(path, "PUT", { regular }, headers, guard);
    return hoursOf(shaped(await response.json(), isBranchHoursBody));
  });
}

/** API-40.11 POST: one key per branch and content, so a retry after a lost answer adds once. */
export function addSpecialHours(
  branchId: string,
  row: NewSpecialHours,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<BranchOutcome<SpecialHoursRow>> {
  return attempt(async () => {
    const path = `${branchPath(branchId)}/special-hours`;
    const headers = { "Idempotency-Key": idempotencyKey };
    const response = await sendWithSession(path, "POST", row, headers, guard);
    return rowOf(shaped(await response.json(), isSpecialHoursRow));
  });
}

/**
 * API-40.11 DELETE: 204. A row that has started is ended early (its end set to yesterday, the days
 * before kept as history); only a row wholly past is refused (409 `conflict`), which is what a
 * retried "End early" finds (`SpecialHoursService`).
 */
export function removeSpecialHours(
  branchId: string,
  rowId: string,
  guard: CallGuard,
): Promise<BranchOutcome<null>> {
  return attempt(async () => {
    const path = `${branchPath(branchId)}/special-hours/${encodeURIComponent(rowId)}`;
    await sendWithSession(path, "DELETE", undefined, undefined, guard);
    return null;
  });
}

/** The schedule read: the hours, the status and its tag, and whether "until closing" can be. */
export function readSchedule(
  branchId: string,
  guard: CallGuard,
): Promise<BranchOutcome<BranchSchedule>> {
  return attempt(async () => {
    const response = await getWithSession(`${branchPath(branchId)}/schedule`, guard);
    const body = shaped(await response.json(), isScheduleBody);
    return {
      branchId: body.branchId,
      name: body.name,
      nameKn: body.nameKn,
      ...hoursOf(body),
      liveStatus: body.liveStatus === null ? null : liveStatusOf(body.liveStatus),
      liveStatusTag: body.liveStatusTag,
      isOpenNow: body.isOpenNow,
      untilClosingEndsAt: body.untilClosingEndsAt,
    };
  });
}

/** The durations API-40.12 takes, so the web offers what the phone does (q7). */
export function readLiveStatusOptions(guard: CallGuard): Promise<BranchOutcome<LiveStatusOptions>> {
  return attempt(async () => {
    const response = await getWithSession("/v1/provider/live-status-options", guard);
    const body = shaped(await response.json(), isOptionsBody);
    return {
      durationsHours: [...body.durationsHours],
      defaultHours: body.defaultHours,
      maxHours: body.maxHours,
    };
  });
}

/**
 * API-40.12 PUT, naming the tag the page read (a change elsewhere is a 412). The key is kept until
 * an answer, so a retry after a lost one is replayed, which the API does before the precondition.
 */
export function setLiveStatus(
  read: TagRead,
  choice: { status: string } & LiveStatusLength,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<BranchOutcome<LiveStatusAnswer>> {
  return attempt(async () => {
    const path = `${branchPath(read.branchId)}/live-status`;
    const headers = { "If-Match": `"${read.liveStatusTag}"`, "Idempotency-Key": idempotencyKey };
    const response = await sendWithSession(path, "PUT", choice, headers, guard);
    const body = shaped(await response.json(), isLiveStatusAnswer);
    return { status: body.status, setAt: body.setAt, expiresAt: body.expiresAt, tag: body.tag };
  });
}

/** API-40.12 DELETE: 204; clearing twice clears once, so it needs no key. */
export function clearLiveStatus(read: TagRead, guard: CallGuard): Promise<BranchOutcome<null>> {
  return attempt(async () => {
    const headers = { "If-Match": `"${read.liveStatusTag}"` };
    await sendWithSession(
      `${branchPath(read.branchId)}/live-status`,
      "DELETE",
      undefined,
      headers,
      guard,
    );
    return null;
  });
}

/** Copies of the listed fields only: a body's other fields never reach the page. */
function hoursOf(body: HoursAnswer): HoursAnswer {
  return {
    version: body.version,
    regularHours: body.regularHours.map(({ scheduleKind, dayOfWeek, opensAt, closesAt }) => ({
      scheduleKind,
      dayOfWeek,
      opensAt,
      closesAt,
    })),
    specialHours: body.specialHours.map(rowOf),
  };
}

function rowOf(row: SpecialHoursRow): SpecialHoursRow {
  const { id, dateFrom, dateTo, kind, opensAt, closesAt, note } = row;
  return { id, dateFrom, dateTo, kind, opensAt, closesAt, note };
}

function liveStatusOf(status: LiveStatus): LiveStatus {
  const { setAt, expiresAt, isCurrent } = status;
  return { status: status.status, setAt, expiresAt, isCurrent };
}

function isBranchHoursBody(value: unknown): value is HoursAnswer {
  return isObject(value) && hasHours(value);
}

function hasHours(value: Record<string, unknown>): boolean {
  return (
    isNumber(value.version) &&
    Array.isArray(value.regularHours) &&
    value.regularHours.every(isRegularHours) &&
    Array.isArray(value.specialHours) &&
    value.specialHours.every(isSpecialHoursRow)
  );
}

function isRegularHours(value: unknown): value is RegularHours {
  return (
    isObject(value) &&
    isText(value.scheduleKind) &&
    isNumber(value.dayOfWeek) &&
    isText(value.opensAt) &&
    isText(value.closesAt)
  );
}

function isSpecialHoursRow(value: unknown): value is SpecialHoursRow {
  return (
    isObject(value) &&
    ["id", "dateFrom", "dateTo", "kind"].every((key) => isText(value[key])) &&
    ["opensAt", "closesAt", "note"].every((key) => isTextOrNull(value[key]))
  );
}

function isLiveStatus(value: unknown): value is LiveStatus {
  return (
    isObject(value) &&
    ["status", "setAt", "expiresAt"].every((key) => isText(value[key])) &&
    typeof value.isCurrent === "boolean"
  );
}

function isScheduleBody(value: unknown): value is BranchSchedule {
  return (
    isObject(value) &&
    hasHours(value) &&
    ["branchId", "name", "liveStatusTag"].every((key) => isText(value[key])) &&
    isTextOrNull(value.nameKn) &&
    (value.liveStatus === null || isLiveStatus(value.liveStatus)) &&
    (value.isOpenNow === null || typeof value.isOpenNow === "boolean") &&
    isTextOrNull(value.untilClosingEndsAt)
  );
}

function isOptionsBody(value: unknown): value is LiveStatusOptions {
  return (
    isObject(value) &&
    Array.isArray(value.durationsHours) &&
    value.durationsHours.every(isNumber) &&
    isNumber(value.defaultHours) &&
    isNumber(value.maxHours)
  );
}

function isLiveStatusAnswer(value: unknown): value is LiveStatusAnswer {
  return (
    isObject(value) && ["status", "setAt", "expiresAt", "tag"].every((key) => isText(value[key]))
  );
}
