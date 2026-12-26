import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { LinkGrid, type LinkTile } from "@/components/LinkGrid";
import { SiteHeader } from "@/components/SiteHeader";
import {
  getCategories,
  getCategory,
  getClusters,
  MAX_CATEGORY_QUERY_LENGTH,
  type Category,
  type CategoryDetail,
  type Cluster,
  type Lookup,
} from "@/lib/api";
import { format, isLocale, t, type Locale } from "@/lib/i18n";
import { queryString } from "@/lib/query";
import { searchCategories } from "@/lib/server-api";
import { cutToCodeUnits } from "@/lib/text";
import { isUuid } from "@/lib/uuid";

type SearchParam = string | string[] | undefined;

type CategoriesPageProps = {
  params: Promise<{ locale: string }>;
  searchParams: Promise<{ cluster?: SearchParam; parentId?: SearchParam; q?: SearchParam }>;
};

type Crumb = { href: string; name: string };

/** What the page shows. `tiles` is null when the API couldn't be reached. */
type View = {
  heading: string;
  trail: Crumb[];
  /** The cluster a search on this page stays within. */
  scope: Cluster | undefined;
  tiles: LinkTile[] | null;
  empty: string;
};

// Navigation, not a landing page: its query variants would be duplicate content. The indexable
// category pages are /bengaluru/{category} (SCR-WC-03); links stay followable.
export const metadata: Metadata = { robots: { index: false, follow: true } };

// SCR-MC-12 All categories on the web (DEC-011): the clusters, a cluster's categories, a
// category's sub-categories, and a search within categories. A category with sub-categories opens
// their list; any other opens Results filtered to it (API-20.1). Names
// come from the API in the page language (UX-I18N-03).
export default async function Categories({ params, searchParams }: CategoriesPageProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  const request = await searchParams;
  // A hand-typed URL can carry a longer query than the box allows; cut it as the box would. The cut
  // can end on a space, which would show and make its own cache key.
  const query = cutToCodeUnits(
    (first(request.q) ?? "").trim(),
    MAX_CATEGORY_QUERY_LENGTH,
  ).trimEnd();
  const clusterCode = first(request.cluster);
  const parentId = first(request.parentId);
  const view = await viewOf(locale, query, clusterCode, parentId);
  const pageQuery = { cluster: clusterCode, parentId, q: query || undefined };
  const path = `/categories${queryString(pageQuery)}`;

  return (
    <main>
      <SiteHeader locale={locale} path={path} />

      {view.trail.length > 0 && (
        <nav aria-label={t(locale, "categories.breadcrumb")}>
          <ol className="breadcrumb">
            {view.trail.map((crumb) => (
              <li key={crumb.href}>
                <Link href={crumb.href}>{crumb.name}</Link>
              </li>
            ))}
          </ol>
        </nav>
      )}

      <h1>{view.heading}</h1>

      <form className="search" action={`/${locale}/categories`} role="search">
        {view.scope && <input type="hidden" name="cluster" value={view.scope.code} />}
        <input
          name="q"
          defaultValue={query}
          maxLength={MAX_CATEGORY_QUERY_LENGTH}
          placeholder={t(locale, "categories.search")}
          aria-label={t(locale, "categories.search")}
        />
        <button type="submit">{t(locale, "search.button")}</button>
      </form>

      {view.tiles === null ? (
        <p className="muted">{t(locale, "categories.unavailable")}</p>
      ) : view.tiles.length === 0 ? (
        <p className="muted">{view.empty}</p>
      ) : (
        <LinkGrid tiles={view.tiles} />
      )}
    </main>
  );
}

/** What every view needs: the locale, the clusters (null while unavailable), the way back. */
type ViewContext = { locale: Locale; clusters: Cluster[] | null; all: Crumb };

