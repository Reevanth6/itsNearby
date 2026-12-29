import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Choice, Origin, Point } from "@/lib/location";
import { keepPoint, keptPoint } from "@/lib/search-arrival";
import { clearSearches } from "@/lib/search-store";
import { answered, newHistoryEntry, pageOfFans, type AskedPage } from "@/test/search-results";
import { SearchResults } from "./SearchResults";

// ST-035 (DEC-026 item 7; design note, section 4a): a saved place's or a fix's point says where
// the visitor is. It goes with the search's history entry and to the API, never into the URL.

const api = vi.hoisted(() => ({ asked: [] as AskedPage[] }));
vi.mock("@/lib/search-api", async (importOriginal) => {
  const { waitingSearchApi } = await import("@/test/search-results");
  return {
    ...(await importOriginal<typeof import("@/lib/search-api")>()),
    fetchSearchPage: waitingSearchApi(api.asked),
  };
});
vi.mock("@/lib/auth", () => ({
  useSession: () => ({ status: "guest", user: null }),
  getSession: () => ({ status: "guest", user: null }),
  restoreSession: () => Promise.resolve(),
}));
// Typing words that name a place, which the box then offers to leave out (ST-119).
vi.mock("@/lib/search-suggestions", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/search-suggestions")>()),
  fetchSuggestions: () =>
    Promise.resolve({
      suggestions: [],
      didYouMean: null,
      place: { text: "Whitefield", kind: "LOCALITY", id: "l-1", locale: "en" },
    }),
}));
const visitor = vi.hoisted(() => ({ origin: null as Origin | null }));
vi.mock("@/components/location/use-origin", () => ({
  useOrigin: () => ({
    stored: { lastUsed: null, isChosenThisVisit: false, savedPlaces: [] },
    origin: visitor.origin,
  }),
}));
vi.mock("next/navigation", async () =>
  (await import("@/test/following-history")).navigationFollowingHistory(),
);

const HOME: Point = { lat: 12.912, lon: 77.638 };
const WORK: Point = { lat: 12.972, lon: 77.595 };
const PLUMBING_ID = "0193b000-0000-7000-8000-000000000011";
const chosen = (choice: Choice): Origin => ({
  kind: "CHOSEN",
  isLastUsed: false,
  isStale: false,
  choice,
});
const atHome = chosen({
  source: "SAVED",
  place: { label: "HOME", customName: null },
  point: HOME,
  localityId: null,
  chosenAt: "2026-12-11T10:00:00.000Z",
});
const atAFix = chosen({
  source: "CURRENT",
  isApproximate: false,
  isInServiceRegion: true,
  point: { lat: 12.97161, lon: 77.59462 },
  localityId: null,
  chosenAt: "2026-12-11T10:00:00.000Z",
});

/** Opens the page on a new history entry, which keeps `kept` if one is given. */
async function open(query: string, kept: Point | null = null) {
  newHistoryEntry(`/en/search?${query}`);
  if (kept !== null) keepPoint(kept);
  await act(async () => {
    render(<SearchResults locale="en" category={null} startSuggestions={null} />);
  });
}
const query = () => window.location.search.slice(1);
const click = (name: string) =>
  act(async () => void fireEvent.click(screen.getByRole("button", { name })));
const lastOrigin = () => api.asked.at(-1)?.request.origin;

beforeEach(() => {
  api.asked.length = 0;
  visitor.origin = atHome;
  localStorage.clear();
  clearSearches();
  vi.stubGlobal("scrollTo", vi.fn());
});
afterEach(() => vi.unstubAllGlobals());

describe("a search from a saved place or a fix", () => {
  it.each([
    ["a saved place", atHome, HOME],
    ["a fix", atAFix, WORK],
  ])(
    "from %s: the point goes with the entry and to the API, not into the URL",
    async (_c, own, point) => {
      visitor.origin = own;

      await open("q=fan");

      expect(query()).toBe("q=fan");
      expect(keptPoint()).toEqual(point);
      expect(api.asked).toHaveLength(1);
      expect(lastOrigin()).toEqual(point);
    },
  );

  it("starts from the point its entry keeps, whatever the visitor's own place is now", async () => {
    await open("q=fan", WORK);

    expect(lastOrigin()).toEqual(WORK);
    expect(keptPoint()).toEqual(WORK);
    expect(screen.getByText("These results are for another place.")).toBeVisible();
  });

  it("another search from there takes the point to its new entry", async () => {
    await open("q=fan");
    const entries = window.history.length;

    await click("Verified");

    expect(query()).toBe("q=fan&verifiedOnly=true");
    expect(window.history.length).toBe(entries + 1);
    expect(keptPoint()).toEqual(HOME);
    expect(lastOrigin()).toEqual(HOME);
  });

  it("the same words again are the same entry, asked again from the same point", async () => {
    await open("q=fan");
    const entries = window.history.length;

    await click("Search");

    expect(window.history.length).toBe(entries);
    expect(keptPoint()).toEqual(HOME);
    expect(api.asked).toHaveLength(2);
    expect(lastOrigin()).toEqual(HOME);
  });
});

