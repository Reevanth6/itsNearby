import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { apiOffer, apiOffers } from "@/test/public-offers";
import { offersPageOf, publicOffersOf, readMoreOffers } from "./public-offers";

// ST-066 design §3 (API-21.1's preview, API-21.2): every answer checked before it is drawn.

beforeEach(() => {
  vi.spyOn(console, "warn").mockImplementation(() => undefined);
});
afterEach(() => {
  vi.unstubAllGlobals();
});

describe("the offers of an answer", () => {
  it("keeps what a card shows, and nothing else of the answer", () => {
    expect(publicOffersOf([apiOffer({ validUntil: "2026-12-31T18:29:59Z", sku: "S-1" })])).toEqual([
      {
        id: "offer-1",
        slug: null,
        title: "Ceiling fan",
        brand: "Crompton",
        model: "Hill Briz",
        price: {
          type: "FIXED",
          amountInr: 2499,
          maxAmountInr: null,
          unit: null,
          minHours: null,
          confirmedAt: "2026-12-13T08:00:00Z",
          freshness: "FRESH",
        },
        stock: { status: "IN_STOCK", confirmedAt: "2026-12-13T08:00:00Z", freshness: "FRESH" },
        validUntil: "2026-12-31T18:29:59Z",
        availability: null,
        stay: null,
      },
    ]);
  });

  it("an offer with only a title and a quote has nothing more, and no number (CAT-02.1)", () => {
    const quote = { type: "QUOTE", amount: 999, freshness: "STALE" };
    const bare = { id: "o", title: "Wiring", price: quote };
    expect(publicOffersOf([bare])).toEqual([
      {
        id: "o",
        slug: null,
        title: "Wiring",
        brand: null,
        model: null,
        price: { type: "QUOTE", confirmedAt: null, freshness: "STALE" },
        stock: null,
        validUntil: null,
        availability: null,
        stay: null,
      },
    ]);
  });

  it.each([
    ["not an object", "fan"],
    ["null", null],
    ["no id", apiOffer({ id: undefined })],
    ["an empty title", apiOffer({ title: "" })],
    ["no price", apiOffer({ price: undefined })],
    ["a price without its amount", apiOffer({ price: { type: "FIXED", freshness: "FRESH" } })],
  ])("leaves out one of another shape: %s", (_name, wrong) => {
    expect(publicOffersOf([wrong, apiOffer()]).map((offer) => offer.id)).toEqual(["offer-1"]);
    expect(console.warn).toHaveBeenCalledWith("Offers left out: unexpected shape", 1);
  });

  it.each([
    ["ceiling-fan", "ceiling-fan"],
    ["../admin", null],
    ["Fan", null],
    [7, null],
  ])("takes a slug only as the API writes them: %j", (slug, kept) => {
    expect(publicOffersOf([apiOffer({ slug })])[0].slug).toBe(kept);
  });

  it("a stock of another shape is no stock", () => {
    expect(publicOffersOf([apiOffer({ stock: { status: "MANY" } })])[0].stock).toBeNull();
  });

  it.each(["soon", 7, ""])("an end that isn't a moment is no end: %j", (validUntil) => {
    expect(publicOffersOf([apiOffer({ validUntil })])[0].validUntil).toBeNull();
  });

  it.each([undefined, null, {}, "offers"])("none for what isn't a list: %j", (value) => {
    expect(publicOffersOf(value)).toEqual([]);
  });
});

describe("a page of the list", () => {
  it("has its offers and the next cursor, or none at the end", () => {
    const page = offersPageOf({ items: apiOffers(2), nextCursor: "c-2" });
    expect(page?.offers).toHaveLength(2);
    expect(page?.nextCursor).toBe("c-2");
    expect(offersPageOf({ items: [], nextCursor: null })).toEqual({ offers: [], nextCursor: null });
  });

  it.each([null, "x", {}, { items: "x" }, { items: [{ id: "broken" }], nextCursor: "c" }])(
    "is null for another shape: %j",
    (body) => {
      expect(offersPageOf(body)).toBeNull();
    },
  );
});

describe("the next page, read by the browser", () => {
  const answer = (status: number, body: unknown) =>
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify(body), { status })),
    );
  const read = (signal = new AbortController().signal) =>
    readMoreOffers("b/1", "kn", "c=2", signal);

  it("asks for 20 after the cursor, in the page's language, with no token", async () => {
    answer(200, { items: apiOffers(1), nextCursor: null });
    expect((await read())?.offers).toHaveLength(1);
    const [url, init] = vi.mocked(fetch).mock.calls[0];
    const asked = new URL(url as string);
    expect(asked.pathname).toBe("/v1/branches/b%2F1/offers");
    expect(Object.fromEntries(asked.searchParams)).toEqual({
      lang: "kn",
      limit: "20",
      cursor: "c=2",
    });
    expect(init).not.toHaveProperty("headers");
  });

  it.each([429, 500])("is null on a %i", async (status) => {
    answer(status, {});
    expect(await read()).toBeNull();
  });

  it("is null when the API can't be reached", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("offline")));
    expect(await read()).toBeNull();
  });
});
