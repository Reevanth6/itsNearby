"use client";

import {
  useCallback,
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type Dispatch,
  type RefObject,
  type SetStateAction,
} from "react";
import type { Locale } from "@/lib/i18n";
import {
  fetchSearchPage,
  SEARCH_PAGE_SIZE,
  SEARCH_RESTORE_PAGE_SIZE,
  type SearchOutcome,
  type SearchRequest,
} from "@/lib/search-api";
import { searchArrival } from "@/lib/search-arrival";
import type { SearchPlan } from "@/lib/search-plan";
import {
  appendPage,
  awaitSignIn,
  clearSearches,
  dropSearch,
  dropSearchProgress,
  keepSearch,
  keepSearchProgress,
  progressKeyOf,
  resumeAfterSignIn,
  searchProgress,
  storedSearch,
  type StoredSearch,
} from "@/lib/search-store";
import type { SearchState } from "@/lib/search-url";

// One search of the results page, from its first page to its last (SCR-WC-02, DEC-026): asked by
// the browser, restored when the visitor returns to it, started afresh otherwise.

/** DEC-025 item 2, security review ST-034 S-4: refused clients don't all come back at once. */
const BUSY_RETRY_SPREAD_MS = 2_000;

/** What stopped a page from loading, the first or a later one. */
export type SearchProblem =
  /** 503: refused, not empty; the visitor may try again after `retryAt` (ms). */
  | { status: "busy"; retryAt: number }
  /** 429: this address's limit; the visitor may try again after `retryAt` (ms). */
  | { status: "rateLimited"; retryAt: number }
  | { status: "failed"; correlationId: string | null };

export type MoreState =
  | { status: "ready" }
  | { status: "loading" }
  /** A guest at 200 results (SRCH-X4): the list goes on after sign-in. */
  | { status: "signInRequired" }
  | SearchProblem;

export type ResultsView =
  | { status: "loading" }
  | { status: "listed"; search: StoredSearch; more: MoreState }
  /** The API needs an origin for this query (DEC-016): the page asks for an area. */
  | { status: "needsArea" }
  | SearchProblem;

export type RunnableSearch = Extract<SearchPlan, { kind: "search" }>;

type Input = {
  /** The search to show; null while there is none to run (nothing typed, origin not known yet). */
  plan: RunnableSearch | null;
  state: SearchState;
  locale: Locale;
  /** The signed-in user's id; null for a guest and while the session isn't known. */
  userId: string | null;
  /** Counts the searches asked for on this page, so the same search asked again runs again. */
  searchCount: number;
};

/** What the latest render knows, for effects and callbacks that must not run again for it. */
type Latest = Omit<Input, "userId" | "searchCount"> & { run: string | null; view: ResultsView };

type Shown = { run: string; view: ResultsView } | null;

type Unanswered = Exclude<SearchOutcome, { status: "answered" }>;

const LOADING: ResultsView = { status: "loading" };
const READY: MoreState = { status: "ready" };

export function useSearchResults({ plan, state, locale, userId, searchCount }: Input): {
  view: ResultsView;
  /** Asks for the next page: when the list's end comes into view, or by the button. */
  loadMore: (by: "scroll" | "button") => void;
  /** Asks again after a problem with the first page; ignored until its wait is over. */
  retry: () => void;
} {
  const [restartCount, setRestartCount] = useState(0);
  const run = plan === null ? null : `${searchCount}:${restartCount}:${plan.key}`;
  const [shown, setShown] = useState<Shown>(null);
  const view = run !== null && shown?.run === run ? shown.view : LOADING;
  const latest = useRef<Latest>({ plan, state, locale, run, view });
  useLayoutEffect(() => {
    latest.current = { plan, state, locale, run, view };
  });
  const restart = useCallback(() => setRestartCount((count) => count + 1), []);

  useForgottenOnUserChange(userId);
  const moreRequest = useRef<AbortController | null>(null);
  const loadMore = useLoadMore({ latest, setShown, moreRequest, restart });
  useFirstPage({
    run,
    isListed: view.status === "listed",
    latest,
    setShown,
    moreRequest,
    loadMore,
  });
  useKeptProgress(run, latest);

  const retry = useCallback(() => {
    const seen = latest.current.view;
    if (seen.status !== "busy" && seen.status !== "rateLimited" && seen.status !== "failed") return;
    if (seen.status !== "failed" && Date.now() < seen.retryAt) return;
    restart();
  }, [restart]);

  return { view, loadMore, retry };
}

/**
 * Sign-out or another user: nothing of the previous asker's searches stays in the tab. Declared
 * before the search's own effect, so the store is empty before the new asker's search starts.
 */
