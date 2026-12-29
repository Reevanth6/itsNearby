import { CLOSED, type NewSpecialHours, type SpecialHoursRow } from "@/lib/branch-hours-api";
import type { ProviderCopyKey } from "@/lib/copy-provider";

// Holidays and special hours (ST-053 slice d; design §36.3; AC-d6, AC-d7; UX N4, N10, q12). The
// checks mirror the API's SpecialHoursRules: a rule changed in one must be changed in the other.

/** SpecialHoursRules.MaxNoteLength: the note is public, one line (N4). */
export const MAX_NOTE_LENGTH = 200;
/** Provider:SpecialHours:MaxDaysAhead (365). */
export const MAX_DAYS_AHEAD = 365;
const DAY_MS = 86_400_000;
const DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;
const TIME_PATTERN = /^([01][0-9]|2[0-3]):[0-5][0-9]$/;
// S-74: C0, DEL and C1, as the API refuses them all.
const CONTROL_CHARACTER = /[\u0000-\u001f\u007f-\u009f]/;

export type SpecialValues = {
  dateFrom: string;
  dateTo: string;
  kind: string;
  opensAt: string;
  closesAt: string;
  note: string;
};

export type SpecialField = "dateFrom" | "dateTo" | "opensAt" | "closesAt" | "note";
export type SpecialProblems = Partial<Record<SpecialField, ProviderCopyKey>>;

export const emptySpecial = (kind: string): SpecialValues => ({
  dateFrom: "",
  dateTo: "",
  kind,
  opensAt: "",
  closesAt: "",
  note: "",
});

/** Today in Bengaluru, as "YYYY-MM-DD" (the API's "today" is Asia/Kolkata's). */
export function todayInIndia(now: Date): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kolkata" }).format(now);
}

/** A date some days after another, both "YYYY-MM-DD". */
export function daysAfter(date: string, days: number): string {
  return new Date(Date.parse(`${date}T00:00:00Z`) + days * DAY_MS).toISOString().slice(0, 10);
}

/**
 * The page's check (SpecialHoursRules), as copy keys by field: dates from today to 365 days ahead,
 * the end on or after the start; times for anything but a closure, different; the note one line of
 * at most 200 characters. Contact details in the note are the API's to refuse (DEC-032).
 */
export function specialProblems(values: SpecialValues, today: string): SpecialProblems {
  const problems: SpecialProblems = {};
  if (!DATE_PATTERN.test(values.dateFrom)) problems.dateFrom = "wp.special.error.date";
  else if (values.dateFrom < today) problems.dateFrom = "wp.special.error.past";
  if (!DATE_PATTERN.test(values.dateTo)) problems.dateTo = "wp.special.error.date";
  else if (values.dateTo > daysAfter(today, MAX_DAYS_AHEAD))
    problems.dateTo = "wp.special.error.far";
  else if (problems.dateFrom === undefined && values.dateTo < values.dateFrom)
    problems.dateTo = "wp.special.error.order";
  if (values.kind !== CLOSED) {
    if (!TIME_PATTERN.test(values.opensAt)) problems.opensAt = "wp.special.error.time";
    if (!TIME_PATTERN.test(values.closesAt)) problems.closesAt = "wp.special.error.time";
    else if (values.closesAt === values.opensAt) problems.closesAt = "wp.special.error.sameTime";
  }
  const note = values.note.trim();
  if (CONTROL_CHARACTER.test(values.note)) problems.note = "wp.special.error.noteLine";
  else if (note.length > MAX_NOTE_LENGTH) problems.note = "wp.special.error.noteLong";
  return problems;
}

/** API-40.11's row from checked values: a closure has no times, a blank note is none. */
export function specialRowOf(values: SpecialValues): NewSpecialHours {
  const isClosed = values.kind === CLOSED;
  const note = values.note.trim();
  return {
    dateFrom: values.dateFrom,
    dateTo: values.dateTo,
    kind: values.kind,
    opensAt: isClosed ? null : values.opensAt,
    closesAt: isClosed ? null : values.closesAt,
    note: note === "" ? null : note,
  };
}

/**
 * D-A2, S-72: a row from today on is deleted, and can be added back (Undo); one that has started
 * is ended early (the API sets its end to yesterday), and a start before today can't be added.
 */
export function hasStarted(row: SpecialHoursRow, today: string): boolean {
  return row.dateFrom < today;
}
