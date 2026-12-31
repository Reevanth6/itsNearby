import { cardContactOf, cardSlugOf, type CardContact } from "@/lib/card-contact";
import { cardGroupOf, RESULT_KINDS, type ResultGroup, type ResultKind } from "@/lib/card-group";
import { cardHoursOf, type CardHours } from "@/lib/card-hours";
import { cardRentalOf, type CardRental } from "@/lib/card-rental";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { PRICE_TYPES, type PriceType } from "@/lib/price-types";
import { isSlug } from "@/lib/slug";

// What the results page shows of an API-20.1 answer (03 §4.7), checked field by field before
// anything is rendered (CS-17): an answer of another shape is refused, one odd card is left out.

/** 01 §5.4, computed by the API: the page never works freshness out itself (UX-DS-03). */
export const FRESHNESS_STATES = ["FRESH", "AGING", "STALE"] as const;
export type Freshness = (typeof FRESHNESS_STATES)[number];

export const STOCK_STATUSES = [
  "IN_STOCK",
  "LOW_STOCK",
  "OUT_OF_STOCK",
  "ON_ORDER",
  "UNKNOWN",
] as const;
export type StockStatus = (typeof STOCK_STATUSES)[number];

/** The notices the page has words for; the API may add others, which are left out. */
export const SEARCH_NOTICES = [
  "RADIUS_EXPANDED",
  "OUTSIDE_COVERAGE",
  "THIRD_PARTY_UNAVAILABLE",
] as const;
export type SearchNotice = (typeof SEARCH_NOTICES)[number];

const LOCATION_TYPES = ["STOREFRONT", "SERVICE_AREA_ONLY", "HYBRID"] as const;
const MANAGEMENT_STATUSES = ["MANAGED", "UNMANAGED", "NEVER_MANAGED"] as const;
const SUGGESTION_KINDS = ["LOCATION", "CATEGORY"] as const;
const MAX_STARS = 5;

export type CardCategory = { id: string; name: string };

/**
 * A price by its type (01 §5.2): a quote has no amount ("Price on enquiry"), and every other type
 * has one, in rupees. A card can't show a figure for a quote, or a fixed price without one.
 */
export type CardPrice = { confirmedAt: string | null; freshness: Freshness } & (
  | { type: "QUOTE" }
  | {
      type: Exclude<PriceType, "QUOTE">;
      amountInr: number;
      /** A STARTING_AT range's top, the provider's unit, an HOURLY minimum (ST-060 §13.6). */
      maxAmountInr: number | null;
      unit: string | null;
      minHours: number | null;
    }
);

export type CardStock = { status: StockStatus; confirmedAt: string | null; freshness: Freshness };

export type ResultCard = {
  /** One per result of a search: the offer's id, or the branch's id with its kind. */
  key: string;
  kind: ResultKind;
  group: ResultGroup;
  /** An offer's title, or the branch's name. */
  title: string;
  /**
   * The branch's name, for the card's actions ("Call Sharma Hardware"). Every card carries it once
   * hydrated from the profile (ST-040 slice 2); a card that wasn't falls back to its title.
   */
  name: string;
  /** The business's slug for the profile link `/b/{slug}-{branchId}`; null links by the id. */
  slug: string | null;
  /** The offer an EXACT_OFFER card is about, for its page's path; null on every other card. */
  offer: { id: string; slug: string | null } | null;
  brand: string | null;
  model: string | null;
  branchId: string;
  /** Straight-line; always null for a service-area-only provider (LOC-05.1). */
  distanceKm: number | null;
  /**
   * The shop's point came from its address, not its owner's GPS, so the distance is shown as
   * "~2.4 km" (01 §4.4, ST-051 UX §12). False whenever there is no distance.
   */
  isLocationApproximate: boolean;
  /** A service area covers the origin: "Serves your area" in place of a distance. */
  coversYourArea: boolean;
  /** "Indiranagar": never an address (LOC-05.1); null when the API names none. */
  localityName: string | null;
  /** Open or closed now; null when it can't be told. */
  hours: CardHours | null;
  categories: CardCategory[];
  price: CardPrice | null;
  stock: CardStock | null;
  /** Only on a rental offer's card. */
  rental: CardRental | null;
  /** A PG, hostel or service apartment (ST-114): with no distance, to call for its address. */
  isStay: boolean;
  /** A potential seller's "Product availability not confirmed", in the answer's language. */
  disclaimer: string | null;
  isVerifiedProvider: boolean;
  /** False for a listing its owner doesn't manage: its details may be out of date. */
  isManaged: boolean;
  rating: { average: number; count: number } | null;
  /** Whether there is a number to call (BUG-035); true from an API that doesn't say. */
  hasPhone: boolean;
  /** Call and Directions (ST-042): null for a potential seller or a closed business. */
  contact: CardContact | null;
};

