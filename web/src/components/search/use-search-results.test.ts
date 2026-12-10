import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  clearSearches,
  keepSearch,
  keepSearchProgress,
  searchProgress,
  storedSearch,
} from "@/lib/search-store";
import {
  answered,
  fanSearch,
  NOW,
  pageOfFans,
  runnablePlan,
  type AskedPage,
} from "@/test/search-results";
import { useSearchResults } from "./use-search-results";

// ST-035 (SCR-WC-02, SRCH-06, DEC-026): a search's first page, what stops it, and whether it is
// restored or started afresh. The next pages are in use-search-results.more.test.ts, and what
// else can happen meanwhile in use-search-results.races.test.ts.

const api = vi.hoisted(() => ({ asked: [] as AskedPage[] }));
vi.mock("@/lib/search-api", async (importOriginal) => {
  const { waitingSearchApi } = await import("@/test/search-results");
  return {
    ...(await importOriginal<typeof import("@/lib/search-api")>()),
    fetchSearchPage: waitingSearchApi(api.asked),
  };
});

// How the visitor arrived is the test's to say; `search-arrival.test.ts` covers how it is told.
const visitor = vi.hoisted(() => ({ arrival: "new" as "new" | "return" }));
vi.mock("@/lib/search-arrival", () => ({ searchArrival: () => visitor.arrival }));

type Props = Parameters<typeof useSearchResults>[0];

const fans = runnablePlan(fanSearch);
const props = (overrides: Partial<Props> = {}): Props => ({
  plan: fans,
  state: fanSearch,
  locale: "en",
  userId: null,
  searchCount: 1,
  ...overrides,
});

const show = (initialProps: Props = props()) =>
  renderHook((current: Props) => useSearchResults(current), { initialProps });

const answer = (index: number, outcome: Parameters<AskedPage["answer"]>[0]) =>
  act(async () => api.asked[index].answer(outcome));

let scrollTo: ReturnType<typeof vi.fn>;
let now: number;

beforeEach(() => {
  api.asked.length = 0;
  visitor.arrival = "new";
  clearSearches();
  sessionStorage.clear();
  now = NOW;
  vi.spyOn(Date, "now").mockImplementation(() => now);
  vi.spyOn(Math, "random").mockReturnValue(0.5);
  scrollTo = vi.fn();
  vi.stubGlobal("scrollTo", scrollTo);
  vi.stubGlobal("scrollY", 0);
  return () => vi.unstubAllGlobals();
});

describe("a new search", () => {
  it("asks for the first page, shows it, and starts at the top", async () => {
    const { result } = show();

    expect(result.current.view).toEqual({ status: "loading" });
    expect(api.asked[0].request).toEqual({
      state: fanSearch,
      origin: { lat: 12.935, lon: 77.624 },
      lang: "en",
      isSignedIn: false,
      cursor: null,
      limit: 20,
    });

    await answer(0, answered(pageOfFans(1, 20, "cursor-2")));

    expect(result.current.view).toMatchObject({
      status: "listed",
      more: { status: "ready" },
      search: { nextCursor: "cursor-2" },
    });
    expect(storedSearch(fans.key, now)?.cards).toHaveLength(20);
    expect(scrollTo).toHaveBeenCalledWith(0, 0);
  });

  it("carries the user's token and language when signed in on the Kannada site", () => {
    const plan = runnablePlan(fanSearch, { userId: "user-1", locale: "kn" });

    show(props({ plan, locale: "kn", userId: "user-1" }));

    expect(api.asked[0].request).toMatchObject({ lang: "kn", isSignedIn: true });
  });

  it("asks again and starts at the top, though the same search is still kept (M7)", async () => {
    keepSearch(fans.key, pageOfFans(1, 20), now);
    keepSearchProgress(fans.progressKey, { cardCount: 20, scrollY: 900 });

    const { result } = show();

    expect(result.current.view).toEqual({ status: "loading" });
    expect(storedSearch(fans.key, now)).toBeNull();
    expect(searchProgress(fans.progressKey)).toBeNull();
    expect(api.asked).toHaveLength(1);
  });

  it("runs again when the same search is asked for again", async () => {
    const { result, rerender } = show();
    await answer(0, answered(pageOfFans(1, 20)));

    rerender(props({ searchCount: 2 }));

    expect(result.current.view).toEqual({ status: "loading" });
    expect(api.asked).toHaveLength(2);
  });

  it("shows nothing and asks nothing while there is no search to run", () => {
    const { result } = show(props({ plan: null }));

    expect(result.current.view).toEqual({ status: "loading" });
    expect(api.asked).toHaveLength(0);
  });
});

