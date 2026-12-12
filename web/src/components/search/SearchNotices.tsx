import Link from "next/link";
import { format, t, type Locale } from "@/lib/i18n";
import type { DidYouMean } from "@/lib/search-answer";
import type { StoredSearch } from "@/lib/search-store";

type NoticesProps = {
  locale: Locale;
  search: StoredSearch;
} & CategoryLinkProps;

type CategoryLinkProps = {
  /** The URL of the search for an offered category, for a new tab or a copied link. */
  categoryHref: (categoryId: string) => string;
  /** Searches an offered category from the place of the results on screen. */
  onSearchCategory: (offered: DidYouMean) => void;
};

/** What the API says about the search it ran (LOC-03.1, LOC-01.6, SRCH-03, SRCH-X2). */
export function SearchNotices({ locale, search, ...categoryLink }: NoticesProps) {
  const { placeFromQuery, didYouMean, notices, radiusKm } = search;
  return (
    <>
      {placeFromQuery !== null && (
        <p>{format(t(locale, "results.placeFromQuery"), { place: placeFromQuery })}</p>
      )}
      {didYouMean !== null && (
        <DidYouMeanLine locale={locale} offered={didYouMean} {...categoryLink} />
      )}
      {notices.includes("RADIUS_EXPANDED") && search.cards.length > 0 && (
        <p className="notice">{format(t(locale, "results.expanded"), { km: radiusKm })}</p>
      )}
      {notices.includes("OUTSIDE_COVERAGE") && (
        <p className="notice">{t(locale, "location.outside")}</p>
      )}
      {notices.includes("THIRD_PARTY_UNAVAILABLE") && (
        <p className="notice">{t(locale, "results.thirdParty")}</p>
      )}
    </>
  );
}

type DidYouMeanProps = { locale: Locale; offered: DidYouMean } & CategoryLinkProps;

/**
 * SRCH-03.2: offered, never applied. A category opens its results from the same place, which a
 * saved place or a fix keeps out of the link (DEC-026 items 7 and 12); a place is text until the
 * API can apply it (DEC-026 item 4).
 */
function DidYouMeanLine({ locale, offered, categoryHref, onSearchCategory }: DidYouMeanProps) {
  const [before, after] = t(locale, "search.didYouMean").split("{text}");
  const searchHereOnPlainClick = (event: React.MouseEvent<HTMLAnchorElement>) => {
    // A click that opens a new tab or window is the browser's: the tab opens the link itself, with
    // a named area but without a kept point.
    if (isPlainClick(event)) {
      event.preventDefault();
      onSearchCategory(offered);
    }
  };
  return (
    <p>
      {before}
      {offered.kind === "CATEGORY" ? (
        // No prefetch: a plain click never opens this URL, the page searches it itself.
        <Link href={categoryHref(offered.id)} prefetch={false} onClick={searchHereOnPlainClick}>
          {offered.name}
        </Link>
      ) : (
        <strong>{offered.name}</strong>
      )}
      {after}
    </p>
  );
}

/** A click with a modifier key opens a new tab or window, or saves the link. */
function isPlainClick(event: React.MouseEvent): boolean {
  return !(event.metaKey || event.ctrlKey || event.shiftKey || event.altKey);
}
