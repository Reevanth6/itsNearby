import { format, t, type Locale } from "@/lib/i18n";
import type { CardPrice, CardStock, ResultCard } from "@/lib/search-answer";
import type { SearchState } from "@/lib/search-url";

// What a result card says, as text (01 §3.3, 02 §1.1): each part once, for the card and for its
// accessible name.

// Made once and shared: a list formats every card again each time it renders (CS-42).
const perLocale = <T>(make: (tag: string) => T): Record<Locale, T> => ({
  en: make("en-IN"),
  kn: make("kn-IN"),
});
const RELATIVE_TIME = perLocale((tag) => new Intl.RelativeTimeFormat(tag, { numeric: "auto" }));
const DATE = perLocale(
  (tag) => new Intl.DateTimeFormat(tag, { dateStyle: "medium", timeZone: "Asia/Kolkata" }),
);
const DATE_AND_TIME = perLocale(
  (tag) =>
    new Intl.DateTimeFormat(tag, {
      dateStyle: "medium",
      timeStyle: "short",
      timeZone: "Asia/Kolkata",
    }),
);
/** "1,50,000" on both sites: the browsers' Kannada format groups digits the Western way. */
const RUPEES = new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 });
const HOUR_MS = 60 * 60 * 1_000;
const MIN_APPROXIMATE_KM = 0.1;
const DAY_MS = 24 * HOUR_MS;

/** UX-DS-16: "850 m" under a kilometre, else "1.2 km". */
export function distanceText(locale: Locale, distanceKm: number): string {
  const metres = Math.round(distanceKm * 100) * 10;
  if (metres < 1_000) return format(t(locale, "results.m"), { m: metres });
  return format(t(locale, "results.km"), { km: Number(distanceKm.toFixed(1)) });
}

/** What a card shows of where a provider is, and what a screen reader says of it. */
export type PlaceText = { shown: string; spoken: string };

/**
 * ST-051 UX §12/§19: "~2.4 km" to a point found from an address, always in kilometres to one
 * decimal and never under 0.1, since the point may be a locality's centre. A screen reader would
 * read "~" as "tilde" or not at all, so it says "About 2.4 km".
 */
export function approximateDistanceText(locale: Locale, distanceKm: number): PlaceText {
  const km = Math.max(MIN_APPROXIMATE_KM, Number(distanceKm.toFixed(1)));
  return {
    shown: format(t(locale, "results.kmApprox"), { km }),
    spoken: format(t(locale, "results.kmApproxSpoken"), { km }),
  };
}

/**
 * A distance, or "Serves your area" (LOC-05.1); null when neither is known. A PG that shows no
 * address doesn't serve an area, people live there: it says to call for it (ST-114), or nothing
 * when there is no number to call (BUG-035).
 */
export function placeText(locale: Locale, card: ResultCard): PlaceText | null {
  if (card.distanceKm !== null) {
    if (card.isLocationApproximate) return approximateDistanceText(locale, card.distanceKm);
    return sayAsShown(distanceText(locale, card.distanceKm));
  }
  if (!card.coversYourArea) return null;
  if (!card.isStay) return sayAsShown(t(locale, "card.servesYourArea"));
  return card.hasPhone ? sayAsShown(t(locale, "stay.callForAddress")) : null;
}

function sayAsShown(text: string): PlaceText {
  return { shown: text, spoken: text };
}

/** 01 §3.3: stale stock is never shown as in stock; an unknown status says nothing. */
export function stockText(locale: Locale, stock: CardStock): string | null {
  if (stock.status === "UNKNOWN") return null;
  if (stock.freshness === "STALE") return t(locale, "card.stockStale");
  return t(locale, `card.stock.${stock.status}`);
}

