import { beforeEach, describe, expect, it } from "vitest";
import { newHistoryEntry } from "@/test/search-results";
import {
  arriveAtSearch,
  entryKeeping,
  keepPoint,
  keptEntryState,
  keptPoint,
} from "./search-arrival";

// ST-035 (SRCH-06, DEC-026): a search is restored only when the visitor returns to its history
// entry; anything else is a new search, which asks again and starts at the top.

/** Goes back or forward, and waits until the browser is there. */
function traverse(steps: number): Promise<void> {
  return new Promise((resolve) => {
    window.addEventListener("popstate", () => resolve(), { once: true });
    window.history.go(steps);
  });
}

beforeEach(() => newHistoryEntry());

describe("how the visitor arrived at a search", () => {
  it("a new entry is a new search: a submit, a link, a typed address", () => {
    expect(arriveAtSearch()).toBe("new");
  });

  it("the same entry again is a return: a reload, a second mount, trying again", () => {
    arriveAtSearch();

    expect(arriveAtSearch()).toBe("return");
  });

  it("back from another page is a return (AC-SRCH-06)", async () => {
    arriveAtSearch();
    newHistoryEntry("/en/categories");

    await traverse(-1);

    expect(arriveAtSearch()).toBe("return");
  });

  it("a search submitted after going back to the home page is new", async () => {
    newHistoryEntry("/en");
    newHistoryEntry("/en/search?q=fan");
    arriveAtSearch();
    await traverse(-1);

    newHistoryEntry("/en/search?q=fan");

    expect(arriveAtSearch()).toBe("new");
  });

  it("forward to a search that was left is a return", async () => {
    arriveAtSearch();
    newHistoryEntry("/en/search?q=light");
    arriveAtSearch();
    await traverse(-1);
    await traverse(1);

    expect(arriveAtSearch()).toBe("return");
  });

  it("leaves a point kept with the entry where it is (DEC-026 item 7)", () => {
    keepPoint({ lat: 12.912, lon: 77.638 });

    arriveAtSearch();

    expect(keptPoint()).toEqual({ lat: 12.912, lon: 77.638 });
  });

  it("keeps the fields Next.js has in the entry, and works without any", () => {
    arriveAtSearch();
    expect(window.history.state).toMatchObject({ __NA: true });

    window.history.pushState(null, "", "/en/search?q=light");
    expect(arriveAtSearch()).toBe("new");
    expect(arriveAtSearch()).toBe("return");
  });
});

describe("a point kept with a history entry (DEC-026 item 7)", () => {
  it("is kept beside what the entry has, rounded to 3 decimals", () => {
    arriveAtSearch();

    keepPoint({ lat: 12.91234, lon: 77.63849 });

    expect(keptPoint()).toEqual({ lat: 12.912, lon: 77.638 });
    expect(window.history.state).toMatchObject({ __NA: true });
    expect(arriveAtSearch()).toBe("return");
  });

  it.each([
    ["nothing", null],
    ["not an object", "itsnearbyOrigin"],
    ["no point", { itsnearbyOrigin: null }],
    ["half a point", { itsnearbyOrigin: { lat: 12.9 } }],
    ["text for numbers", { itsnearbyOrigin: { lat: "12.9", lon: "77.6" } }],
    ["not a number", { itsnearbyOrigin: { lat: Number.NaN, lon: 77.6 } }],
    ["a latitude off the Earth", { itsnearbyOrigin: { lat: 91, lon: 77.6 } }],
    ["a longitude off the Earth", { itsnearbyOrigin: { lat: 12.9, lon: -181 } }],
  ])("is none when the entry holds %s", (_case, state) => {
    window.history.replaceState(state, "");

    expect(keptPoint()).toBeNull();
    expect(keptEntryState()).toEqual({});
  });

  it("goes with its entry's mark to a corrected URL; an entry with neither takes nothing", () => {
    expect(keptEntryState()).toEqual({});

    arriveAtSearch();
    keepPoint({ lat: 12.912, lon: 77.638 });

    expect(keptEntryState()).toEqual({
      itsnearbySearched: true,
      itsnearbyOrigin: { lat: 12.912, lon: 77.638 },
    });
  });

  it("is what a new entry starts with, or nothing", () => {
    expect(entryKeeping(null)).toBeNull();
    expect(entryKeeping({ lat: 12.91234, lon: 77.63849 })).toEqual({
      itsnearbyOrigin: { lat: 12.912, lon: 77.638 },
    });
  });
});
