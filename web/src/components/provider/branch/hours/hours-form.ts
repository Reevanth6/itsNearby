import type { FieldProblem } from "@/lib/api-problem";
import type { RegularHours } from "@/lib/branch-hours-api";
import type { FieldProblems } from "@/lib/field-problems";

// The weekly grid's drafts and checks (ST-053 slice d; design §36.2; AC-d1 to AC-d5, UX M6). The
// checks mirror the API's BranchHoursRules: a rule changed in one must be changed in the other.

export const DAYS_PER_WEEK = 7;
/** BranchHoursRules.MaxIntervalsPerDayAndKind. */
export const MAX_RANGES_PER_DAY = 3;
const MINUTES_PER_DAY = 24 * 60;
const MINUTES_PER_WEEK = DAYS_PER_WEEK * MINUTES_PER_DAY;
const START_OF_DAY = "00:00";
const END_OF_DAY = "24:00";
const TIME_PATTERN = /^([01][0-9]|2[0-3]):[0-5][0-9]$/;

export type DayMode = "closed" | "times" | "allDay";
/** A range as typed: "" until both times are chosen. */
export type Range = { opensAt: string; closesAt: string };
export type DayDraft = { mode: DayMode; ranges: Range[] };
/** One kind's week, Monday first (index 0 is ISO day 1). */
export type WeekDraft = DayDraft[];

/** What is wrong with a range: one code, with the range it overlaps for "overlap". */
export type RangeProblem =
  | { code: "incomplete" | "sameTime" | "tooMany" | "invalid" | "overlapsAnother" }
  | { code: "overlap"; with: { dayOfWeek: number; range: Range } };

/** Problems by day (0–6) and range index, as "day:range". */
export type WeekProblems = FieldProblems<RangeProblem>;

export const problemKey = (day: number, range: number) => `${day}:${range}`;

/** The range a problem's key names, and its day's mode, to tell whether it was edited since. */
export function rangeAt(week: WeekDraft, key: string): string {
  const [day, range] = key.split(":").map(Number);
  const { mode, ranges } = week[day!]!;
  return JSON.stringify([mode, ranges[range!]]);
}

export const emptyRange = (): Range => ({ opensAt: "", closesAt: "" });

/** The week of one kind as read: a whole day reads as "Open 24 hours", none as closed. */
export function weekOf(regular: readonly RegularHours[], kind: string): WeekDraft {
  return Array.from({ length: DAYS_PER_WEEK }, (_, day) => {
    const ranges = regular
      .filter((row) => row.scheduleKind === kind && row.dayOfWeek === day + 1)
      .map(({ opensAt, closesAt }) => ({ opensAt, closesAt }));
    if (ranges.length === 0) return { mode: "closed", ranges: [] };
    const [first] = ranges;
    const isWholeDay =
      ranges.length === 1 && first!.opensAt === START_OF_DAY && first!.closesAt === END_OF_DAY;
    return isWholeDay ? { mode: "allDay", ranges: [] } : { mode: "times", ranges };
  });
}

/** Whether the branch has any range of this kind. */
export function hasKind(regular: readonly RegularHours[], kind: string): boolean {
  return regular.some((row) => row.scheduleKind === kind);
}

/** AC-d1: the source day's choice and ranges copied to each target day. */
export function copyDay(week: WeekDraft, from: number, to: readonly number[]): WeekDraft {
  const source = week[from]!;
  return week.map((day, index) =>
    to.includes(index)
      ? { mode: source.mode, ranges: source.ranges.map((range) => ({ ...range })) }
      : day,
  );
}

/** A day with its mode changed: "times" starts with one empty range when it had none. */
export function withMode(day: DayDraft, mode: DayMode): DayDraft {
  if (mode !== "times") return { mode, ranges: day.ranges };
  return { mode, ranges: day.ranges.length > 0 ? day.ranges : [emptyRange()] };
}

/** Whether two weeks would save the same ranges. */
export function isSameWeek(first: WeekDraft, second: WeekDraft): boolean {
  return JSON.stringify(rangesOf(first, "")) === JSON.stringify(rangesOf(second, ""));
}

/**
 * The page's check before sending (BranchHoursRules): each range complete and in "HH:mm", its two
 * times different, at most 3 a day, and none overlapping an earlier one on the week's circle: a
 * close before the open runs into the next day, and Sunday's into Monday; touching ranges don't.
 */
export function weekProblems(week: WeekDraft): WeekProblems {
  const problems: WeekProblems = {};
  const placed: { day: number; index: number; start: number; end: number }[] = [];
  week.forEach((day, dayIndex) => {
    if (day.mode !== "times") return;
    day.ranges.forEach((range, index) => {
      const key = problemKey(dayIndex, index);
      const own = ownProblem(range, index);
      if (own !== null) {
        problems[key] = own;
        return;
      }
      const span = spanOf(dayIndex, range);
      const earlier = placed.find((other) => overlaps(other, span));
      if (earlier !== undefined) {
        const other = week[earlier.day]!.ranges[earlier.index]!;
        problems[key] = { code: "overlap", with: { dayOfWeek: earlier.day + 1, range: other } };
      }
      placed.push({ day: dayIndex, index, ...span });
    });
  });
  return problems;
}

