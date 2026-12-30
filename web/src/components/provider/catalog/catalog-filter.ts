import {
  NEEDS_CONFIRMING,
  OFFER_STATUSES,
  STALE_STOCK,
  STOCK_STATUSES,
  type OfferFilter,
} from "@/lib/offers-api";

// The catalog list's filters in its URL (ST-053 slice e1; design §38.10; UX E-UX10, E-UX15;
// security S-78, S-81): status, needs confirming, category and stock, each only as one of the
// values the page offers; anything else in the URL is dropped, never sent. The search text and
// the cursor are never in the URL (S-78): they stay in the page's state.

/** The URL's names, short and readable. */
export const FILTER_PARAMS = {
  status: "status",
  freshness: "needs",
  categoryId: "category",
  stockStatus: "stock",
} as const;

export type UrlFilter = Omit<OfferFilter, "q">;
type UrlKey = keyof UrlFilter;
const URL_KEYS: readonly UrlKey[] = ["status", "freshness", "categoryId", "stockStatus"];

/**
 * What the page may offer: the reconfirm filters only for a managed business (D-E6), and those by
 * stock only where something listed can have it: rooms, services and rentals never do (BUG-087).
 */
export type FilterChoices = {
  categoryIds: readonly string[];
  isManaged: boolean;
  hasStock: boolean;
};

/** The values a filter may take. */
export function filterChoicesOf(key: UrlKey, choices: FilterChoices): readonly string[] {
  switch (key) {
    case "status":
      return OFFER_STATUSES;
    case "freshness":
      // Unmanaged prices and stock all read STALE, so the filter would say nothing (D-E6).
      if (!choices.isManaged) return [];
      return choices.hasStock
        ? NEEDS_CONFIRMING
        : NEEDS_CONFIRMING.filter((value) => value !== STALE_STOCK);
    case "categoryId":
      // Only the business's own categories (S-81): a category id typed into the URL is dropped.
      return choices.categoryIds;
    case "stockStatus":
      return choices.hasStock ? STOCK_STATUSES : [];
  }
}

/** The filters the URL holds, each one the page offers; `q` is the page's own. */
export function filterOf(params: URLSearchParams, choices: FilterChoices): UrlFilter {
  const filter: UrlFilter = { status: null, freshness: null, categoryId: null, stockStatus: null };
  for (const key of URL_KEYS) {
    const value = params.get(FILTER_PARAMS[key]);
    if (value !== null && filterChoicesOf(key, choices).includes(value)) filter[key] = value;
  }
  return filter;
}

/** The URL's query for these filters, in a fixed order; "" when none is set. */
export function queryOfFilter(filter: UrlFilter): string {
  const query = new URLSearchParams();
  for (const key of URL_KEYS) {
    const value = filter[key];
    if (value !== null) query.set(FILTER_PARAMS[key], value);
  }
  const text = query.toString();
  return text === "" ? "" : `?${text}`;
}

export function hasFilter(filter: OfferFilter): boolean {
  return URL_KEYS.some((key) => filter[key] !== null) || (filter.q?.trim() ?? "") !== "";
}
