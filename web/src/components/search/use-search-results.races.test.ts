import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { clearSearches, keepSearch, searchProgress, storedSearch } from "@/lib/search-store";
import {
  answered,
  fanSearch,
  lightSearch,
  NOW,
  pageOfFans,
  runnablePlan,
  type AskedPage,
} from "@/test/search-results";
import { useSearchResults } from "./use-search-results";

// ST-035 (DEC-026, the design note's races): what else happens while a search runs. A newer search,
// a second mount, the page being left, sign-out, another user, a token refresh.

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

describe("a newer search while one is in flight (race 1)", () => {
  it("aborts the older request, and never shows its answer", async () => {
    const lights = runnablePlan(lightSearch);
    const { result, rerender } = show();

    rerender(props({ plan: lights, state: lightSearch }));

    expect(api.asked[0].signal.aborted).toBe(true);
    await answer(0, answered(pageOfFans(1, 20)));
    expect(result.current.view).toEqual({ status: "loading" });
    expect(storedSearch(fans.key, now)).toBeNull();

    await answer(1, answered(pageOfFans(21, 25)));
    expect(result.current.view).toMatchObject({ status: "listed" });
    expect(storedSearch(lights.key, now)?.cards).toHaveLength(5);
  });

  it("aborts the request when the page is left", () => {
    const { unmount } = show();

    unmount();

    expect(api.asked[0].signal.aborted).toBe(true);
  });
});

describe("React StrictMode mounts twice (race 7)", () => {
  const showTwice = () =>
    renderHook((current: Props) => useSearchResults(current), {
      initialProps: props(),
      reactStrictMode: true,
    });

  it("aborts the first mount's request, and shows the second's answer", async () => {
    const { result } = showTwice();

    expect(api.asked.map((page) => page.signal.aborted)).toEqual([true, false]);
    await answer(0, answered(pageOfFans(1, 5)));
    expect(result.current.view).toEqual({ status: "loading" });

    await answer(1, answered(pageOfFans(1, 20)));
    expect(result.current.view).toMatchObject({ status: "listed" });
    expect(storedSearch(fans.key, now)?.cards).toHaveLength(20);
  });

  it("restores a search the visitor returned to, and asks nothing", () => {
    visitor.arrival = "return";
    keepSearch(fans.key, pageOfFans(1, 20), now);

    const { result } = showTwice();

    expect(result.current.view).toMatchObject({ status: "listed" });
    expect(api.asked).toHaveLength(0);
  });
});

describe("where the visitor was is kept for a reload", () => {
  it("when the search is left for another", async () => {
    const { rerender } = show();
    await answer(0, answered(pageOfFans(1, 20, "cursor-2")));
    vi.stubGlobal("scrollY", 1_250);

    rerender(props({ plan: runnablePlan(lightSearch), state: lightSearch }));

    expect(searchProgress(fans.progressKey)).toEqual({ cardCount: 20, scrollY: 1_250 });
  });

  it("when the page is hidden: a reload, another site, the tab closed", async () => {
    show();
    await answer(0, answered(pageOfFans(1, 20)));
    vi.stubGlobal("scrollY", 640);

    window.dispatchEvent(new Event("pagehide"));

    expect(searchProgress(fans.progressKey)).toEqual({ cardCount: 20, scrollY: 640 });
  });

  it("not while there is no list: nothing to come back to", () => {
    const { unmount } = show();

    window.dispatchEvent(new Event("pagehide"));
    unmount();

    expect(searchProgress(fans.progressKey)).toBeNull();
  });

  it("stops listening when the page is left", async () => {
    const { unmount } = show();
    await answer(0, answered(pageOfFans(1, 20)));
    unmount();
    sessionStorage.clear();

    window.dispatchEvent(new Event("pagehide"));

    expect(searchProgress(fans.progressKey)).toBeNull();
  });
});

describe("sign-out or another user (race 3)", () => {
  const asUser = runnablePlan(fanSearch, { userId: "user-1" });

  it.each([
    ["sign-out", null],
    ["another user", "user-2"],
  ])("%s empties the tab's searches before the new asker's search starts", async (_case, next) => {
    keepSearch("another search of user-1", pageOfFans(1, 20), now);
    const { rerender } = show(props({ plan: asUser, userId: "user-1" }));
    await answer(0, answered(pageOfFans(1, 20)));

    const plan = runnablePlan(fanSearch, { userId: next });
    rerender(props({ plan, userId: next }));

    expect(storedSearch("another search of user-1", now)).toBeNull();
    expect(storedSearch(asUser.key, now)).toBeNull();
    expect(searchProgress(asUser.progressKey)).toBeNull();
    expect(api.asked).toHaveLength(2);
  });

  it("signing in empties nothing: a guest's search may go on as the user's", async () => {
    keepSearch("a guest's other search", pageOfFans(1, 20), now);
    const { rerender } = show();

    rerender(props({ plan: asUser, userId: "user-1" }));

    expect(storedSearch("a guest's other search", now)).not.toBeNull();
  });

  it("a token refresh restarts nothing: the user is the same (race 4)", async () => {
    const { rerender } = show(props({ plan: asUser, userId: "user-1" }));
    await answer(0, answered(pageOfFans(1, 20)));

    // A refresh gives the page a new session object and so a new plan object, with the same key.
    rerender(props({ plan: { ...asUser }, userId: "user-1" }));

    expect(api.asked).toHaveLength(1);
  });
});
