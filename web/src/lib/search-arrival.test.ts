import { beforeEach, describe, expect, it, vi } from "vitest";

// ST-035 (SRCH-06, DEC-026): a search is restored only when the visitor returns to it; anything
// else is a new search, which asks again and starts at the top.

type ArrivalModule = typeof import("./search-arrival");

let arrivals: ArrivalModule;
let stopWatching: () => void;

/** The document as the browser reports it loaded: how, and at which address. */
function documentLoadedBy(type: string, path = window.location.pathname): void {
  vi.spyOn(performance, "getEntriesByType").mockReturnValue([
    { type, name: `http://localhost:3000${path}?q=fan` } as unknown as PerformanceEntry,
  ]);
}

beforeEach(async () => {
  // A fresh module is a freshly loaded document: nothing shown, nothing traversed.
  vi.resetModules();
  arrivals = await import("./search-arrival");
  stopWatching = arrivals.watchHistoryTraversals();
  documentLoadedBy("navigate");
  return () => stopWatching();
});

describe("a new search", () => {
  it("is what a link, a submit or a typed address leads to", () => {
    expect(arrivals.searchArrival("1:a")).toBe("new");
  });

  it("is each further search on the page", () => {
    arrivals.searchArrival("1:a");

    expect(arrivals.searchArrival("2:b")).toBe("new");
  });

  it("is a search after the home page was reloaded: the results were not what was reloaded", () => {
    documentLoadedBy("reload", "/en");

    expect(arrivals.searchArrival("1:a")).toBe("new");
  });

  it("is assumed when the browser doesn't say how the document was loaded", () => {
    vi.spyOn(performance, "getEntriesByType").mockReturnValue([]);

    expect(arrivals.searchArrival("1:a")).toBe("new");
  });
});

describe("a return", () => {
  it("is back or forward within the site", () => {
    arrivals.searchArrival("1:a");
    arrivals.searchArrival("2:b");

    window.dispatchEvent(new PopStateEvent("popstate"));

    expect(arrivals.searchArrival("2:a")).toBe("return");
  });

  it("is used up by the search it led to: the next one is new", () => {
    window.dispatchEvent(new PopStateEvent("popstate"));
    arrivals.searchArrival("1:a");

    expect(arrivals.searchArrival("2:b")).toBe("new");
  });

  it.each(["reload", "back_forward"])("is a document loaded by %s at the results", (type) => {
    documentLoadedBy(type);

    expect(arrivals.searchArrival("1:a")).toBe("return");
  });

  it("is only the reloaded document's first search", () => {
    documentLoadedBy("reload");
    arrivals.searchArrival("1:a");

    expect(arrivals.searchArrival("2:b")).toBe("new");
  });

  it("is no longer noted once the page stops watching", () => {
    stopWatching();

    window.dispatchEvent(new PopStateEvent("popstate"));

    expect(arrivals.searchArrival("1:a")).toBe("new");
  });
});

describe("asked again for the same search (an effect that runs twice, React StrictMode)", () => {
  it("says the same for a return, instead of taking it for a new search", () => {
    window.dispatchEvent(new PopStateEvent("popstate"));

    expect(arrivals.searchArrival("1:a")).toBe("return");
    expect(arrivals.searchArrival("1:a")).toBe("return");
  });

  it("says the same for a new search, though the visitor has gone back meanwhile", () => {
    arrivals.searchArrival("1:a");
    window.dispatchEvent(new PopStateEvent("popstate"));

    expect(arrivals.searchArrival("1:a")).toBe("new");
    // The traversal still counts for the search it leads to.
    expect(arrivals.searchArrival("1:b")).toBe("return");
  });
});
