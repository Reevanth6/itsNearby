import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  answered,
  fanSearch,
  lightSearch,
  newHistoryEntry,
  NOW,
  pageOfFans,
  runnablePlan,
  type AskedPage,
} from "@/test/search-results";
import { SearchRun, type ResultsView } from "./search-run";
import { appendPage, clearSearches, searchProgress, storedSearch } from "./search-store";

// ST-035 (SRCH-X3, SRCH-X4, DEC-026): the pages after the first, sign-in at 200 results,
// an expired cursor, and a run that is stopped or whose user has gone.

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

const fans = runnablePlan(fanSearch);
const fansOfUser = runnablePlan(fanSearch, { userId: "user-1" });
let now: number;
let shown: { view: ResultsView; scrollY: number | null }[];

const viewNow = () => shown.at(-1)?.view;
const moreNow = () => {
  const view = viewNow();
  return view?.status === "listed" ? view.more : view;
};
const cardCount = () => {
  const view = viewNow();
  return view?.status === "listed" ? view.search.cards.length : null;
};

function start(plan = fans): SearchRun {
  const run = new SearchRun(plan, (view, scrollY) => shown.push({ view, scrollY }));
  run.start();
  return run;
}

async function answer(index: number, outcome: Parameters<AskedPage["answer"]>[0]): Promise<void> {
  api.asked[index].answer(outcome);
  await new Promise((resolve) => setTimeout(resolve));
}

/** A run with its first 20 cards shown and more to come. */
async function startListed(plan = fans): Promise<SearchRun> {
  const run = start(plan);
  await answer(api.asked.length - 1, answered(pageOfFans(1, 20, "cursor-2")));
  return run;
}

/** A guest's run that has been refused its next page at the depth cap, and left. */
async function leaveForSignIn(): Promise<void> {
  const run = await startListed();
  run.loadMore("scroll");
  await answer(1, { status: "signInRequired" });
  run.keepPlace(7_700);
  run.stop();
  auth.user = { id: "user-1" };
  newHistoryEntry();
}

beforeEach(() => {
  api.asked.length = 0;
  shown = [];
  auth.user = null;
  clearSearches();
  newHistoryEntry();
  now = NOW;
  vi.spyOn(Date, "now").mockImplementation(() => now);
  vi.spyOn(Math, "random").mockReturnValue(0.5);
});

describe("the next page (SRCH-X3)", () => {
  it("is asked for with the list's cursor, and added without scrolling", async () => {
    const run = await startListed();

    run.loadMore("scroll");

    expect(moreNow()).toEqual({ status: "loading" });
    expect(api.asked[1].request).toMatchObject({ cursor: "cursor-2", limit: 20, lang: "en" });
    await answer(1, answered(pageOfFans(21, 40, "cursor-3")));
    expect(moreNow()).toEqual({ status: "ready" });
    expect(cardCount()).toBe(40);
    expect(shown.at(-1)?.scrollY).toBeNull();
  });

  it("is not asked for past the end of the list, or before there is one", async () => {
    const run = start();
    run.loadMore("button");
    await answer(0, answered(pageOfFans(1, 12, null)));

    run.loadMore("button");

    expect(api.asked).toHaveLength(1);
  });

  it("is asked for once when scrolling and the button ask together (race 2)", async () => {
    const run = await startListed();

    run.loadMore("scroll");
    run.loadMore("button");
    run.loadMore("scroll");

    expect(api.asked).toHaveLength(2);
  });

  it("that the store no longer expects is a failure, which scrolling can't repeat", async () => {
    const run = await startListed();
    run.loadMore("scroll");
    clearSearches();

    await answer(1, answered(pageOfFans(21, 40, "cursor-3")));

    expect(cardCount()).toBe(20);
    expect(moreNow()).toEqual({ status: "failed", correlationId: null });
    run.loadMore("scroll");
    expect(api.asked).toHaveLength(2);
  });
});

describe("after a next page fails, only the button asks again (S-4)", () => {
  it("a failure keeps the cards, and is not retried by scrolling", async () => {
    const run = await startListed();
    run.loadMore("scroll");
    await answer(1, { status: "failed", correlationId: "corr-9" });

    expect(cardCount()).toBe(20);
    expect(moreNow()).toEqual({ status: "failed", correlationId: "corr-9" });
    run.loadMore("scroll");
    expect(api.asked).toHaveLength(2);
    run.loadMore("button");
    expect(api.asked[2].request).toMatchObject({ cursor: "cursor-2" });
  });

  it.each([
    ["busy", { status: "busy", retryAfterSeconds: 5 } as const, 6_000],
    ["over the address's limit", { status: "rateLimited", retryAfterSeconds: 30 } as const, 30_000],
  ])("while %s, the button too waits until the wait is over", async (_case, outcome, waitMs) => {
    const run = await startListed();
    run.loadMore("scroll");
    await answer(1, outcome);
    expect(moreNow()).toEqual({ status: outcome.status, retryAt: NOW + waitMs });

    now = NOW + waitMs - 1;
    run.loadMore("button");
    expect(api.asked).toHaveLength(2);

    now = NOW + waitMs;
    run.loadMore("scroll");
    expect(api.asked).toHaveLength(2);
    run.loadMore("button");
    expect(api.asked).toHaveLength(3);
  });
});