/** A state's colour, always beside its words (UX-DS-01); stale stock has none (UX-INV-08). */
export type Tone = "good" | "careful" | "bad" | "plain";
const STOCK_TONES: Partial<Record<string, Tone>> = {
  IN_STOCK: "good",
  LOW_STOCK: "careful",
  ON_ORDER: "careful",
  OUT_OF_STOCK: "bad",
};
export function stockTone(stock: { status: string | null; freshness: string }): Tone {
  return stock.freshness === "STALE" ? "plain" : (STOCK_TONES[stock.status ?? ""] ?? "plain");
}

type Confirmed = Pick<CardStock, "confirmedAt" | "freshness">;

/**
 * How sure a price is (ST-066 design §3, 01 §5.4), by the freshness the API sends: the page never
 * works it out itself (UX-DS-03). "Confirmed 2 days ago", "… – may have changed" while ageing, and
 * once stale "Last confirmed price ({date})", or "Not recently confirmed" when no confirmation
 * counts. A quote says nothing: there is no price to be sure of.
 */
export function priceConfirmedText(locale: Locale, price: CardPrice, now: number): string | null {
  if (price.type === "QUOTE") return null;
  if (price.freshness !== "STALE") return confirmedAgoText(locale, price, now);
  const date = dateText(locale, price.confirmedAt);
  return date === null
    ? t(locale, "trust.notRecentlyConfirmed")
    : format(t(locale, "trust.lastConfirmedPrice"), { date });
}

/** The same for a stock; null once stale, as `stockText` then says so in place of the status. */
export function stockConfirmedText(locale: Locale, stock: Confirmed, now: number): string | null {
  return stock.freshness === "STALE" ? null : confirmedAgoText(locale, stock, now);
}

function confirmedAgoText(locale: Locale, { confirmedAt, freshness }: Confirmed, now: number) {
  const at = momentOf(confirmedAt);
  if (at === null) return null;
  const key = freshness === "AGING" ? "card.confirmedAging" : "card.confirmed";
  return format(t(locale, key), { time: relativeTime(locale, at, now) });
}

/** "14 Dec 2026", the day in India; null when it can't be told. */
export function dateText(locale: Locale, moment: string | null): string | null {
  const at = momentOf(moment);
  return at === null ? null : DATE[locale].format(at);
}

function momentOf(moment: string | null): number | null {
  const at = moment === null ? Number.NaN : Date.parse(moment);
  return Number.isNaN(at) ? null : at;
}

/** "Confirmed yesterday"; null when it can't be told. */
export function confirmedText(
  locale: Locale,
  confirmedAt: string | null,
  now: number,
): string | null {
  const at = momentOf(confirmedAt);
  if (at === null) return null;
  return format(t(locale, "offer.availability.confirmed"), {
    time: relativeTime(locale, at, now),
  });
}

/** UX-DS-02: the confirmation's date and time in India; undefined when it can't be told. */
export function confirmedAtText(locale: Locale, confirmedAt: string | null): string | undefined {
  const at = momentOf(confirmedAt);
  return at === null ? undefined : DATE_AND_TIME[locale].format(at);
}

/** "2 days ago", in whole days from one day on, else in whole hours; a future time is "now". */
export function relativeTime(locale: Locale, at: number, now: number): string {
  const formatter = RELATIVE_TIME[locale];
  const age = Math.max(0, now - at);
  if (age >= DAY_MS) return formatter.format(-Math.floor(age / DAY_MS), "day");
  const hours = Math.floor(age / HOUR_MS);
  return hours === 0 ? formatter.format(0, "second") : formatter.format(-hours, "hour");
}

export function rupees(amountInr: number): string {
  return RUPEES.format(amountInr);
}

/** The price filter in words; null when no price is set. */
export function priceRangeText(locale: Locale, state: SearchState): string | null {
  const min = state.minPriceInr === null ? null : rupees(state.minPriceInr);
  const max = state.maxPriceInr === null ? null : rupees(state.maxPriceInr);
  if (min !== null && max !== null) {
    return format(t(locale, "results.priceBetween"), { min, max });
  }
  if (min !== null) return format(t(locale, "results.priceFrom"), { min });
  return max === null ? null : format(t(locale, "results.priceTo"), { max });
}
