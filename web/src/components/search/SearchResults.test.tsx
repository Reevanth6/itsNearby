import { act, fireEvent, render, screen } from "@testing-library/react";
import { useSyncExternalStore } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Origin } from "@/lib/location";
import { clearSearches } from "@/lib/search-store";
import { koramangala, richmondTown } from "@/test/location";
import { answered, newHistoryEntry, pageOfFans, type AskedPage } from "@/test/search-results";
import { SearchResults, type SearchedCategory } from "./SearchResults";

// ST-035 (SCR-WC-02, DEC-026): the page as a whole. The search is the URL; the origin, the session
// and the controls decide what it asks. Each part's details are in its own tests.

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
vi.mock("@/lib/location-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/location-api")>()),
  searchLocalities: () => Promise.resolve([koramangala]),
}));

// As Next.js does: `useSearchParams` follows the History API.
const urlListeners = vi.hoisted(() => new Set<() => void>());
vi.mock("next/navigation", () => ({
  useSearchParams: () => {
    const search = useSyncExternalStore(
      (listener) => {
        urlListeners.add(listener);
        return () => urlListeners.delete(listener);
      },
      () => window.location.search,
    );
    return new URLSearchParams(search);
  },
}));
for (const method of ["pushState", "replaceState"] as const) {
  const original = window.history[method].bind(window.history);
  window.history[method] = (...change) => {
    original(...change);
    if (change[2] !== undefined) urlListeners.forEach((listener) => listener());
  };
}

const CATEGORY_ID = "0193b000-0000-7000-8000-000000000011";
const FROM_KORAMANGALA = "q=fan&lat=12.935&lon=77.624";
const chosen = (point: { lat: number; lon: number }): Origin => ({
  kind: "CHOSEN",
  isLastUsed: false,
  isStale: false,
  choice: {
    source: "LOCALITY",
    label: "Koramangala",
    point,
    localityId: koramangala.id,
    chosenAt: "2026-12-10T10:00:00.000Z",
  },
});
const inKoramangala = chosen({ lat: 12.935, lon: 77.624 });
const inIndiranagar = chosen({ lat: 12.972, lon: 77.641 });

async function open(query: string, category: SearchedCategory | null = null) {
  newHistoryEntry(`/en/search?${query}`);
  await act(async () => {
    render(<SearchResults locale="en" category={category} />);
  });
}
const query = () => window.location.search.slice(1);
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

describe("where the search starts from (LOC-01.9)", () => {
  it("the URL's place, at once", async () => {
    await open(FROM_KORAMANGALA);

    expect(api.asked).toHaveLength(1);
    expect(api.asked[0].request.origin).toEqual({ lat: 12.935, lon: 77.624 });
    expect(screen.queryByText("These results are for another place.")).toBeNull();
  });

  it("without one, the visitor's chosen place, which goes into the URL first", async () => {
    await open("q=fan");

    expect(query()).toBe(FROM_KORAMANGALA);
    expect(api.asked).toHaveLength(1);
    expect(api.asked[0].request.origin).toEqual({ lat: 12.935, lon: 77.624 });
  });

  it("or their approximate area, which is sent and not written (LOC-01.7)", async () => {
    visitor.origin = { kind: "APPROXIMATE", area: richmondTown };

    await open("q=fan");

    expect(api.asked[0].request.origin).toEqual({ lat: 12.963, lon: 77.605 });
    expect(query()).toBe("q=fan");
  });

  it("another place than the visitor's is said, with a way to search from their own", async () => {
    visitor.origin = inIndiranagar;
    await open(`${FROM_KORAMANGALA}&r=10`);
    expect(screen.getByText("These results are for another place.")).toBeVisible();

    await click("Search from my area");

    expect(query()).toBe("q=fan&lat=12.972&lon=77.641");
  });

  it("searching from one's own approximate area takes the other place out of the URL", async () => {
    visitor.origin = { kind: "APPROXIMATE", area: richmondTown };
    await open(`${FROM_KORAMANGALA}&r=10`);

    await click("Search from my area");

    expect(query()).toBe("q=fan");
    expect(api.asked[1].request.origin).toEqual({ lat: 12.963, lon: 77.605 });
  });

  it("says nothing of another place until the visitor's own is known", async () => {
    visitor.origin = null;

    await open(FROM_KORAMANGALA);

    expect(api.asked).toHaveLength(1);
    expect(screen.queryByText("These results are for another place.")).toBeNull();
  });

  it("offers no area of their own to a visitor who has none", async () => {
    visitor.origin = { kind: "NONE" };

    await open(FROM_KORAMANGALA);

    expect(screen.getByText("These results are for another place.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Search from my area" })).toBeNull();
  });
});

