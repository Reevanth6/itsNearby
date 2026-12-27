import type { Locale } from "@/lib/i18n";
import type { SpecialHours, WeeklyHours } from "@/lib/opening-hours";

// Hours as the profile shows them (ST-042 UX review §13): 12-hour times and day names from Intl in
// en-IN or kn-IN, in Asia/Kolkata (UX-I18N-07), never from copy keys.

const INDIA_TIME_ZONE = "Asia/Kolkata";
/** 2026-12-14 was a Monday: day names are read from the week that starts there. */
const A_MONDAY_UTC = Date.UTC(2026, 11, 14);
const DAY_MS = 86_400_000;
export const ISO_WEEK = [1, 2, 3, 4, 5, 6, 7] as const;

export type DayHours = { dayOfWeek: number; name: string; intervals: string[] };

function intlLocale(locale: Locale): string {
  return locale === "kn" ? "kn-IN" : "en-IN";
}

/** "Monday" or "ಸೋಮವಾರ" for an ISO day (1 = Monday). */
export function dayName(locale: Locale, dayOfWeek: number): string {
  return new Intl.DateTimeFormat(intlLocale(locale), { weekday: "long", timeZone: "UTC" }).format(
    A_MONDAY_UTC + (dayOfWeek - 1) * DAY_MS,
  );
}

/** "HH:mm" as a 12-hour time ("9:00 am"); "24:00" is midnight. */
export function clockText(locale: Locale, time: string): string {
  const minutes = (Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5))) % (24 * 60);
  return new Intl.DateTimeFormat(intlLocale(locale), {
    hour: "numeric",
    minute: "2-digit",
    hour12: true,
    timeZone: "UTC",
  }).format(minutes * 60_000);
}

/** A moment's time in Bengaluru, 12-hour. */
export function momentTime(locale: Locale, moment: Date): string {
  return new Intl.DateTimeFormat(intlLocale(locale), {
    hour: "numeric",
    minute: "2-digit",
    hour12: true,
    timeZone: INDIA_TIME_ZONE,
  }).format(moment);
}

/** A moment's day name in Bengaluru. */
export function momentDay(locale: Locale, moment: Date): string {
  return new Intl.DateTimeFormat(intlLocale(locale), {
    weekday: "long",
    timeZone: INDIA_TIME_ZONE,
  }).format(moment);
}

const INDIA_DATE = new Intl.DateTimeFormat("en-CA", {
  year: "numeric",
  month: "2-digit",
  day: "2-digit",
  timeZone: INDIA_TIME_ZONE,
});

/** A moment's date in Bengaluru, "YYYY-MM-DD", and its ISO day (1 = Monday). */
export function indiaDate(moment: Date): { date: string; dayOfWeek: number } {
  const date = INDIA_DATE.format(moment);
  return { date, dayOfWeek: new Date(`${date}T00:00:00Z`).getUTCDay() || 7 };
}

/** "14 Dec" for a "YYYY-MM-DD" date. */
export function dateText(locale: Locale, date: string): string {
  return new Intl.DateTimeFormat(intlLocale(locale), {
    day: "numeric",
    month: "short",
    timeZone: "UTC",
  }).format(Date.parse(`${date}T00:00:00Z`));
}

/** An interval as "9:00 am – 6:00 pm". */
export function intervalText(locale: Locale, opensAt: string, closesAt: string): string {
  return `${clockText(locale, opensAt)} – ${clockText(locale, closesAt)}`;
}

/** Whether an interval is the whole day (00:00 to 24:00). */
export function isAllDay(opensAt: string, closesAt: string): boolean {
  return opensAt === "00:00" && closesAt === "24:00";
}

/**
 * The rows that decide open now, as the API's OpeningHours: OPENING, or SERVICE when there are none
 * (01 §4.6). Empty means hours not provided.
 */
export function decidingRows(regular: readonly WeeklyHours[]): WeeklyHours[] {
  const opening = regular.filter((row) => row.scheduleKind === "OPENING");
  return opening.length > 0 ? opening : regular.filter((row) => row.scheduleKind === "SERVICE");
}

/** Monday to Sunday with each day's intervals in order; a day with none is closed. */
export function weekOf(
  locale: Locale,
  rows: readonly WeeklyHours[],
  allDayText: string,
): DayHours[] {
  return ISO_WEEK.map((dayOfWeek) => ({
    dayOfWeek,
    name: dayName(locale, dayOfWeek),
    intervals: rows
      .filter((row) => row.dayOfWeek === dayOfWeek)
      .sort((first, second) => first.opensAt.localeCompare(second.opensAt))
      .map((row) =>
        isAllDay(row.opensAt, row.closesAt)
          ? allDayText
          : intervalText(locale, row.opensAt, row.closesAt),
      ),
  }));
}

/** Days in a row with the same hours, first and last by name. */
export type DayRun = { first: string; last: string; days: number; intervals: string };

/** A week in as few lines as it takes: "Monday – Friday"; days without hours are left out. */
export function dayRunsOf(week: readonly DayHours[]): DayRun[] {
  const runs: DayRun[] = [];
  let isJoined = false;
  for (const { name, intervals } of week) {
    const text = intervals.join(", ");
    const run = runs[runs.length - 1]; // there is one when joined: the day before made or grew it
    if (isJoined && run.intervals === text) {
      run.last = name;
      run.days += 1;
    } else if (text !== "") runs.push({ first: name, last: name, days: 1, intervals: text });
    isJoined = text !== "";
  }
  return runs;
}

/** "14 Dec" or "24 Dec – 2 Jan" for a special row's dates. */
export function specialDatesText(
  locale: Locale,
  row: Pick<SpecialHours, "dateFrom" | "dateTo">,
): string {
  return row.dateFrom === row.dateTo
    ? dateText(locale, row.dateFrom)
    : `${dateText(locale, row.dateFrom)} – ${dateText(locale, row.dateTo)}`;
}
