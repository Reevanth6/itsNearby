import { apiBaseUrl } from "@/lib/api";
import { apiFetch } from "@/lib/faults/steps";
import { reportUnreadable } from "@/lib/faults/unreadable";
import type { Locale } from "@/lib/i18n";
import { queryString } from "@/lib/query";
import { rentalAvailabilityOf, type RentalAvailability } from "@/lib/rental-availability";
import { cardPriceFrom, cardStockFrom, type CardPrice, type CardStock } from "@/lib/search-answer";
import { isSlug } from "@/lib/slug";
import { stayOf, type Stay } from "@/lib/stay";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

// A business's offers as customers see them (ST-066 design §3; API-21.1's `offersPreview`,
// API-21.2). Every answer is checked before it is drawn (CS-17): an offer of another shape is left
// out, as a search card is.

/** API-21.2: a page of the list; the browser asks for no more on a tap (S-5). */
export const OFFERS_PAGE_SIZE = 20;

/** API-21.1's preview holds at most this many, so a full one may not be all (060 §12). */
export const PREVIEW_SIZE = 10;

const MORE_TIMEOUT_MS = 15_000;

export type PublicOffer = {
  id: string;
  /** The words of its page's address (UX-WEB-02), the same in both languages; null for the id alone. */
  slug: string | null;
  title: string;
  brand: string | null;
  model: string | null;
  price: CardPrice;
  stock: CardStock | null;
  validUntil: string | null;
  /** Whether a rental can be had (ST-111, ST-112); null for every other item. */
  availability: RentalAvailability | null;
  /** Who can stay and what is included, of a kind of room (ST-114); null for every other item. */
  stay: Stay | null;
};

/**
 * API-21.1's preview: the offers that can be drawn, and whether it said all there is to say. An
 * answer that can't be read is `unreadable`, never "nothing listed".
 */
export type OffersPreview = {
  offers: PublicOffer[];
  mayHaveMore: boolean;
  isUnreadable: boolean;
};

export type OffersPage = { offers: PublicOffer[]; nextCursor: string | null };

type Fields = Record<string, unknown>;

/** The offers of a list the API sent; none for anything that isn't a list. */
export function publicOffersOf(value: unknown): PublicOffer[] {
  if (!Array.isArray(value)) return [];
  const offers = value.map(publicOfferOf).filter((offer) => offer !== null);
  if (offers.length < value.length) {
    console.warn("Offers left out: unexpected shape", value.length - offers.length);
    reportUnreadable("offers");
  }
  return offers;
}

export function offersPreviewOf(value: unknown): OffersPreview {
  const sent = Array.isArray(value) ? value.length : null;
  const offers = publicOffersOf(value);
  return {
    offers,
    mayHaveMore: sent !== null && sent >= PREVIEW_SIZE,
    isUnreadable: sent === null || (sent > 0 && offers.length === 0),
  };
}

/** API-21.2's page; null for an answer of another shape, or one whose offers all are. */
export function offersPageOf(body: unknown): OffersPage | null {
  if (typeof body !== "object" || body === null) return null;
  const { items, nextCursor } = body as Fields;
  if (!Array.isArray(items)) return null;
  const offers = publicOffersOf(items);
  if (items.length > 0 && offers.length === 0) return null;
  return {
    offers,
    nextCursor: typeof nextCursor === "string" ? nextCursor : null,
  };
}

/** The list's path and query, for the server's first page and the browser's next ones. */
export function branchOffersRequest(branchId: string, locale: Locale, cursor?: string) {
  return {
    path: `/v1/branches/${encodeURIComponent(branchId)}/offers`,
    params: { lang: locale, limit: String(OFFERS_PAGE_SIZE), cursor },
  };
}

/** The next page, asked for by the browser as a guest; null when it can't be had. */
export async function readMoreOffers(
  branchId: string,
  locale: Locale,
  cursor: string,
  signal: AbortSignal,
): Promise<OffersPage | null> {
  const { path, params } = branchOffersRequest(branchId, locale, cursor);
  try {
    const response = await apiFetch(`${apiBaseUrl()}${path}${queryString(params)}`, {
      signal: firstSignal([signal, timeoutSignal(MORE_TIMEOUT_MS)]),
    });
    return response.ok ? offersPageOf(await response.json()) : null;
  } catch {
    return null;
  }
}

export function publicOfferOf(value: unknown): PublicOffer | null {
  if (typeof value !== "object" || value === null) return null;
  const { id, slug, title, brand, model, price, stock, validUntil, availability, stay } =
    value as Fields;
  const checkedPrice = cardPriceFrom(price);
  if (!isWords(id) || !isWords(title) || checkedPrice === null) return null;
  return {
    id,
    slug: isSlug(slug) ? slug : null,
    title,
    brand: wordsOrNull(brand),
    model: wordsOrNull(model),
    price: checkedPrice,
    stock: cardStockFrom(stock),
    validUntil: isWords(validUntil) && !Number.isNaN(Date.parse(validUntil)) ? validUntil : null,
    availability: rentalAvailabilityOf(availability),
    stay: stayOf(stay),
  };
}

/** Text that says something: an empty one is as good as none. */
export const isWords = (value: unknown): value is string =>
  typeof value === "string" && value !== "";
const wordsOrNull = (value: unknown) => (isWords(value) ? value : null);
