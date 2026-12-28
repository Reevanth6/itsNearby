import type { Metadata } from "next";
import { notFound } from "next/navigation";
import type { CategoryDetail } from "@/lib/api";
import { profilePath } from "@/lib/branch-path";
import {
  getCategoryAreas,
  getCategoryBySlug,
  getCategoryListing,
  getLocalityBySlug,
  pairCount,
  type CategoryArea,
  type ListingOrigin,
  type PageLocality,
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
      places: ResultCard[];
      /** The city page's counted areas, linking to their pages (DEC-043); none on a pair page. */
      areas: CategoryArea[];
      isIndexable: boolean;
      /** Below the locale: "/c/plumbing" or "/c/plumbing/jayanagar". */
      path: string;
    }
  | { status: "unavailable"; locale: Locale; path: string };

/**
 * The page a URL names: notFound for a locale that isn't served, a segment that isn't a slug, or
 * a category or locality the API doesn't show; unavailable when the API can't answer.
 */
export async function categoryPageOf(
  locale: string,
  categorySlug: string,
  localitySlug?: string,
): Promise<CategoryPage> {
  if (!isLocale(locale) || !isSlug(categorySlug)) notFound();
  if (localitySlug !== undefined && !isSlug(localitySlug)) notFound();
  const path = localitySlug ? `/c/${categorySlug}/${localitySlug}` : `/c/${categorySlug}`;
  const unavailable = { status: "unavailable", locale, path } as const;

  const [category, locality] = await Promise.all([
    getCategoryBySlug(categorySlug, locale),
    localitySlug ? getLocalityBySlug(localitySlug, locale) : null,
  ]);
  if (category.status === "notFound" || locality?.status === "notFound") notFound();
  if (category.status === "unavailable" || locality?.status === "unavailable") return unavailable;

  const found = { status: "found", locale, category: category.value, path } as const;
  if (locality === null) {
    const [places, areas] = await Promise.all([
      getCategoryListing(category.value.id, locale, { kind: "city" }),
      getCategoryAreas(category.value.slug, locale),
    ]);
    if (places.status !== "found") return unavailable;
    // Without its areas the page still shows its places (design §15).
    const shownAreas = areas.status === "found" ? areas.value.slice(0, CITY_PAGE_AREA_LIMIT) : [];
    // Indexed with 3 places, or with an area (each counted one has 3), as the sitemap lists it.
    const isIndexable = places.value.length >= MIN_INDEXED_PLACES || shownAreas.length > 0;
    return { ...found, locality: null, places: places.value, areas: shownAreas, isIndexable };
  }
  // A pair the daily table hasn't counted runs no search (architect review §11: 1.2 million URLs).
  const counted = await pairCount(category.value.slug, locality.value.slug, locale);
  if (counted.status !== "found") return unavailable;
  if (counted.value === null) {
    return { ...found, locality: locality.value, places: [], areas: [], isIndexable: false };
  }
  const origin: ListingOrigin = { kind: "locality", localityId: locality.value.id };
  const places = await getCategoryListing(category.value.id, locale, origin);
  if (places.status !== "found") return unavailable;
  // Counted, and still 3 places on the page: the table may be a day old (02 §4.2).
  const isIndexable = places.value.length >= MIN_INDEXED_PLACES;
  return { ...found, locality: locality.value, places: places.value, areas: [], isIndexable };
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
  const title = categoryPageTitle(page.locale, page.category, page.locality);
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
 * "12 places · updated 2 days ago", from the newest price or stock confirmation on the page; the
 * count alone when none has one (a service has no stock or a quote no date). Null with no places.
 */
export function placesSummary(locale: Locale, places: ResultCard[], now: number): string | null {
  if (places.length === 0) return null;
  const count = places.length;
  const newest = Math.max(
    ...places
      .flatMap((place) => [place.price?.confirmedAt, place.stock?.confirmedAt])
      .map((confirmedAt) => (confirmedAt ? Date.parse(confirmedAt) : Number.NaN))
      .filter((at) => !Number.isNaN(at)),
  );
  if (newest === -Infinity) {
    return format(t(locale, count === 1 ? "category.countOne" : "category.countOther"), { count });
  }
  const when = relativeTime(locale, newest, now);
  return format(t(locale, count === 1 ? "category.summaryOne" : "category.summaryOther"), {
    count,
    when,
  });
}

/** schema.org ItemList of the places, each by its profile URL (02 §4.2); no location. */
export function itemListJsonLd(locale: Locale, title: string, places: ResultCard[]): object {
  return {
    "@context": "https://schema.org",
    "@type": "ItemList",
    name: title,
    itemListElement: places.map((place, index) => ({
      "@type": "ListItem",
      position: index + 1,
      name: place.name,
      url: absoluteUrl(profilePath(locale, place.branchId, place.slug)),
    })),
  };
}