describe("a search the visitor returns to (SRCH-06, AC-SRCH-06)", () => {
  beforeEach(() => {
    visitor.arrival = "return";
  });

  it("shows the same cards at the same place, and asks nothing", () => {
    const kept = keepSearch(fans.key, pageOfFans(1, 40, "cursor-3"), now);
    keepSearchProgress(fans.progressKey, { cardCount: 40, scrollY: 2_300 });

    const { result } = show();

    expect(result.current.view).toEqual({
      status: "listed",
      search: kept,
      more: { status: "ready" },
    });
    expect(api.asked).toHaveLength(0);
    expect(scrollTo).toHaveBeenCalledWith(0, 2_300);
  });

  it("leaves the scroll alone when it doesn't know where the visitor was", () => {
    keepSearch(fans.key, pageOfFans(1, 20), now);

    show();

    expect(scrollTo).not.toHaveBeenCalled();
  });

  it("after a reload, loads its 60 cards with two requests of 50 and scrolls back", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });

    const { result } = show();
    expect(api.asked[0].request).toMatchObject({ cursor: null, limit: 50 });
    await answer(0, answered(pageOfFans(1, 50, "cursor-51")));
    expect(result.current.view).toEqual({ status: "loading" });
    expect(api.asked[1].request).toMatchObject({ cursor: "cursor-51", limit: 50 });
    await answer(1, answered(pageOfFans(51, 100, "cursor-101")));

    expect(result.current.view).toMatchObject({
      status: "listed",
      search: { nextCursor: "cursor-101" },
    });
    expect(storedSearch(fans.key, now)?.cards).toHaveLength(100);
    expect(api.asked).toHaveLength(2);
    expect(scrollTo).toHaveBeenCalledWith(0, 4_100);
  });

  it("after a reload, stays where it got to when the second request fails", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });

    const { result } = show();
    await answer(0, answered(pageOfFans(1, 50, "cursor-51")));
    await answer(1, { status: "busy", retryAfterSeconds: 5 });

    expect(result.current.view).toMatchObject({
      status: "listed",
      more: { status: "ready" },
      search: { nextCursor: "cursor-51" },
    });
    expect(storedSearch(fans.key, now)?.cards).toHaveLength(50);
  });

  it("after a reload, shows what it has when the store is emptied meanwhile", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });

    const { result } = show();
    await answer(0, answered(pageOfFans(1, 50, "cursor-51")));
    clearSearches(); // another tab signed out
    await answer(1, answered(pageOfFans(51, 100, "cursor-101")));

    expect(result.current.view).toMatchObject({
      status: "listed",
      search: { nextCursor: "cursor-51" },
    });
  });

  it.each([
    ["up to 20 cards", { cardCount: 20, scrollY: 300 }, 20, 300],
    ["21 to 50 cards", { cardCount: 35, scrollY: 1_500 }, 50, 1_500],
  ])("after a reload with %s, asks once", async (_case, progress, limit, scrollY) => {
    keepSearchProgress(fans.progressKey, progress);

    show();
    await answer(0, answered(pageOfFans(1, limit, "cursor-next")));

    expect(api.asked).toHaveLength(1);
    expect(api.asked[0].request).toMatchObject({ limit });
    expect(scrollTo).toHaveBeenCalledWith(0, scrollY);
  });

  it("after a reload, doesn't ask past the end of a list that has become shorter", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });

    show();
    await answer(0, answered(pageOfFans(1, 30, null)));

    expect(api.asked).toHaveLength(1);
  });

  it("starts at the top of a search it has no progress for", async () => {
    show();
    await answer(0, answered(pageOfFans(1, 20)));

    expect(api.asked[0].request).toMatchObject({ limit: 20 });
    expect(scrollTo).toHaveBeenCalledWith(0, 0);
  });
});

describe("what stops a first page", () => {
  it("503 is busy, never 'no results', and the wait is spread between clients", async () => {
    const { result } = show();

    await answer(0, { status: "busy", retryAfterSeconds: 5 });

    // 5 s, and half of the 2 s spread.
    expect(result.current.view).toEqual({ status: "busy", retryAt: NOW + 6_000 });
  });

  it("429 waits exactly as long as the API says", async () => {
    const { result } = show();

    await answer(0, { status: "rateLimited", retryAfterSeconds: 60 });

    expect(result.current.view).toEqual({ status: "rateLimited", retryAt: NOW + 60_000 });
  });

  it.each([
    ["a failure", { status: "failed", correlationId: "corr-1" } as const, "corr-1"],
    [
      "a refusal of a search that had an origin",
      { status: "refused", correlationId: "corr-2" } as const,
      "corr-2",
    ],
    [
      "an expired cursor that was never sent",
      { status: "invalidCursor", correlationId: null } as const,
      null,
    ],
    ["a sign-in demand for a first page", { status: "signInRequired" } as const, null],
  ])("%s is the error state, with the request's id (UX-ST-03)", async (_case, outcome, id) => {
    const { result } = show();

    await answer(0, outcome);

    expect(result.current.view).toEqual({ status: "failed", correlationId: id });
  });

  it("a refusal of a search sent without an origin asks for an area (DEC-016)", async () => {
    const withoutOrigin = { ...fanSearch, origin: null };
    const plan = { ...runnablePlan(fanSearch), originSent: null };
    const { result } = show(props({ plan, state: withoutOrigin }));

    await answer(0, { status: "refused", correlationId: "corr-3" });

    expect(result.current.view).toEqual({ status: "needsArea" });
  });
});

describe("trying again", () => {
  it("asks again at once after a failure", async () => {
    const { result } = show();
    await answer(0, { status: "failed", correlationId: null });

    act(() => result.current.retry());

    expect(result.current.view).toEqual({ status: "loading" });
    expect(api.asked).toHaveLength(2);
  });

  it.each([
    ["busy", { status: "busy", retryAfterSeconds: 5 } as const, 6_000],
    ["over the address's limit", { status: "rateLimited", retryAfterSeconds: 60 } as const, 60_000],
  ])("is ignored while %s, until the wait is over (S-4)", async (_case, outcome, waitMs) => {
    const { result } = show();
    await answer(0, outcome);

    now = NOW + waitMs - 1;
    act(() => result.current.retry());
    expect(api.asked).toHaveLength(1);

    now = NOW + waitMs;
    act(() => result.current.retry());
    expect(api.asked).toHaveLength(2);
  });

  it.each([
    ["while loading", async () => {}],
    ["once the list is shown", () => answer(0, answered(pageOfFans(1, 20)))],
  ])("does nothing %s", async (_case, arrange) => {
    const { result } = show();
    await arrange();

    act(() => result.current.retry());

    expect(api.asked).toHaveLength(1);
  });
});
