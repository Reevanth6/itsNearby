import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  offerCard,
  potentialSellerCard,
  providerCard,
  providerCards,
  searchAnswer,
} from "@/test/search";

// ST-042 (design §5, SCR-WC-03/04, 02 §4.2; architect review §11): the category pages' guest reads.
const { guestRead, guestReadPages } = vi.hoisted(() => ({
  guestRead: vi.fn(),
  guestReadPages: vi.fn(),
}));
vi.mock("@/lib/server-api", () => ({ guestRead, guestReadPages }));

const {
  getCategoryAreas,
  getCategoryBySlug,
  getCategoryListing,
  getLocalityBySlug,
  getSitemapPairs,
  pairCount,
} = await import("./category-page-api");

beforeEach(() => {
  guestRead.mockReset().mockResolvedValue({ status: "notFound" });
  guestReadPages.mockReset();
});

afterEach(() => {
  vi.unstubAllEnvs();
});

describe("the category and the locality by slug", () => {
  it("read API-20.6/20.7 in the page language, tagged for the taxonomy", async () => {
    expect(await getCategoryBySlug("plumbing", "kn")).toEqual({ status: "notFound" });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/categories/by-slug/plumbing",
      params: { lang: "kn" },
      tags: ["taxonomy"],
      isNotFoundAnAnswer: true,
    });

    await getLocalityBySlug("jayanagar", "en");
    expect(guestRead).toHaveBeenLastCalledWith({
      path: "/v1/localities/by-slug/jayanagar",
      params: { lang: "en" },
      tags: ["taxonomy"],
      isNotFoundAnAnswer: true,
    });
  });
});

describe("a category's areas (DEC-043)", () => {
  const areas = [
    { localitySlug: "jayanagar", localityName: "ಜಯನಗರ", firstPartyCount: 9 },
    { localitySlug: "koramangala", localityName: "Koramangala", firstPartyCount: 4 },
  ];

  it("read the category's counted areas in the page language, in the API's order", async () => {
    guestRead.mockResolvedValue({ status: "found", value: { items: areas, refreshedAt: null } });

    expect(await getCategoryAreas("plumbing", "kn")).toEqual({ status: "found", value: areas });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/sitemap/category-localities/plumbing",
      params: { lang: "kn" },
      tags: ["sitemap"],
      isNotFoundAnAnswer: true,
    });
  });

  it("leave out an area of another shape (CS-17)", async () => {
    const odd = [
      null,
      ...areas,
      { localitySlug: "Jayanagar", localityName: "Jayanagar", firstPartyCount: 3 },
      { localitySlug: "hsr", localityName: " ", firstPartyCount: 3 },
      { localitySlug: "btm", localityName: 7, firstPartyCount: 3 },
      { localitySlug: "hal", localityName: "HAL", firstPartyCount: 3.5 },
    ];
    guestRead.mockResolvedValue({ status: "found", value: { items: odd } });

    expect(await getCategoryAreas("plumbing", "en")).toEqual({ status: "found", value: areas });
  });

  it("are not found for a category the API doesn't show, else unavailable", async () => {
    expect(await getCategoryAreas("plumbing", "en")).toEqual({ status: "notFound" });

    guestRead.mockResolvedValue({ status: "unavailable" });
    expect(await getCategoryAreas("plumbing", "en")).toEqual({ status: "unavailable" });

    guestRead.mockResolvedValue({ status: "found", value: { items: "no" } });
    expect(await getCategoryAreas("plumbing", "en")).toEqual({ status: "unavailable" });
  });
});

