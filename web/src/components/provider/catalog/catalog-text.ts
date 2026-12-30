import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { isProviderCopyKey, tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { PriceInput } from "@/lib/offer-price";
import type { OfferStamp, ProviderOffer } from "@/lib/offers-api";
import { confirmedAtText, relativeTime } from "@/lib/result-text";
import type { OfferName } from "./Titled";

// What a catalog card says (ST-053 slice e1; design §38.10, UX E-UX4, E-UX17): each value's
// freshness beside it in the provider's words, the time it was confirmed in full beside the
// relative one, and the names the page reads in its own language.

const HOUR_MS = 60 * 60 * 1_000;
const DATE = {
  en: new Intl.DateTimeFormat("en-IN", { dateStyle: "medium", timeZone: "Asia/Kolkata" }),
  kn: new Intl.DateTimeFormat("kn-IN", { dateStyle: "medium", timeZone: "Asia/Kolkata" }),
};

/** A freshness in words, and the full time it was confirmed (undefined when unknown). */
export type FreshnessWords = { text: string; at: string | undefined };

/**
 * E-UX4: FRESH "Confirmed 3 days ago", AGING "… – check it's still right", STALE "Not recently
 * confirmed – customers see this too", UNKNOWN "Never confirmed", EXPIRED "Ended on {date}".
 */
export function freshnessWords(
  locale: Locale,
  stamp: OfferStamp,
  validUntil: string | null,
  now: number,
): FreshnessWords {
  const at = confirmedAtText(locale, stamp.confirmedAt);
  switch (stamp.freshness) {
    case "FRESH":
    case "AGING": {
      const time = timeAgo(locale, stamp.confirmedAt, now);
      // The API calls it confirmed; without a time it can only say it never was.
      if (time === null) return { text: tp(locale, "wp.catalog.fresh.UNKNOWN"), at };
      const key = stamp.freshness === "FRESH" ? "wp.catalog.fresh.FRESH" : "wp.catalog.fresh.AGING";
      return { text: tp(locale, key, { time }), at };
    }
    case "EXPIRED":
      return { text: endedText(locale, validUntil), at: lastConfirmed(locale, at) };
    case "STALE":
      return { text: tp(locale, "wp.catalog.fresh.STALE"), at: lastConfirmed(locale, at) };
    default:
      return { text: tp(locale, "wp.catalog.fresh.UNKNOWN"), at };
  }
}

/** After words that aren't about the confirming, the time says what it is (UX review 8). */
function lastConfirmed(locale: Locale, at: string | undefined): string | undefined {
  return at === undefined ? undefined : tp(locale, "wp.catalog.lastConfirmedAt", { at });
}

/** E-UX17: under an hour is "just now"; else "3 days ago" as the customer cards say it. */
export function timeAgo(locale: Locale, confirmedAt: string | null, now: number): string | null {
  const at = confirmedAt === null ? Number.NaN : Date.parse(confirmedAt);
  if (Number.isNaN(at)) return null;
  if (now - at < HOUR_MS) return tp(locale, "wp.catalog.justNow");
  return relativeTime(locale, at, now);
}

function endedText(locale: Locale, validUntil: string | null): string {
  const at = validUntil === null ? Number.NaN : Date.parse(validUntil);
  if (Number.isNaN(at)) return tp(locale, "wp.catalog.fresh.ended");
  return tp(locale, "wp.catalog.fresh.EXPIRED", { date: DATE[locale].format(at) });
}

/** A code's words; one this page doesn't know is shown as sent, never dropped. */
export function codeWords(
  locale: Locale,
  key: string,
  code: string,
  kind: BusinessKind = "general",
): string {
  return isProviderCopyKey(key) ? tpAs(locale, kind, key) : code;
}

/** A publish check's words; one this page doesn't know still says something needs fixing. */
export function checkWords(locale: Locale, code: string, kind: BusinessKind): string {
  const key = `wp.catalog.check.${code}`;
  return tpAs(locale, kind, isProviderCopyKey(key) ? key : "wp.catalog.check.other");
}

export function statusWords(locale: Locale, status: string): string {
  return codeWords(locale, `wp.catalog.status.${status}`, status);
}

/** 01 §3.3's stock words; a product without a status set is "Not sure". */
export function stockWords(locale: Locale, status: string | null): string {
  const code = status ?? "UNKNOWN";
  return codeWords(locale, `wp.catalog.stock.${code}`, code);
}

/** The name customers see: the branch's own, else the item's, in the page's language. */
export function offerTitle(offer: ProviderOffer, locale: Locale): string {
  const english = offer.titleOverride ?? offer.title;
  if (locale !== "kn") return english;
  return offer.titleOverrideKn ?? offer.titleKn ?? english;
}

/** The title as a sentence or a status names it (S-87). */
export function offerNameOf(offer: ProviderOffer, locale: Locale): OfferName {
  return { text: offerTitle(offer, locale), lang: offerTitleLang(offer, locale) };
}

/** The title's language when it isn't the page's: an English title on a Kannada page. */
export function offerTitleLang(offer: ProviderOffer, locale: Locale): "kn" | "en" | undefined {
  if (locale !== "kn") return undefined;
  return (offer.titleOverrideKn ?? offer.titleKn) === null ? "en" : "kn";
}

/**
 * Provider text inside a plain-text sentence (a document title), between U+2068 and U+2069 so
 * its letters can't reorder the words around it (S-87). The API refuses both in names (S-83).
 */
export function isolated(text: string): string {
  return `\u2068${text}\u2069`;
}

/** The price as the wording takes it, the unit in the page's language where one is kept. */
export function priceInputOf(offer: ProviderOffer, locale: Locale): PriceInput {
  const { price } = offer;
  const unit = locale === "kn" ? (price.unitKn ?? price.unit) : price.unit;
  return {
    type: price.type,
    amount: price.amount,
    maxAmount: price.maxAmount,
    unit,
    minHours: price.minHours,
    mrp: offer.kind === "PRODUCT" ? price.mrp : null,
  };
}
