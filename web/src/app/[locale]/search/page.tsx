import { notFound } from "next/navigation";
import { isLocale, t } from "@/lib/i18n";

// SCR-WC search results (SRCH-01..08, D019 list-first with map toggle).
// TODO(R0): call GET /v1/search, render ResultCards grouped EXACT_OFFER > PROVIDER > POTENTIAL_SELLER,
// show the radius notice ("Showing results within 10 km") and the map toggle.
export default async function Search({
  params,
  searchParams,
}: {
  params: Promise<{ locale: string }>;
  searchParams: Promise<{ q?: string }>;
}) {
  const { locale } = await params;
  const { q } = await searchParams;
  if (!isLocale(locale)) notFound();

  return (
    <main>
      <form className="search" role="search">
        <input name="q" defaultValue={q} placeholder={t(locale, "search.placeholder")} />
        <button type="submit">{t(locale, "search.button")}</button>
      </form>
      <p className="muted">Search results for “{q}” are not implemented yet (API-20.1).</p>
    </main>
  );
}
