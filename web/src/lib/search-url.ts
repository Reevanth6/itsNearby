import { roundedPoint, type Point } from "@/lib/location";
import { PRICE_TYPES, type PriceType } from "@/lib/price-types";
import { MAX_SEARCH_QUERY_LENGTH } from "@/lib/search-suggestions";
import { cutToCodeUnits } from "@/lib/text";
import { isUuid } from "@/lib/uuid";

// The results page's search is its URL (SCR-WC-02, SRCH-06, DEC-026): query, origin, radius,
// filters and sort, under the API's own names (API-20.1) and `r` for the radius (02 §4.2). One
// place reads a URL and writes it back, always in one order, so equal searches have equal URLs.

/** LOC-03, UX `RadiusSelector`: the radii a visitor can choose; none chosen means Auto. */
export const RADII_KM = [5, 10, 20, 50] as const;
export type RadiusKm = (typeof RADII_KM)[number];

export { PRICE_TYPES, type PriceType };

/** 01 §3.5: "rating at least" 3 or 4, by the platform's rating. */
export const MIN_RATINGS = [3, 4] as const;
export type MinRating = (typeof MIN_RATINGS)[number];

/** API-20.1 sorts; RELEVANCE is the default and is never written into a URL. */
export const SORTS = ["RELEVANCE", "DISTANCE", "PRICE_LOW"] as const;
export type SearchSort = (typeof SORTS)[number];

/** 01 §3.5: a price filter is whole rupees from 0 to 1 crore. */
export const MAX_PRICE_INR = 10_000_000;

/** DEC-026 item 4: the API's value that takes an applied place off the words. */
export const QUERY_PLACE_OFF = "OFF";

/** `OFF`, or the id of the locality "Did you mean" offered for the words. */
export type QueryPlace = typeof QUERY_PLACE_OFF | (string & {});

export type SearchState = {
  /** Cleaned as the API cleans it; "" for a category browse. */
  q: string;
  /**
   * The visitor's choice about a place the words name (DEC-026 item 4): `OFF` takes an applied
   * place off, a locality id takes the place "Did you mean" offered. It belongs to the words: null
   * for none.
   */
  queryPlace: QueryPlace | null;
  /** The URL's `lat` and `lon`, rounded to 3 decimals; null when the URL names no origin. */
  origin: Point | null;
  /** A radius the visitor chose; null is Auto (LOC-03). */
  radiusKm: RadiusKm | null;
  categoryId: string | null;
  /** In `PRICE_TYPES` order; empty means any. */
  priceTypes: readonly PriceType[];
  minPriceInr: number | null;
  maxPriceInr: number | null;
  minRating: MinRating | null;
  /** Only verified businesses (API-20.1, DEC-026 item 5); false is any. */
  verifiedOnly: boolean;
  /** Only businesses open at this moment (SRCH-08.2, ST-097); the API decides. False is any. */
  openNow: boolean;
  sort: SearchSort;
};

/** Whether a filter may be why nothing is found; how far to look and the order never are. */
export function hasFilter(state: SearchState): boolean {
  return (
    state.categoryId !== null ||
    state.priceTypes.length > 0 ||
    state.minPriceInr !== null ||
    state.maxPriceInr !== null ||
    state.minRating !== null ||
    state.verifiedOnly ||
    state.openNow
  );
}

export const EMPTY_SEARCH: SearchState = {
  q: "",
  queryPlace: null,
  origin: null,
  radiusKm: null,
  categoryId: null,
  priceTypes: [],
  minPriceInr: null,
  maxPriceInr: null,
  minRating: null,
  verifiedOnly: false,
  openNow: false,
  sort: "RELEVANCE",
};

/** The parameters of a results URL, in the order `writeSearchState` writes them. */
const PARAMETERS = [
  "q",
  "queryPlace",
  "lat",
  "lon",
  "r",
  "categoryId",
  "priceType",
  "minPrice",
  "maxPrice",
  "minRating",
  "verifiedOnly",
  "openNow",
  "sort",
] as const;
type Parameter = (typeof PARAMETERS)[number];

