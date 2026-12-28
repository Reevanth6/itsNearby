import type { BranchSchedule, LiveStatus, LiveStatusOptions } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { momentTime } from "@/lib/hours-text";

// ST-053 slice d: what the live-status page's tests share (CS-10 split them by concern).

/** 10:00 am in Bengaluru on the day the tests run in. */
export const NOW = Date.parse("2026-12-21T04:30:00Z");
export const HOUR_MS = 3_600_000;
/** 8:00 pm in Bengaluru: when the branch closes today. */
export const CLOSES_AT = "2026-12-21T14:30:00Z";

export const at = (ms: number) => momentTime("en", new Date(ms));

export function aSchedule(overrides: Partial<BranchSchedule> = {}): BranchSchedule {
  return {
    branchId: "branch-1",
    name: "Jayanagar",
    nameKn: null,
    version: 3,
    regularHours: [],
    specialHours: [],
    liveStatus: null,
    liveStatusTag: "tag-1",
    isOpenNow: true,
    untilClosingEndsAt: CLOSES_AT,
    ...overrides,
  };
}

/** A status set `agoMs` before NOW, for `hours`. */
export function aStatus(status: string, agoMs: number, hours: number, isCurrent = true) {
  const setAt = NOW - agoMs;
  return {
    status,
    setAt: new Date(setAt).toISOString(),
    expiresAt: new Date(setAt + hours * HOUR_MS).toISOString(),
    isCurrent,
  } satisfies LiveStatus;
}

/** What the API ships with (DEC-072 item 1). */
export const OPTIONS: LiveStatusOptions = {
  durationsHours: [1, 2, 4, 8, 12, 24],
  defaultHours: 4,
  maxHours: 24,
};

export const foundValue = <T>(value: T): BranchOutcome<T> => ({ status: "found", value });