function useForgottenOnUserChange(userId: string | null): void {
  const lastUserId = useRef(userId);
  useEffect(() => {
    const previous = lastUserId.current;
    lastUserId.current = userId;
    if (previous !== null && previous !== userId) clearSearches();
  }, [userId]);
}

type FirstPageInput = {
  run: string | null;
  /** The search of `run` is on the page. */
  isListed: boolean;
  latest: RefObject<Latest>;
  setShown: Dispatch<SetStateAction<Shown>>;
  moreRequest: RefObject<AbortController | null>;
  loadMore: (by: "scroll" | "button") => void;
};

/** Shows each search once: when `run` changes, the search before it is aborted and dropped. */
function useFirstPage(input: FirstPageInput): void {
  const { run, isListed, latest, setShown, moreRequest, loadMore } = input;
  const [scrollTarget, setScrollTarget] = useState<number | null>(null);
  const [continuing, setContinuing] = useState<string | null>(null);

  useEffect(() => {
    const { plan, state, locale } = latest.current;
    if (run === null || plan === null) return;
    const controller = new AbortController();
    const show = (view: ResultsView, scrollY: number | null = null) => {
      setShown({ run, view });
      setScrollTarget(scrollY);
    };
    const request = requestOf(plan, state, locale);
    firstPage({ plan, run, request, signal: controller.signal, show }).then(
      (isContinuing) => setContinuing(isContinuing ? run : null),
      () => {
        // Only an abort rejects: the search was replaced, and its answer is no longer wanted.
      },
    );
    return () => {
      controller.abort();
      moreRequest.current?.abort();
      moreRequest.current = null;
    };
  }, [run, latest, setShown, moreRequest]);

  // After the list has rendered: back where the visitor was, or at the top of a new search.
  useLayoutEffect(() => {
    if (scrollTarget === null) return;
    window.scrollTo(0, scrollTarget);
    setScrollTarget(null);
  }, [scrollTarget]);

  // The list goes on after sign-in (SCR-MC-05): the next page follows once the guest's are shown.
  useEffect(() => {
    if (continuing === null || continuing !== run || !isListed) return;
    setContinuing(null);
    loadMore("button");
  }, [continuing, run, isListed, loadMore]);
}

/** Where the visitor was, kept for a reload: when the search is left, and when the page is. */
function useKeptProgress(run: string | null, latest: RefObject<Latest>): void {
  useLayoutEffect(() => {
    if (run === null) return;
    const keep = () => {
      const { plan, view, run: latestRun } = latest.current;
      if (plan === null || latestRun !== run || view.status !== "listed") return;
      keepSearchProgress(plan.progressKey, {
        cardCount: view.search.cards.length,
        scrollY: window.scrollY,
      });
    };
    window.addEventListener("pagehide", keep);
    return () => {
      window.removeEventListener("pagehide", keep);
      keep();
    };
  }, [run, latest]);
}

type LoadMoreInput = {
  latest: RefObject<Latest>;
  setShown: Dispatch<SetStateAction<Shown>>;
  moreRequest: RefObject<AbortController | null>;
  restart: () => void;
};

function useLoadMore({ latest, setShown, moreRequest, restart }: LoadMoreInput) {
  // The search whose expired cursor restarted it: a second expiry in a row is an error.
  const cursorRestart = useRef<string | null>(null);

  return useCallback(
    (by: "scroll" | "button") => {
      const { plan, state, locale, run, view } = latest.current;
      if (plan === null || run === null || view.status !== "listed") return;
      const cursor = view.search.nextCursor;
      // One next-page request at a time: the ref says so before the next render can.
      if (cursor === null || moreRequest.current !== null) return;
      if (!mayAskForMore(view.more, by, Date.now())) return;

      const controller = new AbortController();
      moreRequest.current = controller;
      const showList = (search: StoredSearch, more: MoreState) =>
        setShown({ run, view: { status: "listed", search, more } });
      showList(view.search, { status: "loading" });
      const request = { ...requestOf(plan, state, locale), cursor, limit: SEARCH_PAGE_SIZE };
      fetchSearchPage(request, controller.signal).then(
        (outcome) => {
          moreRequest.current = null;
          if (outcome.status === "invalidCursor") {
            // Over 30 minutes old: the list starts again once; a second time is an error.
            if (cursorRestart.current === plan.key) {
              return setShown({ run, view: problemOf(outcome, Date.now()) });
            }
            cursorRestart.current = plan.key;
            return restart();
          }
          if (outcome.status === "signInRequired" && plan.userId === null) awaitSignIn(plan.key);
          if (outcome.status !== "answered") {
            return showList(view.search, moreStateOf(outcome, Date.now()));
          }
          cursorRestart.current = null;
          const longer = appendPage(plan.key, cursor, outcome.page, Date.now());
          // Null: the search no longer expects this page; what is shown stays.
          showList(longer ?? view.search, READY);
        },
        () => {
          // Only an abort rejects: the search was replaced, and with it this request.
        },
      );
    },
    [latest, setShown, moreRequest, restart],
  );
}

