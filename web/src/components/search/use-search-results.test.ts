import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { clearSearches, searchProgress } from "@/lib/search-store";
import {
  answered,
  fanSearch,
  lightSearch,
  newHistoryEntry,
  pageOfFans,
  runnablePlan,
  type AskedPage,
} from "@/test/search-results";
import { useSearchResults } from "./use-search-results";

// ST-035 (SRCH-06, DEC-026): one run per search on the page, and the visitor's place in its list.
// What a run does is in lib/search-run.test.ts.

const api = vi.hoisted(() => ({ asked: [] as AskedPage[] }));
vi.mock("@/lib/search-api", async (importOriginal) => {
  const { waitingSearchApi } = await import("@/test/search-results");
  return {
    ...(await importOriginal<typeof import("@/lib/search-api")>()),
    fetchSearchPage: waitingSearchApi(api.asked),
  };
});

const auth = vi.hoisted(() => ({ user: null as { id: string } | null }));
vi.mock("@/lib/auth", () => ({ getSession: () => ({ user: auth.user }) }));

type Props = Parameters<typeof useSearchResults>[0];
const fans = runnablePlan(fanSearch);
const lights = runnablePlan(lightSearch);

const show = (initialProps: Props = { plan: fans, searchCount: 1 }, reactStrictMode = false) =>
  renderHook((props: Props) => useSearchResults(props), { initialProps, reactStrictMode });

const answer = (index: number, outcome: Parameters<AskedPage["answer"]>[0]) =>
  act(async () => api.asked[index].answer(outcome));

/** The visitor scrolls, or the page does: the window moves, then says so. */
function scrollWindowTo(scrollY: number): void {
  vi.stubGlobal("scrollY", scrollY);
  window.dispatchEvent(new Event("scroll"));
}

beforeEach(() => {
  api.asked.length = 0;
  auth.user = null;
  clearSearches();
  newHistoryEntry();
  vi.stubGlobal("scrollY", 0);
  vi.stubGlobal(
    "scrollTo",
    vi.fn((_x: number, y: number) => scrollWindowTo(y)),
  );
  return () => vi.unstubAllGlobals();
});

describe("one run per search", () => {
  it("shows the search, its next page, and trying again", async () => {
    const { result } = show();
    expect(result.current.view).toEqual({ status: "loading" });
    await answer(0, { status: "failed", correlationId: null });
    act(() => result.current.retry());
    await answer(1, answered(pageOfFans(1, 20, "cursor-2")));

    act(() => result.current.loadMore("button"));
    await answer(2, answered(pageOfFans(21, 40)));

    expect(result.current.view).toMatchObject({ status: "listed", search: { nextCursor: null } });
  });

  it("asks nothing while there is no search to run", () => {
    const { result } = show({ plan: null, searchCount: 1 });

    act(() => {
      result.current.loadMore("button");
      result.current.retry();
    });

    expect(result.current.view).toEqual({ status: "loading" });
    expect(api.asked).toHaveLength(0);
  });

  it("stops the older search when a newer one replaces it (race 1)", async () => {
    const { result, rerender } = show();
    await answer(0, answered(pageOfFans(1, 20)));

    newHistoryEntry("/en/search?q=light");
    rerender({ plan: lights, searchCount: 1 });

    expect(result.current.view).toEqual({ status: "loading" });
    expect(api.asked).toHaveLength(2);
  });

  it("shows the skeleton, not the old list, when a search is left and started again", async () => {
    const { result, rerender } = show();
    await answer(0, answered(pageOfFans(1, 20)));
    // A filter turned on and off again before its answer came: two new searches.
    newHistoryEntry("/en/search?q=light");
    rerender({ plan: lights, searchCount: 1 });
    newHistoryEntry();
    rerender({ plan: fans, searchCount: 1 });

    expect(result.current.view).toEqual({ status: "loading" });
  });

  it("runs the same search again when it is asked for again", async () => {
    const { rerender } = show();
    await answer(0, answered(pageOfFans(1, 20)));

    newHistoryEntry(); // as a submit makes one, also for the same words
    rerender({ plan: fans, searchCount: 2 });

    expect(api.asked).toHaveLength(2);
  });

  it("goes on undisturbed when a token refresh makes a new plan for it (race 4)", () => {
    const { rerender } = show();

    rerender({ plan: { ...fans }, searchCount: 1 });

    expect(api.asked).toHaveLength(1);
    expect(api.asked[0].signal.aborted).toBe(false);
  });

  it("aborts its request when the page is left", () => {
    const { unmount } = show();

    unmount();

    expect(api.asked[0].signal.aborted).toBe(true);
  });

  it("shows the second mount's answer when React mounts twice (StrictMode, race 7)", async () => {
    const { result } = show({ plan: fans, searchCount: 1 }, true);

    expect(api.asked.map((page) => page.signal.aborted)).toEqual([true, false]);
    await answer(1, answered(pageOfFans(1, 20)));
    expect(result.current.view.status).toBe("listed");
  });
});

