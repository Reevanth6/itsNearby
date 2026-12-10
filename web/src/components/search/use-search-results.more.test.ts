import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { clearSearches, storedSearch } from "@/lib/search-store";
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

// ST-035 (SRCH-X3, SRCH-X4, DEC-026): the pages after the first. One request at a time, no retry
// by scrolling after a failure, sign-in at the guest's 200 results, and an expired cursor.

const api = vi.hoisted(() => ({ asked: [] as AskedPage[] }));
vi.mock("@/lib/search-api", async (importOriginal) => {
  const { waitingSearchApi } = await import("@/test/search-results");
  return {
    ...(await importOriginal<typeof import("@/lib/search-api")>()),
    fetchSearchPage: waitingSearchApi(api.asked),
  };
});

const visitor = vi.hoisted(() => ({ arrival: "new" as "new" | "return" }));
vi.mock("@/lib/search-arrival", () => ({ searchArrival: () => visitor.arrival }));

type Props = Parameters<typeof useSearchResults>[0];
type Hook = ReturnType<typeof renderHook<ReturnType<typeof useSearchResults>, Props>>;

const fans = runnablePlan(fanSearch);
const props = (overrides: Partial<Props> = {}): Props => ({
  plan: fans,
  state: fanSearch,
  locale: "en",
  userId: null,
  searchCount: 1,
  ...overrides,
});

const answer = (index: number, outcome: Parameters<AskedPage["answer"]>[0]) =>
  act(async () => api.asked[index].answer(outcome));

/** The list with its first 20 cards shown and more to come. */
async function showFirstPage(initialProps: Props = props()): Promise<Hook> {
  const hook = renderHook((current: Props) => useSearchResults(current), { initialProps });
  await answer(0, answered(pageOfFans(1, 20, "cursor-2")));
  return hook;
}

const moreOf = (hook: Hook) => {
  const { view } = hook.result.current;
  return view.status === "listed" ? view.more : view;
};
const cardCountOf = (hook: Hook) => {
  const { view } = hook.result.current;
  return view.status === "listed" ? view.search.cards.length : null;
};

let now: number;

beforeEach(() => {
  api.asked.length = 0;
  visitor.arrival = "new";
  clearSearches();
  sessionStorage.clear();
  now = NOW;
  vi.spyOn(Date, "now").mockImplementation(() => now);
  vi.spyOn(Math, "random").mockReturnValue(0.5);
  vi.stubGlobal("scrollTo", vi.fn());
  vi.stubGlobal("scrollY", 0);
  return () => vi.unstubAllGlobals();
});

describe("the next page (SRCH-X3)", () => {
  it("is asked for with the list's cursor, and added to the cards", async () => {
    const hook = await showFirstPage();

    act(() => hook.result.current.loadMore("scroll"));

    expect(moreOf(hook)).toEqual({ status: "loading" });
    expect(api.asked[1].request).toMatchObject({ cursor: "cursor-2", limit: 20, lang: "en" });

    await answer(1, answered(pageOfFans(21, 40, "cursor-3")));

    expect(moreOf(hook)).toEqual({ status: "ready" });
    expect(cardCountOf(hook)).toBe(40);
    expect(storedSearch(fans.key, now)?.nextCursor).toBe("cursor-3");
  });

  it("is not asked for past the end of the list", async () => {
    const hook = renderHook((current: Props) => useSearchResults(current), {
      initialProps: props(),
    });
    await answer(0, answered(pageOfFans(1, 12, null)));

    act(() => hook.result.current.loadMore("button"));

    expect(api.asked).toHaveLength(1);
  });

  it("is not asked for before there is a list", () => {
    const hook = renderHook((current: Props) => useSearchResults(current), {
      initialProps: props(),
    });

    act(() => hook.result.current.loadMore("button"));
    hook.rerender(props({ plan: null }));
    act(() => hook.result.current.loadMore("button"));

    expect(api.asked).toHaveLength(1);
  });

  it("is asked for once when scrolling and the button ask together (race 2)", async () => {
    const hook = await showFirstPage();

    act(() => {
      hook.result.current.loadMore("scroll");
      hook.result.current.loadMore("button");
    });
    act(() => hook.result.current.loadMore("scroll"));

    expect(api.asked).toHaveLength(2);
  });

  it("keeps what is shown when the search no longer expects the page it asked for", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));

    // Another tab's sign-out emptied the store while the page was on its way.
    clearSearches();
    await answer(1, answered(pageOfFans(21, 40, "cursor-3")));

    expect(cardCountOf(hook)).toBe(20);
    expect(moreOf(hook)).toEqual({ status: "ready" });
  });

  it("is aborted when a newer search replaces the list (race 1)", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));

    hook.rerender(props({ plan: runnablePlan(lightSearch), state: lightSearch }));

    expect(api.asked[1].signal.aborted).toBe(true);
    await answer(1, answered(pageOfFans(21, 40)));
    expect(hook.result.current.view).toEqual({ status: "loading" });
    // The newer search can ask for its own next page: nothing is left "in flight".
    await answer(2, answered(pageOfFans(1, 20, "cursor-2")));
    act(() => hook.result.current.loadMore("scroll"));
    expect(api.asked).toHaveLength(4);
  });
});