describe("when an area is needed (DEC-016)", () => {
  beforeEach(() => {
    visitor.origin = { kind: "NONE" };
  });

  it("a category asks for one first, and searches from the one chosen", async () => {
    await open(`categoryId=${CATEGORY_ID}`, { id: CATEGORY_ID, isKnown: true, name: "Plumbing" });
    expect(screen.getByText("Choose your area to see results.")).toBeVisible();
    expect(api.asked).toHaveLength(0);

    vi.useFakeTimers({ shouldAdvanceTime: true });
    fireEvent.change(screen.getByRole("searchbox"), { target: { value: "kora" } });
    fireEvent.click(await screen.findByRole("button", { name: "Koramangala" }));

    expect(query()).toBe(`lat=12.935&lon=77.624&categoryId=${CATEGORY_ID}`);
  });

  it("a query is asked without one, and the area only once the API needs it", async () => {
    await open("q=fan");
    expect(api.asked[0].request.origin).toBeNull();
    expect(screen.queryByText("Choose your area to see results.")).toBeNull();

    await answer(0, { status: "refused", correlationId: null } as never);

    expect(screen.getByText("Choose your area to see results.")).toBeVisible();
    expect(screen.getByRole("searchbox")).toBeVisible();
  });

  it("with nothing typed there is nothing to search, also after an area is chosen", async () => {
    await open("");
    expect(screen.getByText("Type what you are looking for.")).toBeVisible();
    expect(screen.queryByRole("group", { name: "Distance" })).toBeNull();

    await click("Choose your area, search location");
    vi.useFakeTimers({ shouldAdvanceTime: true });
    fireEvent.change(screen.getByRole("searchbox"), { target: { value: "kora" } });
    fireEvent.click(await screen.findByRole("button", { name: "Koramangala" }));

    expect(query()).toBe("");
    expect(api.asked).toHaveLength(0);
  });
});

describe("the URL is the search", () => {
  it("what can't be used is taken out of it, named without its value", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});

    await open(`${FROM_KORAMANGALA}&r=7&note=secret`);

    expect(query()).toBe(FROM_KORAMANGALA);
    expect(warn).toHaveBeenCalledWith("Search parameters left out", "note, r");
    expect(api.asked).toHaveLength(1);
  });

  it("is written one way, so the same search is kept once, without a warning", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});

    await open("lon=77.624&lat=12.935&q=fan");

    expect(query()).toBe(FROM_KORAMANGALA);
    expect(api.asked).toHaveLength(1);
    expect(warn).not.toHaveBeenCalled();
  });

  it("a control makes another search, and the header's links follow it", async () => {
    await open(FROM_KORAMANGALA);

    await click("10 km");

    expect(query()).toBe(`${FROM_KORAMANGALA}&r=10`);
    expect(api.asked[0].signal.aborted).toBe(true);
    expect(api.asked[1].request.state.radiusKm).toBe(10);
    expect(screen.getByRole("link", { name: "ಕನ್ನಡ" })).toHaveAttribute(
      "href",
      `/kn/search?${FROM_KORAMANGALA}&r=10`,
    );
  });

  it("new words keep the area, and the same words again ask again", async () => {
    await open(`${FROM_KORAMANGALA}&sort=DISTANCE`);
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "light" } });
    await click("Search");
    expect(query()).toBe("q=light&lat=12.935&lon=77.624");
    expect(api.asked).toHaveLength(2);

    await click("Search");

    expect(query()).toBe("q=light&lat=12.935&lon=77.624");
    expect(api.asked).toHaveLength(3);
  });

  it("widening from the end of the list is a search with that radius", async () => {
    await open(FROM_KORAMANGALA);
    await answer(0);

    await click("Widen search to 10 km");

    expect(query()).toBe(`${FROM_KORAMANGALA}&r=10`);
  });
});

describe("the category of the URL (UX-I18N-03)", () => {
  const url = `lat=12.935&lon=77.624&categoryId=${CATEGORY_ID}`;

  it.each([
    ["its name", "Plumbing", "Plumbing"],
    ["'Category' when the API couldn't say", null, "Category"],
  ])("is shown by %s, and can be removed", async (_case, name, shown) => {
    await open(`q=tap&${url}`, { id: CATEGORY_ID, isKnown: true, name });

    await click(`Remove filter: ${shown}`);

    expect(query()).toBe("q=tap&lat=12.935&lon=77.624");
  });

  it.each([
    ["none", null],
    ["another", { id: "0193b000-0000-7000-8000-000000000012", isKnown: true, name: "Painting" }],
  ])("is never given another's name: the server named %s", async (_case, category) => {
    await open(url, category);

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(/^Category$/);
  });

  it("heads the page when nothing is typed", async () => {
    await open(url, { id: CATEGORY_ID, isKnown: true, name: "Plumbing" });

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Plumbing");
  });

  it("that doesn't exist is taken out, and the words are still searched", async () => {
    vi.spyOn(console, "warn").mockImplementation(() => {});

    await open(`q=tap&${url}`, { id: CATEGORY_ID, isKnown: false, name: null });

    expect(query()).toBe("q=tap&lat=12.935&lon=77.624");
    expect(api.asked.at(-1)!.request.state.categoryId).toBeNull();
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
