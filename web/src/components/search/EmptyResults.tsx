import Link from "next/link";
import { format, t, type Locale } from "@/lib/i18n";
import type { RentalSearch } from "@/lib/search-answer";
import type { StoredSearch } from "@/lib/search-store";
import { WidenButton } from "./ResultList";
import { SearchNotices } from "./SearchNotices";

type EmptyProps = {
  search: StoredSearch;
  /** Then the filter may be why, so nothing is said of what is nearby. */
  isFiltered: boolean;
  onWiden: React.ComponentProps<typeof WidenButton>["onWiden"];
} & React.ComponentProps<typeof SearchNotices>;

/** Nothing found: what was looked for and how far, and what can help (SCR-WC-02). */
export function EmptyResults({ isFiltered, onWiden, ...notices }: EmptyProps) {
  const { locale, search } = notices;
  const { radiusKm, rental } = search;
  if (rental !== null && !isFiltered) return <NoRental {...{ rental, onWiden, ...notices }} />;
  return (
    <>
      <p role="status">{format(t(locale, "results.empty"), { km: radiusKm })}</p>
      <SearchNotices {...notices} />
      <p>{t(locale, "results.emptyHelp")}</p>
      <WidenButton locale={locale} radiusKm={radiusKm} onWiden={onWiden} />
      <p>
        <Link href={`/${locale}/categories`}>{t(locale, "results.browse")}</Link>
      </p>
    </>
  );
}

type NoRentalProps = Omit<EmptyProps, "isFiltered"> & { rental: RentalSearch };

/** RENT-09: nobody nearby rents it out yet, and single homes are never listed (DEC-090). */
function NoRental({ rental, onWiden, ...notices }: NoRentalProps) {
  const { locale, search } = notices;
  return (
    <>
      <SearchNotices {...notices} />
      <div className="card-section no-rental">
        <p role="status">{noRentalText(locale, rental)}</p>
        <p>{format(t(locale, "results.rental.looked"), { km: search.radiusKm })}</p>
        {rental.kind === "HOME" && <p>{t(locale, "results.rental.homeNote")}</p>}
        <WidenButton locale={locale} radiusKm={search.radiusKm} onWiden={onWiden} />
        <Link className="action primary" href={`/${locale}/categories`}>
          {t(locale, "results.browse")}
        </Link>
      </div>
    </>
  );
}

function noRentalText(locale: Locale, rental: RentalSearch): string {
  return rental.kind === "HOME"
    ? t(locale, "results.rental.noHome")
    : format(t(locale, "results.rental.noItem"), { category: rental.category });
}
