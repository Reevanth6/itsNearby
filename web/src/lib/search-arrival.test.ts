import { beforeEach, describe, expect, it, vi } from "vitest";
import { newHistoryEntry } from "@/test/search-results";
import {
  entryKeeping,
  isMarkedEntry,
  keepMark,
  keepPoint,
  keepWithEntry,
  keptEntryState,
  keptPoint,
} from "./search-arrival";

// ST-035 (SRCH-06, DEC-026): what the results page keeps with a history entry: the mark of a
// search that has run, and a saved place's or a fix's point. How an arrival reads the mark is in
// `results-history.arrival.test.ts`.

beforeEach(() => {
  sessionStorage.clear();
  newHistoryEntry();
});

describe("the mark of a search that has run", () => {
  it("is kept beside what the entry has, and leaves its point where it is", () => {
    keepPoint({ lat: 12.912, lon: 77.638 });
    expect(isMarkedEntry()).toBe(false);

    keepMark();

    expect(isMarkedEntry()).toBe(true);
    expect(keptPoint()).toEqual({ lat: 12.912, lon: 77.638 });
    expect(window.history.state).toMatchObject({ __NA: true });
  });

  it("goes on an entry that holds nothing", () => {
    window.history.pushState(null, "", "/en/search?q=light");
    expect(isMarkedEntry()).toBe(false);

    keepMark();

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
    keepMark();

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

    keepMark();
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

// LOC-01.8: Back can't be taken from a browser's next user, but the last one's places can.
describe("a point kept before a sign-out", () => {
  const point = { lat: 12.912, lon: 77.638 };
  /** The module as a page loads it: what it remembers by itself is gone, the tab's storage isn't. */
  async function loaded() {
    vi.resetModules();
    return import("./search-arrival");
  }

  it("is read no more, after a reload too, and one kept since is", async () => {
    const page = await loaded();
    page.keepPoint(point);
    const before: unknown = window.history.state;

    page.forgetKeptPoints();
    expect(page.keptPoint()).toBeNull();
    expect(page.keptEntryState()).toEqual({});
    page.keepPoint(point);
    expect(page.keptPoint()).toEqual(point);
    const since: unknown = window.history.state;

    const reloaded = await loaded();
    expect(reloaded.keptPoint()).toEqual(point);
    window.history.replaceState(before, "");
    expect(reloaded.keptPoint()).toBeNull();
    reloaded.forgetKeptPoints();
    window.history.replaceState(since, "");
    expect(reloaded.keptPoint()).toBeNull();
  });

  it("isn't read where the tab's storage is blocked, while the page lives", async () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("blocked");
    });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("blocked");
    });
    const page = await loaded();
    page.keepPoint(point);
    expect(page.keptPoint()).toEqual(point);

    page.forgetKeptPoints();

    expect(page.keptPoint()).toBeNull();
  });

  it("isn't misread when the storage holds something else", async () => {
    sessionStorage.setItem("itsnearby.signOuts", "many");
    const page = await loaded();

    page.keepPoint(point);

    expect(page.keptPoint()).toEqual(point);
  });
});
