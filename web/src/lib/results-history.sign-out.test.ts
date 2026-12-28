import { beforeEach, describe, expect, it, vi } from "vitest";
import { dropState, freshHistoryEntry, goBack, HOME, WORK } from "@/test/search-results";
import {
  entryOf,
  entrySnapshot,
  pushSearch,
  restoreEntryState,
  subscribeToEntry,
} from "./results-history";
import { forgetKeptPoints, keptPoint } from "./search-arrival";

// LOC-01.8, DEC-101: the points that a tab's searches kept, once their person signed out. What
// makes one unreadable has its own tests (`search-arrival.test.ts`).

beforeEach(() => {
  sessionStorage.clear();
  freshHistoryEntry();
});

describe("a sign-out", () => {
  it("takes the point of the entry on screen, tells the page, and nothing puts it back", () => {
    pushSearch("q=light", HOME);
    const known = entryOf(entrySnapshot());
    expect(known.point).toEqual(HOME);
    const told = vi.fn();
    const stop = subscribeToEntry(told);

    forgetKeptPoints();
    restoreEntryState(known);

    expect(told).toHaveBeenCalled();
    expect(entryOf(entrySnapshot()).point).toBeNull();
    expect(keptPoint()).toBeNull();
    expect(window.location.search).toBe("?q=light");
    stop();
  });

  it("takes the point of the entry Back came to, also when Next.js drops its state", async () => {
    pushSearch("q=light", HOME);
    pushSearch("q=fan", null);
    await goBack();
    dropState();

    forgetKeptPoints();
    restoreEntryState(null);

    expect(keptPoint()).toBeNull();
  });

  it("leaves nothing for Back", async () => {
    pushSearch("q=light", HOME);
    pushSearch("q=fan", WORK);
    forgetKeptPoints();

    await goBack();

    expect(entryOf(entrySnapshot()).point).toBeNull();
  });
});
