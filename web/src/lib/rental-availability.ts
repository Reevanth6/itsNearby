import type { Locale } from "@/lib/i18n";
import { isObject, isText } from "@/lib/shape";

// Whether a rental can be had (ST-111, RENT-03, RENT-04; DEC-086), as the API reads it at the
// moment it answers: what the owner said, or that it can't be taken as current. Owners and
// customers get the same answer; the words are each page's own.

/** What an owner can say of a rental (API-50.6's `availability`). */
export const AVAILABLE = "AVAILABLE";
export const FROM_DATE = "FROM_DATE";
export const UNAVAILABLE = "UNAVAILABLE";
/** The day it was to be back has come, and the owner hasn't said that it is. */
export const DUE_BACK = "DUE_BACK";
/** Never said, or "available" longer ago than the window. */
export const NOT_CONFIRMED = "NOT_CONFIRMED";

const STATES = [AVAILABLE, FROM_DATE, UNAVAILABLE, DUE_BACK, NOT_CONFIRMED] as const;
export type RentalState = (typeof STATES)[number];

export type RentalAvailability = {
  state: RentalState;
  /** "yyyy-mm-dd" in India, with FROM_DATE and DUE_BACK only. */
  availableFrom: string | null;
  confirmedAt: string | null;
  /** With AVAILABLE: when it stops being current. */
  currentUntil: string | null;
};

/** What the owner says next. */
export type RentalChange =
  | { availability: typeof AVAILABLE | typeof UNAVAILABLE }
  | { availability: typeof FROM_DATE; availableFrom: string };

const DATE = /^\d{4}-\d{2}-\d{2}$/;
const momentOrNull = (value: unknown) =>
  isText(value) && !Number.isNaN(Date.parse(value)) ? value : null;

/**
 * The answer's availability; null for an item that is no rental. One the page can't read, or a date
 * that is missing, reads as not confirmed: never as available (INV-06).
 */
export function rentalAvailabilityOf(value: unknown): RentalAvailability | null {
  if (value === null || value === undefined) return null;
  const read = isObject(value) ? value : {};
  const state = STATES.find((known) => known === read.state) ?? NOT_CONFIRMED;
  const sent = momentOrNull(read.availableFrom);
  const date = sent !== null && DATE.test(sent) ? sent : null;
  const needsDate = state === FROM_DATE || state === DUE_BACK;
  return {
    state: needsDate && date === null ? NOT_CONFIRMED : state,
    availableFrom: needsDate ? date : null,
    confirmedAt: momentOrNull(read.confirmedAt),
    currentUntil: momentOrNull(read.currentUntil),
  };
}

/** Its owner has to say something before customers read that it can be had (DEC-086). */
export const needsAnswer = (availability: RentalAvailability | null): boolean =>
  availability !== null &&
  (availability.state === NOT_CONFIRMED || availability.state === DUE_BACK);

const TIME_ZONE = "Asia/Kolkata";
const YEAR = new Intl.DateTimeFormat("en-IN", { year: "numeric", timeZone: TIME_ZONE });

/** "28 Dec", with the year when it isn't this one: of a date in India, or of a moment there. */
export function dayText(locale: Locale, day: string, now: number): string {
  const at = Date.parse(DATE.test(day) ? `${day}T00:00:00+05:30` : day);
  return new Intl.DateTimeFormat(locale === "kn" ? "kn-IN" : "en-IN", {
    day: "numeric",
    month: "short",
    ...(YEAR.format(at) !== YEAR.format(now) && { year: "numeric" }),
    timeZone: TIME_ZONE,
  }).format(at);
}
