import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  clearSearches,
  dropSearch,
  keepSearchProgress,
  MAX_KEPT_SEARCHES,
  searchProgress,
} from "./search-store";

// ST-035 (SRCH-06, DEC-026): how far the visitor was in a search, kept in sessionStorage so a
// reload can come back to it.

const STORAGE_KEY = "itsnearby.searchProgress";

beforeEach(() => {
  clearSearches();
  sessionStorage.clear();
});

describe("how far the visitor was is kept across a reload", () => {
  it("keeps the cards loaded and the scroll position per search", () => {
    keepSearchProgress("a", { cardCount: 40, scrollY: 2_300 });
    keepSearchProgress("b", { cardCount: 20, scrollY: 0 });

    expect(searchProgress("a")).toEqual({ cardCount: 40, scrollY: 2_300 });
    expect(searchProgress("b")).toEqual({ cardCount: 20, scrollY: 0 });
    expect(searchProgress("c")).toBeNull();
  });

  it("replaces a search's progress, and keeps the newest 5 searches", () => {
    for (let number = 1; number <= MAX_KEPT_SEARCHES; number++) {
      keepSearchProgress(`search-${number}`, { cardCount: number, scrollY: 0 });
    }

    keepSearchProgress("search-1", { cardCount: 60, scrollY: 900 });
    keepSearchProgress("search-6", { cardCount: 6, scrollY: 0 });

    expect(searchProgress("search-1")).toEqual({ cardCount: 60, scrollY: 900 });
    expect(searchProgress("search-2")).toBeNull();
    expect(JSON.parse(sessionStorage.getItem(STORAGE_KEY)!).items).toHaveLength(5);
  });

  it("keeps a position above the top as the top (Safari, while the page is pulled down)", () => {
    keepSearchProgress("a", { cardCount: 20, scrollY: -42 });

    expect(searchProgress("a")).toEqual({ cardCount: 20, scrollY: 0 });
  });

  it("goes with its search, and only with that one", () => {
    keepSearchProgress("a", { cardCount: 40, scrollY: 10 });
    keepSearchProgress("b", { cardCount: 20, scrollY: 0 });

    dropSearch({ key: "a search", progressKey: "a" });

    expect(searchProgress("a")).toBeNull();
    expect(searchProgress("b")).not.toBeNull();
  });

  it.each([
    [
      "another version",
      JSON.stringify({ version: 2, items: [{ key: "a", cardCount: 1, scrollY: 0 }] }),
    ],
    ["something that isn't JSON", "{"],
    ["JSON null", "null"],
    ["items that are not a list", JSON.stringify({ version: 1, items: "a" })],
  ])("ignores %s: the list starts at the top", (_case, stored) => {
    sessionStorage.setItem(STORAGE_KEY, stored);

    expect(searchProgress("a")).toBeNull();
  });

  it.each([
    ["no key", { cardCount: 1, scrollY: 0 }],
    ["a count that is not whole", { key: "a", cardCount: 1.5, scrollY: 0 }],
    ["a negative count", { key: "a", cardCount: -1, scrollY: 0 }],
    ["a position that is not a number", { key: "a", cardCount: 1, scrollY: "top" }],
    ["a negative position", { key: "a", cardCount: 1, scrollY: -5 }],
    ["an item that is null", null],
  ])("ignores an item with %s, and keeps the others", (_case, item) => {
    const good = { key: "b", cardCount: 20, scrollY: 300 };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ version: 1, items: [item, good] }));

    expect(searchProgress("a")).toBeNull();
    expect(searchProgress("b")).toEqual({ cardCount: 20, scrollY: 300 });
  });

  it("works for this page only when storage is blocked", () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    const blocked = new DOMException("Blocked", "SecurityError");
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw blocked;
    });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw blocked;
    });

    keepSearchProgress("a", { cardCount: 40, scrollY: 10 });

    expect(searchProgress("a")).toBeNull();
    expect(warn).toHaveBeenCalledWith("The place in the search results could not be kept", blocked);
  });
});
