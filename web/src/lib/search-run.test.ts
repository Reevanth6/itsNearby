import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  answered,
  fanSearch,
  newHistoryEntry,
  NOW,
  pageOfFans,
  runnablePlan,
  type AskedPage,
} from "@/test/search-results";
import { SearchRun, type ResultsView } from "./search-run";
import {
  clearSearches,
  keepSearch,
  keepSearchProgress,
  searchProgress,
  storedSearch,
} from "./search-store";

// ST-035 (SCR-WC-02, SRCH-06, DEC-026): a search's first page: new or returned to, what stops it,
// and trying again. The pages after it are in search-run.more.test.ts.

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
let now: number;
let shown: { view: ResultsView; scrollY: number | null }[];

const latest = () => shown.at(-1);

function start(plan = fans): SearchRun {
  const run = new SearchRun(plan, (view, scrollY) => shown.push({ view, scrollY }));
  run.start();
  return run;
}

/** Answers the request and lets the run go on from there. */
async function answer(index: number, outcome: Parameters<AskedPage["answer"]>[0]): Promise<void> {
  api.asked[index].answer(outcome);
  await new Promise((resolve) => setTimeout(resolve));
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

describe("a new search", () => {
  it("asks for the first page, shows it at the top, and keeps it", async () => {
    start();

    expect(shown).toEqual([{ view: { status: "loading" }, scrollY: null }]);
    expect(api.asked[0].request).toEqual({
      state: fanSearch,
      origin: { lat: 12.935, lon: 77.624 },
      lang: "en",
      isSignedIn: false,
      cursor: null,
      limit: 20,
    });

    await answer(0, answered(pageOfFans(1, 20, "cursor-2")));

    const kept = storedSearch(fans.key, now);
    expect(kept?.cards).toHaveLength(20);
    expect(latest()).toEqual({
      view: { status: "listed", search: kept, more: { status: "ready" } },
      scrollY: 0,
    });
  });

  it("carries the user's token and language when signed in on the Kannada site", () => {
    auth.user = { id: "user-1" };

    start(runnablePlan(fanSearch, { userId: "user-1", locale: "kn" }));

    expect(api.asked[0].request).toMatchObject({ lang: "kn", isSignedIn: true });
  });

  it("asks again at the top, though the same search and the place in it are still kept", () => {
    keepSearch(fans.key, pageOfFans(1, 40), now);
    keepSearchProgress(fans.progressKey, { cardCount: 40, scrollY: 900 });

    start();

    expect(api.asked[0].request).toMatchObject({ limit: 20 });
    expect(storedSearch(fans.key, now)).toBeNull();
    expect(searchProgress(fans.progressKey)).toBeNull();
  });
});

describe("a search the visitor returns to (SRCH-06, AC-SRCH-06)", () => {
  beforeEach(() => {
    // The entry's search ran before: as after back, forward or a reload.
    start().stop();
    api.asked.length = 0;
    shown = [];
  });

  it("shows the same cards at the same place, and asks nothing", () => {
    const kept = keepSearch(fans.key, pageOfFans(1, 40, "cursor-3"), now);
    keepSearchProgress(fans.progressKey, { cardCount: 40, scrollY: 2_300 });

    start();

    expect(shown).toEqual([
      { view: { status: "listed", search: kept, more: { status: "ready" } }, scrollY: 2_300 },
    ]);
    expect(api.asked).toHaveLength(0);
  });

  it("shows a list that was never scrolled from its top, wherever the window is now", () => {
    keepSearch(fans.key, pageOfFans(1, 20), now);

    start();

    expect(latest()).toMatchObject({ view: { status: "listed" }, scrollY: 0 });
  });

  it("after a reload, loads its 60 cards with two requests of 50, then scrolls back", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });

    start();
    expect(api.asked[0].request).toMatchObject({ cursor: null, limit: 50 });
    await answer(0, answered(pageOfFans(1, 50, "cursor-51")));
    expect(latest()?.view).toEqual({ status: "loading" });
    expect(api.asked[1].request).toMatchObject({ cursor: "cursor-51", limit: 50 });
    await answer(1, answered(pageOfFans(51, 100, "cursor-101")));

    expect(latest()).toMatchObject({ view: { status: "listed" }, scrollY: 4_100 });
    expect(storedSearch(fans.key, now)?.cards).toHaveLength(100);
    expect(api.asked).toHaveLength(2);
  });

  it("after a reload, stays where it got to when the second request fails", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });

    start();
    await answer(0, answered(pageOfFans(1, 50, "cursor-51")));
    await answer(1, { status: "busy", retryAfterSeconds: 5 });

    expect(latest()?.view).toEqual({
      status: "listed",
      search: storedSearch(fans.key, now),
      more: { status: "ready" },
    });
    expect(storedSearch(fans.key, now)).toMatchObject({ nextCursor: "cursor-51" });
  });

  it("after a reload, keeps the first answer when the second no longer fits it", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });

    start();
    await answer(0, answered(pageOfFans(1, 50, "cursor-51")));
    clearSearches();
    await answer(1, answered(pageOfFans(51, 100)));

    expect(latest()?.view).toMatchObject({ search: { nextCursor: "cursor-51" } });
  });

  it("shows nothing when it is stopped between the two requests", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });
    const run = start();
    await answer(0, answered(pageOfFans(1, 50, "cursor-51")));

    run.stop();
    await answer(1, answered(pageOfFans(51, 100)));

    expect(latest()?.view).toEqual({ status: "loading" });
  });

  it.each([
    ["up to 20 cards", { cardCount: 20, scrollY: 300 }, 20],
    ["21 to 50 cards", { cardCount: 35, scrollY: 1_500 }, 50],
  ])("after a reload with %s, asks once", async (_case, progress, limit) => {
    keepSearchProgress(fans.progressKey, progress);

    start();
    await answer(0, answered(pageOfFans(1, limit, "cursor-next")));

    expect(api.asked).toHaveLength(1);
    expect(api.asked[0].request).toMatchObject({ limit });
    expect(latest()?.scrollY).toBe(progress.scrollY);
  });

  it("after a reload, doesn't ask past the end of a list that has become shorter", async () => {
    keepSearchProgress(fans.progressKey, { cardCount: 60, scrollY: 4_100 });

    start();
    await answer(0, answered(pageOfFans(1, 30, null)));

    expect(api.asked).toHaveLength(1);
  });

  it("starts at the top of a search it has no place for", async () => {
    start();
    await answer(0, answered(pageOfFans(1, 20)));

    expect(latest()?.scrollY).toBe(0);
  });
});