const CONTROL_CHARACTERS = /\p{Cc}/gu;
const DECIMAL = /^-?\d{1,3}(\.\d{1,15})?$/;
const WHOLE_RUPEES = /^\d{1,8}$/;

/**
 * A URL's search, and the names of the parameters it could not use: unknown, repeated, malformed
 * or out of range. Those never reach the API; the page takes them out of the URL and warns with
 * the names only (a value may be personal). A valid parameter written another way
 * (`sort=RELEVANCE`, a point with more decimals) is read without complaint, and the URL written
 * back has its one form.
 */
export function readSearchState(params: URLSearchParams): {
  state: SearchState;
  invalid: string[];
} {
  const invalid = new Set<string>();
  const single = (name: Parameter): string | null => {
    const values = params.getAll(name);
    if (values.length > 1) invalid.add(name);
    return values.length === 1 ? values[0] : null;
  };
  for (const name of new Set(params.keys())) {
    if (!(PARAMETERS as readonly string[]).includes(name)) invalid.add(name);
  }

  const price = priceRangeOf(single("minPrice"), single("maxPrice"), invalid);
  const state: SearchState = {
    q: cleanQuery(single("q") ?? ""),
    queryPlace: queryPlaceOf(single("queryPlace"), invalid),
    origin: originOf(single("lat"), single("lon"), invalid),
    radiusKm: memberOf(RADII_KM, numberOf(single("r")), "r", invalid),
    categoryId: categoryIdOf(single("categoryId"), invalid),
    priceTypes: priceTypesOf(single("priceType"), invalid),
    minPriceInr: price.min,
    maxPriceInr: price.max,
    minRating: memberOf(MIN_RATINGS, numberOf(single("minRating")), "minRating", invalid),
    // Only "true": off is the parameter left out, so a search has one URL.
    verifiedOnly: memberOf(["true"], single("verifiedOnly"), "verifiedOnly", invalid) !== null,
    openNow: memberOf(["true"], single("openNow"), "openNow", invalid) !== null,
    sort: memberOf(SORTS, single("sort"), "sort", invalid) ?? "RELEVANCE",
  };
  return { state, invalid: [...invalid].sort() };
}

/** The search's one query string, without the "?": `q=plumber&lat=12.935&lon=77.624&r=10`. */
export function writeSearchState(state: SearchState): string {
  const values: Record<Parameter, string | null> = {
    q: state.q === "" ? null : state.q,
    queryPlace: state.q === "" ? null : state.queryPlace,
    lat: state.origin === null ? null : String(state.origin.lat),
    lon: state.origin === null ? null : String(state.origin.lon),
    r: state.radiusKm === null ? null : String(state.radiusKm),
    categoryId: state.categoryId,
    priceType: state.priceTypes.length === 0 ? null : state.priceTypes.join(","),
    minPrice: state.minPriceInr === null ? null : String(state.minPriceInr),
    maxPrice: state.maxPriceInr === null ? null : String(state.maxPriceInr),
    minRating: state.minRating === null ? null : String(state.minRating),
    verifiedOnly: state.verifiedOnly ? "true" : null,
    openNow: state.openNow ? "true" : null,
    sort: state.sort === "RELEVANCE" ? null : state.sort,
  };
  const params = new URLSearchParams();
  for (const name of PARAMETERS) {
    const value = values[name];
    if (value !== null) params.set(name, value);
  }
  return params.toString();
}

/** API-20.1 needs a query or a category: without either there is nothing to search. */
export function hasSomethingToSearch(state: SearchState): boolean {
  return state.q !== "" || state.categoryId !== null;
}

/**
 * The search from another area. A radius the visitor chose lasts until they choose a new location
 * (SRCH-LOC-03.2), so it goes; everything else stays.
 */
export function withArea(state: SearchState, point: Point): SearchState {
  return { ...state, origin: roundedPoint(point), radiusKm: null };
}

/**
 * A new query typed on the results page: it keeps the origin and the chosen radius, and starts
 * without the category, the filters and the sort, which belonged to the previous results.
 */
