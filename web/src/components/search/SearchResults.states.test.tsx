import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Origin } from "@/lib/location";
import { clearSearches } from "@/lib/search-store";
import { koramangala } from "@/test/location";
import { answered, newHistoryEntry, pageOfFans, type AskedPage } from "@/test/search-results";
import { SearchResults } from "./SearchResults";

// ST-035 (SCR-WC-02, UX-ST-01, DEC-025 item 2, DEC-027 step 1): what the page shows for a search's
// answer, its wait and its problems, and while nothing is typed. What it asks is in
// SearchResults.test.tsx.

const api = vi.hoisted(() => ({ asked: [] as AskedPage[] }));
vi.mock("@/lib/search-api", async (importOriginal) => {
  const { waitingSearchApi } = await import("@/test/search-results");
  return {
    ...(await importOriginal<typeof import("@/lib/search-api")>()),
    fetchSearchPage: waitingSearchApi(api.asked),
  };
});
const auth = vi.hoisted(() => ({ session: { status: "guest", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  getSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
  signOut: () => Promise.resolve(),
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

const FROM_KORAMANGALA = "q=fan&lat=12.935&lon=77.624";
const inKoramangala: Origin = {
  kind: "CHOSEN",
  isLastUsed: false,
  isStale: false,
  choice: {
    source: "LOCALITY",
    label: "Koramangala",
    point: { lat: 12.935, lon: 77.624 },
    localityId: koramangala.id,
    chosenAt: "2026-12-10T10:00:00.000Z",
  },
};

async function open(query: string) {
  newHistoryEntry(`/en/search?${query}`);
  await act(async () => {
    // The server hands the page the home's shortcuts, with this heading.
    const shortcuts = <h2>Browse categories</h2>;
    render(<SearchResults locale="en" category={null} startSuggestions={shortcuts} />);
  });
}
/** A guest's earlier searches, kept on this device (DEC-020). */
function keepOnDevice(...texts: string[]): void {
  const items = texts.map((text, index) => ({
    text,
    searchedAt: new Date(Date.UTC(2026, 11, 10, 12 - index)).toISOString(),
  }));
  localStorage.setItem("itsnearby.recentSearches", JSON.stringify({ version: 1, items }));
}
const click = (name: string) =>
  act(async () => void fireEvent.click(screen.getByRole("button", { name })));
const answer = (index: number, outcome = answered(pageOfFans(1, 3))) =>
  act(async () => api.asked[index].answer(outcome));

beforeEach(() => {
  api.asked.length = 0;
  auth.session = { status: "guest", user: null };
  visitor.origin = inKoramangala;
  localStorage.clear();
  clearSearches();
  vi.stubGlobal("scrollTo", vi.fn());
});
afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("where a search starts (DEC-027 step 1)", () => {
  it("nothing typed: the hint, the recent searches, then the home's shortcuts", async () => {
    keepOnDevice("plumber hsr");

    await open("");

    expect(screen.getByText("Type what you are looking for.")).toBeVisible();
    // In this order, under the page's own heading.
    expect(screen.getAllByRole("heading").map((heading) => heading.textContent)).toEqual([
      "Search",
      "Your recent searches",
      "Browse categories",
    ]);
    expect(api.asked).toHaveLength(0);
  });

  it("a recent search runs from the visitor's area, and its results take the page", async () => {
    keepOnDevice("plumber hsr");
    await open("");

    await click("plumber hsr");

    expect(window.location.search).toBe("?q=plumber+hsr&lat=12.935&lon=77.624");
    expect(api.asked).toHaveLength(1);
    expect(screen.queryByRole("region", { name: "Your recent searches" })).toBeNull();
    expect(screen.queryByText("Browse categories")).toBeNull();
    expect(screen.queryByText("Type what you are looking for.")).toBeNull();
  });

  it("lists a search made here first, once the visitor is back at nothing typed", async () => {
    keepOnDevice("plumber hsr");
    await open("");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "light" } });
    await click("Search");

    fireEvent.change(screen.getByRole("combobox"), { target: { value: "" } });
    await click("Search");

    const recents = within(screen.getByRole("region", { name: "Your recent searches" }));
    expect(recents.getAllByRole("listitem").map((item) => item.firstChild!.textContent)).toEqual([
      "light",
      "plumber hsr",
    ]);
    expect(recents.getByRole("button", { name: "Clear recent searches" })).toBeVisible();
  });

  it("beside results, neither the recent searches nor the shortcuts show", async () => {
    keepOnDevice("plumber hsr");

    await open(FROM_KORAMANGALA);

    expect(screen.queryByRole("region", { name: "Your recent searches" })).toBeNull();
    expect(screen.queryByText("Browse categories")).toBeNull();
  });
});

describe("what the visitor sees", () => {
  it.each([
    [answered(pageOfFans(1, 1)), "1 result"],
    [answered(pageOfFans(1, 3)), "3 results"],
    [answered(pageOfFans(1, 20, "cursor-2")), "More than 20 results"],
  ])("the number of results", async (outcome, text) => {
    await open(FROM_KORAMANGALA);

    await answer(0, outcome);

    expect(screen.getByText(text)).toBeVisible();
  });

  it("no matches: how far it looked, and what can help", async () => {
    await open(FROM_KORAMANGALA);

    await answer(0, answered({ ...pageOfFans(1, 1), cards: [], radiusKm: 20 }));

    expect(screen.getByText("No matches within 20 km")).toBeVisible();
    expect(screen.getByRole("button", { name: "Widen search to 50 km" })).toBeVisible();
    expect(screen.getByRole("link", { name: "Browse categories" })).toBeVisible();
  });

  describe("nothing to rent nearby (ST-113, RENT-09, DEC-090)", () => {
    const home = { kind: "HOME" } as const;
    const bike = { kind: "ITEM", category: "Self-drive rentals" } as const;
    const nothingFor = (rental: typeof home | typeof bike, radiusKm = 50) =>
      answered({ ...pageOfFans(1, 1), cards: [], radiusKm, rental });

    it("a home: that nobody is nearby yet, and that single homes aren't listed", async () => {
      await open(FROM_KORAMANGALA);

      await answer(0, nothingFor(home));

      expect(screen.getByRole("status")).toHaveTextContent("No PG or rental business nearby yet");
      expect(screen.getByText("We looked within 50 km.")).toBeVisible();
      expect(screen.getByText(/It doesn’t list single houses or rooms\./)).toBeVisible();
      expect(screen.getByRole("link", { name: "Browse categories" })).toHaveAttribute(
        "href",
        "/en/categories",
      );
      expect(screen.queryByText(/Check the spelling|No matches/)).toBeNull();
      expect(screen.queryByRole("button", { name: /Widen/ })).toBeNull(); // nothing is wider
    });

    it("anything else: whose category has nobody nearby, and a wider search", async () => {
      await open(FROM_KORAMANGALA);

      await answer(0, nothingFor(bike, 10));

      expect(screen.getByRole("status")).toHaveTextContent(
        "No business in “Self-drive rentals” nearby yet",
      );
      expect(screen.queryByText(/single houses/)).toBeNull();
      expect(screen.getByRole("button", { name: "Widen search to 20 km" })).toBeVisible();
    });

    it("with a filter on, the filter may be why, so nothing is said of nearby", async () => {
      await open(`${FROM_KORAMANGALA}&openNow=true`);

      await answer(0, nothingFor(home));

      expect(screen.getByText("No matches within 50 km")).toBeVisible();
      expect(screen.queryByText(/nearby yet/)).toBeNull();
    });
  });

  it("a busy search, never 'no matches' (DEC-025 item 2)", async () => {
    await open(FROM_KORAMANGALA);

    await answer(0, { status: "busy", retryAfterSeconds: 5 } as never);

    expect(screen.getByRole("alert")).toHaveTextContent("Search is busy");
    expect(screen.queryByText(/No matches/)).toBeNull();
  });

  it("after 8 s, that it is slow, and a way to ask again each time (UX-ST-01)", async () => {
    vi.useFakeTimers();
    await open(FROM_KORAMANGALA);
    act(() => vi.advanceTimersByTime(7_999));
    expect(screen.queryByText(/slow connection/)).toBeNull();
    act(() => vi.advanceTimersByTime(1));

    await click("Try again");

    expect(api.asked).toHaveLength(2);
    expect(screen.queryByText(/slow connection/)).toBeNull();
    act(() => vi.advanceTimersByTime(8_000));
    expect(screen.getByText(/slow connection/)).toBeVisible();
  });

  it("a search changed while loading has its own 8 s", async () => {
    vi.useFakeTimers();
    await open(FROM_KORAMANGALA);
    act(() => vi.advanceTimersByTime(8_000));

    await click("Verified");

    expect(screen.queryByText(/slow connection/)).toBeNull();
    act(() => vi.advanceTimersByTime(7_999));
    expect(screen.queryByText(/slow connection/)).toBeNull();
    act(() => vi.advanceTimersByTime(1));
    expect(screen.getByText(/slow connection/)).toBeVisible();
  });

  it("a guest's sign-in comes back to this search (SRCH-X4)", async () => {
    await open(FROM_KORAMANGALA);
    await answer(0, answered(pageOfFans(1, 20, "cursor-2")));
    await click("Show more results");
    await answer(1, { status: "signInRequired" } as never);

    expect(screen.getByRole("link", { name: "Sign in to see more results" })).toHaveAttribute(
      "href",
      `/en/signin?returnTo=${encodeURIComponent(`/en/search?${FROM_KORAMANGALA}`)}`,
    );
  });

  it("the skeleton until the session is known: a user's search carries their token", async () => {
    auth.session = { status: "unknown", user: null };

    await open(FROM_KORAMANGALA);

    expect(screen.getByText("Searching…")).toBeInTheDocument();
    expect(api.asked).toHaveLength(0);
  });
});