describe("what stops a first page", () => {
  it("503 is busy, never 'no results', and the wait is spread between clients", async () => {
    start();

    await answer(0, { status: "busy", retryAfterSeconds: 5 });

    // 5 s, and half of the 2 s spread.
    expect(latest()?.view).toEqual({ status: "busy", retryAt: NOW + 6_000 });
  });

  it("429 waits exactly as long as the API says", async () => {
    start();

    await answer(0, { status: "rateLimited", retryAfterSeconds: 60 });

    expect(latest()?.view).toEqual({ status: "rateLimited", retryAt: NOW + 60_000 });
  });

  it.each([
    ["a failure", { status: "failed", correlationId: "corr-1" } as const, "corr-1"],
    [
      "a refusal, with an origin",
      { status: "refused", correlationId: "corr-2" } as const,
      "corr-2",
    ],
    ["an expired cursor", { status: "invalidCursor", correlationId: null } as const, null],
    ["a demand for sign-in", { status: "signInRequired" } as const, null],
  ])("%s is the error state, with the request's id (UX-ST-03)", async (_case, outcome, id) => {
    start();

    await answer(0, outcome);

    expect(latest()?.view).toEqual({ status: "failed", correlationId: id });
  });

  it("an error the client didn't expect is the error state too, and is logged", async () => {
    const logged = vi.spyOn(console, "error").mockImplementation(() => {});
    const error = new Error("a bug");
    start();

    api.asked[0].fail(error);
    await vi.waitFor(() => expect(shown).toHaveLength(2));

    expect(latest()?.view).toEqual({ status: "failed", correlationId: null });
    expect(logged).toHaveBeenCalledWith("A search ended unexpectedly", error);
  });

  it("a refusal of a search sent without an origin asks for an area (DEC-016)", async () => {
    start({ ...fans, originSent: null });

    await answer(0, { status: "refused", correlationId: "corr-3" });

    expect(latest()?.view).toEqual({ status: "needsArea" });
  });
});

describe("trying again", () => {
  it("asks again at once after a failure", async () => {
    const run = start();
    await answer(0, { status: "failed", correlationId: null });

    run.retry();

    expect(latest()?.view).toEqual({ status: "loading" });
    expect(api.asked).toHaveLength(2);
  });

  it("replaces a first page that takes long (UX-ST-01)", async () => {
    const run = start();

    run.retry();

    expect(api.asked[0].signal.aborted).toBe(true);
    await answer(1, answered(pageOfFans(1, 20)));
    expect(latest()?.view.status).toBe("listed");
  });

  it.each([
    ["busy", { status: "busy", retryAfterSeconds: 5 } as const, 6_000],
    ["over the address's limit", { status: "rateLimited", retryAfterSeconds: 60 } as const, 60_000],
  ])("is ignored while %s, until the wait is over (S-4)", async (_case, outcome, waitMs) => {
    const run = start();
    await answer(0, outcome);

    now = NOW + waitMs - 1;
    run.retry();
    expect(api.asked).toHaveLength(1);

    now = NOW + waitMs;
    run.retry();
    expect(api.asked).toHaveLength(2);
  });

  it("keeps the place of a visitor whose reload failed", async () => {
    start().stop();
    keepSearchProgress(fans.progressKey, { cardCount: 40, scrollY: 2_300 });
    const run = start();
    await answer(1, { status: "failed", correlationId: null });

    run.retry();
    expect(api.asked[2].request).toMatchObject({ limit: 50 });
    await answer(2, answered(pageOfFans(1, 50)));

    expect(latest()?.scrollY).toBe(2_300);
  });

  it.each([
    ["there is a list", fans, answered(pageOfFans(1, 20))],
    [
      "an area is needed",
      { ...fans, originSent: null },
      { status: "refused", correlationId: null } as const,
    ],
  ])("does nothing once %s", async (_case, plan, outcome) => {
    const run = start(plan);
    await answer(0, outcome);

    run.retry();

    expect(api.asked).toHaveLength(1);
  });
});
