import type { CardRental } from "@/lib/card-rental";
import { format, t, type Locale } from "@/lib/i18n";
import { MAX_SHORTEST_RENTAL, isRentPeriod } from "@/lib/rental";
import {
  AVAILABLE,
  dayText,
  FROM_DATE,
  type RentalAvailability,
  type RentalState,
} from "@/lib/rental-availability";
import { rupees } from "@/lib/result-text";
import { includedText } from "@/lib/stay";

// A rental in the customer's words (ST-110 to ST-112), the same on its page, a search card and its
// shop's list.

const TONES: Partial<Record<RentalState, string>> = { [AVAILABLE]: "good", [FROM_DATE]: "careful" };

/** The colour of its state; the words always say it too (UX-DS-01). */
export const rentalTone = (state: RentalState): string => TONES[state] ?? "plain";

/** "Available now", "Available from 28 Dec". */
export function rentalStateText(
  locale: Locale,
  { state, availableFrom }: RentalAvailability,
  now: number,
): string {
  const date = availableFrom === null ? "" : dayText(locale, availableFrom, now);
  return format(t(locale, `offer.availability.${state}`), { date });
}

/**
 * Only an amount: "10000", "₹ 10000", or grouped, "1,50,000". "1,0,0,0" is left as typed, and so is
 * one of more than 12 digits (BUG-074). The app's `_bareAmount` (fact_text.dart) is the same.
 */
const BARE_AMOUNT = /^₹?\s*(\d{1,9}|\d{1,3}(?:,\d{2}){0,3},\d{3}|\d{1,3}(?:,\d{3}){1,3})$/;

/**
 * A deposit is the provider's own text ("One month's rent"). One that is only an amount is written
 * as every other price is, "₹10,000" (BUG-059), as in the app.
 */
export function depositText(deposit: string): string {
  const amount = BARE_AMOUNT.exec(deposit.trim())?.[1];
  return amount === undefined ? deposit : `₹${rupees(Number(amount.replaceAll(",", "")))}`;
}

/** "1 day", "2 weeks"; null without a whole number and a period we know. */
export function rentalTimeText(locale: Locale, count: number, period: string): string | null {
  const unit = period.toLowerCase();
  if (!Number.isInteger(count) || count < 1 || count > MAX_SHORTEST_RENTAL) return null;
  if (!isRentPeriod(unit)) return null;
  return new Intl.NumberFormat(locale === "kn" ? "kn-IN" : "en-IN", {
    style: "unit",
    unit,
    unitDisplay: "long",
  }).format(count);
}

/**
 * "At least 1 day · Bring a driving licence and ID proof", after what a room's rent includes
 * (ST-114); null when there is nothing to say.
 */
export function rentalAsksText(locale: Locale, rental: CardRental): string | null {
  const { shortest, papers, stay } = rental;
  const time = shortest === null ? null : rentalTimeText(locale, shortest.count, shortest.period);
  const names = papers.map((paper) => t(locale, `card.rental.${paper}`));
  const list = new Intl.ListFormat(locale === "kn" ? "kn-IN" : "en-IN", { type: "conjunction" });
  const asks = [
    stay !== null && includedText(locale, stay),
    time !== null && format(t(locale, "card.rental.atLeast"), { time }),
    names.length > 0 && format(t(locale, "card.rental.bring"), { papers: list.format(names) }),
  ].filter((ask) => ask !== false && ask !== null);
  return asks.length === 0 ? null : asks.join(" · ");
}
