import Link from "next/link";
import { format, t, type Locale } from "@/lib/i18n";
import type { DidYouMean } from "@/lib/search-answer";
import type { StoredSearch } from "@/lib/search-store";

type NoticesProps = {
  locale: Locale;
  search: StoredSearch;
};

/** What the API says about the search it ran (LOC-03.1, LOC-01.6, SRCH-03, SRCH-X2). */
export function SearchNotices({ locale, search }: NoticesProps) {
  const { placeFromQuery, didYouMean, notices, radiusKm } = search;
  return (
    <>
      {placeFromQuery !== null && (
        <p>{format(t(locale, "results.placeFromQuery"), { place: placeFromQuery })}</p>
      )}
      {didYouMean !== null && <DidYouMeanLine locale={locale} offered={didYouMean} />}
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

/**
 * SRCH-03.2: offered, never applied. A category opens its results; a place is text until the API
 * can apply it (DEC-026 item 4).
 */
function DidYouMeanLine({ locale, offered }: { locale: Locale; offered: DidYouMean }) {
  const [before, after] = t(locale, "search.didYouMean").split("{text}");
  return (
    <p>
      {before}
      {offered.kind === "CATEGORY" ? (
        <Link href={`/${locale}/search?categoryId=${encodeURIComponent(offered.id)}`}>
          {offered.name}
        </Link>
      ) : (
        <strong>{offered.name}</strong>
      )}
      {after}
    </p>
  );
}