type FirstPageRun = {
  plan: RunnableSearch;
  run: string;
  request: Omit<SearchRequest, "cursor" | "limit">;
  signal: AbortSignal;
  show: (view: ResultsView, scrollY?: number | null) => void;
};

/**
 * Shows the search: restored when the visitor returns to it, asked for otherwise. Resolves to true
 * when the next page should follow at once (the list goes on after sign-in); rejects on an abort.
 */
async function firstPage({ plan, run, request, signal, show }: FirstPageRun): Promise<boolean> {
  const resumed = resumeAfterSignIn(plan.parts, Date.now());
  if (resumed !== null) {
    // The guest's place in the list is the user's now: it was kept under the guest's key.
    const asGuest = searchProgress(progressKeyOf({ ...plan.parts, userId: null }));
    show({ status: "listed", search: resumed, more: READY }, asGuest?.scrollY ?? null);
    return true;
  }
  const progress = searchProgress(plan.progressKey);

  const isReturn = searchArrival(run) === "return";
  const kept = isReturn ? storedSearch(plan.key, Date.now()) : null;
  if (kept !== null) {
    show({ status: "listed", search: kept, more: READY }, progress?.scrollY ?? null);
    return false;
  }
  if (!isReturn) {
    dropSearch(plan.key);
    dropSearchProgress(plan.progressKey);
  }

  // A reload loads the cards the visitor had, at most 100: two requests of 50, one after the other.
  const cardsWanted = isReturn ? (progress?.cardCount ?? 0) : 0;
  const limit = cardsWanted > SEARCH_PAGE_SIZE ? SEARCH_RESTORE_PAGE_SIZE : SEARCH_PAGE_SIZE;
  const outcome = await fetchSearchPage({ ...request, cursor: null, limit }, signal);
  if (outcome.status !== "answered") {
    show(firstPageProblemOf(outcome, plan, Date.now()));
    return false;
  }
  let search = keepSearch(plan.key, outcome.page, Date.now());
  const cursor = search.nextCursor;
  if (cardsWanted > limit && cursor !== null) {
    const second = await fetchSearchPage({ ...request, cursor, limit }, signal);
    if (second.status === "answered") {
      search = appendPage(plan.key, cursor, second.page, Date.now()) ?? search;
    }
  }
  show({ status: "listed", search, more: READY }, isReturn ? (progress?.scrollY ?? 0) : 0);
  return false;
}

function requestOf(
  plan: RunnableSearch,
  state: SearchState,
  lang: Locale,
): Omit<SearchRequest, "cursor" | "limit"> {
  return { state, origin: plan.originSent, lang, isSignedIn: plan.userId !== null };
}

/**
 * After a next page fails, only the button asks again, and not before its wait is over: the list's
 * end coming into view never retries by itself (security review ST-034, S-4).
 */
function mayAskForMore(more: MoreState, by: "scroll" | "button", now: number): boolean {
  if (more.status === "ready") return true;
  if (more.status === "loading" || more.status === "signInRequired") return false;
  return by === "button" && (more.status === "failed" || now >= more.retryAt);
}

function moreStateOf(outcome: Unanswered, now: number): MoreState {
  return outcome.status === "signInRequired"
    ? { status: "signInRequired" }
    : problemOf(outcome, now);
}

/** A refused first page that was sent without an origin means the API needs one (DEC-016). */
function firstPageProblemOf(outcome: Unanswered, plan: RunnableSearch, now: number): ResultsView {
  if (outcome.status === "refused" && plan.originSent === null) return { status: "needsArea" };
  return problemOf(outcome, now);
}

function problemOf(outcome: Unanswered, now: number): SearchProblem {
  switch (outcome.status) {
    case "busy": {
      const spread = Math.random() * BUSY_RETRY_SPREAD_MS;
      return { status: "busy", retryAt: now + outcome.retryAfterSeconds * 1_000 + spread };
    }
    case "rateLimited":
      return { status: "rateLimited", retryAt: now + outcome.retryAfterSeconds * 1_000 };
    case "signInRequired":
      // A first page never needs sign-in (the depth cap is on later pages): an API error.
      return { status: "failed", correlationId: null };
    default:
      return { status: "failed", correlationId: outcome.correlationId };
  }
}
