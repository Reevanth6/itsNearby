import type { Metadata } from "next";
import { notFound } from "next/navigation";
import type { CategoryDetail } from "@/lib/api";
import { profilePath } from "@/lib/branch-path";
import {
  getCategoryBySlug,
  getCategoryListing,
  getLocalityBySlug,
  pairCount,
  type ListingOrigin,
  type PageLocality,
} from "@/lib/category-page-api";
import { format, isLocale, t, type Locale } from "@/lib/i18n";
import { relativeTime } from "@/lib/result-text";
import type { ResultCard } from "@/lib/search-answer";
import { absoluteUrl, pageAlternates, siteUrl } from "@/lib/site";
import { isSlug } from "@/lib/slug";

// The category pages (ST-042 design §5, SCR-WC-03/04, 02 §4.2, UX-WEB-01): what the city page
// `/{locale}/c/{category}` and the pair page `/{locale}/c/{category}/{locality}` show and how
// search engines treat them.

/** 02 §4.2 (provisional): a page with fewer first-party places is `noindex,follow`. */
export const MIN_INDEXED_PLACES = 3;

export type CategoryPage =
  | {
      status: "found";
      locale: Locale;
      category: CategoryDetail;
      locality: PageLocality | null;
      places: ResultCard[];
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
    const places = await getCategoryListing(category.value.id, locale, { kind: "city" });
    if (places.status !== "found") return unavailable;
    const isIndexable = places.value.length >= MIN_INDEXED_PLACES;
    return { ...found, locality: null, places: places.value, isIndexable };
  }
  // A pair the daily table hasn't counted runs no search (architect review §11: 1.2 million URLs).
  const counted = await pairCount(categorySlug, locality.value.slug);
  if (counted.status !== "found") return unavailable;
  if (counted.value === null) {
    return { ...found, locality: locality.value, places: [], isIndexable: false };
  }
  const origin: ListingOrigin = { kind: "locality", localityId: locality.value.id };
  const places = await getCategoryListing(category.value.id, locale, origin);
  if (places.status !== "found") return unavailable;
  // Counted, and still 3 places on the page: the table may be a day old (02 §4.2).
  const isIndexable = places.value.length >= MIN_INDEXED_PLACES;
  return { ...found, locality: locality.value, places: places.value, isIndexable };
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
    title: `${title} | itsNearby`,
    description: format(t(page.locale, "category.metaDescription"), { title }),
    alternates: pageAlternates(page.locale, page.path),
    robots: page.isIndexable ? { index: true, follow: true } : { index: false, follow: true },
    openGraph: { title, type: "website", locale: page.locale === "kn" ? "kn_IN" : "en_IN" },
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
