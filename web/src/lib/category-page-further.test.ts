import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { searchPageOf, type ResultCard } from "@/lib/search-answer";
import { expectNotFound } from "@/test/expect-not-found";
import { providerCards, searchAnswer } from "@/test/search";
import { BRAND_NAME } from "./brand";

// ST-119 slice 6 (02 §7: "Pagination uses `?page=` with canonical links"): a category's further
// pages. The first page is `category-page.test.ts`'s.
const api = vi.hoisted(() => ({
  getCategoryBySlug: vi.fn(),
  getLocalityBySlug: vi.fn(),
  getCategoryAreas: vi.fn(),
  pairCount: vi.fn(),
  getCategoryListing: vi.fn(),
}));
vi.mock("@/lib/category-page-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/category-page-api")>()),
  ...api,
}));

const { categoryPageMetadata, categoryPageOf, firstRankOf, pagePath, pageParamOf } =
  await import("./category-page");

const manyPlaces = (count: number) => searchPageOf(searchAnswer(providerCards(count)))!.cards;
/** All a category's places: `hasMore` when the search holds more than were read. */
const listed = (places: ResultCard[], hasMore = false) => ({
  status: "found",
  value: { places, hasMore, counted: { places, hasMore } },
});
const namesOf = (places: ResultCard[]) => places.map((place) => place.name);

beforeEach(() => {
  const plumbing = { id: "cat-1", slug: "plumbing", name: "Plumbing", ancestors: [] };
  const jayanagar = { id: "loc-1", name: "Jayanagar", slug: "jayanagar" };
  api.getCategoryBySlug.mockReset().mockResolvedValue({ status: "found", value: plumbing });
  api.getLocalityBySlug.mockReset().mockResolvedValue({ status: "found", value: jayanagar });
  api.getCategoryAreas.mockReset().mockResolvedValue({ status: "found", value: [] });
  api.pairCount.mockReset().mockResolvedValue({ status: "found", value: 45 });
  api.getCategoryListing.mockReset().mockResolvedValue(listed(manyPlaces(45)));
  vi.stubEnv("WEB_SITE_URL", "https://www.example.com");
});

afterEach(() => {
  vi.unstubAllEnvs();
});

describe("a category's further pages (02 §7, ST-119 slice 6)", () => {
  it("shows places 21 to 40 on page 2 of the city, and the rest on page 3", async () => {
    const places = manyPlaces(45);
    api.getCategoryListing.mockResolvedValue(listed(places, true));

    const second = await categoryPageOf("en", "plumbing", undefined, "2");
    const third = await categoryPageOf("en", "plumbing", undefined, "3");

    expect(second).toMatchObject({
      pageNumber: 2,
      hasNext: true,
      counted: { places, hasMore: true },
      firstPath: "/c/plumbing",
      path: "/c/plumbing?page=2",
      isIndexable: true,
    });
    expect(second.status === "found" && namesOf(second.places)).toEqual(
      namesOf(places.slice(20, 40)),
    );
    expect(third.status === "found" && namesOf(third.places)).toEqual(namesOf(places.slice(40)));
    expect(third).toMatchObject({ hasNext: false });
    expect(api.getCategoryListing.mock.calls.map((call) => call[3])).toEqual([2, 3]);
  });

  it("shows only the first 20 on the first page", async () => {
    const places = manyPlaces(21);
    api.getCategoryListing.mockResolvedValue(listed(places));

    const page = await categoryPageOf("en", "plumbing");

    expect(page.status === "found" && namesOf(page.places)).toEqual(namesOf(places.slice(0, 20)));
  });

  it("has them near a locality too", async () => {
    const places = manyPlaces(21);
    api.getCategoryListing.mockResolvedValue(listed(places));

    expect(await categoryPageOf("en", "plumbing", "jayanagar", "2")).toMatchObject({
      places: places.slice(20),
      path: "/c/plumbing/jayanagar?page=2",
      isIndexable: true,
    });
    expect(api.getCategoryListing.mock.calls.map((call) => call[3])).toEqual([2]);
  });

  it("takes ?page=1 for the first page, whose address has no number", async () => {
    expect(await categoryPageOf("en", "plumbing", undefined, "1")).toMatchObject({
      pageNumber: 1,
      path: "/c/plumbing",
    });
  });

  it("is not found past the last place, and for an uncounted pair", async () => {
    api.getCategoryListing.mockResolvedValue(listed(manyPlaces(20)));
    await expectNotFound(categoryPageOf("en", "plumbing", undefined, "2"));

    api.pairCount.mockResolvedValue({ status: "found", value: null });
    await expectNotFound(categoryPageOf("en", "plumbing", "jayanagar", "2"));
  });

  it.each(["", "0", "-1", "02", "2.5", "two", "2,3", "11", "99", "100"])(
    "is not found for ?page=%s, without asking the API",
    async (pageParam) => {
      await expectNotFound(categoryPageOf("en", "plumbing", undefined, pageParam));
      expect(api.getCategoryBySlug).not.toHaveBeenCalled();
    },
  );

  it("asks for page 10, the last a guest's 200 results can fill (SRCH-X4)", async () => {
    api.getCategoryListing.mockResolvedValue(listed(manyPlaces(181)));

    expect(await categoryPageOf("en", "plumbing", undefined, "10")).toMatchObject({
      pageNumber: 10,
      places: [{ name: "Place 181" }],
    });
  });

  it("keeps the page's address when the API can't answer", async () => {
    api.getCategoryListing.mockResolvedValue({ status: "unavailable" });

    expect(await categoryPageOf("en", "plumbing", undefined, "2")).toEqual({
      status: "unavailable",
      locale: "en",
      path: "/c/plumbing?page=2",
    });
  });

  it("says its number in its title and is canonical to itself (UX-WEB-01)", async () => {
    api.getCategoryListing.mockResolvedValue(listed(manyPlaces(21)));

    const metadata = categoryPageMetadata(await categoryPageOf("en", "plumbing", undefined, "2"));

    const title = "Plumbing in Bengaluru, page 2";
    expect(metadata).toMatchObject({
      title: `${title} | ${BRAND_NAME}`,
      description: `${title}: places, opening hours and prices on ${BRAND_NAME}.`,
      alternates: {
        canonical: "/en/c/plumbing?page=2",
        languages: {
          "en-IN": "/en/c/plumbing?page=2",
          "kn-IN": "/kn/c/plumbing?page=2",
          "x-default": "/en/c/plumbing?page=2",
        },
      },
      robots: { index: true, follow: true },
      openGraph: { title: "Plumbing in Bengaluru, page 2" },
    });
  });

  it("gives each page one address and its first place's rank", () => {
    expect([1, 2, 10].map((page) => pagePath("/c/plumbing", page))).toEqual([
      "/c/plumbing",
      "/c/plumbing?page=2",
      "/c/plumbing?page=10",
    ]);
    expect([1, 2, 10].map(firstRankOf)).toEqual([1, 21, 181]);
  });

  it("reads the query's page, and one given twice as no page", () => {
    expect(pageParamOf({})).toBeUndefined();
    expect(pageParamOf({ page: "2" })).toBe("2");
    expect(pageParamOf({ page: ["2", "3"] })).toBe("2,3");
  });
});
