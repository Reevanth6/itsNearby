import Link from "next/link";
import { CategoryPager } from "@/components/category/CategoryPager";
import { CategoryQuestions } from "@/components/category/CategoryQuestions";
import { ResultCard } from "@/components/search/ResultCard";
import { SiteHeader } from "@/components/SiteHeader";
import {
  categoryPageTitle,
  firstRankOf,
  itemListJsonLd,
  placesSummary,
  type CategoryPage,
} from "@/lib/category-page";
import type { CategoryArea } from "@/lib/category-page-api";
import { format, t, type Locale } from "@/lib/i18n";
import { jsonLdText } from "@/lib/json-ld";

/**
 * SCR-WC-03/04 (ST-042 design §5): the title, how many places and how fresh, one page of the
 * first-party places as cards linking to their profiles, the ways to the other pages, and four
 * questions with their answers (ST-119 slice 6); "No places listed here yet" with a way to the
 * city page when a pair has none. `now` is the render's time, for the freshness text.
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
  const summary = placesSummary(locale, page.counted, now);
  const firstRank = firstRankOf(page.pageNumber);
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
              rankPosition={firstRank + index}
            />
          ))}
        </ul>
      )}
      <CategoryPager page={page} />
      <CategoryAreas locale={locale} category={category} areas={page.areas} />
      {places.length > 0 && (
        <>
          <CategoryQuestions locale={locale} />
          <script
            type="application/ld+json"
            dangerouslySetInnerHTML={{
              __html: jsonLdText(itemListJsonLd(locale, title, places, firstRank)),
            }}
          />
        </>
      )}
    </main>
  );
}

/**
 * "{Category} by area": the city page's counted areas as links to their pages, busiest first
 * (DEC-043, UX review §17: names only, as a count from the daily table could disagree with the
 * page it leads to). Nothing when there are none.
 */
function CategoryAreas({
  locale,
  category,
  areas,
}: {
  locale: Locale;
  category: { slug: string; name: string };
  areas: CategoryArea[];
}) {
  if (areas.length === 0) return null;
  return (
    <section className="category-areas" aria-labelledby="category-areas-heading">
      <h2 id="category-areas-heading">
        {format(t(locale, "category.byArea"), { category: category.name })}
      </h2>
      <ul>
        {areas.map((area) => (
          <li key={area.localitySlug}>
            <Link href={`/${locale}/c/${category.slug}/${area.localitySlug}`}>
              {area.localityName}
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}
