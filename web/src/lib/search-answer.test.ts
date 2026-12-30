import { beforeEach, describe, expect, it, vi } from "vitest";
import { onUnreadable } from "@/lib/faults/unreadable";
import {
  FANS,
  offerCard,
  PLUMBING,
  potentialSellerCard,
  providerCard,
  searchAnswer,
} from "@/test/search";
import { searchPageOf } from "./search-answer";

// ST-035, CS-17: an API-20.1 answer is checked field by field before the page shows any of it.

let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

describe("an answer as 03 §4.7 says", () => {
  it("is read into the page's cards, with only what the page shows", () => {
    const page = searchPageOf(
      searchAnswer([offerCard(), providerCard(), potentialSellerCard()], { nextCursor: "next-1" }),
    );

    expect(page).toEqual({
      otherWords: null,
      placeFromQuery: null,
      didYouMean: null,
      rental: null,
      radiusKm: 5,
      radiusExpandedFromKm: null,
      nextCursor: "next-1",
      notices: [],
      cards: [
        {
          key: "EXACT_OFFER:0193c000-0000-7000-8000-000000000001",
          kind: "EXACT_OFFER",
          title: "Crompton ceiling fan 1200 mm",
          name: "Crompton ceiling fan 1200 mm",
          slug: null,
          offer: { id: "0193c000-0000-7000-8000-000000000001", slug: null },
          brand: "Crompton",
          model: "Hill Briz",
          branchId: "0193d000-0000-7000-8000-000000000001",
          distanceKm: 1.24,
          isLocationApproximate: false,
          coversYourArea: false,
          localityName: null,
          hours: null,
          categories: [FANS],
          price: {
            type: "FIXED",
            amountInr: 1899,
            maxAmountInr: null,
            unit: null,
            minHours: null,
            confirmedAt: "2026-12-09T08:00:00Z",
            freshness: "FRESH",
          },
          stock: { status: "IN_STOCK", confirmedAt: "2026-12-09T08:00:00Z", freshness: "FRESH" },
          disclaimer: null,
          isVerifiedProvider: true,
          isManaged: true,
          rental: null,
          isStay: false,
          hasPhone: true,
          rating: { average: 4.3, count: 27 },
          contact: null,
        },
        {
          key: "PROVIDER:0193d000-0000-7000-8000-000000000002",
          kind: "PROVIDER",
          title: "Sri Lakshmi Plumbing Works",
          name: "Sri Lakshmi Plumbing Works",
          slug: null,
          offer: null,
          brand: null,
          model: null,
          branchId: "0193d000-0000-7000-8000-000000000002",
          distanceKm: null,
          isLocationApproximate: false,
          coversYourArea: true,
          localityName: null,
          hours: null,
          categories: [PLUMBING],
          price: null,
          stock: null,
          disclaimer: null,
          isVerifiedProvider: false,
          isManaged: true,
          rental: null,
          isStay: false,
          hasPhone: true,
          rating: null,
          contact: null,
        },
        {
          key: "POTENTIAL_SELLER:0193d000-0000-7000-8000-000000000003",
          kind: "POTENTIAL_SELLER",
          title: "Ganesh Electricals",
          name: "Ganesh Electricals",
          slug: null,
          offer: null,
          brand: null,
          model: null,
          branchId: "0193d000-0000-7000-8000-000000000003",
          distanceKm: 0.85,
          isLocationApproximate: false,
          coversYourArea: false,
          localityName: null,
          hours: null,
          categories: [FANS],
          price: null,
          stock: null,
          disclaimer: "Product availability not confirmed",
          isVerifiedProvider: false,
          isManaged: false,
          rental: null,
          isStay: false,
          hasPhone: true,
          rating: null,
          contact: null,
        },
      ],
    });
    expect(warn).not.toHaveBeenCalled();
  });

  it("reads a place taken from the query, a suggestion and a widened radius", () => {
    const answer = searchAnswer([], {
      query: {
        interpretedLocation: { localityId: "loc-1", name: "Whitefield", source: "QUERY_TEXT" },
        didYouMean: { kind: "CATEGORY", id: PLUMBING.id, name: "Plumbing", confidence: 0.42 },
      },
      location: { radiusKm: 20, radiusExpandedFromKm: 5, autoExpanded: true, radiusMode: "AUTO" },
      notices: ["RADIUS_EXPANDED", "OUTSIDE_COVERAGE"],
    });

    expect(searchPageOf(answer)).toMatchObject({
      placeFromQuery: "Whitefield",
      didYouMean: { kind: "CATEGORY", id: PLUMBING.id, name: "Plumbing" },
      radiusKm: 20,
      radiusExpandedFromKm: 5,
      notices: ["RADIUS_EXPANDED", "OUTSIDE_COVERAGE"],
      cards: [],
    });
  });

  it("reads the other words the results are for, beside the typed ones (DEC-110)", () => {
    const otherWordsOf = (query: Record<string, unknown>) =>
      searchPageOf(searchAnswer([], { query }))?.otherWords;

    expect(otherWordsOf({ raw: "carpentar", searchedFor: "carpenter" })).toEqual({
      typed: "carpentar",
      shown: "carpenter",
    });
    expect(otherWordsOf({ raw: "carpenter" })).toBeNull();
    expect(otherWordsOf({ raw: "carpenter", searchedFor: 7 })).toBeNull();
    expect(otherWordsOf({ searchedFor: "carpenter" })).toBeNull();
  });

  it("reads a quote, which has no amount, and a price whose freshness has passed", () => {
    const quote = offerCard({ price: { type: "QUOTE", confirmedAt: null, freshness: "STALE" } });

    expect(searchPageOf(searchAnswer([quote]))?.cards[0].price).toEqual({
      type: "QUOTE",
      confirmedAt: null,
      freshness: "STALE",
    });
  });

  it("reads a range's top, the provider's unit and the minimum hours (ST-060 §13.6)", () => {
    const range = offerCard({
      price: {
        type: "STARTING_AT",
        amount: 299,
        maxAmount: 999,
        unit: "month",
        freshness: "AGING",
      },
    });
    const hourly = offerCard({
      price: { type: "HOURLY", amount: 400, minHours: 2, freshness: "FRESH" },
    });

    expect(searchPageOf(searchAnswer([range, hourly]))?.cards.map((card) => card.price)).toEqual([
      {
        type: "STARTING_AT",
        amountInr: 299,
        maxAmountInr: 999,
        unit: "month",
        minHours: null,
        confirmedAt: null,
        freshness: "AGING",
      },
      {
        type: "HOURLY",
        amountInr: 400,
        maxAmountInr: null,
        unit: null,
        minHours: 2,
        confirmedAt: null,
        freshness: "FRESH",
      },
    ]);
  });

  it("shows no figure for a quote, whatever amount came with it (01 §5.2)", () => {
    const quote = offerCard({ price: { type: "QUOTE", amount: 1899, freshness: "FRESH" } });

    expect(searchPageOf(searchAnswer([quote]))?.cards[0].price).toEqual({
      type: "QUOTE",
      confirmedAt: null,
      freshness: "FRESH",
    });
  });

  it("doesn't refuse an answer for a radius mode it has no use for", () => {
    const location = { radiusKm: 5, radiusExpandedFromKm: null, radiusMode: "NEW_MODE" };

    expect(searchPageOf(searchAnswer([], { location }))).not.toBeNull();
  });

  it("leaves out a notice it has no words for, as the API may add one", () => {
    const page = searchPageOf(searchAnswer([], { notices: ["RADIUS_EXPANDED", "NEW_NOTICE", 7] }));

    expect(page?.notices).toEqual(["RADIUS_EXPANDED"]);
    expect(warn).not.toHaveBeenCalled();
  });

  it("is an empty page when the API found nothing", () => {
    expect(searchPageOf(searchAnswer([]))?.cards).toEqual([]);
  });
});

