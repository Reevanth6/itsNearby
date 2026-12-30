import Link from "next/link";
import { format, t, type Locale } from "@/lib/i18n";
import type { DidYouMean } from "@/lib/search-answer";
import type { StoredSearch } from "@/lib/search-store";

type NoticesProps = {
  locale: Locale;
  search: StoredSearch;
  /** "Use my location instead": the same words, without the place they name (SRCH-03.1). */
  onSearchWithoutPlace: () => void;
} & OfferLinkProps;

type OfferLinkProps = {
  /** The URL of the search "Did you mean" offers, for a new tab or a copied link. */
  offeredHref: (offered: DidYouMean) => string;
  /** Searches what "Did you mean" offers, from the place of the results on screen. */
  onSearchOffered: (offered: DidYouMean) => void;
};

/** What the API says about the search it ran (LOC-03.1, LOC-01.6, SRCH-03, SRCH-X2, DEC-110). */
export function SearchNotices(props: NoticesProps) {
  const { locale, search, onSearchWithoutPlace, ...offerLink } = props;
  const { otherWords, placeFromQuery, didYouMean, notices, radiusKm, rental, cards } = search;
  return (
    <>
      {otherWords !== null && cards.length > 0 && (
        <p role="status">{format(t(locale, "results.otherWords"), otherWords)}</p>
      )}
      {placeFromQuery !== null && (
        <p>
          {format(t(locale, "results.placeFromQuery"), { place: placeFromQuery })}{" "}
          <button type="button" onClick={onSearchWithoutPlace}>
            {t(locale, "results.useMyLocation")}
          </button>
        </p>
      )}
      {didYouMean !== null && (
        <DidYouMeanLine locale={locale} offered={didYouMean} {...offerLink} />
      )}
      {rental?.kind === "HOME" && cards.length > 0 && (
        <p className="notice">{t(locale, "results.rental.homeFound")}</p>
      )}
      {notices.includes("RADIUS_EXPANDED") && cards.length > 0 && (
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

type DidYouMeanProps = { locale: Locale; offered: DidYouMean } & OfferLinkProps;

/**
 * SRCH-03.2: offered, never applied unless taken. A category opens its results from the same
 * place, a place reruns the words from it (DEC-026 items 12 and 4); a saved place or a fix stays
 * out of the link (item 7).
 */
function DidYouMeanLine({ locale, offered, offeredHref, onSearchOffered }: DidYouMeanProps) {
  const [before, after] = t(locale, "search.didYouMean").split("{text}");
  const searchHereOnPlainClick = (event: React.MouseEvent<HTMLAnchorElement>) => {
    // A click that opens a new tab or window is the browser's: the tab opens the link itself, with
    // a named area but without a kept point.
    if (isPlainClick(event)) {
      event.preventDefault();
      onSearchOffered(offered);
    }
  };
  return (
    <p>
      {before}
      {/* No prefetch: a plain click never opens this URL, the page searches it itself. */}
      <Link href={offeredHref(offered)} prefetch={false} onClick={searchHereOnPlainClick}>
        {offered.name}
      </Link>
      {after}
    </p>
  );
}

/** A click with a modifier key opens a new tab or window, or saves the link. */
function isPlainClick(event: React.MouseEvent): boolean {
  return !(event.metaKey || event.ctrlKey || event.shiftKey || event.altKey);
}
