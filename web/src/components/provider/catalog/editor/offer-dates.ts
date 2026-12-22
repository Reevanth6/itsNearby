import type { Locale } from "@/lib/i18n";

// "Valid until" (ST-053 slice e2; design §41.10, D-E2-8): from today to today + 364, both taken in
// Asia/Kolkata, so the end of the last day (23:59:59 IST) stays inside `Catalog:MaxValidityDays`
// (365) from any moment of today. The date is shown in words, with its year.

const DAY_MS = 86_400_000;
/** India has one time zone and no daylight saving: Asia/Kolkata is a fixed UTC+05:30. */
const INDIA_OFFSET_MS = 330 * 60_000;
/** `Catalog:MaxValidityDays` less today itself. */
export const LAST_VALID_DAY_OFFSET = 364;

export type ValidityWindow = { firstDay: string; lastDay: string };

/** "yyyy-mm-dd" of today and of the last day "valid until" takes, in Asia/Kolkata. */
export function validityWindowAt(moment: Date): ValidityWindow {
  const today = Math.floor((moment.getTime() + INDIA_OFFSET_MS) / DAY_MS);
  return { firstDay: dayText(today), lastDay: dayText(today + LAST_VALID_DAY_OFFSET) };
}

function dayText(day: number): string {
  return new Date(day * DAY_MS).toISOString().slice(0, 10);
}

/** "20 December 2027" for "2027-12-20", in the page's language. */
export function longDateText(locale: Locale, date: string): string {
  return new Intl.DateTimeFormat(locale === "kn" ? "kn-IN" : "en-IN", {
    day: "numeric",
    month: "long",
    year: "numeric",
    timeZone: "UTC",
  }).format(Date.parse(`${date}T00:00:00Z`));
}
