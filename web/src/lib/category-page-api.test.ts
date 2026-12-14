import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { offerCard, potentialSellerCard, providerCard, searchAnswer } from "@/test/search";

// ST-042 (design §5, SCR-WC-03/04, 02 §4.2; architect review §11): the category pages' guest reads.
const guestRead = vi.hoisted(() => vi.fn());
vi.mock("@/lib/server-api", () => ({ guestRead }));

const { getCategoryBySlug, getCategoryListing, getLocalityBySlug, getSitemapPairs, pairCount } =
  await import("./category-page-api");

beforeEach(() => {
  guestRead.mockReset().mockResolvedValue({ status: "notFound" });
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

describe("a pair's count", () => {
  const items = [
    { categorySlug: "plumbing", localitySlug: "jayanagar", firstPartyCount: 7 },
    { categorySlug: "fans", localitySlug: "jayanagar", firstPartyCount: 3 },
  ];

  it("comes from the counted pairs, null for a pair not counted", async () => {
    guestRead.mockResolvedValue({ status: "found", value: { items, refreshedAt: null } });

    expect(await pairCount("plumbing", "jayanagar")).toEqual({ status: "found", value: 7 });
    expect(await pairCount("fans", "jayanagar")).toEqual({ status: "found", value: 3 });
    expect(await pairCount("plumbing", "indiranagar")).toEqual({ status: "found", value: null });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/sitemap/category-localities",
      tags: ["sitemap"],
      isNotFoundAnAnswer: false,
    });
  });

  it("is unavailable when the pairs can't be read or have another shape (CS-17)", async () => {
    guestRead.mockResolvedValue({ status: "unavailable" });
    expect(await pairCount("plumbing", "jayanagar")).toEqual({ status: "unavailable" });

    guestRead.mockResolvedValue({ status: "found", value: { items: "no" } });
    expect(await pairCount("plumbing", "jayanagar")).toEqual({ status: "unavailable" });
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

    expect(await pairCount("plumbing", "jayanagar")).toEqual({ status: "found", value: null });
  });
});

describe("the places of a category", () => {
  it("searches the city from its centre at 50 km, first-party only, first page", async () => {
    guestRead.mockResolvedValue({ status: "found", value: searchAnswer([]) });

    expect(await getCategoryListing("cat-1", "kn", { kind: "city" })).toEqual({
      status: "found",
      value: [],
    });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/search",
      params: {
        categoryId: "cat-1",
        lang: "kn",
        resultKinds: "EXACT_OFFER,PROVIDER",
        limit: "20",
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

    await getCategoryListing("cat-1", "en", { kind: "locality", localityId: "loc-1" });

    expect(guestRead.mock.calls[0][0].params).toEqual({
      categoryId: "cat-1",
      lang: "en",
      resultKinds: "EXACT_OFFER,PROVIDER",
      limit: "20",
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

    const listing = await getCategoryListing("cat-1", "en", { kind: "city" });

    expect(listing.status).toBe("found");
    const places = listing.status === "found" ? listing.value : [];
    expect(places.map((place) => [place.kind, place.title, place.contact])).toEqual([
      ["EXACT_OFFER", "Crompton ceiling fan 1200 mm", null],
      ["PROVIDER", "Sri Lakshmi Plumbing Works", null],
    ]);
  });

  it("is unavailable when the search fails or answers another shape", async () => {
    guestRead.mockResolvedValue({ status: "unavailable" });
    expect(await getCategoryListing("c", "en", { kind: "city" })).toEqual({
      status: "unavailable",
    });

    vi.spyOn(console, "warn").mockImplementation(() => undefined);
    guestRead.mockResolvedValue({ status: "found", value: { results: "no" } });
    expect(await getCategoryListing("c", "en", { kind: "city" })).toEqual({
      status: "unavailable",
    });
  });
});