describe("an answer of another shape is refused, naming the field (CS-17)", () => {
  const validLocation = { radiusKm: 5, radiusExpandedFromKm: null, radiusMode: "AUTO" };
  const validQuery = { interpretedLocation: null, didYouMean: null };

  it.each([
    ["not an object", null, "body"],
    ["a list", [], "body"],
    ["results that are not a list", searchAnswer([], { results: {} }), "results"],
    ["a cursor that is not text", searchAnswer([], { nextCursor: 7 }), "nextCursor"],
    ["no cursor field", searchAnswer([], { nextCursor: undefined }), "nextCursor"],
    ["notices that are not a list", searchAnswer([], { notices: "none" }), "notices"],
    ["no location", searchAnswer([], { location: null }), "location.radiusKm"],
    [
      "a radius that is not a number",
      searchAnswer([], { location: { ...validLocation, radiusKm: "5" } }),
      "location.radiusKm",
    ],
    [
      "a radius that is not finite",
      searchAnswer([], { location: { ...validLocation, radiusKm: Number.POSITIVE_INFINITY } }),
      "location.radiusKm",
    ],
    [
      "a negative starting radius",
      searchAnswer([], { location: { ...validLocation, radiusExpandedFromKm: -5 } }),
      "location.radiusExpandedFromKm",
    ],
    ["no query", searchAnswer([], { query: "fan" }), "query"],
    [
      "a place without a name",
      searchAnswer([], { query: { ...validQuery, interpretedLocation: { localityId: "loc-1" } } }),
      "query.interpretedLocation",
    ],
    [
      "a suggestion of an unknown kind",
      searchAnswer([], {
        query: { ...validQuery, didYouMean: { kind: "BRAND", id: "b-1", name: "Philips" } },
      }),
      "query.didYouMean",
    ],
    [
      "a suggestion without an id",
      searchAnswer([], { query: { ...validQuery, didYouMean: { kind: "LOCATION", name: "HSR" } } }),
      "query.didYouMean",
    ],
    [
      "a suggestion that is not an object",
      searchAnswer([], { query: { ...validQuery, didYouMean: "HSR" } }),
      "query.didYouMean",
    ],
  ])("%s", (_case, body, field) => {
    expect(searchPageOf(body)).toBeNull();
    expect(warn).toHaveBeenCalledWith("Search answered an unexpected shape", field);
  });
});

