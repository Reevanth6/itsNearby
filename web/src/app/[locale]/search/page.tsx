import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { CategoryShortcuts } from "@/components/CategoryShortcuts";
import { SearchResults, type SearchedCategory } from "@/components/search/SearchResults";
import { getCategory, getClusters } from "@/lib/api";
import { isLocale, type Locale } from "@/lib/i18n";
import { isUuid } from "@/lib/uuid";

// 02 §4.2: results are never indexed; crawlers get the frame (DEC-026 item 6).
export const metadata: Metadata = { robots: { index: false, follow: true } };

type SearchPageProps = {
  params: Promise<{ locale: string }>;
  searchParams: Promise<Record<string, string | string[] | undefined>>;
};

/**
 * SCR-WC-02: the server renders the frame and names the category; the browser runs the search
 * (DEC-026), as only it has a signed-in user's token and the visitor's own address. The server
 * also renders what the page offers while nothing is typed (DEC-027 step 1).
 */
export default async function Search({ params, searchParams }: SearchPageProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  const { categoryId } = await searchParams;
  const [category, shortcuts] = await Promise.all([
    // Only a category id reaches the API; the page itself leaves out what else can't be used.
    isUuid(categoryId) ? searchedCategory(categoryId.toLowerCase(), locale) : null,
    // The answer is kept for 5 minutes and renewed behind a request (`api.ts`), so a search's
    // page waits for it only while none is kept.
    getClusters(locale, { shortcuts: true }),
  ]);

  return (
    <SearchResults
      locale={locale}
      category={category}
      start={<CategoryShortcuts locale={locale} clusters={shortcuts} />}
    />
  );
}

async function searchedCategory(id: string, locale: Locale): Promise<SearchedCategory> {
  const category = await getCategory(id, locale);
  return {
    id,
    isKnown: category.status !== "notFound",
    name: category.status === "found" ? category.value.name : null,
  };
}