describe("going on from the visitor's own saved place", () => {
  it("takes the named area out of the URL and keeps the saved place with the entry", async () => {
    await open("q=fan&lat=12.935&lon=77.624&r=10");

    await click("Search from my area");

    expect(query()).toBe("q=fan");
    expect(keptPoint()).toEqual(HOME);
    expect(lastOrigin()).toEqual(HOME);
  });

  it("is another search, and another entry, also when the URL stays the same", async () => {
    await open("q=fan", WORK);
    const entries = window.history.length;

    await click("Search from my area");

    expect(query()).toBe("q=fan");
    expect(window.history.length).toBe(entries + 1);
    expect(keptPoint()).toEqual(HOME);
    expect(api.asked).toHaveLength(2);
    expect(api.asked[0].signal.aborted).toBe(true);
    expect(lastOrigin()).toEqual(HOME);
    expect(screen.queryByText("These results are for another place.")).toBeNull();
  });
});

describe("a URL to correct and a point to keep, both due on one entry", () => {
  it("corrects the URL first, then keeps the point, and searches once", async () => {
    // The keeping finds another query than its effect read and is dropped: it must come again.
    vi.spyOn(console, "warn").mockImplementation(() => {});

    await open("q=fan&note=x");

    expect(query()).toBe("q=fan");
    expect(keptPoint()).toEqual(HOME);
    expect(api.asked).toHaveLength(1);
    expect(lastOrigin()).toEqual(HOME);
  });
});

describe("a category offered by 'Did you mean' (DEC-026 item 12)", () => {
  it("is searched from the point the results' entry keeps, out of its URL", async () => {
    await open("q=plumbr", WORK);
    const entries = window.history.length;
    const didYouMean = { kind: "CATEGORY", id: PLUMBING_ID, name: "Plumbing" } as const;
    await act(async () => api.asked[0].answer(answered({ ...pageOfFans(1, 3), didYouMean })));

    await act(async () => void fireEvent.click(screen.getByRole("link", { name: "Plumbing" })));

    expect(query()).toBe(`categoryId=${PLUMBING_ID}`);
    expect(window.history.length).toBe(entries + 1);
    expect(keptPoint()).toEqual(WORK);
    expect(api.asked).toHaveLength(2);
    expect(lastOrigin()).toEqual(WORK);
  });
});

describe("a place the words name (SRCH-03.1, DEC-026 item 4)", () => {
  it("leaves another place said when the answer took no place from the words", async () => {
    await open("q=fan+near+whitefield", WORK);

    await act(async () => api.asked[0].answer(answered(pageOfFans(1, 3))));

    expect(screen.getByText("These results are for another place.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Use my location instead" })).toBeNull();
  });

  it("wins over another place, and 'Use my location instead' takes it off", async () => {
    await open("q=fan+near+whitefield", WORK);
    expect(screen.getByText("These results are for another place.")).toBeVisible();

    const fromWhitefield = { ...pageOfFans(1, 3), placeFromQuery: "Whitefield" };
    await act(async () => api.asked[0].answer(answered(fromWhitefield)));

    expect(screen.queryByText("These results are for another place.")).toBeNull();
    await click("Use my location instead");
    expect(query()).toBe("q=fan+near+whitefield&queryPlace=OFF");
    expect(keptPoint()).toEqual(HOME);
    expect(lastOrigin()).toEqual(HOME);
  });

  it("taken off before the visitor's own place is known, waits for it", async () => {
    visitor.origin = null;
    await open("q=fan+near+whitefield&lat=12.963&lon=77.605");
    const fromWhitefield = { ...pageOfFans(1, 3), placeFromQuery: "Whitefield" };
    await act(async () => api.asked[0].answer(answered(fromWhitefield)));

    await click("Use my location instead");

    // Not the URL's area: the search goes once the visitor's own place is known.
    expect(query()).toBe("q=fan+near+whitefield&queryPlace=OFF");
    expect(keptPoint()).toBeNull();
    expect(api.asked).toHaveLength(1);
  });
});

describe("a place named by the words being typed (SRCH-03.1, DEC-104)", () => {
  async function typeAndSearchFromMyLocation(text: string) {
    fireEvent.change(screen.getByRole("combobox"), { target: { value: text } });
    const instead = await screen.findByRole("button", { name: "Use my location instead" });
    await act(async () => void fireEvent.click(instead));
  }

  it("is left out: the typed words are searched from the visitor's own place", async () => {
    await open("q=fan", WORK);

    await typeAndSearchFromMyLocation("wire in whitefield");

    expect(query()).toBe("q=wire+in+whitefield&queryPlace=OFF");
    expect(keptPoint()).toEqual(HOME);
    expect(lastOrigin()).toEqual(HOME);
  });

  it("is left out before the visitor's own place is known; the search waits for it", async () => {
    visitor.origin = null;
    await open("q=fan&lat=12.963&lon=77.605");

    await typeAndSearchFromMyLocation("wire in whitefield");

    expect(query()).toBe("q=wire+in+whitefield&queryPlace=OFF");
    expect(keptPoint()).toBeNull();
    expect(api.asked).toHaveLength(1);
  });
});
