import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CategoryDetail } from "@/lib/api";
import { searchPageOf, type ResultCard } from "@/lib/search-answer";
import { expectNotFound } from "@/test/expect-not-found";
import { offerCard, providerCard, providerCards, searchAnswer } from "@/test/search";
import { BRAND_NAME } from "./brand";

// ST-042 (design §5, SCR-WC-03/04, 02 §4.2, UX-WEB-01; architect review §11): the category pages.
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

const {
  CITY_PAGE_AREA_LIMIT,
  categoryPageMetadata,
  categoryPageOf,
  categoryPageTitle,
  itemListJsonLd,
  placesSummary,
} = await import("./category-page");

const plumbing: CategoryDetail = {
  id: "cat-1",
  slug: "plumbing",
  name: "Plumbing",
  description: null,
  kind: "SERVICE",
  cluster: null,
  parentId: null,
  ancestors: [],
  attributes: [],
};
const jayanagar = { id: "loc-1", name: "Jayanagar", slug: "jayanagar" };
const NOW = Date.parse("2026-12-14T08:00:00Z");
const areas = [
  { localitySlug: "jayanagar", localityName: "Jayanagar", firstPartyCount: 9 },
  { localitySlug: "koramangala", localityName: "Koramangala", firstPartyCount: 4 },
];

function cardsOf(...cards: Record<string, unknown>[]): ResultCard[] {
  return searchPageOf(searchAnswer(cards))!.cards;
}
const three = cardsOf(
  providerCard(),
  providerCard({ branchId: "0193d000-0000-7000-8000-000000000012" }),
  providerCard({ branchId: "0193d000-0000-7000-8000-000000000013" }),
);

/** All a category's places: `hasMore` when the search holds more than were read. */
const listed = (places: ResultCard[], hasMore = false) => ({
  status: "found",
  value: { places, hasMore, counted: { places, hasMore } },
});

beforeEach(() => {
  api.getCategoryBySlug.mockReset().mockResolvedValue({ status: "found", value: plumbing });
  api.getLocalityBySlug.mockReset().mockResolvedValue({ status: "found", value: jayanagar });
  api.getCategoryAreas.mockReset().mockResolvedValue({ status: "found", value: areas });
  api.pairCount.mockReset().mockResolvedValue({ status: "found", value: 5 });
  api.getCategoryListing.mockReset().mockResolvedValue(listed(three));
  vi.stubEnv("WEB_SITE_URL", "https://www.example.com");
});

afterEach(() => {
  vi.unstubAllEnvs();
});

describe("the city page", () => {
  it("lists the category's places across the city, indexed from 3 places", async () => {
    const page = await categoryPageOf("kn", "plumbing");

    expect(page).toEqual({
      status: "found",
      locale: "kn",
      category: plumbing,
      locality: null,
      places: three,
      hasNext: false,
      counted: { places: three, hasMore: false },
      pageNumber: 1,
      areas,
      isIndexable: true,
      firstPath: "/c/plumbing",
      path: "/c/plumbing",
    });
    expect(api.getCategoryBySlug).toHaveBeenCalledWith("plumbing", "kn");
    expect(api.getCategoryListing).toHaveBeenCalledWith("cat-1", "kn", { kind: "city" }, 1);
    expect(api.getCategoryAreas).toHaveBeenCalledWith("plumbing", "kn");
    expect(api.getLocalityBySlug).not.toHaveBeenCalled();
    expect(api.pairCount).not.toHaveBeenCalled();
  });

  it("is noindex,follow with fewer than 3 places and no area (02 §4.2)", async () => {
    api.getCategoryListing.mockResolvedValue(listed(three.slice(0, 2)));
    api.getCategoryAreas.mockResolvedValue({ status: "found", value: [] });

    expect(await categoryPageOf("en", "plumbing")).toMatchObject({ isIndexable: false });
  });

  it("is indexed with an area under 3 places, as the sitemap lists it (DEC-043)", async () => {
    api.getCategoryListing.mockResolvedValue(listed(three.slice(0, 2)));
    api.getCategoryAreas.mockResolvedValue({ status: "found", value: areas.slice(0, 1) });

    expect(await categoryPageOf("en", "plumbing")).toMatchObject({ isIndexable: true });
  });

  it(`lists at most ${CITY_PAGE_AREA_LIMIT} areas, busiest first (the API's order)`, async () => {
    const many = Array.from({ length: CITY_PAGE_AREA_LIMIT + 1 }, (_, index) => ({
      localitySlug: `area-${index}`,
      localityName: `Area ${index}`,
      firstPartyCount: 100 - index,
    }));
    api.getCategoryAreas.mockResolvedValue({ status: "found", value: many });

    const page = await categoryPageOf("en", "plumbing");

    expect(page).toMatchObject({ areas: many.slice(0, CITY_PAGE_AREA_LIMIT) });
  });

  it.each([{ status: "unavailable" }, { status: "notFound" }])(
    "still shows its places without areas when they can't be read ($status)",
    async (lookup) => {
      api.getCategoryAreas.mockResolvedValue(lookup);

      expect(await categoryPageOf("en", "plumbing")).toMatchObject({
        status: "found",
        places: three,
        areas: [],
        isIndexable: true,
      });
    },
  );
});

