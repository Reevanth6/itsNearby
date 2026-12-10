import { beforeEach, describe, expect, it, vi } from "vitest";
import { offerCard, providerCard, searchAnswer } from "@/test/search";
import { searchPageOf, type SearchPage } from "./search-answer";
import {
  appendPage,
  awaitSignIn,
  clearSearches,
  dropSearch,
  dropSearchProgress,
  keepSearch,
  keepSearchProgress,
  MAX_KEPT_SEARCHES,
  progressKeyOf,
  resumeAfterSignIn,
  SEARCH_KEPT_MS,
  searchKeyOf,
  searchProgress,
  storedSearch,
} from "./search-store";

// ST-035 (SRCH-06, DEC-026): what the tab keeps of its searches, and when it lets go.

const NOW = Date.parse("2026-12-10T12:00:00Z");
const STORAGE_KEY = "itsnearby.searchProgress";

const offerNumbered = (number: number) =>
  offerCard({ offerId: `offer-${number}`, title: `Fan ${number}` });

function pageOf(cards: Record<string, unknown>[], nextCursor: string | null = null): SearchPage {
  return searchPageOf(searchAnswer(cards, { nextCursor }))!;
}

const titlesOf = (key: string) => storedSearch(key, NOW)?.cards.map((card) => card.title);

beforeEach(() => {
  clearSearches();
  sessionStorage.clear();
});

describe("one key per search and asker", () => {
  const search = { locale: "en", query: "q=fan", origin: { lat: 12.935, lon: 77.624 } } as const;
  const guestKey = searchKeyOf({ ...search, userId: null });

  it.each([
    ["another language", { ...search, locale: "kn" as const, userId: null }],
    ["another search", { ...search, query: "q=fan&r=10", userId: null }],
    ["another origin", { ...search, origin: { lat: 12.972, lon: 77.595 }, userId: null }],
    ["no origin", { ...search, origin: null, userId: null }],
    ["a signed-in user", { ...search, userId: "user-1" }],
  ])("%s has another key", (_case, parts) => {
    expect(searchKeyOf(parts)).not.toBe(guestKey);
  });

  it("two users have different keys: one can replace the other with no guest between", () => {
    expect(searchKeyOf({ ...search, userId: "user-1" })).not.toBe(
      searchKeyOf({ ...search, userId: "user-2" }),
    );
  });

  it("the same search by the same asker has the same key", () => {
    expect(searchKeyOf({ ...search, origin: { lat: 12.935, lon: 77.624 }, userId: null })).toBe(
      guestKey,
    );
  });

  it("the progress key has neither the origin sent nor the user's id (LOC-01.7)", () => {
    const key = progressKeyOf({ locale: "en", query: "q=fan", userId: "user-1" });

    expect(key).toBe('["en","q=fan","user"]');
    expect(progressKeyOf({ locale: "en", query: "q=fan", userId: null })).toBe(
      '["en","q=fan","guest"]',
    );
  });
});

