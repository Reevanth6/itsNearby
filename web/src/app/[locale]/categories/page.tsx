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
  type Cluster,
  type Lookup,
} from "@/lib/api";
import { format, isLocale, t, type Locale } from "@/lib/i18n";
import { queryString } from "@/lib/query";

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

// Navigation, not a landing page: its query variants would be duplicate content. The indexable category
// pages are /bengaluru/{category} (SCR-WC-03); links stay followable.
export const metadata: Metadata = { robots: { index: false, follow: true } };

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

// SCR-MC-12 All categories on the web (DEC-011): the clusters, a cluster's categories, a category's
// sub-categories, and a search within categories. A category with sub-categories opens their list; any
// other opens Results filtered to it (API-20.1; the Results page is ST-035). Names come from the API in
// the page language (UX-I18N-03).
export default async function Categories({ params, searchParams }: CategoriesPageProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  const request = await searchParams;
  const query = (first(request.q) ?? "").trim().slice(0, MAX_CATEGORY_QUERY_LENGTH);
  const clusterCode = first(request.cluster);
  const parentId = first(request.parentId);
  const view = await viewOf(locale, query, clusterCode, parentId);
  const path = `/categories${queryString({ cluster: clusterCode, parentId, q: query || undefined })}`;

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

async function viewOf(
  locale: Locale,
  query: string,
  clusterCode: string | undefined,
  parentId: string | undefined,
): Promise<View> {
  const clusters = await getClusters(locale, { shortcuts: false });
  const known = clusters.status === "found" ? clusters.value : null;
  const cluster = known?.find((candidate) => candidate.code === clusterCode);
  // An unknown cluster is a dead link, but that is only known once the clusters have loaded.
  if (clusterCode !== undefined && known !== null && cluster === undefined) notFound();

  const all: Crumb = { href: `/${locale}/categories`, name: t(locale, "categories.title") };
  const clusterCrumb = (shown: Cluster): Crumb => ({
    href: `/${locale}/categories?cluster=${encodeURIComponent(shown.code)}`,
    name: shown.name,
  });
  const empty = t(locale, "categories.empty");

  if (query !== "") {
    const found = await getCategories(locale, { q: query, cluster: cluster?.code });
    return {
      heading: format(t(locale, "categories.matching"), { q: query }),
      trail: cluster ? [all, clusterCrumb(cluster)] : [all],
      scope: cluster,
      tiles: categoryTiles(locale, found),
      empty: format(t(locale, "categories.noMatch"), { q: query }),
    };
  }

  if (parentId !== undefined) {
    // Checked here so nothing but a category id reaches the API path.
    if (!UUID.test(parentId)) notFound();
    const parent = await getCategory(parentId, locale);
    if (parent.status === "notFound") notFound();
    if (parent.status === "unavailable") {
      return { heading: all.name, trail: [], scope: undefined, tiles: null, empty };
    }
    const parentCluster = known?.find((candidate) => candidate.code === parent.value.cluster);
    const children = await getCategories(locale, { parentId });
    return {
      heading: parent.value.name,
      trail: [
        all,
        ...(parentCluster ? [clusterCrumb(parentCluster)] : []),
        ...parent.value.ancestors.map((ancestor) => ({
          href: `/${locale}/categories?parentId=${ancestor.id}`,
          name: ancestor.name,
        })),
      ],
      scope: parentCluster,
      tiles: categoryTiles(locale, children),
      empty,
    };
  }

  if (cluster) {
    const roots = await getCategories(locale, { cluster: cluster.code });
    return {
      heading: cluster.name,
      trail: [all],
      scope: cluster,
      tiles: categoryTiles(locale, roots),
      empty,
    };
  }

  return {
    heading: all.name,
    trail: [],
    scope: undefined,
    tiles:
      known?.map((shown) => ({
        key: shown.code,
        href: clusterCrumb(shown).href,
        label: shown.name,
      })) ?? null,
    empty,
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
