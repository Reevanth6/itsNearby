import { clockText } from "@/lib/hours-text";
import { format, t, type Locale } from "@/lib/i18n";

// Whether a result is open, from its search answer (03 §4.7, ST-097): the API's `openNow` decides,
// and `todayHours` only adds when that changes. A list is at most 30 minutes old (SRCH-06.1).

export type CardHours = {
  isOpen: boolean;
  /** Today's intervals in Bengaluru, "HH:mm", in order; "24:00" ends a day. */
  today: { opensAt: string; closesAt: string }[];
};

const CLOCK = /^([01]\d|2[0-3]):[0-5]\d$|^24:00$/;
const INDIA_CLOCK = new Intl.DateTimeFormat("en-GB", {
  hour: "2-digit",
  minute: "2-digit",
  hourCycle: "h23",
  timeZone: "Asia/Kolkata",
});

/**
 * A card's hours, or null when the API sends no state: a potential seller, or hours not provided.
 * Intervals of another shape are left out, so the card says less, never something wrong.
 */
export function cardHoursOf(card: Record<string, unknown>): CardHours | null {
  if (card.resultKind === "POTENTIAL_SELLER" || typeof card.openNow !== "boolean") return null;
  const sent: unknown[] = Array.isArray(card.todayHours) ? card.todayHours : [];
  return { isOpen: card.openNow, today: sent.filter(isInterval) };
}

function isInterval(value: unknown): value is CardHours["today"][number] {
  const interval = value as { opensAt?: unknown; closesAt?: unknown } | null;
  return isClock(interval?.opensAt) && isClock(interval?.closesAt);
}

function isClock(value: unknown): value is string {
  return typeof value === "string" && CLOCK.test(value);
}

/** "Open now · Closes 9:00 pm", "Closed now · Opens 10:00 am", or the state alone. */
export function openStateText(locale: Locale, hours: CardHours, now: number): string {
  const clock = INDIA_CLOCK.format(now);
  if (hours.isOpen) {
    const current = hours.today.find((one) => one.opensAt <= clock && clock < one.closesAt);
    const state = t(locale, "hours.openNow");
    // A day that ends at midnight may go on after it: the card can't tell, so it names no time.
    if (current === undefined || current.closesAt === "24:00") return state;
    const time = clockText(locale, current.closesAt);
    return `${state} · ${format(t(locale, "hours.closesAt"), { time })}`;
  }
  const next = hours.today.find((one) => clock < one.opensAt);
  const state = t(locale, "hours.closedNow");
  if (next === undefined) return state;
  const time = clockText(locale, next.opensAt);
  return `${state} · ${format(t(locale, "hours.opensToday"), { time })}`;
}