describe("the pair page", () => {
  it("searches from the locality when the pair is counted, and is indexed", async () => {
    const page = await categoryPageOf("en", "plumbing", "jayanagar");

    expect(page).toMatchObject({
      status: "found",
      locality: jayanagar,
      places: three,
      areas: [],
      isIndexable: true,
      path: "/c/plumbing/jayanagar",
    });
    expect(api.pairCount).toHaveBeenCalledWith("plumbing", "jayanagar", "en");
    expect(api.getCategoryAreas).not.toHaveBeenCalled();
    const fromJayanagar = { kind: "locality", localityId: "loc-1" };
    expect(api.getCategoryListing).toHaveBeenCalledWith("cat-1", "en", fromJayanagar, 1);
  });

  it("isn't indexed when a counted pair's page shows under 3 places (02 §4.2)", async () => {
    api.getCategoryListing.mockResolvedValue(listed(three.slice(0, 2)));

    expect(await categoryPageOf("en", "plumbing", "jayanagar")).toMatchObject({
      places: three.slice(0, 2),
      isIndexable: false,
    });
  });

  it("runs no search for an uncounted pair: empty and noindex (architect §11)", async () => {
    api.pairCount.mockResolvedValue({ status: "found", value: null });

    expect(await categoryPageOf("en", "plumbing", "jayanagar")).toMatchObject({
      places: [],
      areas: [],
      isIndexable: false,
    });
    expect(api.getCategoryListing).not.toHaveBeenCalled();
  });
});

describe("what isn't a page", () => {
  it.each([
    ["a locale that isn't served", "fr", "plumbing", undefined],
    ["a category segment that isn't a slug", "en", "Plumbing", undefined],
    ["a locality segment that isn't a slug", "en", "plumbing", "Jaya nagar"],
  ])("is not found for %s, without asking the API", async (_label, locale, category, locality) => {
    await expectNotFound(categoryPageOf(locale, category, locality));
    expect(api.getCategoryBySlug).not.toHaveBeenCalled();
  });

  it("is not found for a category or a locality the API doesn't show", async () => {
    api.getCategoryBySlug.mockResolvedValueOnce({ status: "notFound" });
    await expectNotFound(categoryPageOf("en", "plumbing"));

    api.getLocalityBySlug.mockResolvedValueOnce({ status: "notFound" });
    await expectNotFound(categoryPageOf("en", "plumbing", "jayanagar"));
  });
});

describe("when the API can't answer", () => {
  const unavailable = { status: "unavailable" };

  it.each([
    ["the category", () => api.getCategoryBySlug.mockResolvedValue(unavailable), undefined],
    ["the locality", () => api.getLocalityBySlug.mockResolvedValue(unavailable), "jayanagar"],
    ["the pairs", () => api.pairCount.mockResolvedValue(unavailable), "jayanagar"],
    ["the city's places", () => api.getCategoryListing.mockResolvedValue(unavailable), undefined],
    ["the pair's places", () => api.getCategoryListing.mockResolvedValue(unavailable), "jayanagar"],
  ])("says so when %s can't be read", async (_label, fail, locality) => {
    fail();

    const page = await categoryPageOf("en", "plumbing", locality);

    expect(page).toEqual({
      status: "unavailable",
      locale: "en",
      path: locality ? "/c/plumbing/jayanagar" : "/c/plumbing",
    });
    expect(categoryPageMetadata(page)).toEqual({ robots: { index: false, follow: true } });
  });
});

