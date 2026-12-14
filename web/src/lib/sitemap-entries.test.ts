import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// ST-042 (design §7, DEC-035, DEC-036, UX-WEB-02): which pages the sitemap lists.
const guestRead = vi.hoisted(() => vi.fn());
vi.mock("@/lib/server-api", () => ({ guestRead }));
const cacheOptions = vi.hoisted(() => ({ keys: [] as unknown[], options: {} as unknown }));
vi.mock("next/cache", () => ({
  unstable_cache: (read: () => unknown, keys: unknown[], options: unknown) => {
    cacheOptions.keys = keys;
    cacheOptions.options = options;
    return read;
  },
}));

const { MAX_BRANCH_PAGES, sitemapEntries } = await import("./sitemap-entries");

const NOW = new Date("2026-12-14T08:00:00Z");
const id = (n: number) => `0193d000-0000-7000-8000-${String(n).padStart(12, "0")}`;
const branch = (n: number, overrides: Record<string, unknown> = {}) => ({
  id: id(n),
  slug: `shop-${n}`,
  lastUpdatedAt: "2026-12-01T10:00:00Z",
  isPermanentlyClosed: false,
  ...overrides,
});
const pairs = [
  { categorySlug: "plumbing", localitySlug: "jayanagar", firstPartyCount: 5 },
  { categorySlug: "fans", localitySlug: "jayanagar", firstPartyCount: 3 },
  { categorySlug: "plumbing", localitySlug: "indiranagar", firstPartyCount: 4 },
];

/** The API as the reads see it: the pairs, and the branch pages by cursor. */
function scriptApi(branchPages: Record<string, { items: unknown; nextCursor: unknown }>) {
  guestRead.mockImplementation(async ({ path, params }) => {
    if (path === "/v1/sitemap/category-localities") {
      return { status: "found", value: { items: pairs, refreshedAt: null } };
    }
    const page = branchPages[params?.cursor ?? ""];
    return page ? { status: "found", value: page } : { status: "unavailable" };
  });
}

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(NOW);
  guestRead.mockReset();
});

afterEach(() => {
  vi.useRealTimers();
});

describe("the sitemap's pages", () => {
  it("lists the home, the counted categories' city pages, the pairs and the branches", async () => {
    scriptApi({
      "": { items: [branch(1)], nextCursor: "c1" },
      c1: { items: [branch(2, { lastUpdatedAt: "2026-12-02T10:00:00Z" })], nextCursor: null },
    });

    expect(await sitemapEntries()).toEqual([
      { path: "" },
      { path: "/c/fans" },
      { path: "/c/plumbing" },
      { path: "/c/plumbing/jayanagar" },
      { path: "/c/fans/jayanagar" },
      { path: "/c/plumbing/indiranagar" },
      { path: `/b/shop-1-${id(1)}`, lastModified: "2026-12-01T10:00:00Z" },
      { path: `/b/shop-2-${id(2)}`, lastModified: "2026-12-02T10:00:00Z" },
    ]);
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/sitemap/branches",
      params: { cursor: "c1" },
      tags: ["sitemap"],
      isNotFoundAnAnswer: false,
    });
    expect(cacheOptions).toEqual({
      keys: ["sitemap-entries"],
      options: { revalidate: 3600, tags: ["sitemap"] },
    });
  });

  it("keeps a closed branch only within its 90 days (DEC-036)", async () => {
    scriptApi({
      "": {
        items: [
          branch(1, { isPermanentlyClosed: true, lastUpdatedAt: "2026-11-01T10:00:00Z" }),
          branch(2, { isPermanentlyClosed: true, lastUpdatedAt: "2026-08-01T10:00:00Z" }),
        ],
        nextCursor: null,
      },
    });

    const paths = (await sitemapEntries()).map((entry) => entry.path);

    expect(paths).toContain(`/b/shop-1-${id(1)}`);
    expect(paths).not.toContain(`/b/shop-2-${id(2)}`);
  });

  it("leaves out a branch it can't make a path or a date for (CS-17)", async () => {
    scriptApi({
      "": {
        items: [
          null,
          branch(1, { id: "not-a-uuid" }),
          branch(2, { slug: "Bad Slug" }),
          branch(3, { lastUpdatedAt: "yesterday" }),
          branch(4, { lastUpdatedAt: 7 }),
          branch(5, { isPermanentlyClosed: "no" }),
          branch(6),
        ],
        nextCursor: "",
      },
    });

    const branches = (await sitemapEntries()).filter((entry) => entry.path.startsWith("/b/"));

    expect(branches).toEqual([
      { path: `/b/shop-6-${id(6)}`, lastModified: branch(6).lastUpdatedAt },
    ]);
  });

  it("stops at a cursor that repeats, and at its page limit", async () => {
    scriptApi({
      "": { items: [branch(1)], nextCursor: "c1" },
      c1: { items: [], nextCursor: "c1" },
    });
    expect((await sitemapEntries()).at(-1)).toMatchObject({ path: `/b/shop-1-${id(1)}` });
    const branchReads = guestRead.mock.calls.filter(
      ([read]) => read.path === "/v1/sitemap/branches",
    );
    expect(branchReads).toHaveLength(2);

    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);
    let page = 0;
    guestRead.mockImplementation(async ({ path }) =>
      path === "/v1/sitemap/branches"
        ? { status: "found", value: { items: [], nextCursor: `c${++page}` } }
        : { status: "found", value: { items: [] } },
    );
    await sitemapEntries();
    expect(page).toBe(MAX_BRANCH_PAGES);
    expect(warn).toHaveBeenCalledWith(
      "Sitemap branch list cut at its page limit",
      MAX_BRANCH_PAGES,
    );
  });

  it("fails rather than list a partial sitemap", async () => {
    scriptApi({ "": { items: [branch(1)], nextCursor: "c1" } });
    await expect(sitemapEntries()).rejects.toThrow("branches");

    scriptApi({ "": { items: "no", nextCursor: null } });
    await expect(sitemapEntries()).rejects.toThrow("branches");

    guestRead.mockImplementation(async ({ path }) =>
      path === "/v1/sitemap/branches"
        ? { status: "found", value: { items: [], nextCursor: null } }
        : { status: "unavailable" },
    );
    await expect(sitemapEntries()).rejects.toThrow("category pairs");
  });
});