/** SRCH-03.2: a place or category the API offers and has not applied. */
export type DidYouMean = { kind: (typeof SUGGESTION_KINDS)[number]; id: string; name: string };

/**
 * The query asks to rent something (ST-113, RENT-09): a home, or what `category`, by the API's
 * name of it, rents out.
 */
export type RentalSearch = { kind: "HOME" } | { kind: "ITEM"; category: string };

/** DEC-110: what was typed found nothing, so the API searched for `shown` and found these. */
export type OtherWords = { typed: string; shown: string };

export type SearchPage = {
  /** Null when the results are for what was typed. */
  otherWords: OtherWords | null;
  /** A place named in the query, applied as the origin (SRCH-03.1). */
  placeFromQuery: string | null;
  didYouMean: DidYouMean | null;
  rental: RentalSearch | null;
  radiusKm: number;
  /** The radius the ladder started from when it widened (LOC-03.1), else null. */
  radiusExpandedFromKm: number | null;
  cards: ResultCard[];
  nextCursor: string | null;
  notices: SearchNotice[];
};

type Fields = Record<string, unknown>;

/**
 * The page of an answer, or null when its envelope has another shape (warned with the field's
 * name, never its value). A card of another shape is left out and warned about; an answer whose
 * every card was left out is refused too, so it is never shown as "no results".
 */
export function searchPageOf(body: unknown): SearchPage | null {
  const answer = fieldsOf(body);
  const location = fieldsOf(answer?.location);
  const query = fieldsOf(answer?.query);
  const wrongField = wrongEnvelopeField(answer, location, query);
  if (answer === null || location === null || query === null || wrongField !== null) {
    console.warn("Search answered an unexpected shape", wrongField);
    reportUnreadable("search");
    return null;
  }

  const cards = cardsOf(answer.results as unknown[]);
  if (cards === null) return null;
  return {
    otherWords: otherWordsOf(query),
    placeFromQuery: (fieldsOf(query.interpretedLocation)?.name as string | undefined) ?? null,
    didYouMean: didYouMeanOf(query.didYouMean),
    rental: rentalSearchOf(query),
    radiusKm: location.radiusKm as number,
    radiusExpandedFromKm: (location.radiusExpandedFromKm as number | null | undefined) ?? null,
    cards,
    nextCursor: answer.nextCursor as string | null,
    notices: (answer.notices as unknown[]).filter(isKnownNotice),
  };
}

/**
 * The cards of an answer: one of another shape is left out and warned about. Null when every one
 * was left out, so an answer that can't be read is never shown as "nothing here".
 */
export function cardsOf(results: readonly unknown[]): ResultCard[] | null {
  const cards = results.map(cardOf).filter((card) => card !== null);
  if (cards.length < results.length) {
    console.warn("Search results left out: unexpected shape", results.length - cards.length);
    reportUnreadable("search");
  }
  return results.length > 0 && cards.length === 0 ? null : cards;
}

/** The first field of the envelope that isn't as 03 §4.7 says, or null when all are. */
function wrongEnvelopeField(
  answer: Fields | null,
  location: Fields | null,
  query: Fields | null,
): string | null {
  if (answer === null) return "body";
  if (!Array.isArray(answer.results)) return "results";
  if (answer.nextCursor !== null && typeof answer.nextCursor !== "string") return "nextCursor";
  if (!Array.isArray(answer.notices)) return "notices";
  if (location === null || !isNonNegativeNumber(location.radiusKm)) return "location.radiusKm";
  if (!isOptional(location.radiusExpandedFromKm, isNonNegativeNumber))
    return "location.radiusExpandedFromKm";
  if (query === null) return "query";
  if (!isOptional(query.interpretedLocation, isNamed)) return "query.interpretedLocation";
  if (!isOptional(query.didYouMean, isSuggestion)) return "query.didYouMean";
  return null;
}

