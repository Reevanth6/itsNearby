import type { CategoryDetail, Lookup } from "@/lib/api";
import { cityCentre } from "@/lib/city-centre";
import type { Locale } from "@/lib/i18n";
import { searchPageOf, type ResultCard } from "@/lib/search-answer";
import { guestRead } from "@/lib/server-api";
import { isSlug } from "@/lib/slug";

// The guest reads behind the category pages (ST-042 design §5, SCR-WC-03/04, DEC-041), all
// through the shared 5-minute cache: the category and locality by slug (API-20.6/20.7), the
// counted category × locality pairs (the sitemap's table), and the first page of places.

export type PageLocality = { id: string; name: string; slug: string };
export type CategoryPair = { categorySlug: string; localitySlug: string; firstPartyCount: number };
/** A counted area of a category, named in the page language (DEC-043). */
export type CategoryArea = { localitySlug: string; localityName: string; firstPartyCount: number };

/** The first page only: what crawlers and visitors see first (02 §4.2). */
export const CATEGORY_PAGE_LIMIT = 20;
/** The city page searches the whole city from its centre (design §5). */
export const CITY_RADIUS_KM = 50;
/** Taxonomy answers change only with an admin edit; one tag clears them all. */
const TAXONOMY_TAG = "taxonomy";

export function getCategoryBySlug(slug: string, locale: Locale): Promise<Lookup<CategoryDetail>> {
  return guestRead<CategoryDetail>({
    path: `/v1/categories/by-slug/${encodeURIComponent(slug)}`,
    params: { lang: locale },
    tags: [TAXONOMY_TAG],
    isNotFoundAnAnswer: true,
  });
}

export function getLocalityBySlug(slug: string, locale: Locale): Promise<Lookup<PageLocality>> {
  return guestRead<PageLocality>({
    path: `/v1/localities/by-slug/${encodeURIComponent(slug)}`,
    params: { lang: locale },
    tags: [TAXONOMY_TAG],
    isNotFoundAnAnswer: true,
  });
}

/**
 * The counted category × locality pairs (the daily table, API side of the sitemap). An answer of
 * another shape is unavailable, and an item of another shape is left out (CS-17).
 */
export async function getSitemapPairs(): Promise<Lookup<CategoryPair[]>> {
  const answer = await guestRead<{ items?: unknown }>({
    path: "/v1/sitemap/category-localities",
    tags: ["sitemap"],
    isNotFoundAnAnswer: false,
  });
  if (answer.status !== "found" || !Array.isArray(answer.value.items)) {
    return { status: "unavailable" };
  }
  return { status: "found", value: answer.value.items.filter(isCategoryPair) };
}

/**
 * A category's counted areas from the daily table, most places first, named in the page language
 * (DEC-043, design §15): one answer per category and language, shared by its city page and its
 * area pages. notFound for a category the API doesn't show; an item of another shape is left out.
 */
export async function getCategoryAreas(
  categorySlug: string,
  locale: Locale,
): Promise<Lookup<CategoryArea[]>> {
  const answer = await guestRead<{ items?: unknown }>({
    path: `/v1/sitemap/category-localities/${encodeURIComponent(categorySlug)}`,
    params: { lang: locale },
    tags: ["sitemap"],
    isNotFoundAnAnswer: true,
  });
  if (answer.status === "notFound") return answer;
  if (answer.status !== "found" || !Array.isArray(answer.value.items)) {
    return { status: "unavailable" };
  }
  return { status: "found", value: answer.value.items.filter(isCategoryArea) };
}

/**
 * The pair's count from its category's areas, or null when the pair isn't counted (fewer than the
 * minimum first-party places, never counted, or a category gone since the page read it). The
 * table decides whether a pair page searches at all, and the page is indexed only if its own
 * search still shows 3 places (architect §11).
 */
export async function pairCount(
  categorySlug: string,
  localitySlug: string,
  locale: Locale,
): Promise<Lookup<number | null>> {
  const areas = await getCategoryAreas(categorySlug, locale);
  if (areas.status === "notFound") return { status: "found", value: null };
  if (areas.status !== "found") return { status: "unavailable" };
  const area = areas.value.find((item) => item.localitySlug === localitySlug);
  return { status: "found", value: area?.firstPartyCount ?? null };
}

function isCategoryArea(value: unknown): value is CategoryArea {
  const area = value as Partial<CategoryArea> | null;
  return (
    isSlug(area?.localitySlug) &&
    typeof area.localityName === "string" &&
    area.localityName.trim() !== "" &&
    Number.isInteger(area.firstPartyCount)
  );
}

function isCategoryPair(value: unknown): value is CategoryPair {
  const pair = value as Partial<CategoryPair> | null;
  return (
    isSlug(pair?.categorySlug) &&
    isSlug(pair.localitySlug) &&
    Number.isInteger(pair.firstPartyCount)
  );
}

export type ListingOrigin = { kind: "city" } | { kind: "locality"; localityId: string };

/**
 * The first page of places in a category: first-party only (potential sellers are left out of the
 * page, 02 §4.2), one card per branch, in the API's order. Cards carry no contact offer here:
 * the server renders the guest page, and Call and Directions live on the profile.
 */
export async function getCategoryListing(
  categoryId: string,
  locale: Locale,
  origin: ListingOrigin,
): Promise<Lookup<ResultCard[]>> {
  const answer = await guestRead<unknown>({
    path: "/v1/search",
    params: {
      categoryId,
      lang: locale,
      resultKinds: "EXACT_OFFER,PROVIDER",
      limit: String(CATEGORY_PAGE_LIMIT),
      ...originParams(origin),
    },
    tags: ["category-listing"],
    isNotFoundAnAnswer: false,
  });
  if (answer.status !== "found") return { status: "unavailable" };
  const page = searchPageOf(answer.value);
  if (page === null) return { status: "unavailable" };
  return { status: "found", value: onePerBranch(page.cards) };
}

function originParams(origin: ListingOrigin): Record<string, string> {
  if (origin.kind === "locality") return { localityId: origin.localityId };
  const centre = cityCentre();
  return { lat: String(centre.lat), lon: String(centre.lon), radiusKm: String(CITY_RADIUS_KM) };
}

/** A shop with several matching offers is one place: its first card, without contacts. */
function onePerBranch(cards: ResultCard[]): ResultCard[] {
  const seen = new Set<string>();
  const places: ResultCard[] = [];
  for (const card of cards) {
    if (card.kind === "POTENTIAL_SELLER" || seen.has(card.branchId)) continue;
    seen.add(card.branchId);
    places.push({ ...card, contact: null });
  }
  return places;
}
