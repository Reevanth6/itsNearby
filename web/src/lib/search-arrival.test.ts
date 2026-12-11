import { beforeEach, describe, expect, it } from "vitest";
import { newHistoryEntry } from "@/test/search-results";
import {
  entryKeeping,
  isMarkedEntry,
  keepPoint,
  keepWithEntry,
  keptEntryState,
  keptPoint,
} from "./search-arrival";

// ST-035 (SRCH-06, DEC-026): what the results page keeps with a history entry: the mark of a
// search that has run, and a saved place's or a fix's point. How an arrival reads the mark is in
// `results-history.test.ts`.

beforeEach(() => newHistoryEntry());

describe("the mark of a search that has run", () => {
  it("is kept beside what the entry has, and leaves its point where it is", () => {
    keepPoint({ lat: 12.912, lon: 77.638 });
    expect(isMarkedEntry()).toBe(false);

    keepWithEntry(null, true);

    expect(isMarkedEntry()).toBe(true);
    expect(keptPoint()).toEqual({ lat: 12.912, lon: 77.638 });
    expect(window.history.state).toMatchObject({ __NA: true });
  });

  it("goes on an entry that holds nothing", () => {
    window.history.pushState(null, "", "/en/search?q=light");
    expect(isMarkedEntry()).toBe(false);

    keepWithEntry(null, true);

    expect(isMarkedEntry()).toBe(true);
  });

  it("goes with a point in one write, beside Next.js's fields (section 4b)", () => {
    keepWithEntry({ lat: 12.91234, lon: 77.63849 }, true);

    expect(window.history.state).toEqual({
      __NA: true,
      itsnearbySearched: true,
      itsnearbyOrigin: { lat: 12.912, lon: 77.638 },
    });
  });
});

describe("a point kept with a history entry (DEC-026 item 7)", () => {
  it("is kept beside what the entry has, rounded to 3 decimals, and leaves its mark", () => {
    keepWithEntry(null, true);

    keepPoint({ lat: 12.91234, lon: 77.63849 });

    expect(keptPoint()).toEqual({ lat: 12.912, lon: 77.638 });
    expect(window.history.state).toMatchObject({ __NA: true });
    expect(isMarkedEntry()).toBe(true);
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

    keepWithEntry(null, true);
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