describe("the visitor's place (AC-SRCH-06)", () => {
  it("a new search starts at the top", async () => {
    show();

    await answer(0, answered(pageOfFans(1, 20)));

    expect(window.scrollTo).toHaveBeenCalledWith(0, 0);
  });

  it("back from another page shows the same cards at the same place", async () => {
    const first = show();
    await answer(0, answered(pageOfFans(1, 20, "cursor-2")));
    scrollWindowTo(1_450);
    first.unmount(); // a branch's page opens, and then Back
    vi.mocked(window.scrollTo).mockClear();

    const { result } = show();

    expect(result.current.view.status).toBe("listed");
    expect(window.scrollTo).toHaveBeenCalledWith(0, 1_450);
    expect(api.asked).toHaveLength(1);
  });

  it("is the one before the list gave way to another search's skeleton", async () => {
    const { rerender } = show();
    await answer(0, answered(pageOfFans(1, 20)));
    scrollWindowTo(4_000);

    // The skeleton is shorter: the browser moves the window at once, and says so later.
    vi.stubGlobal("scrollY", 310);
    newHistoryEntry("/en/search?q=light");
    rerender({ plan: lights, searchCount: 1 });

    expect(searchProgress(fans.progressKey)).toEqual({ cardCount: 20, scrollY: 4_000 });
  });

  it("is kept when the page is hidden: a reload, another site, the tab closed", async () => {
    show();
    await answer(0, answered(pageOfFans(1, 20)));
    scrollWindowTo(640);

    window.dispatchEvent(new Event("pagehide"));

    expect(searchProgress(fans.progressKey)).toEqual({ cardCount: 20, scrollY: 640 });
  });

  it("is no longer followed once the page is left", async () => {
    const { unmount } = show();
    await answer(0, answered(pageOfFans(1, 20)));
    scrollWindowTo(640);
    unmount();

    scrollWindowTo(5);
    window.dispatchEvent(new Event("pagehide"));

    expect(searchProgress(fans.progressKey)).toMatchObject({ scrollY: 640 });
  });

  it("survives React mounting twice on the way back", async () => {
    const first = show();
    await answer(0, answered(pageOfFans(1, 20)));
    scrollWindowTo(1_450);
    first.unmount();
    vi.stubGlobal("scrollTo", vi.fn()); // a window that hasn't moved yet between the two mounts
    vi.stubGlobal("scrollY", 0);

    show({ plan: fans, searchCount: 1 }, true);

    expect(window.scrollTo).toHaveBeenLastCalledWith(0, 1_450);
    expect(searchProgress(fans.progressKey)).toMatchObject({ scrollY: 1_450 });
  });

  it("is not where the browser scrolls for the page it went back to", async () => {
    const { unmount } = show();
    await answer(0, answered(pageOfFans(1, 20)));
    scrollWindowTo(4_000);

    // Back to the home page: the browser scrolls for it before this list has gone.
    window.dispatchEvent(new PopStateEvent("popstate"));
    scrollWindowTo(120);
    unmount();

    expect(searchProgress(fans.progressKey)).toMatchObject({ scrollY: 4_000 });
  });

  it.each([false, true])("is the guest's after sign-in (StrictMode: %s)", async (isStrict) => {
    const asGuest = show();
    await answer(0, answered(pageOfFans(1, 20, "cursor-2")));
    act(() => asGuest.result.current.loadMore("button"));
    await answer(1, { status: "signInRequired" });
    scrollWindowTo(7_700);
    asGuest.unmount();
    vi.mocked(window.scrollTo).mockClear();
    auth.user = { id: "user-1" };
    newHistoryEntry();

    const plan = runnablePlan(fanSearch, { userId: "user-1" });
    const { result } = show({ plan, searchCount: 1 }, isStrict);

    expect(result.current.view).toMatchObject({ status: "listed", more: { status: "loading" } });
    expect(window.scrollTo).toHaveBeenLastCalledWith(0, 7_700);
  });

  it.each(["auto", "manual"] as const)(
    "is this page's to restore, and the browser's again afterwards (%s before)",
    (before) => {
      window.history.scrollRestoration = before;
      const { unmount } = show();
      expect(window.history.scrollRestoration).toBe("manual");

      unmount();

      expect(window.history.scrollRestoration).toBe("auto");
    },
  );
});