/** The typed words come with every answer (03 §4.7); without them there is nothing to say. */
function otherWordsOf({ raw, searchedFor }: Fields): OtherWords | null {
  return isText(raw) && isText(searchedFor) ? { typed: raw, shown: searchedFor } : null;
}

function didYouMeanOf(value: unknown): DidYouMean | null {
  const offered = fieldsOf(value);
  if (offered === null) return null;
  const { kind, id, name } = offered as DidYouMean;
  return { kind, id, name };
}

/** Null too for a kind the page has no words for, which is then a search like any other. */
function rentalSearchOf(query: Fields): RentalSearch | null {
  if (query.rental === "HOME") return { kind: "HOME" };
  const category = fieldsOf(query.interpretedCategory)?.name;
  return query.rental === "ITEM" && isText(category) ? { kind: "ITEM", category } : null;
}

/** A card as 03 §4.7 says, or null for any other shape. */
function cardOf(value: unknown): ResultCard | null {
  const card = fieldsOf(value);
  if (card === null || !isOneOf(RESULT_KINDS, card.resultKind)) return null;
  const kind = card.resultKind;
  const isOffer = kind === "EXACT_OFFER";
  const title = isOffer ? card.title : card.name;
  const id = isOffer ? card.offerId : card.branchId;
  if (!isText(title) || !isText(id) || !isText(card.branchId) || !hasValidDetails(card))
    return null;

  const withOfferDetails = {
    key: `${kind}:${id}`,
    kind,
    group: cardGroupOf(kind, card.group),
    title,
    name: textOrNull(card.name) ?? title,
    slug: cardSlugOf(card),
    offer: isOffer ? { id, slug: isSlug(card.offerSlug) ? card.offerSlug : null } : null,
    brand: textOrNull(card.brand),
    model: textOrNull(card.model),
    branchId: card.branchId,
    distanceKm: distanceOf(card),
    isLocationApproximate: distanceOf(card) !== null && card.isLocationApproximate === true,
    coversYourArea: card.coversYourArea === true,
    localityName: textOrNull(card.localityName),
    hours: cardHoursOf(card),
    categories: (card.categories as CardCategory[]).map(({ id: categoryId, name }) => ({
      id: categoryId,
      name,
    })),
    price: priceOf(fieldsOf(card.price)),
    stock: stockOf(fieldsOf(card.stock)),
    rental: isOffer ? cardRentalOf(fieldsOf(card.rental)) : null,
    isStay: card.isStay === true,
    hasPhone: card.hasPhone !== false,
    disclaimer: textOrNull(card.disclaimer),
    isVerifiedProvider: card.isVerifiedProvider === true,
    isManaged: card.managementStatus === "MANAGED",
    rating: ratingOf(fieldsOf(fieldsOf(card.rating)?.platform)),
    contact: cardContactOf(card),
  };
  return kind === "POTENTIAL_SELLER" ? withoutOfferDetails(withOfferDetails) : withOfferDetails;
}

/**
 * SRCH-05.1 holds on the page whatever the API sends: a potential seller never shows a price,
 * stock, brand or model.
 */
function withoutOfferDetails(card: ResultCard): ResultCard {
  if (card.price === null && card.stock === null && card.model === null && card.brand === null) {
    return card;
  }
  console.warn("A potential seller's card carried offer details; they are not shown");
  reportUnreadable("search");
  return { ...card, price: null, stock: null, model: null, brand: null };
}

/**
 * LOC-05.1 holds on the page whatever the API sends: a service-area-only provider never shows a
 * distance, which would lead towards a private address.
 */
function distanceOf(card: Fields): number | null {
  const distanceKm = (card.distanceKm as number | null | undefined) ?? null;
  if (card.locationType !== "SERVICE_AREA_ONLY" || distanceKm === null) return distanceKm;
  console.warn("A service-area provider's card carried a distance; it is not shown");
  reportUnreadable("search");
  return null;
}

function hasValidDetails(card: Fields): boolean {
  return (
    isOneOf(LOCATION_TYPES, card.locationType) &&
    isOptional(card.distanceKm, isNonNegativeNumber) &&
    isOptional(card.isLocationApproximate, (value) => typeof value === "boolean") &&
    isOptional(card.coversYourArea, (value) => typeof value === "boolean") &&
    Array.isArray(card.categories) &&
    card.categories.every(isCategory) &&
    isOptional(card.price, isPrice) &&
    isOptional(card.stock, isStock) &&
    isOptional(card.rating, isRating) &&
    typeof card.isVerifiedProvider === "boolean" &&
    isOneOf(MANAGEMENT_STATUSES, card.managementStatus)
  );
}