export function withNewQuery(state: SearchState, q: string): SearchState {
  return { ...EMPTY_SEARCH, q: cleanQuery(q), origin: state.origin, radiusKm: state.radiusKm };
}

/**
 * A category offered by "Did you mean" (SRCH-03.2): another search from the same place, as new
 * words typed on the page are, with the category in place of the words (DEC-026 item 12).
 */
export function withOfferedCategory(state: SearchState, categoryId: string): SearchState {
  return { ...withNewQuery(state, ""), categoryId };
}

/**
 * A query as the API reads it (01 §3.2 step 1): control characters out, trimmed, and at most 200
 * UTF-16 code units, cut on a whole character so a Kannada letter keeps its vowel sign.
 */
export function cleanQuery(raw: string): string {
  const trimmed = raw.replace(CONTROL_CHARACTERS, "").trim();
  return cutToCodeUnits(trimmed, MAX_SEARCH_QUERY_LENGTH).trim();
}

function originOf(lat: string | null, lon: string | null, invalid: Set<string>): Point | null {
  if (lat === null && lon === null) return null;
  const point = { lat: decimalOf(lat), lon: decimalOf(lon) };
  if (Math.abs(point.lat) <= 90 && Math.abs(point.lon) <= 180) return roundedPoint(point);
  // One without the other, not a number, or not on Earth: neither is used.
  if (lat !== null) invalid.add("lat");
  if (lon !== null) invalid.add("lon");
  return null;
}

function priceRangeOf(
  min: string | null,
  max: string | null,
  invalid: Set<string>,
): { min: number | null; max: number | null } {
  const range = {
    min: rupeesOf(min, "minPrice", invalid),
    max: rupeesOf(max, "maxPrice", invalid),
  };
  if (range.min === null || range.max === null || range.min <= range.max) return range;
  // 01 §3.5: the least can't be more than the most; which one is wrong can't be told.
  invalid.add("minPrice").add("maxPrice");
  return { min: null, max: null };
}

function rupeesOf(value: string | null, name: Parameter, invalid: Set<string>): number | null {
  if (value === null) return null;
  const rupees = WHOLE_RUPEES.test(value) ? Number(value) : Number.NaN;
  if (rupees <= MAX_PRICE_INR) return rupees;
  invalid.add(name);
  return null;
}

/** `OFF`, or a locality id: what the API takes (DEC-026 item 4). */
function queryPlaceOf(value: string | null, invalid: Set<string>): QueryPlace | null {
  if (value === null) return null;
  if (value === QUERY_PLACE_OFF) return QUERY_PLACE_OFF;
  if (isUuid(value)) return value.toLowerCase();
  invalid.add("queryPlace");
  return null;
}

function categoryIdOf(value: string | null, invalid: Set<string>): string | null {
  if (value === null) return null;
  if (isUuid(value)) return value.toLowerCase();
  invalid.add("categoryId");
  return null;
}

/** A comma-separated list of price types, each once; one unknown value refuses the parameter. */
function priceTypesOf(value: string | null, invalid: Set<string>): PriceType[] {
  if (value === null) return [];
  const sent = value.split(",");
  const known = PRICE_TYPES.filter((type) => sent.includes(type));
  if (known.length === sent.length) return known;
  invalid.add("priceType");
  return [];
}

/** `value` if it is one of `allowed`; null, and the parameter named, for any other value sent. */
function memberOf<T extends string | number>(
  allowed: readonly T[],
  value: string | number | null,
  name: Parameter,
  invalid: Set<string>,
): T | null {
  if (value === null) return null;
  const member = allowed.find((candidate) => candidate === value);
  if (member === undefined) invalid.add(name);
  return member ?? null;
}

/** The number a parameter spells in digits only ("10"); NaN for anything else sent. */
function numberOf(value: string | null): number | null {
  if (value === null) return null;
  return /^\d{1,2}$/.test(value) ? Number(value) : Number.NaN;
}

function decimalOf(value: string | null): number {
  return value !== null && DECIMAL.test(value) ? Number(value) : Number.NaN;
}
