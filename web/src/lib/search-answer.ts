import { PRICE_TYPES, type PriceType } from "@/lib/search-url";

// What the results page shows of an API-20.1 answer (03 §4.7), checked field by field before
// anything is rendered (CS-17): an answer of another shape is refused, one odd card is left out.

export const RESULT_KINDS = ["EXACT_OFFER", "PROVIDER", "POTENTIAL_SELLER"] as const;
export type ResultKind = (typeof RESULT_KINDS)[number];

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

const MANAGEMENT_STATUSES = ["MANAGED", "UNMANAGED", "NEVER_MANAGED"];
const SUGGESTION_KINDS = ["LOCATION", "CATEGORY"] as const;
const RADIUS_MODES = ["AUTO", "MANUAL"] as const;
const MAX_STARS = 5;

export type CardCategory = { id: string; name: string };

/** QUOTE has no amount ("Price on enquiry"); the others are in rupees. */
export type CardPrice = {
  type: PriceType;
  amountInr: number | null;
  confirmedAt: string | null;
  freshness: Freshness;
};

export type CardStock = { status: StockStatus; confirmedAt: string | null; freshness: Freshness };

export type ResultCard = {
  /** One per result of a search: the offer's id, or the branch's id with its kind. */
  key: string;
  kind: ResultKind;
  /** An offer's title, or the branch's name. */
  title: string;
  brand: string | null;
  model: string | null;
  branchId: string;
  /** Straight-line; never present for a service-area-only provider (LOC-05.1). */
  distanceKm: number | null;
  /** A service area covers the origin: "Serves your area" in place of a distance. */
  coversYourArea: boolean;
  categories: CardCategory[];
  price: CardPrice | null;
  stock: CardStock | null;
  /** A potential seller's "Product availability not confirmed", in the answer's language. */
  disclaimer: string | null;
  isVerifiedProvider: boolean;
  /** False for a listing its owner doesn't manage: its details may be out of date. */
  isManaged: boolean;
  rating: { average: number; count: number } | null;
};

/** SRCH-03.2: a place or category the API offers and has not applied. */
export type DidYouMean = { kind: (typeof SUGGESTION_KINDS)[number]; id: string; name: string };

export type SearchPage = {
  /** A place named in the query, applied as the origin (SRCH-03.1). */
  placeFromQuery: string | null;
  didYouMean: DidYouMean | null;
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
    return null;
  }

  const results = answer.results as unknown[];
  const cards = results.map(cardOf).filter((card) => card !== null);
  if (cards.length < results.length) {
    console.warn("Search results left out: unexpected shape", results.length - cards.length);
  }
  if (results.length > 0 && cards.length === 0) return null;
  return {
    placeFromQuery: (fieldsOf(query.interpretedLocation)?.name as string | undefined) ?? null,
    didYouMean: didYouMeanOf(query.didYouMean),
    radiusKm: location.radiusKm as number,
    radiusExpandedFromKm: (location.radiusExpandedFromKm as number | null | undefined) ?? null,
    cards,
    nextCursor: answer.nextCursor as string | null,
    notices: (answer.notices as unknown[]).filter(isKnownNotice),
  };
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
  if (location === null || !isDistance(location.radiusKm)) return "location.radiusKm";
  if (!isOptional(location.radiusExpandedFromKm, isDistance))
    return "location.radiusExpandedFromKm";
  if (!RADIUS_MODES.includes(location.radiusMode as never)) return "location.radiusMode";
  if (query === null) return "query";
  if (!isOptional(query.interpretedLocation, isNamed)) return "query.interpretedLocation";
  if (!isOptional(query.didYouMean, isSuggestion)) return "query.didYouMean";
  return null;
}

function didYouMeanOf(value: unknown): DidYouMean | null {
  const offered = fieldsOf(value);
  if (offered === null) return null;
  const { kind, id, name } = offered as DidYouMean;
  return { kind, id, name };
}

/** A card as 03 §4.7 says, or null for any other shape. */
function cardOf(value: unknown): ResultCard | null {
  const card = fieldsOf(value);
  if (card === null || !RESULT_KINDS.includes(card.resultKind as never)) return null;
  const kind = card.resultKind as ResultKind;
  const isOffer = kind === "EXACT_OFFER";
  const title = isOffer ? card.title : card.name;
  const id = isOffer ? card.offerId : card.branchId;
  if (!isText(title) || !isText(id) || !isText(card.branchId) || !hasValidDetails(card))
    return null;

  const withOfferDetails = {
    key: `${kind}:${id}`,
    kind,
    title,
    brand: textOrNull(card.brand),
    model: textOrNull(card.model),
    branchId: card.branchId,
    distanceKm: (card.distanceKm as number | undefined) ?? null,
    coversYourArea: card.coversYourArea === true,
    categories: (card.categories as CardCategory[]).map(({ id: categoryId, name }) => ({
      id: categoryId,
      name,
    })),
    price: priceOf(fieldsOf(card.price)),
    stock: stockOf(fieldsOf(card.stock)),
    disclaimer: textOrNull(card.disclaimer),
    isVerifiedProvider: card.isVerifiedProvider === true,
    isManaged: card.managementStatus === "MANAGED",
    rating: ratingOf(fieldsOf(fieldsOf(card.rating)?.platform)),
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
  return { ...card, price: null, stock: null, model: null, brand: null };
}

function hasValidDetails(card: Fields): boolean {
  return (
    isOptional(card.distanceKm, isDistance) &&
    isOptional(card.coversYourArea, (value) => typeof value === "boolean") &&
    Array.isArray(card.categories) &&
    card.categories.every(isCategory) &&
    isOptional(card.price, isPrice) &&
    isOptional(card.stock, isStock) &&
    isOptional(card.rating, isRating) &&
    typeof card.isVerifiedProvider === "boolean" &&
    MANAGEMENT_STATUSES.includes(card.managementStatus as string)
  );
}

function priceOf(price: Fields | null): CardPrice | null {
  if (price === null) return null;
  return {
    type: price.type as PriceType,
    amountInr: (price.amount as number | null | undefined) ?? null,
    confirmedAt: textOrNull(price.confirmedAt),
    freshness: price.freshness as Freshness,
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
    PRICE_TYPES.includes(price.type as never) &&
    isOptional(price.amount, isDistance) &&
    isOptional(price.confirmedAt, isText) &&
    FRESHNESS_STATES.includes(price.freshness as never)
  );
}

function isStock(value: unknown): boolean {
  const stock = fieldsOf(value);
  return (
    stock !== null &&
    STOCK_STATUSES.includes(stock.status as never) &&
    isOptional(stock.confirmedAt, isText) &&
    FRESHNESS_STATES.includes(stock.freshness as never)
  );
}

function isRating(value: unknown): boolean {
  const platform = fieldsOf(fieldsOf(value)?.platform);
  return (
    platform !== null &&
    isDistance(platform.avg) &&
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
  return (
    SUGGESTION_KINDS.includes(offered?.kind as never) && isText(offered?.id) && isText(offered.name)
  );
}

function isKnownNotice(value: unknown): value is SearchNotice {
  return SEARCH_NOTICES.includes(value as never);
}

/** A finite number that isn't negative: a distance, a radius, an amount, a rating. */
function isDistance(value: unknown): value is number {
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
