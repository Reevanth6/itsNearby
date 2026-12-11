import { getSession } from "@/lib/auth";
import { arriveAtSearch } from "@/lib/results-history";
import type { SearchPage } from "@/lib/search-answer";
import {
  fetchSearchPage,
  SEARCH_PAGE_SIZE,
  SEARCH_RESTORE_PAGE_SIZE,
  type SearchOutcome,
} from "@/lib/search-api";
import type { RunnableSearch } from "@/lib/search-plan";
import {
  appendPage,
  awaitSignIn,
  dropSearch,
  keepSearch,
  keepSearchProgress,
  resumeAfterSignIn,
  searchProgress,
  storedSearch,
  type StoredSearch,
} from "@/lib/search-store";

// One search of the results page, from its first page to its last (SCR-WC-02, DEC-026).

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

export const LOADING: ResultsView = { status: "loading" };

/** Shows a view; with `scrollY`, at that place once it is rendered, else without scrolling. */
export type ShowResults = (view: ResultsView, scrollY: number | null) => void;

type Unanswered = Exclude<SearchOutcome, { status: "answered" }>;

/**
 * Runs one search: restored when the visitor returns to it, asked for otherwise, and continued page
 * by page. The page makes one per search and stops it before the next: a stopped run shows nothing
 * and keeps nothing, whatever still arrives for it.
 */
export class SearchRun {
  private view: ResultsView = LOADING;
  private request = new AbortController();
  private hasRestarted = false;

  constructor(
    private readonly plan: RunnableSearch,
    private readonly show: ShowResults,
  ) {}

  start(): void {
    const isResumed = resumeAfterSignIn(this.plan.parts, Date.now());
    const isReturn = arriveAtSearch() === "return" || isResumed;
    // A new search asks again and starts at the top, though the same one may still be kept.
    if (!isReturn) dropSearch(this.plan);
    const kept = storedSearch(this.plan.key, Date.now());
    if (kept === null) return void this.loadFirst();
    // A list that was never scrolled has no place kept: it was at the top.
    const scrollY = searchProgress(this.plan.progressKey)?.scrollY ?? 0;
    // SCR-MC-05: after sign-in the list goes on from where the guest's ended. One update for both:
    // of two in a row the page renders only the second, and the place would be lost.
    if (kept.isContinuing && kept.nextCursor !== null) {
      return this.askForMore(kept, kept.nextCursor, scrollY);
    }
    this.update(listed(kept), scrollY);
  }

  /** The page shows another search, or is left. */
  stop(): void {
    this.request.abort();
  }

  /**
   * Asks for the first page again, after a problem or when it takes long (UX-ST-01). Ignored until
   * a refused search's wait is over, and once there is a list.
   */
  retry(): void {
    const { view } = this;
    if (view.status === "listed" || view.status === "needsArea") return;
    if ("retryAt" in view && Date.now() < view.retryAt) return;
    void this.loadFirst();
  }

  /**
   * Asks for the next page: when the list's end comes into view, or by the button. One request at
   * a time, and after a failure only by the button (security review ST-034, S-4).
   */
  loadMore(by: "scroll" | "button"): void {
    if (this.view.status !== "listed") return;
    const { search, more } = this.view;
    if (search.nextCursor === null || !mayAskForMore(more, by, Date.now())) return;
    this.askForMore(search, search.nextCursor);
  }

  /** Keeps how far the visitor is in the list, for when they return to it. */
  keepPlace(scrollY: number): void {
    if (this.view.status !== "listed" || !this.isOfCurrentUser()) return;
    const cardCount = this.view.search.cards.length;
    keepSearchProgress(this.plan.progressKey, { cardCount, scrollY });
  }

  private async loadFirst(): Promise<void> {
    this.request.abort();
    this.request = new AbortController();
    this.update(LOADING);
    // What a returning visitor had, at most 100 cards: two requests of 50, one after the other.
    const progress = searchProgress(this.plan.progressKey);
    const cardsWanted = progress?.cardCount ?? 0;
    const limit = cardsWanted > SEARCH_PAGE_SIZE ? SEARCH_RESTORE_PAGE_SIZE : SEARCH_PAGE_SIZE;
    const first = await this.ask(null, limit);
    if (first === null) return;
    if (first.status !== "answered") return this.update(this.firstPageProblem(first));
    let search = keepSearch(this.plan.key, first.page, Date.now());
    const cursor = search.nextCursor;
    if (cardsWanted > limit && cursor !== null) {
      const second = await this.ask(cursor, limit);
      if (second === null) return;
      // Without the second answer the list stays where it got to.
      if (second.status === "answered") search = this.append(cursor, second.page) ?? search;
    }
    this.update(listed(search), progress?.scrollY ?? 0);
  }