describe("after a next page fails, only the button asks again (S-4)", () => {
  it("a failure keeps the cards, and is not retried by scrolling", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));
    await answer(1, { status: "failed", correlationId: "corr-9" });

    expect(cardCountOf(hook)).toBe(20);
    expect(moreOf(hook)).toEqual({ status: "failed", correlationId: "corr-9" });

    act(() => hook.result.current.loadMore("scroll"));
    expect(api.asked).toHaveLength(2);

    act(() => hook.result.current.loadMore("button"));
    expect(api.asked).toHaveLength(3);
    expect(api.asked[2].request).toMatchObject({ cursor: "cursor-2" });
  });

  it.each([
    ["busy", { status: "busy", retryAfterSeconds: 5 } as const, 6_000],
    ["over the address's limit", { status: "rateLimited", retryAfterSeconds: 30 } as const, 30_000],
  ])("while %s, the button too waits until the wait is over", async (_case, outcome, waitMs) => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));
    await answer(1, outcome);
    expect(moreOf(hook)).toEqual({ status: outcome.status, retryAt: NOW + waitMs });

    now = NOW + waitMs - 1;
    act(() => hook.result.current.loadMore("button"));
    expect(api.asked).toHaveLength(2);

    now = NOW + waitMs;
    act(() => hook.result.current.loadMore("scroll"));
    expect(api.asked).toHaveLength(2);
    act(() => hook.result.current.loadMore("button"));
    expect(api.asked).toHaveLength(3);
  });

  it("a refusal of a next page is a failure of that page, with its id", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));

    await answer(1, { status: "refused", correlationId: "corr-7" });

    expect(moreOf(hook)).toEqual({ status: "failed", correlationId: "corr-7" });
  });
});

