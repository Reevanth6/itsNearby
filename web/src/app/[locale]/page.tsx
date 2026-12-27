import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { CategoryShortcuts } from "@/components/CategoryShortcuts";
import { LocationChip } from "@/components/location/LocationChip";
import { SearchBox } from "@/components/search/SearchBox";
import { SiteHeader } from "@/components/SiteHeader";
import { getClusters } from "@/lib/api";
import { homeJsonLd } from "@/lib/home-json-ld";
import { isLocale, t } from "@/lib/i18n";
import { jsonLdText } from "@/lib/json-ld";
import { shareMetadata } from "@/lib/share-metadata";
import { pageAlternates, siteUrl } from "@/lib/site";

const SEARCH_FORM_ID = "site-search";

type HomeProps = { params: Promise<{ locale: string }> };

// SCR-WC unified home (D009): search box first, then the recent searches (DEC-020), the cluster
// shortcuts and "All categories" (SCR-MC-03, DEC-011). SSR for SEO (ARC-07.1).
export default async function Home({ params }: HomeProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  const shortcuts = await getClusters(locale, { shortcuts: true });

  return (
    <main className="home">
      <SiteHeader locale={locale} path="" />

      {/* Outside the form, so the picker's own fields never submit the search (SCR-MC-02). */}
      <LocationChip locale={locale} formId={SEARCH_FORM_ID} />

      <h1>{t(locale, "home.tagline")}</h1>

      <SearchBox
        locale={locale}
        formId={SEARCH_FORM_ID}
        action={`/${locale}/search`}
        showRecentSearches
      />

      <CategoryShortcuts locale={locale} clusters={shortcuts} />
      <script
        type="application/ld+json"
        dangerouslySetInnerHTML={{ __html: jsonLdText(homeJsonLd(locale)) }}
      />
    </main>
  );
}

export async function generateMetadata({ params }: HomeProps): Promise<Metadata> {
  const { locale } = await params;
  if (!isLocale(locale)) return {};
  const title = `${t(locale, "app.name")} – ${t(locale, "home.tagline")}`;
  return {
    metadataBase: siteUrl(),
    title,
    alternates: pageAlternates(locale, ""),
    ...shareMetadata(locale, title),
  };
}