  private askForMore(search: StoredSearch, cursor: string, scrollY: number | null = null): void {
    this.update(listed(search, { status: "loading" }), scrollY);
    void this.loadNext(search, cursor);
  }

  private async loadNext(search: StoredSearch, cursor: string): Promise<void> {
    const outcome = await this.ask(cursor, SEARCH_PAGE_SIZE);
    if (outcome === null) return;
    if (outcome.status === "invalidCursor") return this.restartOnce(outcome);
    if (outcome.status !== "answered") {
      if (outcome.status === "signInRequired" && this.plan.userId === null) {
        awaitSignIn(this.plan.key);
      }
      return this.update(listed(search, moreStateOf(outcome)));
    }
    this.hasRestarted = false;
    const longer = this.append(cursor, outcome.page);
    // A page the store no longer expects is a failure, so the list's end can't ask for it forever.
    this.update(
      longer === null ? listed(search, { status: "failed", correlationId: null }) : listed(longer),
    );
  }

  /** A cursor over 30 minutes old (07 SR-5): from the first page again, once in a row. */
  private restartOnce(expired: Unanswered): void {
    if (this.hasRestarted) return this.update(problemOf(expired));
    this.hasRestarted = true;
    dropSearch(this.plan);
    void this.loadFirst();
  }

  /** An outcome still wanted, or null: the run was stopped, asked again, or its user is gone. */
  private async ask(cursor: string | null, limit: number): Promise<SearchOutcome | null> {
    const { plan, request } = this;
    const { signal } = request;
    const { locale: lang, userId } = plan.parts;
    let outcome: SearchOutcome;
    try {
      outcome = await fetchSearchPage(
        {
          state: plan.state,
          origin: plan.originSent,
          lang,
          cursor,
          limit,
          isSignedIn: userId !== null,
        },
        signal,
      );
    } catch (error) {
      if (signal.aborted) return null;
      console.error("A search ended unexpectedly", error);
      outcome = { status: "failed", correlationId: null };
    }
    return signal.aborted || !this.isOfCurrentUser() ? null : outcome;
  }

  private append(cursor: string, page: SearchPage): StoredSearch | null {
    return appendPage(this.plan.key, cursor, page, Date.now());
  }

  /** A refused first page that was sent without an origin means the API needs one (DEC-016). */
  private firstPageProblem(outcome: Unanswered): ResultsView {
    const needsArea = outcome.status === "refused" && this.plan.originSent === null;
    return needsArea ? { status: "needsArea" } : problemOf(outcome);
  }

  /**
   * Sign-out empties the tab's searches at once, and the page follows a moment later: until then
   * nothing more of the previous user's search may be kept or shown.
   */
  private isOfCurrentUser(): boolean {
    return (getSession().user?.id ?? null) === this.plan.userId;
  }

  private update(view: ResultsView, scrollY: number | null = null): void {
    this.view = view;
    this.show(view, scrollY);
  }
}

function listed(search: StoredSearch, more: MoreState = { status: "ready" }): ResultsView {
  return { status: "listed", search, more };
}

function mayAskForMore(more: MoreState, by: "scroll" | "button", now: number): boolean {
  if (more.status === "ready") return true;
  if (more.status === "loading" || more.status === "signInRequired") return false;
  return by === "button" && (more.status === "failed" || now >= more.retryAt);
}

function moreStateOf(outcome: Unanswered): MoreState {
  return outcome.status === "signInRequired" ? { status: "signInRequired" } : problemOf(outcome);
}

function problemOf(outcome: Unanswered): SearchProblem {
  switch (outcome.status) {
    case "busy": {
      const waitMs = outcome.retryAfterSeconds * 1_000 + Math.random() * BUSY_RETRY_SPREAD_MS;
      return { status: "busy", retryAt: Date.now() + waitMs };
    }
    case "rateLimited":
      return { status: "rateLimited", retryAt: Date.now() + outcome.retryAfterSeconds * 1_000 };
    case "signInRequired":
      // A first page never needs sign-in (the depth cap is on later pages): an API error.
      return { status: "failed", correlationId: null };
    default:
      return { status: "failed", correlationId: outcome.correlationId };
  }
}
