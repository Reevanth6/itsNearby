import Link from "next/link";
import { pagePath, type CategoryPage } from "@/lib/category-page";
import { CATEGORY_PAGE_LIMIT } from "@/lib/category-page-api";
import { format, t } from "@/lib/i18n";

/**
 * "‹ Previous", "Page 2" and "Next ›" under a category's places, as links a crawler follows too
 * (02 §7, ST-119 slice 6). Nothing when all the places are on one page.
 */
export function CategoryPager({ page }: { page: Extract<CategoryPage, { status: "found" }> }) {
  const { locale, firstPath, pageNumber, listing } = page;
  const hasNext = listing.places.length > pageNumber * CATEGORY_PAGE_LIMIT;
  if (pageNumber === 1 && !hasNext) return null;
  const hrefOf = (target: number) => `/${locale}${pagePath(firstPath, target)}`;
  return (
    <nav className="category-pager" aria-label={t(locale, "category.pages")}>
      {pageNumber > 1 && (
        <Link className="pager-previous" rel="prev" href={hrefOf(pageNumber - 1)}>
          <span aria-hidden="true">‹ </span>
          {t(locale, "category.previous")}
        </Link>
      )}
      <span className="pager-current">
        {format(t(locale, "category.page"), { page: pageNumber })}
      </span>
      {hasNext && (
        <Link className="pager-next" rel="next" href={hrefOf(pageNumber + 1)}>
          {t(locale, "category.next")}
          <span aria-hidden="true"> ›</span>
        </Link>
      )}
    </nav>
  );
}
