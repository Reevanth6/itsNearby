import { beforeEach, describe, expect, it, vi } from "vitest";
import { newHistoryEntry } from "@/test/search-results";
import {
  correctSearchUrl,
  entryOf,
  entrySnapshot,
  keepSearchOrigin,
  pushSearch,
  rereadEntry,
  restoreSearchOrigin,
  searchAgain,
  subscribeToEntry,
  urlShown,
} from "./results-history";
import { arriveAtSearch, keptPoint } from "./search-arrival";

// ST-035 (DEC-026): the results page's history writes, and what they mean for Back. A saved
// place's or a fix's point goes with the entry, never into its URL (item 7).

const url = () => window.location.pathname + window.location.search;
const HOME = { lat: 12.912, lon: 77.638 };
const WORK = { lat: 12.972, lon: 77.595 };

/** Goes back, and waits until the browser is there. */
function back(): Promise<void> {
  return new Promise((resolve) => {
    window.addEventListener("popstate", () => resolve(), { once: true });
    window.history.back();
  });
}

// A fresh entry, come to by Back with no point, so no test inherits an earlier one's arrival.
beforeEach(() => {
  newHistoryEntry("/en/search?q=fan");
  window.dispatchEvent(new PopStateEvent("popstate"));
});

describe("the results page's URL", () => {
  it("another search is another entry, and new", () => {
    arriveAtSearch();
    const before = window.history.length;

    pushSearch("q=light", null);

    expect(url()).toBe("/en/search?q=light");
    expect(window.history.length).toBeGreaterThanOrEqual(before);
    expect(arriveAtSearch()).toBe("new");
  });

  it("the same search again is the same entry, as new", () => {
    arriveAtSearch();
    const before = window.history.length;

    searchAgain("q=fan", null);

    expect(window.history.length).toBe(before);
    expect(arriveAtSearch()).toBe("new");
  });

  it("a search without any parameter has no bare question mark", () => {
    pushSearch("", null);

    expect(url()).toBe("/en/search");
  });
});

describe("a personal point (DEC-026 item 7)", () => {
  it("goes with a new entry and not into its URL, and Back finds the one before", async () => {
    pushSearch("q=fan", HOME);
    expect(url()).toBe("/en/search?q=fan");
    expect(keptPoint()).toEqual(HOME);

    pushSearch("q=fan", { lat: 12.9716, lon: 77.5946 });
    expect(keptPoint()).toEqual(WORK);
    await back();

    expect(keptPoint()).toEqual(HOME);
  });

  it("stays with a search asked for again, which is as new", () => {
    pushSearch("q=fan", HOME);
    arriveAtSearch();

    searchAgain("q=fan", HOME);

    expect(keptPoint()).toEqual(HOME);
    expect(arriveAtSearch()).toBe("new");
  });

  it("is kept from an effect, after the page's effects, beside what the entry has", async () => {
    arriveAtSearch();

    keepSearchOrigin("q=fan", HOME);
    expect(keptPoint()).toBeNull();
    await Promise.resolve();

    expect(keptPoint()).toEqual(HOME);
    expect(url()).toBe("/en/search?q=fan");
    expect(window.history.state).toMatchObject({ __NA: true });
    expect(arriveAtSearch()).toBe("return");
  });

  it("isn't kept with a search the visitor has moved on to meanwhile", async () => {
    keepSearchOrigin("q=fan", HOME);
    pushSearch("q=light", null);

    await Promise.resolve();

    expect(keptPoint()).toBeNull();
  });

  it("never replaces the point of a newer search of the same words", async () => {
    keepSearchOrigin("q=fan", HOME);
    pushSearch("q=fan", WORK);

    await Promise.resolve();

    expect(keptPoint()).toEqual(WORK);
  });

  it("survives a correction of its entry's URL, with the mark", async () => {
    pushSearch("q=fan&note=x", HOME);
    arriveAtSearch();

    correctSearchUrl("q=fan&note=x", "q=fan");
    await Promise.resolve();

    expect(url()).toBe("/en/search?q=fan");
    expect(keptPoint()).toEqual(HOME);
    expect(arriveAtSearch()).toBe("return");
  });
});