function ownProblem(range: Range, index: number): RangeProblem | null {
  if (range.opensAt === "" || range.closesAt === "") return { code: "incomplete" };
  if (!TIME_PATTERN.test(range.opensAt) || !isCloseTime(range.closesAt)) return { code: "invalid" };
  if (range.opensAt === range.closesAt) return { code: "sameTime" };
  return index >= MAX_RANGES_PER_DAY ? { code: "tooMany" } : null;
}

function isCloseTime(time: string): boolean {
  return time === END_OF_DAY || TIME_PATTERN.test(time);
}

const minutesOf = (time: string) => Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5));

/** Whether a range closes the next day: its close is before (or at) its open. */
export function isOvernight(range: Range): boolean {
  return range.closesAt !== END_OF_DAY && minutesOf(range.closesAt) <= minutesOf(range.opensAt);
}

function spanOf(dayIndex: number, range: Range): { start: number; end: number } {
  const dayStart = dayIndex * MINUTES_PER_DAY;
  const opens = minutesOf(range.opensAt);
  const closes = minutesOf(range.closesAt);
  return {
    start: dayStart + opens,
    end: dayStart + closes + (closes > opens ? 0 : MINUTES_PER_DAY),
  };
}

/** On the week's circle: a span past Sunday's midnight is two parts. */
function overlaps(first: { start: number; end: number }, second: { start: number; end: number }) {
  return partsOf(first).some((part) =>
    partsOf(second).some((other) => part.start < other.end && other.start < part.end),
  );
}

function partsOf(span: { start: number; end: number }): { start: number; end: number }[] {
  return span.end <= MINUTES_PER_WEEK
    ? [span]
    : [
        { start: span.start, end: MINUTES_PER_WEEK },
        { start: 0, end: span.end - MINUTES_PER_WEEK },
      ];
}

/** A day's ranges as API-40.10 takes them; "Open 24 hours" is 00:00 to 24:00 (AC-d5). */
function rangesOf(week: WeekDraft, kind: string): RegularHours[] {
  return week.flatMap((day, index) => {
    const dayOfWeek = index + 1;
    if (day.mode === "allDay")
      return [{ scheduleKind: kind, dayOfWeek, opensAt: START_OF_DAY, closesAt: END_OF_DAY }];
    if (day.mode === "closed") return [];
    return day.ranges.map(({ opensAt, closesAt }) => ({
      scheduleKind: kind,
      dayOfWeek,
      opensAt,
      closesAt,
    }));
  });
}

/**
 * API-40.10's body for one kind's save: that kind's draft, and every other kind as last read (never
 * another kind's unsaved draft). `origins[i]` names the draft range sent at `regular[i]`, so the
 * API's `errors[]` land on the range they name (AC-d4); null for another kind's.
 */
export function hoursBody(
  week: WeekDraft,
  kind: string,
  saved: readonly RegularHours[],
): { regular: RegularHours[]; origins: (string | null)[] } {
  const others = saved.filter((row) => row.scheduleKind !== kind);
  const origins: (string | null)[] = [];
  week.forEach((day, dayIndex) => {
    if (day.mode === "allDay") origins.push(problemKey(dayIndex, 0));
    if (day.mode === "times")
      day.ranges.forEach((_, index) => origins.push(problemKey(dayIndex, index)));
  });
  return {
    regular: [...rangesOf(week, kind), ...others],
    origins: [...origins, ...others.map(() => null)],
  };
}

const API_RANGE = /^regular\[(\d+)\]$/;

/** The API's `errors[]` as the ranges they name; an error on another kind's row is the form's. */
export function apiProblems(
  fields: readonly FieldProblem[],
  origins: readonly (string | null)[],
): { ranges: WeekProblems; isOtherwise: boolean } {
  const ranges: WeekProblems = {};
  let isOtherwise = false;
  for (const field of fields) {
    const index = API_RANGE.exec(field.field)?.[1];
    const origin = index === undefined ? null : (origins[Number(index)] ?? null);
    if (origin === null) isOtherwise = true;
    else ranges[origin] ??= apiProblemOf(field.code);
  }
  return { ranges, isOtherwise };
}

function apiProblemOf(code: string): RangeProblem {
  switch (code) {
    case "empty_interval":
      return { code: "sameTime" };
    case "too_many_intervals":
      return { code: "tooMany" };
    case "overlap":
      return { code: "overlapsAnother" };
    default:
      return { code: "invalid" };
  }
}
