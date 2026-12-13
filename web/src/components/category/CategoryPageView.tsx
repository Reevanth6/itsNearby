import Link from "next/link";
import { ResultCard } from "@/components/search/ResultCard";
import { SiteHeader } from "@/components/SiteHeader";
import {
  categoryPageTitle,
  itemListJsonLd,
  placesSummary,
  type CategoryPage,
} from "@/lib/category-page";
import { t } from "@/lib/i18n";
import { jsonLdText } from "@/lib/json-ld";

/**
 * SCR-WC-03/04 (ST-042 design §5): the title, how many places and how fresh, and the first page
 * of first-party places as cards linking to their profiles; "No places listed here yet" with a
 * way to the city page when a pair has none. `now` is the render's time, for the freshness text.
 */
export function CategoryPageView({ page, now }: { page: CategoryPage; now: number }) {
  if (page.status === "unavailable") {
    return (
      <main>
        <SiteHeader locale={page.locale} path={page.path} />
        <p className="muted">{t(page.locale, "category.unavailable")}</p>
      </main>
    );
  }
  const { locale, category, locality, places } = page;
  const title = categoryPageTitle(locale, category, locality);
  const summary = placesSummary(locale, places, now);
  return (
    <main>
      <SiteHeader locale={locale} path={page.path} />
      <h1>{title}</h1>
      {summary !== null && <p className="muted">{summary}</p>}
      {places.length === 0 ? (
        <>
          <p>{t(locale, "category.empty")}</p>
          {locality !== null && (
            <p>
              <Link href={`/${locale}/c/${category.slug}`}>{t(locale, "category.searchCity")}</Link>
            </p>
          )}
        </>
      ) : (
        <ul className="results">
          {places.map((place, index) => (
            <ResultCard
              key={place.key}
              locale={locale}
              card={place}
              now={now}
              rankPosition={index + 1}
            />
          ))}
        </ul>
      )}
      {places.length > 0 && (
        <script
          type="application/ld+json"
          dangerouslySetInnerHTML={{ __html: jsonLdText(itemListJsonLd(locale, title, places)) }}
        />
      )}
    </main>
  );
}