describe("a point that someone else's write dropped", () => {
  const dropped = () => {
    pushSearch("q=fan", HOME);
    const entry = entryOf(entrySnapshot());
    // As Next.js does after it had to ask the server for the page: its own fields only.
    window.history.replaceState({ __NA: true }, "");
    return entry;
  };

  it("is put back beside what the entry has, and the page is told", () => {
    const entry = dropped();
    const listener = vi.fn();
    const leave = subscribeToEntry(listener);

    restoreSearchOrigin(entry);
    leave();

    expect(keptPoint()).toEqual(HOME);
    expect(window.history.state).toMatchObject({ __NA: true });
    expect(listener).toHaveBeenCalledOnce();
    // Nothing of the entry's own changed: it is the entry the page knew.
    expect(entryOf(entrySnapshot())).toEqual(entry);
  });

  // Next.js's own writes, which the page doesn't count.
  it.each([
    ["another query", () => newHistoryEntry("/en/search?q=light"), null],
    ["the other language's page", () => newHistoryEntry("/kn/search?q=fan"), null],
    [
      "a point that is there",
      () => window.history.replaceState({ __NA: true, itsnearbyOrigin: WORK }, ""),
      WORK,
    ],
  ])("isn't put on %s", (_, write, expected) => {
    const entry = dropped();

    write();
    restoreSearchOrigin(entry);

    expect(keptPoint()).toEqual(expected);
  });

  it.each([
    ["the page searched again from no point", () => searchAgain("q=fan", null)],
    ["back or forward came by", () => window.dispatchEvent(new PopStateEvent("popstate"))],
  ])("isn't put back on the same URL once %s", (_, change) => {
    const entry = dropped();

    change();
    restoreSearchOrigin(entry);

    expect(keptPoint()).toBeNull();
  });

  it("is nothing to put back for an entry that kept none", () => {
    pushSearch("q=fan", null);
    const listener = vi.fn();
    const leave = subscribeToEntry(listener);

    restoreSearchOrigin(entryOf(entrySnapshot()));
    leave();

    expect(keptPoint()).toBeNull();
    expect(listener).not.toHaveBeenCalled();
  });
});

describe("the entry Back or Forward came to", () => {
  const cameToHome = async () => {
    pushSearch("q=fan", HOME);
    pushSearch("q=light", WORK);
    await back();
  };
  // After a reload on another page, Next.js writes it anew before the results page is there.
  const dropped = () => window.history.replaceState({ __NA: true }, "");

  it("keeps the point the browser gave it, which the results page writes back", async () => {
    await cameToHome();
    urlShown("/en/search", "q=fan");
    dropped();
    expect(entryOf(entrySnapshot()).point).toEqual(HOME);

    restoreSearchOrigin(null);

    expect(keptPoint()).toEqual(HOME);
    expect(window.history.state).toMatchObject({ __NA: true });
  });

  it.each([
    ["another page", "/en/categories", ""],
    ["another search", "/en/search", "q=light"],
    ["the other language's page", "/kn/search", "q=fan"],
  ])(
    "is forgotten once the site shows %s: a Next.js link back to its URL has none",
    async (_, path, query) => {
      await cameToHome();
      // The visitor leaves by a link before the results page is there.
      newHistoryEntry(query === "" ? path : `${path}?${query}`);
      urlShown(path, query);

      // A recent search on the home page, say: a new entry with the same URL.
      newHistoryEntry("/en/search?q=fan");

      expect(entryOf(entrySnapshot()).point).toBeNull();
      restoreSearchOrigin(null);
      expect(keptPoint()).toBeNull();
    },
  );

  it.each([
    ["the page searched again from no point", () => searchAgain("q=fan", null)],
    ["Next.js went to another query", () => newHistoryEntry("/en/search?q=light")],
    ["Next.js went to the other language's page", () => newHistoryEntry("/kn/search?q=fan")],
  ])("isn't taken once %s", async (_, change) => {
    await cameToHome();
    dropped();

    change();

    expect(entryOf(entrySnapshot()).point).toBeNull();
    restoreSearchOrigin(null);
    expect(keptPoint()).toBeNull();
  });
});

