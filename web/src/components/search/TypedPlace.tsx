import { format, t, type Locale } from "@/lib/i18n";
import type { Suggestion } from "@/lib/search-suggestions";

type TypedPlaceProps = {
  locale: Locale;
  /** The place the typed words name, which their search would start from; null for none. */
  place: Suggestion | null;
  onUseMyLocation: () => void;
};

/**
 * "In Whitefield · Use my location instead" while typing (SRCH-03.1, DEC-104). Outside the list of
 * suggestions, so that a screen reader's list holds suggestions only; the live text is there before
 * the place is, so that the place is said when it comes. It has no "status" role: the page's one
 * status is what the search found.
 */
export function TypedPlace({ locale, place, onUseMyLocation }: TypedPlaceProps) {
  const name = place === null ? "" : format(t(locale, "search.inPlace"), { place: place.text });
  return (
    <div className={place === null ? undefined : "typed-place"}>
      <strong aria-live="polite">{name}</strong>
      {place !== null && (
        <>
          <span aria-hidden="true">·</span>
          <button type="button" onClick={onUseMyLocation}>
            {t(locale, "results.useMyLocation")}
          </button>
        </>
      )}
    </div>
  );
}
