import { branchSegment } from "@/lib/branch-path";
import { getSitemapPairs } from "@/lib/category-page-api";
import { isProfileIndexable } from "@/lib/profile-robots";
import { guestRead } from "@/lib/server-api";
import { isSlug } from "@/lib/slug";
import { isUuid } from "@/lib/uuid";

// The pages the sitemap lists (ST-042 design §7, UX-WEB-01/02, DEC-041, DEC-042): the home, the
// page for businesses (BUG-051), each public branch's profile (a permanently closed one only while
// it is still indexable), each counted category × locality pair, and the city page of each category
// that has one. A category with no counted pair is left out: its city page has under 3 places, so
// it is noindex.

/** A page below the locale ("" for the home, "/c/plumbing", "/b/sharma-hardware-…"). */
export type SitemapEntry = { path: string; lastModified?: string };

type SitemapBranch = {
  id: string;
  slug: string;
  lastUpdatedAt: string;
  isPermanentlyClosed: boolean;
};

/** Crawlers and the edge may keep a sitemap answer an hour (design §7). */
export const SITEMAP_REVALIDATE_SECONDS = 3600;
/** API page size is 1 000: this bounds the walk at 200 000 branches (CS-42), far past launch. */
export const MAX_BRANCH_PAGES = 200;

class SitemapUnavailableError extends Error {}

/**
 * Every entry, in a stable order. Throws when the API can't answer, so no partial or empty sitemap
 * is served: a crawler retries later. Not cached as one item: Next's data cache refuses items over
 * 2 MB (about 20 000 branches), after which every request would walk the API again. Each read
 * below is cached on its own by `guestRead` (one page of 1 000 branches, the pairs list).
 */
export async function sitemapEntries(): Promise<SitemapEntry[]> {
  const [pairs, branches] = await Promise.all([getSitemapPairs(), readBranches()]);
  if (pairs.status !== "found") throw new SitemapUnavailableError("category pairs");
  const categories = [...new Set(pairs.value.map((pair) => pair.categorySlug))].sort();
  const now = new Date();
  return [
    { path: "" },
    { path: "/for-business" },
    ...categories.map((slug) => ({ path: `/c/${slug}` })),
    ...pairs.value.map((pair) => ({ path: `/c/${pair.categorySlug}/${pair.localitySlug}` })),
    ...branches
      .filter((branch) => isProfileIndexable(statusOf(branch), now))
      .map((branch) => ({
        path: `/b/${branchSegment(branch.id, branch.slug)}`,
        lastModified: branch.lastUpdatedAt,
      })),
  ];
}

/** All public branches, a page of 1 000 at a time by cursor. */
async function readBranches(): Promise<SitemapBranch[]> {
  const branches: SitemapBranch[] = [];
  let cursor: string | undefined;
  for (let page = 0; page < MAX_BRANCH_PAGES; page++) {
    const answer = await guestRead<{ items?: unknown; nextCursor?: unknown }>({
      path: "/v1/sitemap/branches",
      params: { cursor },
      tags: ["sitemap"],
      isNotFoundAnAnswer: false,
    });
    if (answer.status !== "found" || !Array.isArray(answer.value.items)) {
      throw new SitemapUnavailableError("branches");
    }
    branches.push(...answer.value.items.filter(isSitemapBranch));
    const next = answer.value.nextCursor;
    if (typeof next !== "string" || next === "" || next === cursor) return branches;
    cursor = next;
  }
  console.warn("Sitemap branch list cut at its page limit", MAX_BRANCH_PAGES);
  return branches;
}

function statusOf(branch: SitemapBranch) {
  return {
    operationalStatus: branch.isPermanentlyClosed ? "PERMANENTLY_CLOSED" : "ACTIVE",
    lastUpdatedAt: branch.lastUpdatedAt,
  } as const;
}

/** Only what makes a well-formed path goes in: a uuid, a slug, a date (CS-17). */
function isSitemapBranch(value: unknown): value is SitemapBranch {
  const branch = value as Partial<SitemapBranch> | null;
  return (
    isUuid(branch?.id) &&
    isSlug(branch.slug) &&
    typeof branch.lastUpdatedAt === "string" &&
    !Number.isNaN(Date.parse(branch.lastUpdatedAt)) &&
    typeof branch.isPermanentlyClosed === "boolean"
  );
}
