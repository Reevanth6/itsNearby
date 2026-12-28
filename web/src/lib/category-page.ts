import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { cache } from "react";
import type { CategoryDetail } from "@/lib/api";
import { profilePath } from "@/lib/branch-path";
import {
  CATEGORY_PAGE_LIMIT,
  getCategoryAreas,
  getCategoryBySlug,
  getCategoryListing,
  getLocalityBySlug,
  MAX_CATEGORY_PAGES,
  pairCount,
  type CategoryArea,
  type CategoryListing,
  type ListingOrigin,
  type PageLocality,
  type PlacesRead,
} from "@/lib/category-page-api";
import { format, isLocale, t, type Locale } from "@/lib/i18n";
import { relativeTime } from "@/lib/result-text";
import type { ResultCard } from "@/lib/search-answer";
import { shareMetadata } from "@/lib/share-metadata";
import { absoluteUrl, pageAlternates, siteUrl } from "@/lib/site";
import { isSlug } from "@/lib/slug";
import { BRAND_NAME } from "./brand";

// The category pages (ST-042 design §5, SCR-WC-03/04, 02 §4.2, UX-WEB-01): what the city page
// `/{locale}/c/{category}` and the pair page `/{locale}/c/{category}/{locality}` show and how
// search engines treat them.

/** 02 §4.2 (provisional): a page with fewer first-party places is `noindex,follow`. */
export const MIN_INDEXED_PLACES = 3;

/**
 * The most areas the city page lists (DEC-043, design §15-§16): a list of links a visitor can
 * scan, busiest first; the sitemap lists every area page.
 */
export const CITY_PAGE_AREA_LIMIT = 60;

export type CategoryPage =
  | {
      status: "found";
      locale: Locale;
      category: CategoryDetail;
      locality: PageLocality | null;
      /** This page's places. */
      places: ResultCard[];
      /** Whether another page follows. */
      hasNext: boolean;
      /** What every page's count speaks of. */
      counted: PlacesRead;
      /** From 1; a further page is `?page=2` (02 §7). */
      pageNumber: number;
      /** The city page's counted areas, linking to their pages (DEC-043); none on a pair page. */
      areas: CategoryArea[];
      isIndexable: boolean;
      /** The first page, below the locale: "/c/plumbing" or "/c/plumbing/jayanagar". */
      firstPath: string;
      /** This page: `firstPath`, with "?page=2" on a further one. */
      path: string;
    }
  | { status: "unavailable"; locale: Locale; path: string };

const NOTHING_READ: PlacesRead = { places: [], hasMore: false };
const NOTHING_LISTED: CategoryListing = { ...NOTHING_READ, counted: NOTHING_READ };

/** The path of a page of the list: the first has no `?page=`, so each page has one address. */
export function pagePath(firstPath: string, pageNumber: number): string {
  return pageNumber === 1 ? firstPath : `${firstPath}?page=${pageNumber}`;
}

/** A category page's query, as Next.js reads it: a name given twice is a list. */
export type PageQuery = { page?: string | string[] };

/** The query's `page`; one given twice names no page, as "2,3" does. */
export function pageParamOf({ page }: PageQuery): string | undefined {
  return Array.isArray(page) ? page.join(",") : page;
}

/** The number `?page=` names, 1 without it; notFound for what no page has (02 §7). */
function pageNumberOf(pageParam: string | undefined): number {
  if (pageParam === undefined || pageParam === "1") return 1;
  const isPageNumber = /^[1-9]\d?$/.test(pageParam) && Number(pageParam) <= MAX_CATEGORY_PAGES;
  if (!isPageNumber) notFound();
  return Number(pageParam);
}

/**
 * The page a URL names: notFound for a locale that isn't served, a segment that isn't a slug, a
 * category or locality the API doesn't show, or a `?page=` past the last place; unavailable when
 * the API can't answer. Read once a request: the page and its metadata ask for the same.
 */
export const categoryPageOf = cache(readCategoryPage);

async function readCategoryPage(
  locale: string,
  categorySlug: string,
  localitySlug?: string,
  pageParam?: string,
): Promise<CategoryPage> {
  if (!isLocale(locale) || !isSlug(categorySlug)) notFound();
  if (localitySlug !== undefined && !isSlug(localitySlug)) notFound();
  const pageNumber = pageNumberOf(pageParam);
  const firstPath = localitySlug ? `/c/${categorySlug}/${localitySlug}` : `/c/${categorySlug}`;
  const path = pagePath(firstPath, pageNumber);
  const unavailable = { status: "unavailable", locale, path } as const;

  const [category, locality] = await Promise.all([
    getCategoryBySlug(categorySlug, locale),
    localitySlug ? getLocalityBySlug(localitySlug, locale) : null,
  ]);
  if (category.status === "notFound" || locality?.status === "notFound") notFound();
  if (category.status === "unavailable" || locality?.status === "unavailable") return unavailable;

  const listed =
    locality === null
      ? await listCity(category.value, locale, pageNumber)
      : await listPair(category.value, locality.value, locale, pageNumber);
  if (listed === null) return unavailable;
  const { listing, ...around } = listed;
  const end = pageNumber * CATEGORY_PAGE_LIMIT;
  const places = listing.places.slice(end - CATEGORY_PAGE_LIMIT, end);
  if (pageNumber > 1 && places.length === 0) notFound();
  const address = { locale, category: category.value, pageNumber, firstPath, path };
  const shown = { places, hasNext: listing.places.length > end, counted: listing.counted };
  return { status: "found", ...address, ...around, ...shown };
}