describe("a guest at 200 results (SRCH-X4, SCR-MC-05)", () => {
  it("is asked to sign in, and nothing asks for more until then", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));

    await answer(1, { status: "signInRequired" });

    expect(moreOf(hook)).toEqual({ status: "signInRequired" });
    act(() => hook.result.current.loadMore("button"));
    expect(api.asked).toHaveLength(2);
  });

  it("goes on from the same card after sign-in: the guest's pages, then the next one", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));
    await answer(1, { status: "signInRequired" });
    vi.stubGlobal("scrollY", 7_700);
    hook.unmount(); // to the sign-in page: the guest's place is kept as it leaves

    const asUser = runnablePlan(fanSearch, { userId: "user-1" });
    const back = renderHook((current: Props) => useSearchResults(current), {
      initialProps: props({ plan: asUser, userId: "user-1" }),
    });
    await act(async () => {}); // the next page follows once the guest's pages are shown

    expect(cardCountOf(back)).toBe(20);
    expect(window.scrollTo).toHaveBeenLastCalledWith(0, 7_700);
    // No first page again: the next one, with the guest's cursor and the user's token.
    expect(api.asked).toHaveLength(3);
    expect(api.asked[2].request).toMatchObject({ cursor: "cursor-2", isSignedIn: true });

    await answer(2, answered(pageOfFans(21, 40, "cursor-3")));
    expect(cardCountOf(back)).toBe(40);
    expect(storedSearch(asUser.key, now)?.cards).toHaveLength(40);
  });

  it("goes on after sign-in without scrolling when the place could not be kept", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));
    await answer(1, { status: "signInRequired" });
    hook.unmount();
    sessionStorage.clear(); // as when storage is blocked
    vi.mocked(window.scrollTo).mockClear();

    const asUser = runnablePlan(fanSearch, { userId: "user-1" });
    const back = renderHook((current: Props) => useSearchResults(current), {
      initialProps: props({ plan: asUser, userId: "user-1" }),
    });
    await act(async () => {});

    expect(cardCountOf(back)).toBe(20);
    expect(window.scrollTo).not.toHaveBeenCalled();
  });

  it("still waits when a signed-in user is refused on another search meanwhile", async () => {
    const asGuest = await showFirstPage();
    act(() => asGuest.result.current.loadMore("scroll"));
    await answer(1, { status: "signInRequired" });
    asGuest.unmount();

    // Signed in, the visitor opens another search first, and its next page is refused too.
    const lights = runnablePlan(lightSearch, { userId: "user-1" });
    const other = renderHook((current: Props) => useSearchResults(current), {
      initialProps: props({ plan: lights, state: lightSearch, userId: "user-1" }),
    });
    await answer(2, answered(pageOfFans(41, 60, "cursor-lights")));
    act(() => other.result.current.loadMore("scroll"));
    await answer(3, { status: "signInRequired" });
    other.unmount();

    const asUser = runnablePlan(fanSearch, { userId: "user-1" });
    const back = renderHook((current: Props) => useSearchResults(current), {
      initialProps: props({ plan: asUser, userId: "user-1" }),
    });
    await act(async () => {});

    expect(cardCountOf(back)).toBe(20);
    expect(api.asked[4].request).toMatchObject({ cursor: "cursor-2", isSignedIn: true });
  });
});

describe("a cursor over 30 minutes old (07 SR-5)", () => {
  it("starts the list again once from the first page", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));

    await answer(1, { status: "invalidCursor", correlationId: "corr-5" });

    expect(hook.result.current.view).toEqual({ status: "loading" });
    expect(api.asked[2].request).toMatchObject({ cursor: null, limit: 20 });
  });

  it("is the error state the second time in a row, not a loop", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));
    await answer(1, { status: "invalidCursor", correlationId: "corr-5" });
    await answer(2, answered(pageOfFans(1, 20, "cursor-2b")));
    act(() => hook.result.current.loadMore("scroll"));

    await answer(3, { status: "invalidCursor", correlationId: "corr-6" });

    expect(hook.result.current.view).toEqual({ status: "failed", correlationId: "corr-6" });
    expect(api.asked).toHaveLength(4);
  });

  it("may start again later, once a page has loaded since", async () => {
    const hook = await showFirstPage();
    act(() => hook.result.current.loadMore("scroll"));
    await answer(1, { status: "invalidCursor", correlationId: null });
    await answer(2, answered(pageOfFans(1, 20, "cursor-2b")));
    act(() => hook.result.current.loadMore("scroll"));
    await answer(3, answered(pageOfFans(21, 40, "cursor-3b")));
    act(() => hook.result.current.loadMore("scroll"));

    await answer(4, { status: "invalidCursor", correlationId: null });

    expect(hook.result.current.view).toEqual({ status: "loading" });
    expect(api.asked[5].request).toMatchObject({ cursor: null });
  });
});
