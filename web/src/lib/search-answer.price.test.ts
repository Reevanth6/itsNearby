import { describe, expect, it } from "vitest";
import { offerCard, searchAnswer } from "@/test/search";
import { searchPageOf } from "./search-answer";

describe("a card's price (01 §5.2)", () => {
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
});
