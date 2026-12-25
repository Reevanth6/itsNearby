import { describe, expect, it } from "vitest";
import { searchAnswer } from "@/test/search";
import { searchPageOf } from "./search-answer";

describe("a search to rent something (ST-113, RENT-09)", () => {
  const rentalOf = (query: Record<string, unknown>) =>
    searchPageOf(searchAnswer([], { query: { ...(searchAnswer().query as object), ...query } }))
      ?.rental;
  const interpretedCategory = { id: "cat-1", name: "Self-drive rentals", confidence: 1 };

  it("says whether a home was asked for, or whose category", () => {
    expect(rentalOf({ rental: "HOME", interpretedCategory })).toEqual({ kind: "HOME" });
    expect(rentalOf({ rental: "ITEM", interpretedCategory })).toEqual({
      kind: "ITEM",
      category: "Self-drive rentals",
    });
  });

  it.each([
    [{}],
    [{ rental: null, interpretedCategory }],
    [{ rental: "BOAT", interpretedCategory }],
    [{ rental: "ITEM", interpretedCategory: null }],
    [{ rental: "ITEM", interpretedCategory: { id: "cat-1", name: "" } }],
  ])("is a search like any other for %j", (query) => {
    expect(rentalOf(query)).toBeNull();
  });
});
