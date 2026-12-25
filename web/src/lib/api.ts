import { reportFailedRead } from "@/lib/faults/server";
import { apiFetch } from "@/lib/faults/steps";
import { queryString } from "@/lib/query";
import { timeoutSignal } from "@/lib/timeout";

// Thin API client. Replaced by a client generated from /openapi/v1.json in CI (ARC-07.4).
export const DEFAULT_API_BASE_URL = "http://localhost:5080";

// The taxonomy changes rarely and the API caches it for 5 minutes (DEC-010); reuse answers as long
// here (API-20.6).
const TAXONOMY_REVALIDATE_SECONDS = 300;

/**
 * A page doesn't wait longer than this for the taxonomy: it then says it couldn't load it. A fetch
 * with a signal isn't shared within one render (Next.js 15.5 dedupes only fetches without one); the
 * data cache still keeps the answer. No page asks for one taxonomy URL twice in a render today: one
 * that does, such as a page and its `generateMetadata`, sends two requests (developer notes).
 */
const TAXONOMY_TIMEOUT_MS = 5_000;

/** DEC-010: a search within categories is 1–60 UTF-16 code units; the API refuses a longer one. */
export const MAX_CATEGORY_QUERY_LENGTH = 60;

export type Category = {
  id: string;
  slug: string;
  name: string;
  kind: "PRODUCT" | "SERVICE" | "MIXED";
  cluster: string | null;
  hasChildren: boolean;
  iconUrl: string | null;
  /** ST-064: no business can enter it yet. Absent from the previous API, which means open. */
  isClosedToBusinesses?: boolean;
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

/**
 * The part of `GET /v1/categories/{id}` the customer site uses; the profile and attributes are for
 * providers.
 */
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
  /** What its offers can say; the customer site reads only which there are (ST-110). */
  attributes: { key: string }[];
};

/** API-20.6 filters: at most one of `cluster` and `parentId`; `q` may be narrowed by `cluster`. */
export type CategoryFilter = {
  cluster?: string;
  parentId?: string;
  q?: string;
};

/**
 * A taxonomy answer. `unavailable` is an error status or an unreachable API: the page shows that
 * it couldn't load instead of failing. Only a single category can be `notFound`.
 */
export type Lookup<T> =
  { status: "found"; value: T } | { status: "notFound" } | { status: "unavailable" };

/**
 * The API's address. On the server `WEB_SERVER_API_BASE_URL` comes first: it is read when the
 * server starts, while `NEXT_PUBLIC_API_BASE_URL` is fixed into the build, so a built app can be
 * pointed at another API (the e2e tests point it at one that isn't there, BUG-017). Browsers never
 * see it.
 */
export function apiBaseUrl(): string {
  return (
    process.env.WEB_SERVER_API_BASE_URL ??
    process.env.NEXT_PUBLIC_API_BASE_URL ??
    DEFAULT_API_BASE_URL
  );
}

/**
 * API-20.6: root categories, a cluster's roots, a category's children, or a search within
 * categories.
 */
export async function getCategories(
  lang: string,
  filter: CategoryFilter = {},
): Promise<Lookup<Category[]>> {
  const result = await getTaxonomy<{ items: Category[] }>("/v1/categories", {
    params: { lang, ...filter },
    logSubject: "Category",
    isNotFoundAnAnswer: false,
  });
  return result.status === "found" ? { status: "found", value: result.value.items } : result;
}

/**
 * DEC-010: the clusters that have categories, or only the home's shortcuts in their order
 * (DEC-011).
 */
export async function getClusters(
  lang: string,
  { shortcuts }: { shortcuts: boolean },
): Promise<Lookup<Cluster[]>> {
  const result = await getTaxonomy<{ items: Cluster[] }>("/v1/category-clusters", {
    params: shortcuts ? { lang, shortcuts: "true" } : { lang },
    logSubject: "Cluster",
    isNotFoundAnAnswer: false,
  });
  return result.status === "found" ? { status: "found", value: result.value.items } : result;
}

/** DEC-010: one visible category with its breadcrumb; `notFound` for an unknown or hidden one. */
export async function getCategory(id: string, lang: string): Promise<Lookup<CategoryDetail>> {
  return getTaxonomy<CategoryDetail>(`/v1/categories/${encodeURIComponent(id)}`, {
    params: { lang },
    logSubject: "Category",
    isNotFoundAnAnswer: true,
  });
}

/** A page the server drew without this answer (ST-088); in the browser it is a step instead. */
function reportOnServer(path: string, status: number) {
  if (typeof window === "undefined") reportFailedRead(path, status);
}

type TaxonomyRequest = {
  params: Record<string, string | undefined>;
  /** What the warning names when the request fails ("Category request failed"). */
  logSubject: string;
  /** True for a single item, whose 404 means "no such item"; a list's 404 is a broken API. */
  isNotFoundAnAnswer: boolean;
};

async function getTaxonomy<T>(
  path: string,
  { params, logSubject, isNotFoundAnAnswer }: TaxonomyRequest,
): Promise<Lookup<T>> {
  try {
    const response = await apiFetch(`${apiBaseUrl()}${path}${queryString(params)}`, {
      next: { revalidate: TAXONOMY_REVALIDATE_SECONDS },
      signal: timeoutSignal(TAXONOMY_TIMEOUT_MS),
    });
    if (isNotFoundAnAnswer && response.status === 404) return { status: "notFound" };
    if (!response.ok) {
      console.warn(`${logSubject} request failed`, response.status);
      reportOnServer(path, response.status);
      return { status: "unavailable" };
    }
    return { status: "found", value: (await response.json()) as T };
  } catch (error) {
    // API unreachable or too slow: render the unavailable state instead of failing the page, but
    // leave a trace.
    console.warn(`${logSubject} request failed`, error);
    reportOnServer(path, 0);
    return { status: "unavailable" };
  }
}