/** What a category lists around one origin. */
type Listed = { listing: CategoryListing } & Pick<
  Extract<CategoryPage, { status: "found" }>,
  "locality" | "areas" | "isIndexable"
>;

/** The whole city's places and its counted areas; null when the search can't answer. */
async function listCity(
  category: CategoryDetail,
  locale: Locale,
  pageNumber: number,
): Promise<Listed | null> {
  const [listing, areas] = await Promise.all([
    getCategoryListing(category.id, locale, { kind: "city" }, pageNumber),
    getCategoryAreas(category.slug, locale),
  ]);
  if (listing.status !== "found") return null;
  // Without its areas the page still shows its places (design §15).
  const shownAreas = areas.status === "found" ? areas.value.slice(0, CITY_PAGE_AREA_LIMIT) : [];
  // Indexed with 3 places, or with an area (each counted one has 3), as the sitemap lists it.
  const isIndexable = listing.value.places.length >= MIN_INDEXED_PLACES || shownAreas.length > 0;
  return { locality: null, listing: listing.value, areas: shownAreas, isIndexable };
}

/** The places near a locality, searched for a counted pair only; null when the API can't answer. */
async function listPair(
  category: CategoryDetail,
  locality: PageLocality,
  locale: Locale,
  pageNumber: number,
): Promise<Listed | null> {
  // A pair the daily table hasn't counted runs no search (architect review §11: 1.2 million URLs).
  const counted = await pairCount(category.slug, locality.slug, locale);
  if (counted.status !== "found") return null;
  if (counted.value === null) {
    return { locality, listing: NOTHING_LISTED, areas: [], isIndexable: false };
  }
  const origin: ListingOrigin = { kind: "locality", localityId: locality.id };
  const listing = await getCategoryListing(category.id, locale, origin, pageNumber);
  if (listing.status !== "found") return null;
  // Counted, and still 3 places on the page: the table may be a day old (02 §4.2).
  const isIndexable = listing.value.places.length >= MIN_INDEXED_PLACES;
  return { locality, listing: listing.value, areas: [], isIndexable };
}

/** "Plumbing in Bengaluru", or "Plumbing near Jayanagar, Bengaluru". */
export function categoryPageTitle(
  locale: Locale,
  category: Pick<CategoryDetail, "name">,
  locality: Pick<PageLocality, "name"> | null,
): string {
  return locality === null
    ? format(t(locale, "category.cityTitle"), { category: category.name })
    : format(t(locale, "category.localityTitle"), {
        category: category.name,
        locality: locality.name,
      });
}

export function categoryPageMetadata(page: CategoryPage): Metadata {
  if (page.status === "unavailable") return { robots: { index: false, follow: true } };
  const listTitle = categoryPageTitle(page.locale, page.category, page.locality);
  // A further page says its number, so that no two pages share a title.
  const title =
    page.pageNumber === 1
      ? listTitle
      : format(t(page.locale, "category.pagedTitle"), { title: listTitle, page: page.pageNumber });
  return {
    metadataBase: siteUrl(),
    title: `${title} | ${BRAND_NAME}`,
    description: format(t(page.locale, "category.metaDescription"), { title }),
    alternates: pageAlternates(page.locale, page.path),
    robots: page.isIndexable ? { index: true, follow: true } : { index: false, follow: true },
    ...shareMetadata(page.locale, title),
  };
}

/**
 * "12 places · updated 2 days ago", from the newest price or stock confirmation among the places
 * read; the count alone when none has one (a service has no stock or a quote no date), and "50+
 * places" when the search holds more than were read: a round number, as 47 may be read of many.
 * Null with no places.
 */
export function placesSummary(
  locale: Locale,
  { places, hasMore }: PlacesRead,
  now: number,
): string | null {
  if (places.length === 0) return null;
  const isRounded = hasMore && places.length > 10;
  const count = isRounded ? places.length - (places.length % 10) : places.length;
  const amount = hasMore ? "More" : count === 1 ? "One" : "Other";
  const newest = Math.max(
    ...places
      .flatMap((place) => [place.price?.confirmedAt, place.stock?.confirmedAt])
      .map((confirmedAt) => (confirmedAt ? Date.parse(confirmedAt) : Number.NaN))
      .filter((at) => !Number.isNaN(at)),
  );
  if (newest === -Infinity) {
    return format(t(locale, `category.count${amount}`), { count });
  }
  const when = relativeTime(locale, newest, now);
  return format(t(locale, `category.summary${amount}`), { count, when });
}

/** The rank of a page's first place in the whole list, from 1. */
export function firstRankOf(pageNumber: number): number {
  return (pageNumber - 1) * CATEGORY_PAGE_LIMIT + 1;
}

/**
 * schema.org ItemList of the page's places, each by its profile URL (02 §4.2), numbered from
 * `firstRank` as in the whole list; no location.
 */
export function itemListJsonLd(
  locale: Locale,
  title: string,
  places: ResultCard[],
  firstRank: number,
): object {
  return {
    "@context": "https://schema.org",
    "@type": "ItemList",
    name: title,
    itemListElement: places.map((place, index) => ({
      "@type": "ListItem",
      position: firstRank + index,
      name: place.name,
      url: absoluteUrl(profilePath(locale, place.branchId, place.slug)),
    })),
  };
}