describe("an entry someone else moved", () => {
  it("is read again, and not while it is the one the page read", () => {
    const read = entrySnapshot();
    const listener = vi.fn();
    const leave = subscribeToEntry(listener);

    rereadEntry(read);
    expect(listener).not.toHaveBeenCalled();

    newHistoryEntry("/en/search?q=light");
    rereadEntry(read);
    leave();
    expect(listener).toHaveBeenCalledOnce();
  });
});

describe("a URL corrected from an effect", () => {
  it("changes after the page's effects, once Next.js follows the History API", async () => {
    correctSearchUrl("q=fan", "q=fan&r=10");
    expect(url()).toBe("/en/search?q=fan");

    await Promise.resolve();

    expect(url()).toBe("/en/search?q=fan&r=10");
  });

  it("keeps the mark of a search that has run, and adds none to one that hasn't", async () => {
    correctSearchUrl("q=fan", "q=fan&r=5");
    await Promise.resolve();
    expect(arriveAtSearch()).toBe("new");

    correctSearchUrl("q=fan&r=5", "q=fan&r=10");
    await Promise.resolve();
    expect(arriveAtSearch()).toBe("return");
  });

  it("is left alone when the visitor has gone to another page meanwhile", async () => {
    correctSearchUrl("q=fan", "q=fan&r=10");
    newHistoryEntry("/en/categories?q=fan");

    await Promise.resolve();

    expect(url()).toBe("/en/categories?q=fan");
  });

  it("never overwrites a newer search with the one its effect still saw", async () => {
    pushSearch("q=fan&lat=12.935&lon=77.624", null);

    correctSearchUrl("q=fan&r=10", "q=fan&lat=12.935&lon=77.624&r=10");
    await Promise.resolve();

    expect(url()).toBe("/en/search?q=fan&lat=12.935&lon=77.624");
  });

  it("knows its own search however the address bar spells it", async () => {
    newHistoryEntry("/en/search?q=ceiling%20fan");

    correctSearchUrl("q=ceiling+fan", "q=ceiling+fan&r=10");
    await Promise.resolve();

    expect(url()).toBe("/en/search?q=ceiling+fan&r=10");
  });
});

describe("the entry as the page reads it", () => {
  it("is its path, its query as URLSearchParams writes it and its kept point, as one value", () => {
    newHistoryEntry("/kn/search?q=ceiling%20fan");
    const entry = { path: "/kn/search", query: "q=ceiling+fan", point: null };
    expect(entryOf(entrySnapshot())).toMatchObject(entry);

    pushSearch("q=fan", HOME);

    const pushed = { path: "/kn/search", query: "q=fan", point: HOME };
    expect(entryOf(entrySnapshot())).toMatchObject(pushed);
    expect(entrySnapshot()).toBe(entrySnapshot());
  });

  it("counts what may change a kept point: the page's writes, and back and forward", async () => {
    const revision = () => entryOf(entrySnapshot()).revision;
    const first = revision();

    pushSearch("q=light", HOME);
    expect(revision()).toBe(first + 1);
    searchAgain("q=light", null);
    expect(revision()).toBe(first + 2);
    await back();
    expect(revision()).toBe(first + 3);

    // Someone else's write, as Next.js's after it asked the server for the page.
    window.history.replaceState({ __NA: true }, "");
    expect(revision()).toBe(first + 3);
  });

  it("tells its listeners of each write and of Back, until they leave", async () => {
    const listener = vi.fn();
    const leave = subscribeToEntry(listener);

    pushSearch("q=light", null);
    searchAgain("q=light", HOME);
    correctSearchUrl("q=light", "q=light&r=10");
    keepSearchOrigin("q=light", HOME);
    await Promise.resolve();
    expect(listener).toHaveBeenCalledTimes(3);
    await Promise.resolve();
    expect(listener).toHaveBeenCalledTimes(3);
    await back();
    expect(listener).toHaveBeenCalledTimes(4);

    leave();
    pushSearch("q=tap", null);
    expect(listener).toHaveBeenCalledTimes(4);
  });
});