describe("one odd card is left out, and the rest are shown", () => {
  it.each([
    ["not an object", "card"],
    ["an unknown result kind", offerCard({ resultKind: "SPONSORED" })],
    ["an offer without a title", offerCard({ title: undefined })],
    ["an offer with an empty title", offerCard({ title: "" })],
    ["an offer without its id", offerCard({ offerId: undefined })],
    ["a provider without a name", providerCard({ name: null })],
    ["a card without a branch", offerCard({ branchId: 7 })],
    ["a distance that is not a number", offerCard({ distanceKm: "near" })],
    ["a negative distance", offerCard({ distanceKm: -1 })],
    ["a distance that is not finite", offerCard({ distanceKm: Number.NaN })],
    ["a coverage flag that is not a boolean", providerCard({ coversYourArea: "yes" })],
    ["an approximate flag that is not a boolean", offerCard({ isLocationApproximate: "yes" })],
    ["categories that are not a list", offerCard({ categories: null })],
    ["a category without a name", offerCard({ categories: [{ id: FANS.id }] })],
    ["a category that is not an object", offerCard({ categories: ["Fans"] })],
    ["a price that is not an object", offerCard({ price: 1899 })],
    ["a price without a type", offerCard({ price: { amount: 1899, freshness: "FRESH" } })],
    ["a price of an unknown type", offerCard({ price: { type: "FREE", freshness: "FRESH" } })],
    [
      "an amount that is not a number",
      offerCard({ price: { type: "FIXED", amount: "1899", freshness: "FRESH" } }),
    ],
    [
      "a fixed price without an amount (01 §5.2)",
      offerCard({ price: { type: "FIXED", freshness: "FRESH" } }),
    ],
    [
      "an hourly price whose amount is null",
      offerCard({ price: { type: "HOURLY", amount: null, freshness: "FRESH" } }),
    ],
    ["a negative amount", offerCard({ price: { type: "FIXED", amount: -1, freshness: "FRESH" } })],
    [
      "a range's top that is not a number",
      offerCard({ price: { type: "STARTING_AT", amount: 1, maxAmount: "9", freshness: "FRESH" } }),
    ],
    [
      "a unit that is not text",
      offerCard({ price: { type: "FIXED", amount: 1, unit: 7, freshness: "FRESH" } }),
    ],
    [
      "minimum hours below none",
      offerCard({ price: { type: "HOURLY", amount: 1, minHours: -1, freshness: "FRESH" } }),
    ],
    [
      "a price with unknown freshness",
      offerCard({ price: { type: "FIXED", amount: 10, freshness: "NEW" } }),
    ],
    [
      "a price confirmed at something that isn't text",
      offerCard({ price: { type: "FIXED", amount: 10, confirmedAt: 7, freshness: "FRESH" } }),
    ],
    ["an unknown location type", offerCard({ locationType: "MOBILE_VAN" })],
    ["no location type", offerCard({ locationType: undefined })],
    ["stock of an unknown status", offerCard({ stock: { status: "MAYBE", freshness: "FRESH" } })],
    ["stock with unknown freshness", offerCard({ stock: { status: "IN_STOCK", freshness: 1 } })],
    [
      "stock confirmed at something that isn't text",
      offerCard({ stock: { status: "IN_STOCK", confirmedAt: {}, freshness: "FRESH" } }),
    ],
    ["stock that is not an object", offerCard({ stock: "IN_STOCK" })],
    ["a rating without a platform rating", offerCard({ rating: {} })],
    ["a rating above 5", offerCard({ rating: { platform: { avg: 5.1, count: 3 } } })],
    ["a rating that is not a number", offerCard({ rating: { platform: { avg: "4", count: 3 } } })],
    ["a rating from no reviews", offerCard({ rating: { platform: { avg: 4, count: 0 } } })],
    ["a rating from 2.5 reviews", offerCard({ rating: { platform: { avg: 4, count: 2.5 } } })],
    ["no verified flag", offerCard({ isVerifiedProvider: undefined })],
    ["an unknown management status", offerCard({ managementStatus: "ABANDONED" })],
  ])("%s", (_case, oddCard) => {
    const page = searchPageOf(searchAnswer([oddCard as Record<string, unknown>, providerCard()]));

    expect(page?.cards.map((card) => card.title)).toEqual(["Sri Lakshmi Plumbing Works"]);
    expect(warn).toHaveBeenCalledWith("Search results left out: unexpected shape", 1);
  });

  it("refuses an answer whose every card was left out: it is not 'no results'", () => {
    const page = searchPageOf(searchAnswer([offerCard({ title: 1 }), providerCard({ name: 2 })]));

    expect(page).toBeNull();
    expect(warn).toHaveBeenCalledWith("Search results left out: unexpected shape", 2);
  });
});

