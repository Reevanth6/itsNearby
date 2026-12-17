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

/** A distance, or "Serves your area" (LOC-05.1); null when neither is known. */
export function placeText(locale: Locale, card: ResultCard): PlaceText | null {
  if (card.distanceKm !== null) {
    if (card.isLocationApproximate) return approximateDistanceText(locale, card.distanceKm);
    return sayAsShown(distanceText(locale, card.distanceKm));
  }
  return card.coversYourArea ? sayAsShown(t(locale, "card.servesYourArea")) : null;
}

function sayAsShown(text: string): PlaceText {
  return { shown: text, spoken: text };
}

/** 01 §5.2: "from" and "per hour" are said, and a quote never shows a number. */
export function priceText(locale: Locale, price: CardPrice): string {
  switch (price.type) {
    case "QUOTE":
      return t(locale, "trust.priceQuote");
    case "FIXED":
      return format(t(locale, "card.price"), { amount: rupees(price.amountInr) });
    case "STARTING_AT":
      return format(t(locale, "trust.priceStartingAt"), {
        amount: rupees(price.amountInr),
      });
    case "HOURLY":
      return format(t(locale, "trust.priceHourly"), { amount: rupees(price.amountInr) });
  }
}

/** 01 §3.3: stale stock is never shown as in stock; an unknown status says nothing. */
export function stockText(locale: Locale, stock: CardStock): string | null {
  if (stock.status === "UNKNOWN") return null;
  if (stock.freshness === "STALE") return t(locale, "card.stockStale");
  return t(locale, `card.stock.${stock.status}`);
}

/**
 * "Confirmed 2 days ago", or "Not recently confirmed" once the API says it is stale (UX-DS-03: the
 * page never works freshness out itself); null when there is nothing to say.
 */
export function confirmedText(
  locale: Locale,
  { confirmedAt, freshness }: Pick<CardPrice, "confirmedAt" | "freshness">,
  now: number,
): string | null {
  if (freshness === "STALE") return t(locale, "trust.notRecentlyConfirmed");
  const at = confirmedAt === null ? Number.NaN : Date.parse(confirmedAt);
  return Number.isNaN(at)
    ? null
    : format(t(locale, "card.confirmed"), { time: relativeTime(locale, at, now) });
}

/** UX-DS-02: the confirmation's date and time in India; undefined when it can't be told. */
export function confirmedAtText(locale: Locale, confirmedAt: string | null): string | undefined {
  const at = confirmedAt === null ? Number.NaN : Date.parse(confirmedAt);
  if (Number.isNaN(at)) return undefined;
  return DATE_AND_TIME[locale].format(at);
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
