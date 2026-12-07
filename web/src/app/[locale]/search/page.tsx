import { notFound } from "next/navigation";
import { LocationChip } from "@/components/location/LocationChip";
import { isLocale, t } from "@/lib/i18n";

const SEARCH_FORM_ID = "site-search";

type SearchPageProps = {
  params: Promise<{ locale: string }>;
  searchParams: Promise<{ q?: string }>;
};

// SCR-WC search results (SRCH-01..08). List only: no in-app map (ADR-13).
// TODO(R0, ST-035): call GET /v1/search and render result cards grouped EXACT_OFFER > PROVIDER >
// POTENTIAL_SELLER, with the radius notice and distance or "Serves your area" per card.
export default async function Search({ params, searchParams }: SearchPageProps) {
  const { locale } = await params;
  const { q } = await searchParams;
  if (!isLocale(locale)) notFound();

  return (
    <main>
      <form id={SEARCH_FORM_ID} className="search" role="search">
        <input
          name="q"
          defaultValue={q}
          placeholder={t(locale, "search.placeholder")}
          aria-label={t(locale, "search.placeholder")}
        />
        <button type="submit">{t(locale, "search.button")}</button>
      </form>
      <LocationChip locale={locale} formId={SEARCH_FORM_ID} />
      <p className="muted">{t(locale, "search.comingSoon")}</p>
    </main>
  );
}