describe("a service-area provider never shows a distance (LOC-05.1)", () => {
  it("drops a distance the API should not have sent", () => {
    const provider = providerCard({ distanceKm: 0.4 });

    const heard = vi.fn();
    onUnreadable(heard);
    const card = searchPageOf(searchAnswer([provider]))?.cards[0];
    onUnreadable(null);

    expect(heard).toHaveBeenCalledWith("search");
    expect(card).toMatchObject({ distanceKm: null, coversYourArea: true });
    expect(warn).toHaveBeenCalledWith(
      "A service-area provider's card carried a distance; it is not shown",
    );
  });

  it("says no distance is approximate when it shows none", () => {
    const provider = providerCard({ distanceKm: 0.4, isLocationApproximate: true });

    expect(searchPageOf(searchAnswer([provider]))?.cards[0].isLocationApproximate).toBe(false);
  });

  it("keeps the distance to a hybrid provider's shop", () => {
    const hybrid = providerCard({ locationType: "HYBRID", distanceKm: 0.4 });

    expect(searchPageOf(searchAnswer([hybrid]))?.cards[0].distanceKm).toBe(0.4);
    expect(warn).not.toHaveBeenCalled();
  });
});

describe("a potential seller never shows offer details (SRCH-05.1)", () => {
  it("drops a price, stock, brand and model the API should not have sent", () => {
    const { price, stock } = offerCard() as { price: unknown; stock: unknown };
    const seller = potentialSellerCard({ price, stock, brand: "Crompton", model: "Hill Briz" });

    const heard = vi.fn();
    onUnreadable(heard);
    const card = searchPageOf(searchAnswer([seller]))?.cards[0];
    onUnreadable(null);

    expect(heard).toHaveBeenCalledExactlyOnceWith("search");
    expect(card).toMatchObject({ price: null, stock: null, brand: null, model: null });
    expect(card?.disclaimer).toBe("Product availability not confirmed");
    expect(warn).toHaveBeenCalledWith(
      "A potential seller's card carried offer details; they are not shown",
    );
  });

  it.each([
    ["a price", { price: { type: "QUOTE", freshness: "FRESH" } }],
    ["stock", { stock: { status: "IN_STOCK", freshness: "FRESH" } }],
    ["a model", { model: "Hill Briz" }],
    ["a brand", { brand: "Crompton" }],
  ])("warns for %s alone", (_detail, extra) => {
    searchPageOf(searchAnswer([potentialSellerCard(extra)]));

    expect(warn).toHaveBeenCalledTimes(1);
  });
});
