import { tp } from "@/lib/copy-provider";
import { indiaDate, momentTime } from "@/lib/hours-text";
import type { Locale } from "@/lib/i18n";

/**
 * When a live status ends, as the app's `endTimeOf`: one of 12 or 24 hours can end tomorrow, which
 * its time alone doesn't say (BUG-041). None lasts longer than a day (01 §4.7).
 */
export function endTimeOf(locale: Locale, end: Date, now: number): string {
  const time = momentTime(locale, end);
  if (indiaDate(end).date === indiaDate(new Date(now)).date) return time;
  return tp(locale, "wp.status.tomorrow", { time });
}