describe("a pair's count", () => {
  const items = [
    { categorySlug: "plumbing", localitySlug: "jayanagar", firstPartyCount: 7 },
    { categorySlug: "fans", localitySlug: "jayanagar", firstPartyCount: 3 },
  ];

  it("comes from its category's areas, null for an area not counted", async () => {
    const areas = [{ localitySlug: "jayanagar", localityName: "Jayanagar", firstPartyCount: 7 }];
    guestRead.mockResolvedValue({ status: "found", value: { items: areas } });

    expect(await pairCount("plumbing", "jayanagar", "kn")).toEqual({ status: "found", value: 7 });
    expect(await pairCount("plumbing", "indiranagar", "kn")).toEqual({
      status: "found",
      value: null,
    });
    // The same answer as the city page of that language (architect §16).
    expect(guestRead).toHaveBeenCalledWith(
      expect.objectContaining({
        path: "/v1/sitemap/category-localities/plumbing",
        params: { lang: "kn" },
      }),
    );
  });

  it("is null for a category gone since the page read it", async () => {
    expect(await pairCount("plumbing", "jayanagar", "en")).toEqual({
      status: "found",
      value: null,
    });
  });

  it("is unavailable when the areas can't be read or have another shape (CS-17)", async () => {
    guestRead.mockResolvedValue({ status: "unavailable" });
    expect(await pairCount("plumbing", "jayanagar", "en")).toEqual({ status: "unavailable" });

    guestRead.mockResolvedValue({ status: "found", value: { items: "no" } });
    expect(await pairCount("plumbing", "jayanagar", "en")).toEqual({ status: "unavailable" });
  });

  it("lists the counted pairs, leaving out an item of another shape", async () => {
    const odd = [
      ...items,
      { categorySlug: "Plumbing", localitySlug: "jayanagar", firstPartyCount: 3 },
      { categorySlug: "plumbing", localitySlug: 7, firstPartyCount: 3 },
      { categorySlug: "plumbing", localitySlug: "hsr", firstPartyCount: 3.5 },
    ];
    guestRead.mockResolvedValue({ status: "found", value: { items: odd } });

    expect(await getSitemapPairs()).toEqual({ status: "found", value: items });
  });

  it("skips odd items and takes a count only when it is a number", async () => {
    const odd = [
      null,
      { categorySlug: "plumbing", localitySlug: "jayanagar", firstPartyCount: "7" },
    ];
    guestRead.mockResolvedValue({ status: "found", value: { items: odd } });

    expect(await getSitemapPairs()).toEqual({ status: "found", value: [] });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/sitemap/category-localities",
      tags: ["sitemap"],
      isNotFoundAnAnswer: false,
    });
  });

  it("are unavailable when the list can't be read or has another shape (CS-17)", async () => {
    guestRead.mockResolvedValue({ status: "unavailable" });
    expect(await getSitemapPairs()).toEqual({ status: "unavailable" });

    guestRead.mockResolvedValue({ status: "found", value: { items: "no" } });
    expect(await getSitemapPairs()).toEqual({ status: "unavailable" });
  });
});

