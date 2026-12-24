import { apiBaseUrl } from "@/lib/api";
import { accessToken, refreshSession } from "@/lib/auth";
import { apiFetch } from "@/lib/faults/steps";
import { reportUnreadable } from "@/lib/faults/unreadable";
import type { Locale } from "@/lib/i18n";
import { roundedPoint, type Point } from "@/lib/location";
import { searchPageOf, type SearchPage } from "@/lib/search-answer";
import type { SearchState } from "@/lib/search-url";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

// API-20.1 `GET /v1/search`, called by the browser (DEC-026): only it holds a signed-in user's
// token (DEC-009), and the API limits guests by the caller's address.

/** SRCH-X3: a page of the list. */
export const SEARCH_PAGE_SIZE = 20;

/** API-01.4's most: used when a reload loads again what the visitor had (DEC-026). */
export const SEARCH_RESTORE_PAGE_SIZE = 50;

/** A stalled search must not leave the list waiting: as `auth.ts`'s requests. */
const SEARCH_TIMEOUT_MS = 15_000;

/** The wait when a 503 or 429 names none (DEC-025 item 2: `Search:BusyRetryAfterSeconds`). */
const DEFAULT_RETRY_AFTER_SECONDS = 5;

const CORRELATION_HEADER = "X-Correlation-Id";

export type SearchRequest = {
  state: SearchState;
  /**
   * The point sent as `lat` and `lon`: the URL's, or the centre of the visitor's approximate area,
   * which is sent as a point so that nothing of it is kept in a search history (LOC-01.7). Null
   * sends no origin: the API then answers only a query that names a place (LOC-01.9).
   */
  origin: Point | null;
  lang: Locale;
  /** The previous page's `nextCursor`; null for the first page. */
  cursor: string | null;
  limit: number;
  /** Send the user's token, so the search goes into their history and may pass 200 results. */
  isSignedIn: boolean;
};

export type SearchOutcome =
  | { status: "answered"; page: SearchPage }
  /** 503 (DEC-025 item 2): the search was refused, not empty. */
  | { status: "busy"; retryAfterSeconds: number }
  /** 429: the limit for this address (03 §4.3). */
  | { status: "rateLimited"; retryAfterSeconds: number }
  /** 401 `sign_in_required`: a guest at 200 results (SRCH-X4). */
  | { status: "signInRequired" }
  /** 400 `invalid_cursor`: the cursor is over 30 minutes old (07 SR-5). */
  | { status: "invalidCursor"; correlationId: string | null }
  /** 400 `validation_failed`: for a search sent without an origin, the API needs one (DEC-016). */
  | { status: "refused"; correlationId: string | null }
  /** Anything else: unreachable, timed out, an error status, an answer of another shape. */
  | { status: "failed"; correlationId: string | null };

/**
 * One page of a search. A signed-in page answered `sign_in_required` is asked for once more after a
 * token refresh, as the API answers an expired token as a guest's. Rejects when `signal` aborts,
 * at whatever step, and only then: a newer search replaced this one, which is not a failure.
 */
export async function fetchSearchPage(
  request: SearchRequest,
  signal: AbortSignal,
): Promise<SearchOutcome> {
  const outcome = await send(request, signal);
  if (outcome.status !== "signInRequired" || !request.isSignedIn) return outcome;
  let token: string | null;
  try {
    token = await refreshSession();
  } catch (error) {
    if (signal.aborted) throw signal.reason;
    console.warn("Session refresh failed during a search", error);
    return { status: "failed", correlationId: null };
  }
  if (signal.aborted) throw signal.reason;
  return token === null ? outcome : send(request, signal);
}