/** A price or a stock of a card, or null for any other shape (ST-066: the offer answers too). */
export const cardPriceFrom = (value: unknown) => (isPrice(value) ? priceOf(fieldsOf(value)) : null);
export const cardStockFrom = (value: unknown) => (isStock(value) ? stockOf(fieldsOf(value)) : null);

function priceOf(price: Fields | null): CardPrice | null {
  if (price === null) return null;
  const shared = {
    confirmedAt: textOrNull(price.confirmedAt),
    freshness: price.freshness as Freshness,
  };
  // A quote never shows a number, whatever came with it.
  return price.type === "QUOTE"
    ? { type: "QUOTE", ...shared }
    : {
        type: price.type as Exclude<PriceType, "QUOTE">,
        amountInr: price.amount as number,
        maxAmountInr: isNonNegativeNumber(price.maxAmount) ? price.maxAmount : null,
        unit: textOrNull(price.unit),
        minHours: isNonNegativeNumber(price.minHours) ? price.minHours : null,
        ...shared,
      };
}

function stockOf(stock: Fields | null): CardStock | null {
  if (stock === null) return null;
  return {
    status: stock.status as StockStatus,
    confirmedAt: textOrNull(stock.confirmedAt),
    freshness: stock.freshness as Freshness,
  };
}

function ratingOf(platform: Fields | null): ResultCard["rating"] {
  return platform === null
    ? null
    : { average: platform.avg as number, count: platform.count as number };
}

function isPrice(value: unknown): boolean {
  const price = fieldsOf(value);
  return (
    price !== null &&
    isOneOf(PRICE_TYPES, price.type) &&
    // 01 §5.2: only a quote has no amount; a fixed price without a figure can't be shown.
    (price.type === "QUOTE" || isNonNegativeNumber(price.amount)) &&
    isOptional(price.maxAmount, isNonNegativeNumber) &&
    isOptional(price.unit, isText) &&
    isOptional(price.minHours, isNonNegativeNumber) &&
    isOptional(price.confirmedAt, isText) &&
    isOneOf(FRESHNESS_STATES, price.freshness)
  );
}

function isStock(value: unknown): boolean {
  const stock = fieldsOf(value);
  return (
    stock !== null &&
    isOneOf(STOCK_STATUSES, stock.status) &&
    isOptional(stock.confirmedAt, isText) &&
    isOneOf(FRESHNESS_STATES, stock.freshness)
  );
}

function isRating(value: unknown): boolean {
  const platform = fieldsOf(fieldsOf(value)?.platform);
  return (
    platform !== null &&
    isNonNegativeNumber(platform.avg) &&
    platform.avg <= MAX_STARS &&
    Number.isInteger(platform.count) &&
    (platform.count as number) > 0
  );
}

function isCategory(value: unknown): boolean {
  const category = fieldsOf(value);
  return isText(category?.id) && isText(category.name);
}

function isNamed(value: unknown): boolean {
  return isText(fieldsOf(value)?.name);
}

function isSuggestion(value: unknown): boolean {
  const offered = fieldsOf(value);
  return isOneOf(SUGGESTION_KINDS, offered?.kind) && isText(offered?.id) && isText(offered.name);
}

function isKnownNotice(value: unknown): value is SearchNotice {
  return isOneOf(SEARCH_NOTICES, value);
}

function isOneOf<T>(values: readonly T[], value: unknown): value is T {
  return (values as readonly unknown[]).includes(value);
}

/** A finite number that isn't negative: a distance, a radius, an amount, a rating. */
function isNonNegativeNumber(value: unknown): value is number {
  return typeof value === "number" && Number.isFinite(value) && value >= 0;
}

function isText(value: unknown): value is string {
  return typeof value === "string" && value !== "";
}

/** Absent, null, or as `isValid` says: the API leaves out what a card doesn't carry. */
function isOptional(value: unknown, isValid: (present: unknown) => boolean): boolean {
  return value === undefined || value === null || isValid(value);
}

function textOrNull(value: unknown): string | null {
  return isText(value) ? value : null;
}

function fieldsOf(value: unknown): Fields | null {
  return typeof value === "object" && value !== null && !Array.isArray(value)
    ? (value as Fields)
    : null;
}