describe("a search's pages are kept for 30 minutes", () => {
  it("keeps the first page's header and cards", () => {
    const kept = keepSearch("a", pageOf([offerNumbered(1)], "cursor-2"), NOW);

    expect(kept).toMatchObject({ radiusKm: 5, nextCursor: "cursor-2", answeredAt: NOW });
    expect(storedSearch("a", NOW + SEARCH_KEPT_MS - 1)).toBe(kept);
  });

  it("lets go after 30 minutes: its cursor has expired (07 SR-5)", () => {
    keepSearch("a", pageOf([offerNumbered(1)]), NOW);

    expect(storedSearch("a", NOW + SEARCH_KEPT_MS)).toBeNull();
    expect(storedSearch("a", NOW)).toBeNull(); // gone, not only hidden
  });

  it("doesn't trust an entry from the future, when the clock was set back", () => {
    keepSearch("a", pageOf([offerNumbered(1)]), NOW);

    expect(storedSearch("a", NOW - 1)).toBeNull();
  });

  it("knows nothing of a search it never kept", () => {
    expect(storedSearch("never", NOW)).toBeNull();
  });

  it("keeps the newest 5 searches", () => {
    for (let number = 1; number <= MAX_KEPT_SEARCHES + 1; number++) {
      keepSearch(`search-${number}`, pageOf([offerNumbered(number)]), NOW);
    }

    expect(storedSearch("search-1", NOW)).toBeNull();
    expect(titlesOf("search-2")).toEqual(["Fan 2"]);
    expect(titlesOf("search-6")).toEqual(["Fan 6"]);
  });

  it("a search kept again becomes the newest, and replaces its older pages", () => {
    keepSearch("search-1", pageOf([offerNumbered(1)]), NOW);
    for (let number = 2; number <= MAX_KEPT_SEARCHES; number++) {
      keepSearch(`search-${number}`, pageOf([offerNumbered(number)]), NOW);
    }

    keepSearch("search-1", pageOf([offerNumbered(10)]), NOW);
    keepSearch("search-6", pageOf([offerNumbered(6)]), NOW);

    expect(titlesOf("search-1")).toEqual(["Fan 10"]);
    expect(storedSearch("search-2", NOW)).toBeNull();
  });

  it("drops a search on request", () => {
    keepSearch("a", pageOf([offerNumbered(1)]), NOW);

    dropSearch("a");

    expect(storedSearch("a", NOW)).toBeNull();
  });
});

describe("the next page", () => {
  it("is added after the cards already there, and moves the cursor on", () => {
    keepSearch("a", pageOf([offerNumbered(1), offerNumbered(2)], "cursor-2"), NOW);

    const next = appendPage("a", "cursor-2", pageOf([offerNumbered(3)], "cursor-3"));

    expect(next?.nextCursor).toBe("cursor-3");
    expect(titlesOf("a")).toEqual(["Fan 1", "Fan 2", "Fan 3"]);
  });

  it("is refused when the search no longer expects that cursor (two requests at once)", () => {
    keepSearch("a", pageOf([offerNumbered(1)], "cursor-2"), NOW);
    appendPage("a", "cursor-2", pageOf([offerNumbered(2)], "cursor-3"));

    const again = appendPage("a", "cursor-2", pageOf([offerNumbered(2)], "cursor-3"));

    expect(again).toBeNull();
    expect(titlesOf("a")).toEqual(["Fan 1", "Fan 2"]);
  });

  it("is refused for a search that is no longer kept", () => {
    expect(appendPage("gone", "cursor-2", pageOf([offerNumbered(2)]))).toBeNull();
  });

  it("shows a document once when it moved across the cursor (07 SR-5)", () => {
    keepSearch("a", pageOf([offerNumbered(1), providerCard()], "cursor-2"), NOW);

    appendPage("a", "cursor-2", pageOf([providerCard(), offerNumbered(1), offerNumbered(3)]));

    expect(titlesOf("a")).toEqual(["Fan 1", "Sri Lakshmi Plumbing Works", "Fan 3"]);
  });

  it("moves the cursor on even when the page added nothing new", () => {
    keepSearch("a", pageOf([offerNumbered(1)], "cursor-2"), NOW);

    const next = appendPage("a", "cursor-2", pageOf([offerNumbered(1)], "cursor-3"));

    expect(next).toMatchObject({ nextCursor: "cursor-3" });
    expect(titlesOf("a")).toEqual(["Fan 1"]);
  });

  it("drops a repeat inside one page too", () => {
    keepSearch("a", pageOf([offerNumbered(1), offerNumbered(1)]), NOW);

    expect(titlesOf("a")).toEqual(["Fan 1"]);
  });

  it("keeps an offer and its branch's own card apart: they are different results", () => {
    const branchId = "branch-1";
    const offer = offerCard({ offerId: branchId, branchId });
    const branch = providerCard({ branchId });

    keepSearch("a", pageOf([offer, branch]), NOW);

    expect(storedSearch("a", NOW)?.cards).toHaveLength(2);
  });
});