describe("titles and metadata (UX-WEB-01)", () => {
  it("titles the city and the pair page in each language", () => {
    expect(categoryPageTitle("en", plumbing, null)).toBe("Plumbing in Bengaluru");
    expect(categoryPageTitle("en", plumbing, jayanagar)).toBe("Plumbing near Jayanagar, Bengaluru");
    expect(categoryPageTitle("kn", { name: "ಪ್ಲಂಬಿಂಗ್" }, { name: "ಜಯನಗರ" })).toBe(
      "ಬೆಂಗಳೂರಿನ ಜಯನಗರ ಬಳಿ ಪ್ಲಂಬಿಂಗ್",
    );
  });

  it("gives title, description, canonical, hreflang and robots", async () => {
    const metadata = categoryPageMetadata(await categoryPageOf("en", "plumbing", "jayanagar"));

    expect(metadata).toMatchObject({
      title: `Plumbing near Jayanagar, Bengaluru | ${BRAND_NAME}`,
      description:
        "Plumbing near Jayanagar, Bengaluru: places, opening hours and prices " +
        `on ${BRAND_NAME}.`,
      alternates: {
        canonical: "/en/c/plumbing/jayanagar",
        languages: {
          "en-IN": "/en/c/plumbing/jayanagar",
          "kn-IN": "/kn/c/plumbing/jayanagar",
          "x-default": "/en/c/plumbing/jayanagar",
        },
      },
      robots: { index: true, follow: true },
      openGraph: {
        title: "Plumbing near Jayanagar, Bengaluru",
        locale: "en_IN",
        images: [{ url: "/brand/share-card.png" }],
      },
    });
    expect(metadata.metadataBase?.toString()).toBe("https://www.example.com/");

    api.pairCount.mockResolvedValue({ status: "found", value: null });
    const empty = categoryPageMetadata(await categoryPageOf("kn", "plumbing", "jayanagar"));
    expect(empty).toMatchObject({
      robots: { index: false, follow: true },
      openGraph: { locale: "kn_IN" },
    });
  });
});

describe("the places' summary", () => {
  const confirmed = (at: string) => ({
    type: "FIXED",
    amount: 100,
    currency: "INR",
    confirmedAt: at,
    freshness: "FRESH",
  });

  it("counts the places and says when the newest price or stock was confirmed", () => {
    const places = cardsOf(
      offerCard({ price: confirmed("2026-12-10T08:00:00Z"), stock: undefined }),
      offerCard({
        branchId: "0193d000-0000-7000-8000-000000000012",
        price: undefined,
        stock: { status: "IN_STOCK", confirmedAt: "2026-12-12T08:00:00Z", freshness: "FRESH" },
      }),
      providerCard(),
    );

    expect(placesSummary("en", { places, hasMore: false }, NOW)).toBe(
      "3 places · updated 2 days ago",
    );
    expect(placesSummary("en", { places: places.slice(0, 1), hasMore: false }, NOW)).toBe(
      "1 place · updated 4 days ago",
    );
  });

  it("counts alone when nothing has a date, and says nothing without places", () => {
    const summaryOf = (locale: "en" | "kn", places: ResultCard[]) =>
      placesSummary(locale, { places, hasMore: false }, NOW);
    expect(summaryOf("en", three)).toBe("3 places");
    expect(summaryOf("kn", three.slice(0, 1))).toBe("1 ಸ್ಥಳ");
    const undated = cardsOf(
      offerCard({ price: { type: "QUOTE", freshness: "STALE" }, stock: undefined }),
    );
    expect(summaryOf("en", undated)).toMatch(/^1 place$/);
    expect(summaryOf("en", [])).toBeNull();
  });

  it('says "50+ places" when the search holds more than were read', () => {
    const dated = cardsOf(offerCard({ price: confirmed("2026-12-10T08:00:00Z") }));

    expect(placesSummary("en", { places: cardsOf(...providerCards(50)), hasMore: true }, NOW)).toBe(
      "50+ places",
    );
    expect(placesSummary("en", { places: cardsOf(...providerCards(47)), hasMore: true }, NOW)).toBe(
      "40+ places",
    );
    expect(placesSummary("en", { places: dated, hasMore: true }, NOW)).toBe(
      "1+ places · updated 4 days ago",
    );
  });
});

describe("the ItemList (02 §4.2)", () => {
  it("lists each place by its profile URL and name, in order, with no location", () => {
    const places = cardsOf(
      providerCard({ slug: "ravi-plumbing" }),
      offerCard({ name: "Sharma Hardware" }),
    );

    const list = itemListJsonLd("kn", "Plumbing in Bengaluru", places, 1);

    expect(list).toEqual({
      "@context": "https://schema.org",
      "@type": "ItemList",
      name: "Plumbing in Bengaluru",
      itemListElement: [
        {
          "@type": "ListItem",
          position: 1,
          name: "Sri Lakshmi Plumbing Works",
          url: "https://www.example.com/kn/b/ravi-plumbing-0193d000-0000-7000-8000-000000000002",
        },
        {
          "@type": "ListItem",
          position: 2,
          name: "Sharma Hardware",
          url: "https://www.example.com/kn/b/0193d000-0000-7000-8000-000000000001",
        },
      ],
    });
    expect(JSON.stringify(list)).not.toMatch(/lat|lon|distance|geo/i);
  });

  it("goes on numbering on a further page", () => {
    const list = itemListJsonLd("en", "Plumbing in Bengaluru", cardsOf(...providerCards(2)), 21);

    expect(list).toMatchObject({ itemListElement: [{ position: 21 }, { position: 22 }] });
  });
});