describe("the places of a category", () => {
  const city = { kind: "city" } as const;
  const answered = (value: unknown) => ({ status: "found", value });

  it("searches the city from its centre at 50 km, first-party only", async () => {
    guestRead.mockResolvedValue({ status: "found", value: searchAnswer([]) });

    expect(await getCategoryListing("cat-1", "kn", city, 1)).toEqual({
      status: "found",
      value: { places: [], hasMore: false, counted: { places: [], hasMore: false } },
    });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/search",
      params: {
        categoryId: "cat-1",
        lang: "kn",
        resultKinds: "EXACT_OFFER,PROVIDER",
        limit: "50",
        lat: "12.9716",
        lon: "77.5946",
        radiusKm: "50",
      },
      tags: ["category-listing"],
      isNotFoundAnAnswer: false,
    });
  });

  it("searches a pair from its locality", async () => {
    guestRead.mockResolvedValue({ status: "found", value: searchAnswer([]) });

    await getCategoryListing("cat-1", "en", { kind: "locality", localityId: "loc-1" }, 1);

    expect(guestRead.mock.calls[0][0].params).toEqual({
      categoryId: "cat-1",
      lang: "en",
      resultKinds: "EXACT_OFFER,PROVIDER",
      limit: "50",
      localityId: "loc-1",
    });
  });

  it("lists each branch once, without potential sellers or contacts", async () => {
    const signedIn = { contactAccess: "SIGN_IN_REQUIRED" };
    const answer = searchAnswer([
      offerCard(signedIn),
      offerCard({ offerId: "0193c000-0000-7000-8000-000000000009" }),
      potentialSellerCard(),
      providerCard(signedIn),
    ]);
    guestRead.mockResolvedValue({ status: "found", value: answer });

    const listing = await getCategoryListing("cat-1", "en", city, 1);

    expect(listing.status).toBe("found");
    const places = listing.status === "found" ? listing.value.places : [];
    expect(places.map((place) => [place.kind, place.title, place.contact])).toEqual([
      ["EXACT_OFFER", "Crompton ceiling fan 1200 mm", null],
      ["PROVIDER", "Sri Lakshmi Plumbing Works", null],
    ]);
  });

  it("is unavailable when the search fails or answers another shape", async () => {
    guestRead.mockResolvedValue({ status: "unavailable" });
    expect(await getCategoryListing("c", "en", city, 1)).toEqual({ status: "unavailable" });

    vi.spyOn(console, "warn").mockImplementation(() => undefined);
    guestRead.mockResolvedValue({ status: "found", value: { results: "no" } });
    expect(await getCategoryListing("c", "en", city, 1)).toEqual({ status: "unavailable" });
  });

  it("asks once for the first page when one answer fills it (ST-119 slice 6)", async () => {
    guestRead.mockResolvedValue(answered(searchAnswer(providerCards(21), { nextCursor: "c-1" })));

    const listing = await getCategoryListing("cat-1", "en", city, 1);

    expect(listing).toMatchObject({ status: "found", value: { hasMore: true } });
    expect(listing.status === "found" && listing.value.places).toHaveLength(21);
    expect(guestReadPages).not.toHaveBeenCalled();
  });

  it("reads on for the first page when one answer holds 20 places or fewer", async () => {
    guestRead.mockResolvedValue(answered(searchAnswer(providerCards(20), { nextCursor: "c-1" })));
    guestReadPages.mockResolvedValue(
      answered([
        searchAnswer(providerCards(20), { nextCursor: "c-1" }),
        searchAnswer(providerCards(5, 20)),
      ]),
    );

    const listing = await getCategoryListing("cat-1", "en", city, 1);

    // The branch at the end of the first answer comes again in the second: it is one place.
    expect(listing).toMatchObject({ status: "found", value: { hasMore: false } });
    expect(listing.status === "found" && listing.value.places.map((place) => place.name)).toEqual(
      Array.from({ length: 24 }, (_, index) => `Place ${index + 1}`),
    );
    // All that was read, as the first page shows more than its first answer.
    expect(listing.status === "found" && listing.value.counted.places).toHaveLength(24);
  });

  it("reads the search's 4 answers at once for a further page, a guest's 200 results", async () => {
    guestReadPages.mockResolvedValue(
      answered(
        [1, 51, 101, 151].map((from) => searchAnswer(providerCards(50, from), { nextCursor: "c" })),
      ),
    );

    const listing = await getCategoryListing("cat-1", "en", city, 2);

    expect(listing).toMatchObject({ status: "found", value: { hasMore: true } });
    expect(listing.status === "found" && listing.value.places).toHaveLength(200);
    // The first page's 50, so that every page says the same count.
    expect(listing.status === "found" && listing.value.counted).toMatchObject({ hasMore: true });
    expect(listing.status === "found" && listing.value.counted.places).toHaveLength(50);
    expect(guestRead).not.toHaveBeenCalled();
    const [search, nextCursorOf, maxPages] = guestReadPages.mock.calls[0];
    expect(search).toMatchObject({ path: "/v1/search", params: { limit: "50" } });
    expect(maxPages).toBe(4);
    const cursors = [{ nextCursor: "c-1" }, { nextCursor: null }, { nextCursor: 7 }, {}, null];
    expect(cursors.map(nextCursorOf)).toEqual(["c-1", null, null, null, null]);
  });

  it("is unavailable when a further answer fails or has another shape", async () => {
    guestReadPages.mockResolvedValue({ status: "unavailable" });
    expect(await getCategoryListing("c", "en", city, 2)).toEqual({ status: "unavailable" });

    vi.spyOn(console, "warn").mockImplementation(() => undefined);
    guestReadPages.mockResolvedValue(
      answered([searchAnswer(providerCards(50)), { results: "no" }]),
    );
    expect(await getCategoryListing("c", "en", city, 2)).toEqual({ status: "unavailable" });
  });
});