/** What the API is asked: the URL's search with the origin sent, the page and the language. */
export function searchApiQuery({ state, origin, lang, cursor, limit }: SearchRequest): string {
  const values: Record<string, string | null> = {
    q: state.q === "" ? null : state.q,
    queryPlace: state.q === "" ? null : state.queryPlace,
    // 3 decimals, as everywhere a point leaves the page (LOC-01.4).
    lat: origin === null ? null : String(roundedPoint(origin).lat),
    lon: origin === null ? null : String(roundedPoint(origin).lon),
    radiusKm: state.radiusKm === null ? null : String(state.radiusKm),
    lang,
    categoryId: state.categoryId,
    priceType: state.priceTypes.length === 0 ? null : state.priceTypes.join(","),
    minPrice: state.minPriceInr === null ? null : String(state.minPriceInr),
    maxPrice: state.maxPriceInr === null ? null : String(state.maxPriceInr),
    minRating: state.minRating === null ? null : String(state.minRating),
    verifiedOnly: state.verifiedOnly ? "true" : null,
    openNow: state.openNow ? "true" : null,
    sort: state.sort === "RELEVANCE" ? null : state.sort,
    cursor,
    limit: String(limit),
  };
  const params = new URLSearchParams();
  for (const [name, value] of Object.entries(values)) {
    if (value !== null) params.set(name, value);
  }
  return params.toString();
}

async function send(request: SearchRequest, signal: AbortSignal): Promise<SearchOutcome> {
  let response: Response;
  try {
    response = await apiFetch(`${apiBaseUrl()}/v1/search?${searchApiQuery(request)}`, {
      headers: await authorization(request.isSignedIn),
      signal: firstSignal([signal, timeoutSignal(SEARCH_TIMEOUT_MS)]),
    });
  } catch (error) {
    // The abort is why, whatever failed meanwhile (the token, the request).
    if (signal.aborted) throw signal.reason;
    // Unreachable, timed out, or the user's token could not be had: never sent as a guest's.
    console.warn("Search request failed", error);
    return { status: "failed", correlationId: null };
  }
  const outcome = await outcomeOf(response, signal);
  // The headers may have arrived before the abort, and the whole body with them.
  if (signal.aborted) throw signal.reason;
  return outcome;
}

async function authorization(isSignedIn: boolean): Promise<Record<string, string>> {
  if (!isSignedIn) return {};
  const token = await accessToken();
  if (token === null) throw new Error("The session ended before the search was sent");
  return { Authorization: `Bearer ${token}` };
}

async function outcomeOf(response: Response, signal: AbortSignal): Promise<SearchOutcome> {
  const correlationId = response.headers.get(CORRELATION_HEADER);
  const failed = { status: "failed" as const, correlationId };
  if (response.status === 503) return { status: "busy", retryAfterSeconds: retryAfterOf(response) };
  if (response.status === 429) {
    return { status: "rateLimited", retryAfterSeconds: retryAfterOf(response) };
  }
  let body: unknown;
  try {
    body = await response.json();
  } catch {
    // `fetch` resolves when the headers arrive: an abort after that ends the body's read.
    if (signal.aborted) throw signal.reason;
    // Not JSON: a proxy's error page, or an answer cut off on the way.
    console.warn("Search answered something that isn't JSON", response.status);
    reportUnreadable("search");
    return failed;
  }
  if (!response.ok) return refusalOf(response.status, body, correlationId) ?? failed;
  const page = searchPageOf(body);
  return page === null ? failed : { status: "answered", page };
}

/** The refusals the page has an answer to (03 §4.2); null for any other error. */
function refusalOf(
  status: number,
  body: unknown,
  correlationId: string | null,
): SearchOutcome | null {
  const code = (body as { code?: unknown } | null)?.code;
  if (status === 401 && code === "sign_in_required") return { status: "signInRequired" };
  if (status === 400 && code === "invalid_cursor")
    return { status: "invalidCursor", correlationId };
  if (status === 400 && code === "validation_failed") return { status: "refused", correlationId };
  console.warn("Search was refused", status, typeof code === "string" ? code : "unknown");
  return null;
}

function retryAfterOf(response: Response): number {
  const seconds = Number.parseInt(response.headers.get("Retry-After") ?? "", 10);
  return Number.isNaN(seconds) || seconds < 0 ? DEFAULT_RETRY_AFTER_SECONDS : seconds;
}
