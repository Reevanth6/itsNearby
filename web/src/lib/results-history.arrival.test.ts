import { beforeEach, describe, expect, it, vi } from "vitest";
import { freshHistoryEntry, goBack, HOME, newHistoryEntry } from "@/test/search-results";
import {
  arriveAtSearch,
  entryOf,
  entrySnapshot,
  pushSearch,
  restoreEntryState,
  searchAgain,
  subscribeToEntry,
  urlShown,
} from "./results-history";
import { isMarkedEntry, keepPoint, keptPoint } from "./search-arrival";

// ST-035 (SRCH-06, DEC-026): how the visitor arrived at a search, from the mark kept with its
// history entry, and the mark Next.js drops after a reload (design note, section 4b).

/** Goes back or forward, and waits until the browser is there. */
function traverse(steps: number): Promise<void> {
  return new Promise((resolve) => {
    window.addEventListener("popstate", () => resolve(), { once: true });
    window.history.go(steps);
  });
}

/** As Next.js writes an entry after it had to ask the server for the page: its own fields only. */
const dropState = () => window.history.replaceState({ __NA: true }, "");

beforeEach(freshHistoryEntry);

// SRCH-06: a search is restored only when the visitor returns to its history entry; anything else
// is a new search, which asks again and starts at the top.
describe("how the visitor arrived at a search", () => {
  it("a new entry is a new search: a submit, a link, a typed address", () => {
    newHistoryEntry("/en/search?q=light");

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
    keepPoint(HOME);

    arriveAtSearch();

    expect(keptPoint()).toEqual(HOME);
  });

  it("keeps the fields Next.js has in the entry, and works without any", () => {
    arriveAtSearch();
    expect(window.history.state).toMatchObject({ __NA: true });

    window.history.pushState(null, "", "/en/search?q=light");
    expect(arriveAtSearch()).toBe("new");
    expect(arriveAtSearch()).toBe("return");
  });
});

// Section 4b: Next.js drops the mark of a search that has run with the kept point.
describe("a mark that Next.js dropped (section 4b)", () => {
  it("still makes Back from another page a return, and is there again (race 12)", async () => {
    arriveAtSearch();
    newHistoryEntry("/en/categories");
    urlShown("/en/categories", "");
    await traverse(-1);
    urlShown("/en/search", "q=fan");
    // After a reload on the other page, Next.js writes the entry before the results page is there.
    dropState();

    expect(arriveAtSearch()).toBe("return");

    expect(isMarkedEntry()).toBe(true);
  });

  it("is put back when it goes after the arrival, without telling the page (race 13)", async () => {
    arriveAtSearch();
    pushSearch("q=light", null);
    arriveAtSearch();
    await traverse(-1);
    expect(arriveAtSearch()).toBe("return");
    const read = entrySnapshot();
    // Next.js's answer, about 250 ms after Back.
    dropState();
    const listener = vi.fn();
    const leave = subscribeToEntry(listener);

    restoreEntryState(entryOf(read));
    leave();

    expect(isMarkedEntry()).toBe(true);
    expect(listener).not.toHaveBeenCalled();
    expect(entrySnapshot()).toBe(read);
    // Forward and Back: a return still.
    await traverse(1);
    await traverse(-1);
    expect(arriveAtSearch()).toBe("return");
  });

  it("is put back with a lost point in one write, beside Next.js's fields", async () => {
    pushSearch("q=fan", HOME);
    arriveAtSearch();
    pushSearch("q=light", null);
    await goBack();
    dropState();

    restoreEntryState(null);

    expect(window.history.state).toEqual({
      __NA: true,
      itsnearbySearched: true,
      itsnearbyOrigin: HOME,
    });
  });

  it("is put back on an entry the page arrived at as new (race 14)", async () => {
    // A search the visitor left before it ran: its entry has no mark.
    pushSearch("q=fan", null);
    newHistoryEntry("/en/categories");
    await goBack();
    expect(arriveAtSearch()).toBe("new");
    dropState();

    restoreEntryState(null);

    expect(isMarkedEntry()).toBe(true);
  });

  it.each([
    ["another search of the same words", () => pushSearch("q=fan", null)],
    ["the same search again", () => searchAgain("q=fan", null)],
  ])(
    "isn't put on the entry of the page's own write before Next.js's answer: %s (race 15)",
    async (_, write) => {
      arriveAtSearch();
      pushSearch("q=light", null);
      await goBack();
      expect(arriveAtSearch()).toBe("return");

      write();
      dropState();
      restoreEntryState(null);

      expect(isMarkedEntry()).toBe(false);
      expect(arriveAtSearch()).toBe("new");
    },
  );

  it("is forgotten once the site shows another URL: a later link to its URL is new", async () => {
    arriveAtSearch();
    newHistoryEntry("/en/categories");
    await traverse(-1);
    // The visitor leaves by a link before the results page is there.
    newHistoryEntry("/en");
    urlShown("/en", "");

    // A recent search on the home page: a new entry with the same URL.
    newHistoryEntry("/en/search?q=fan");

    expect(arriveAtSearch()).toBe("new");
  });
});
