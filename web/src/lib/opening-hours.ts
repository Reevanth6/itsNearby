// Open now and the next change, worked out in the browser from a profile's hours (ST-042 design §2,
// DEC-035), so a cached answer up to 5 minutes old never shows "Open" wrongly. A port of the API's
// OpeningHours.StateAt (01 §4.6, PROV-05); both read
// backend/tests/fixtures/opening-hours-cases.json in their tests, so they can't drift.

/**
 * A weekly row as the profile sends it: ISO day (1 = Monday), "HH:mm" in Asia/Kolkata, "24:00" ends
 * the day.
 */
export type WeeklyHours = {
  scheduleKind: string;
  dayOfWeek: number;
  opensAt: string;
  closesAt: string;
};

/** A special-hours row: dates "YYYY-MM-DD" in Asia/Kolkata, both ends included. */
export type SpecialHours = {
  dateFrom: string;
  dateTo: string;
  kind: string;
  opensAt: string | null;
  closesAt: string | null;
};

/** The next moment open now flips, and whether the branch is open after it. */
export type HoursChange = { at: Date; isOpenAfter: boolean };

/**
 * openNow null: hours not provided. nextChange null: nothing changes within a year, or hours are
 * unknown.
 */
export type OpenState = { openNow: boolean | null; nextChange: HoursChange | null };

/**
 * How far ahead the next change is looked for, as the API: a holiday as long as the year 01 §4.6
 * allows.
 */
export const LOOK_AHEAD_DAYS = 366;

const MINUTE_MS = 60_000;
const DAY_MS = 86_400_000;
/** India has one time zone and no daylight saving: Asia/Kolkata is a fixed UTC+05:30. */
const INDIA_OFFSET_MS = 330 * MINUTE_MS;
const OPENING = "OPENING";
const SERVICE = "SERVICE";
const CLOSED = "CLOSED";
const SPECIAL_HOURS = "SPECIAL_HOURS";

type Period = { start: number; end: number };
type Interval = { opensAt: number; closesAt: number };

/**
 * 01 §4.6's priority: a temporarily or permanently closed business is closed; a branch without
 * weekly hours has "hours not provided"; otherwise OPENING rows decide, or SERVICE rows when there
 * are none (EMERGENCY never does).
 */
export function openStateAt(
  weekly: readonly WeeklyHours[],
  special: readonly SpecialHours[],
  now: Date,
  isBusinessClosed: boolean,
): OpenState {
  if (isBusinessClosed) return { openNow: false, nextChange: null };
  const opening = weekly.filter((row) => row.scheduleKind === OPENING);
  const deciding =
    opening.length > 0 ? opening : weekly.filter((row) => row.scheduleKind === SERVICE);
  if (deciding.length === 0) return { openNow: null, nextChange: null };

  const nowMs = now.getTime();
  const today = localDay(nowMs);
  const periods = openPeriods(deciding, special, today - 1, today + LOOK_AHEAD_DAYS);
  const horizon = nowMs + LOOK_AHEAD_DAYS * DAY_MS;
  const current = periods.find((period) => period.start <= nowMs && nowMs < period.end);
  if (current) {
    return {
      openNow: true,
      nextChange: current.end <= horizon ? change(current.end, false) : null,
    };
  }

  const next = periods.find((period) => period.start > nowMs);
  return {
    openNow: false,
    nextChange: next && next.start <= horizon ? change(next.start, true) : null,
  };
}

function change(atMs: number, isOpenAfter: boolean): HoursChange {
  return { at: new Date(atMs), isOpenAfter };
}

/** Days since 1970-01-01 of the date in Asia/Kolkata at a moment. */
function localDay(momentMs: number): number {
  return Math.floor((momentMs + INDIA_OFFSET_MS) / DAY_MS);
}

/** Days since 1970-01-01 of a "YYYY-MM-DD" date. */
function dayOf(date: string): number {
  return (
    Date.UTC(Number(date.slice(0, 4)), Number(date.slice(5, 7)) - 1, Number(date.slice(8, 10))) /
    DAY_MS
  );
}

/** "HH:mm" as minutes; "24:00" is 1440, the end of the day. */
function minutesOf(time: string): number {
  return Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5));
}

/** ISO day of week (1 = Monday): 1970-01-01 was a Thursday. */
function isoDayOf(day: number): number {
  return ((day + 3) % 7) + 1;
}

/**
 * The open periods of every date from firstDay to lastDay, in order, touching or overlapping ones
 * merged.
 */
function openPeriods(
  deciding: readonly WeeklyHours[],
  special: readonly SpecialHours[],
  firstDay: number,
  lastDay: number,
): Period[] {
  const periods: Period[] = [];
  for (let day = firstDay; day <= lastDay; day++) {
    const midnight = day * DAY_MS - INDIA_OFFSET_MS;
    for (const { opensAt, closesAt } of effectiveIntervals(deciding, special, day)) {
      // A closing time before the opening time crosses midnight into the next date.
      const endMinutes = closesAt > opensAt ? closesAt : closesAt + 24 * 60;
      periods.push({
        start: midnight + opensAt * MINUTE_MS,
        end: midnight + endMinutes * MINUTE_MS,
      });
    }
  }

  return merged(periods.sort((first, second) => first.start - second.start));
}

/**
 * A date's special rows if any cover it (CLOSED wins; each SPECIAL_HOURS row adds its times), else
 * its weekly rows.
 */
function effectiveIntervals(
  deciding: readonly WeeklyHours[],
  special: readonly SpecialHours[],
  day: number,
): Interval[] {
  const covering = special.filter((row) => dayOf(row.dateFrom) <= day && day <= dayOf(row.dateTo));
  if (covering.length > 0) {
    if (covering.some((row) => row.kind === CLOSED)) return [];
    return covering.flatMap((row) =>
      row.kind === SPECIAL_HOURS && row.opensAt !== null && row.closesAt !== null
        ? [{ opensAt: minutesOf(row.opensAt), closesAt: minutesOf(row.closesAt) }]
        : [],
    );
  }

  const isoDay = isoDayOf(day);
  return deciding
    .filter((row) => row.dayOfWeek === isoDay)
    .map((row) => ({ opensAt: minutesOf(row.opensAt), closesAt: minutesOf(row.closesAt) }));
}

function merged(orderedPeriods: readonly Period[]): Period[] {
  const result: Period[] = [];
  for (const period of orderedPeriods) {
    const last = result[result.length - 1];
    if (last && period.start <= last.end) {
      last.end = Math.max(last.end, period.end);
      continue;
    }

    result.push({ ...period });
  }

  return result;
}