describe("sign-in at the guest's 200 results (SRCH-X4, SCR-MC-05)", () => {
  const search = { locale: "en", query: "q=fan", origin: { lat: 12.935, lon: 77.624 } } as const;
  const asGuest = { ...search, userId: null };
  const asUser = { ...search, userId: "user-1" };
  const guestKey = searchKeyOf(asGuest);
  const userKey = searchKeyOf(asUser);

  it("hands the guest's pages to the user's key, so the list continues", () => {
    const kept = keepSearch(guestKey, pageOf([offerNumbered(1)], "cursor-11"), NOW);
    awaitSignIn(guestKey);

    const resumed = resumeAfterSignIn(asUser, NOW + 60_000);

    expect(resumed).toBe(kept);
    expect(storedSearch(userKey, NOW + 60_000)).toBe(kept);
    expect(storedSearch(guestKey, NOW + 60_000)).toBeNull();
  });

  it("resumes once", () => {
    keepSearch(guestKey, pageOf([offerNumbered(1)]), NOW);
    awaitSignIn(guestKey);
    resumeAfterSignIn(asUser, NOW);
    keepSearch(guestKey, pageOf([offerNumbered(2)]), NOW);

    expect(resumeAfterSignIn(asUser, NOW)).toBeNull();
    expect(titlesOf(guestKey)).toEqual(["Fan 2"]);
  });

  it("never hands the waiting search's cards to another search", () => {
    keepSearch(guestKey, pageOf([offerNumbered(1)]), NOW);
    awaitSignIn(guestKey);

    const other = resumeAfterSignIn({ ...asUser, query: "q=light" }, NOW);

    expect(other).toBeNull();
    expect(titlesOf(guestKey)).toEqual(["Fan 1"]);
    // The first search still waits, for when the visitor goes back to it signed in.
    expect(resumeAfterSignIn(asUser, NOW)).not.toBeNull();
  });

  it("goes on waiting when the visitor comes back without signing in", () => {
    const kept = keepSearch(guestKey, pageOf([offerNumbered(1)]), NOW);
    awaitSignIn(guestKey);

    expect(resumeAfterSignIn(asGuest, NOW)).toBeNull();
    expect(storedSearch(guestKey, NOW)).toBe(kept);
    expect(resumeAfterSignIn(asUser, NOW)).toBe(kept);
  });

  it("resumes nothing when no search waits", () => {
    keepSearch(guestKey, pageOf([offerNumbered(1)]), NOW);

    expect(resumeAfterSignIn(asUser, NOW)).toBeNull();
    expect(storedSearch(guestKey, NOW)).not.toBeNull();
  });

  it("resumes nothing when sign-in took over 30 minutes", () => {
    keepSearch(guestKey, pageOf([offerNumbered(1)]), NOW);
    awaitSignIn(guestKey);

    expect(resumeAfterSignIn(asUser, NOW + SEARCH_KEPT_MS)).toBeNull();
    expect(storedSearch(userKey, NOW + SEARCH_KEPT_MS)).toBeNull();
  });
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

  it("drops one search's progress on request", () => {
    keepSearchProgress("a", { cardCount: 40, scrollY: 10 });
    keepSearchProgress("b", { cardCount: 20, scrollY: 0 });

    dropSearchProgress("a");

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

describe("sign-out or another user: nothing of the previous asker stays", () => {
  it("empties the pages", () => {
    keepSearch("a", pageOf([offerNumbered(1)]), NOW);

    clearSearches();

    expect(storedSearch("a", NOW)).toBeNull();
  });

  it("empties the progress and forgets the search waiting for sign-in", () => {
    const search = { locale: "en", query: "q=fan", origin: null } as const;
    const guestKey = searchKeyOf({ ...search, userId: null });
    keepSearchProgress("a", { cardCount: 40, scrollY: 10 });
    awaitSignIn(guestKey);

    clearSearches();
    keepSearch(guestKey, pageOf([offerNumbered(1)]), NOW);

    expect(searchProgress("a")).toBeNull();
    // Nothing waits any more, though the same search is kept again.
    expect(resumeAfterSignIn({ ...search, userId: "user-1" }, NOW)).toBeNull();
  });
});