describe("a guest at 200 results (SRCH-X4, SCR-MC-05)", () => {
  it("is asked to sign in, and nothing asks for more until then", async () => {
    const run = await startListed();
    run.loadMore("scroll");

    await answer(1, { status: "signInRequired" });

    expect(moreNow()).toEqual({ status: "signInRequired" });
    run.loadMore("button");
    expect(api.asked).toHaveLength(2);
  });

  it("goes on after sign-in: the guest's cards and place, then the next page", async () => {
    await leaveForSignIn();
    shown = [];

    start(fansOfUser);

    // In one update: of two in a row the page would render only the second.
    expect(shown).toHaveLength(1);
    expect(shown[0]).toMatchObject({
      view: { status: "listed", more: { status: "loading" } },
      scrollY: 7_700,
    });
    // No first page again: the next one, with the guest's cursor and the user's token.
    expect(api.asked).toHaveLength(3);
    expect(api.asked[2].request).toMatchObject({ cursor: "cursor-2", isSignedIn: true });
    await answer(2, answered(pageOfFans(21, 40, "cursor-3")));
    expect(storedSearch(fansOfUser.key, now)?.cards).toHaveLength(40);
  });

  it("shows the guest's list as it is when it had no more pages after all", async () => {
    const run = await startListed();
    run.loadMore("scroll");
    await answer(1, { status: "signInRequired" });
    appendPage(fans.key, "cursor-2", pageOfFans(21, 22, null), now);
    auth.user = { id: "user-1" };
    newHistoryEntry();

    start(fansOfUser);

    expect(moreNow()).toEqual({ status: "ready" });
    expect(api.asked).toHaveLength(2);
  });

  it("goes on after sign-in when the run starts twice (StrictMode, race 7)", async () => {
    await leaveForSignIn();

    start(fansOfUser).stop();
    start(fansOfUser);

    expect(cardCount()).toBe(20);
    expect(
      api.asked.slice(2).map(({ request, signal }) => [request.cursor, signal.aborted]),
    ).toEqual([
      ["cursor-2", true],
      ["cursor-2", false],
    ]);
  });

  it("still waits when a signed-in user is refused on another search meanwhile", async () => {
    await leaveForSignIn();
    const lights = await startListed(runnablePlan(lightSearch, { userId: "user-1" }));
    lights.loadMore("scroll");
    await answer(3, { status: "signInRequired" });
    lights.stop();
    newHistoryEntry();

    start(fansOfUser);

    expect(api.asked[4].request).toMatchObject({ cursor: "cursor-2", isSignedIn: true });
  });
});

describe("a cursor over 30 minutes old (07 SR-5)", () => {
  it("starts the list again once, from the first page and at the top", async () => {
    const run = await startListed();
    run.keepPlace(900);
    run.loadMore("scroll");

    await answer(1, { status: "invalidCursor", correlationId: "corr-5" });

    expect(viewNow()).toEqual({ status: "loading" });
    expect(api.asked[2].request).toMatchObject({ cursor: null, limit: 20 });
    await answer(2, answered(pageOfFans(1, 20)));
    expect(shown.at(-1)?.scrollY).toBe(0);
  });

  it("is the error state the second time in a row, not a loop", async () => {
    const run = await startListed();
    run.loadMore("scroll");
    await answer(1, { status: "invalidCursor", correlationId: "corr-5" });
    await answer(2, answered(pageOfFans(1, 20, "cursor-2b")));
    run.loadMore("scroll");

    await answer(3, { status: "invalidCursor", correlationId: "corr-6" });

    expect(viewNow()).toEqual({ status: "failed", correlationId: "corr-6" });
    expect(api.asked).toHaveLength(4);
  });

  it("may start again later, once a page has loaded since", async () => {
    const run = await startListed();
    run.loadMore("scroll");
    await answer(1, { status: "invalidCursor", correlationId: null });
    await answer(2, answered(pageOfFans(1, 20, "cursor-2b")));
    run.loadMore("scroll");
    await answer(3, answered(pageOfFans(21, 40, "cursor-3b")));
    run.loadMore("scroll");

    await answer(4, { status: "invalidCursor", correlationId: null });

    expect(viewNow()).toEqual({ status: "loading" });
  });
});

describe("a run that is stopped (race 1)", () => {
  it("aborts its request, and shows and keeps nothing that still arrives", async () => {
    const run = start();

    run.stop();
    await answer(0, answered(pageOfFans(1, 20)));

    expect(api.asked[0].signal.aborted).toBe(true);
    expect(viewNow()).toEqual({ status: "loading" });
    expect(storedSearch(fans.key, now)).toBeNull();
  });

  it("drops an answer that had arrived just before it was stopped", async () => {
    const run = start();

    api.asked[0].answer(answered(pageOfFans(1, 20)));
    run.stop();
    await new Promise((resolve) => setTimeout(resolve));

    expect(viewNow()).toEqual({ status: "loading" });
    expect(storedSearch(fans.key, now)).toBeNull();
  });
});

describe("the user signs out or another takes over while the run is still there (race 3)", () => {
  it.each([
    ["signed out", null],
    ["replaced", { id: "user-2" }],
  ])("%s: nothing more of their search is shown or kept", async (_case, next) => {
    auth.user = { id: "user-1" };
    const run = await startListed(fansOfUser);
    run.loadMore("scroll");
    const before = shown.length;

    auth.user = next;
    clearSearches(); // as ForgetSearches does when the session changes
    await answer(1, answered(pageOfFans(21, 40)));
    run.keepPlace(1_200);

    expect(shown).toHaveLength(before);
    expect(storedSearch(fansOfUser.key, now)).toBeNull();
    expect(searchProgress(fansOfUser.progressKey)).toBeNull();
  });
});

describe("the visitor's place", () => {
  it("is kept with the number of cards, once there is a list", async () => {
    const run = start();
    run.keepPlace(300);
    expect(searchProgress(fans.progressKey)).toBeNull();
    await answer(0, answered(pageOfFans(1, 20)));

    run.keepPlace(1_250);

    expect(searchProgress(fans.progressKey)).toEqual({ cardCount: 20, scrollY: 1_250 });
  });
});
