import { notFound } from "next/navigation";
import { CategoryShortcuts } from "@/components/CategoryShortcuts";
import { LocationChip } from "@/components/location/LocationChip";
import { SearchBox } from "@/components/search/SearchBox";
import { SiteHeader } from "@/components/SiteHeader";
import { getClusters } from "@/lib/api";
import { isLocale, t } from "@/lib/i18n";

const SEARCH_FORM_ID = "site-search";

// SCR-WC unified home (D009): search box first, then the recent searches (DEC-020), the cluster
// shortcuts and "All categories" (SCR-MC-03, DEC-011). SSR for SEO (ARC-07.1).
export default async function Home({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  const shortcuts = await getClusters(locale, { shortcuts: true });

  return (
    <main>
      <SiteHeader locale={locale} path="" />

      <h1>{t(locale, "home.tagline")}</h1>

      <SearchBox
        locale={locale}
        formId={SEARCH_FORM_ID}
        action={`/${locale}/search`}
        showRecentSearches
      >
        {/* Outside the form, so the picker's own fields never submit the search (SCR-MC-02). */}
        <LocationChip locale={locale} formId={SEARCH_FORM_ID} />
      </SearchBox>

      <CategoryShortcuts locale={locale} clusters={shortcuts} />
    </main>
  );
}