async function viewOf(
  locale: Locale,
  query: string,
  clusterCode: string | undefined,
  parentId: string | undefined,
): Promise<View> {
  // A search ignores parentId. Checked before any request, so only a category id reaches the API.
  const subCategoriesOf = query === "" ? parentId : undefined;
  if (subCategoriesOf !== undefined && !isUuid(subCategoriesOf)) notFound();
  const [clusters, parent] = await Promise.all([
    getClusters(locale, { shortcuts: false }),
    subCategoriesOf === undefined ? undefined : getCategory(subCategoriesOf, locale),
  ]);
  const known = clusters.status === "found" ? clusters.value : null;
  const cluster = known?.find((candidate) => candidate.code === clusterCode);
  // An unknown cluster is a dead link, but that is only known once the clusters have loaded.
  if (clusterCode !== undefined && known !== null && cluster === undefined) notFound();

  const context: ViewContext = {
    locale,
    clusters: known,
    all: { href: `/${locale}/categories`, name: t(locale, "categories.title") },
  };
  if (query !== "") return searchView(context, query, cluster);
  if (parent !== undefined) return subCategoryView(context, parent);
  if (cluster) return clusterView(context, cluster);
  return allClustersView(context);
}

/** Categories matching `query` at any depth, within `cluster` when there is one. */
async function searchView(
  { locale, all }: ViewContext,
  query: string,
  cluster: Cluster | undefined,
): Promise<View> {
  // The visitor's words: asked for them alone and kept in no cache (security scan 2026-12-26).
  const found = await searchCategories(locale, query, cluster?.code);
  return {
    heading: format(t(locale, "categories.matching"), { q: query }),
    trail: cluster ? [all, clusterCrumb(locale, cluster)] : [all],
    scope: cluster,
    tiles: categoryTiles(locale, found),
    empty: format(t(locale, "categories.noMatch"), { q: query }),
  };
}

/** A category's sub-categories under a breadcrumb of its cluster and ancestors. */
async function subCategoryView(
  { locale, clusters, all }: ViewContext,
  parent: Lookup<CategoryDetail>,
): Promise<View> {
  const empty = t(locale, "categories.empty");
  if (parent.status === "notFound") notFound();
  if (parent.status === "unavailable") {
    return { heading: all.name, trail: [], scope: undefined, tiles: null, empty };
  }
  const category = parent.value;
  const cluster = clusters?.find((candidate) => candidate.code === category.cluster);
  const children = await getCategories(locale, { parentId: category.id });
  return {
    heading: category.name,
    trail: [
      all,
      ...(cluster ? [clusterCrumb(locale, cluster)] : []),
      ...category.ancestors.map((ancestor) => ({
        href: `/${locale}/categories?parentId=${ancestor.id}`,
        name: ancestor.name,
      })),
    ],
    scope: cluster,
    tiles: categoryTiles(locale, children),
    empty,
  };
}

/** A cluster's root categories. */
async function clusterView({ locale, all }: ViewContext, cluster: Cluster): Promise<View> {
  const roots = await getCategories(locale, { cluster: cluster.code });
  return {
    heading: cluster.name,
    trail: [all],
    scope: cluster,
    tiles: categoryTiles(locale, roots),
    empty: t(locale, "categories.empty"),
  };
}

/** The clusters that have categories. */
function allClustersView({ locale, clusters, all }: ViewContext): View {
  return {
    heading: all.name,
    trail: [],
    scope: undefined,
    tiles:
      clusters?.map((cluster) => ({
        key: cluster.code,
        href: clusterCrumb(locale, cluster).href,
        label: cluster.name,
      })) ?? null,
    empty: t(locale, "categories.empty"),
  };
}

function clusterCrumb(locale: Locale, cluster: Cluster): Crumb {
  return {
    href: `/${locale}/categories?cluster=${encodeURIComponent(cluster.code)}`,
    name: cluster.name,
  };
}

/** A category with sub-categories opens their list; any other opens Results for it (DEC-011). */
function categoryTiles(locale: Locale, categories: Lookup<Category[]>): LinkTile[] | null {
  if (categories.status !== "found") return null;
  return categories.value.map((category) => ({
    key: category.id,
    href: category.hasChildren
      ? `/${locale}/categories?parentId=${category.id}`
      : `/${locale}/search?categoryId=${category.id}`,
    label: category.name,
  }));
}

/** The first value of a repeated query parameter (`?q=a&q=b`). */
function first(value: SearchParam): string | undefined {
  return Array.isArray(value) ? value[0] : value;
}
