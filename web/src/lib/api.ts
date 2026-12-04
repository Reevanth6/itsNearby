import { queryString } from "@/lib/query";

// Thin API client. Replaced by a client generated from /openapi/v1.json in CI (ARC-07.4).
export const DEFAULT_API_BASE_URL = "http://localhost:5080";

// The taxonomy changes rarely and the API caches it for 5 minutes (DEC-010); reuse answers as long here (API-20.6).
const TAXONOMY_REVALIDATE_SECONDS = 300;

/** DEC-010: a search within categories is 1–60 characters; the API refuses a longer one. */
export const MAX_CATEGORY_QUERY_LENGTH = 60;

export type Category = {
  id: string;
  slug: string;
  name: string;
  kind: "PRODUCT" | "SERVICE" | "MIXED";
  cluster: string | null;
  hasChildren: boolean;
  iconUrl: string | null;
};

/** DEC-010 `GET /v1/category-clusters` item, named in the requested language. */
export type Cluster = {
  code: string;
  name: string;
  isRestricted: boolean;
};

export type CategoryReference = {
  id: string;
  slug: string;
  name: string;
};

/** The part of `GET /v1/categories/{id}` the customer site uses; the profile and attributes are for providers. */
export type CategoryDetail = {
  id: string;
  slug: string;
  name: string;
  description: string | null;
  kind: Category["kind"];
  cluster: string | null;
  parentId: string | null;
  /** Root first: a breadcrumb. */
  ancestors: CategoryReference[];
};

/** API-20.6 filters: at most one of `cluster` and `parentId`; `q` may be narrowed by `cluster`. */
export type CategoryFilter = {
  cluster?: string;
  parentId?: string;
  q?: string;
};

/**
 * A taxonomy answer. `unavailable` is an error status or an unreachable API: the page shows that it couldn't load
 * instead of failing. Only a single category can be `notFound`.
 */
export type Lookup<T> =
  { status: "found"; value: T } | { status: "notFound" } | { status: "unavailable" };

export function apiBaseUrl(): string {
  return process.env.NEXT_PUBLIC_API_BASE_URL ?? DEFAULT_API_BASE_URL;
}

/** API-20.6: root categories, a cluster's roots, a category's children, or a search within categories. */
export async function getCategories(
  lang: string,
  filter: CategoryFilter = {},
): Promise<Lookup<Category[]>> {
  const result = await getTaxonomy<{ items: Category[] }>(
    "/v1/categories",
    { lang, ...filter },
    "Category",
    false,
  );
  return result.status === "found" ? { status: "found", value: result.value.items } : result;
}

/** DEC-010: the clusters that have categories, or only the home's shortcuts in their order (DEC-011). */
export async function getClusters(
  lang: string,
  { shortcuts }: { shortcuts: boolean },
): Promise<Lookup<Cluster[]>> {
  const result = await getTaxonomy<{ items: Cluster[] }>(
    "/v1/category-clusters",
    shortcuts ? { lang, shortcuts: "true" } : { lang },
    "Cluster",
    false,
  );
  return result.status === "found" ? { status: "found", value: result.value.items } : result;
}

/** DEC-010: one visible category with its breadcrumb; `notFound` for an unknown or hidden one. */
export async function getCategory(id: string, lang: string): Promise<Lookup<CategoryDetail>> {
  return getTaxonomy<CategoryDetail>(
    `/v1/categories/${encodeURIComponent(id)}`,
    { lang },
    "Category",
    true,
  );
}

async function getTaxonomy<T>(
  path: string,
  params: Record<string, string | undefined>,
  what: string,
  notFoundIsAnAnswer: boolean,
): Promise<Lookup<T>> {
  try {
    const response = await fetch(`${apiBaseUrl()}${path}${queryString(params)}`, {
      next: { revalidate: TAXONOMY_REVALIDATE_SECONDS },
    });
    if (notFoundIsAnAnswer && response.status === 404) return { status: "notFound" };
    if (!response.ok) {
      console.warn(`${what} request failed`, response.status);
      return { status: "unavailable" };
    }
    return { status: "found", value: (await response.json()) as T };
  } catch (error) {
    // API unreachable: render the unavailable state instead of failing the page, but leave a trace.
    console.warn(`${what} request failed`, error);
    return { status: "unavailable" };
  }
}
