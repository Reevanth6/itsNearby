"use client";

import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import type { RunnableSearch } from "@/lib/search-plan";
import { LOADING, SearchRun, type ResultsView } from "@/lib/search-run";

type Input = {
  /** The search to show; null while there is none to run (nothing typed, origin not known yet). */
  plan: RunnableSearch | null;
  /**
   * Counts the searches asked for on this page, so the same search asked again runs again; its new
   * history entry makes it a new search.
   */
  searchCount: number;
};

type Shown = { runId: string; view: ResultsView; scrollY: number | null };

/**
 * Shows one search at a time on the results page (SCR-WC-02, DEC-026): a `SearchRun` for each, and
 * the visitor's place in its list, restored when they return (AC-SRCH-06).
 */
export function useSearchResults({ plan, searchCount }: Input): {
  view: ResultsView;
  loadMore: SearchRun["loadMore"];
  retry: SearchRun["retry"];
} {
  const runId = plan === null ? null : `${searchCount}:${plan.key}`;
  const [shown, setShown] = useState<Shown | null>(null);
  const run = useRef<SearchRun | null>(null);
  // A token refresh makes a new plan for the same key: the run must not start again for it.
  const latestPlan = useRef(plan);
  useLayoutEffect(() => {
    latestPlan.current = plan;
  });
  useManualScrollRestoration();

  // In a layout effect, so a restored list is there in the first paint, without its skeleton.
  useLayoutEffect(() => {
    if (runId === null || latestPlan.current === null) return;
    const search = new SearchRun(latestPlan.current, (view, scrollY) =>
      setShown({ runId, view, scrollY }),
    );
    run.current = search;
    const stopFollowing = followPlace(search);
    search.start();
    return () => {
      stopFollowing();
      search.stop();
      run.current = null;
    };
  }, [runId]);

  // Once the list is rendered: back where the visitor was, or at the top of a new search.
  useLayoutEffect(() => {
    if (shown !== null && shown.scrollY !== null) window.scrollTo(0, shown.scrollY);
  }, [shown]);

  const loadMore = useCallback((by: "scroll" | "button") => run.current?.loadMore(by), []);
  const retry = useCallback(() => run.current?.retry(), []);
  return { view: shown?.runId === runId ? shown.view : LOADING, loadMore, retry };
}

/**
 * Follows the visitor's place while the search is shown, and keeps it when the search or the page
 * is left. It is noted as they scroll: once another search is on its way, the list has already
 * given way to a shorter page, and the window's position with it. Until something scrolls there is
 * nothing to keep, and what was kept before stays. From back or forward on it is noted no more: the
 * browser may scroll for the entry it went to while this list is still there.
 */
function followPlace(search: SearchRun): () => void {
  let scrollY: number | null = null;
  const note = () => {
    scrollY = window.scrollY;
  };
  const keep = () => {
    if (scrollY !== null) search.keepPlace(scrollY);
  };
  const stopNoting = () => window.removeEventListener("scroll", note);
  window.addEventListener("scroll", note, { passive: true });
  window.addEventListener("popstate", stopNoting);
  window.addEventListener("pagehide", keep);
  return () => {
    stopNoting();
    window.removeEventListener("popstate", stopNoting);
    window.removeEventListener("pagehide", keep);
    keep();
  };
}

/**
 * The browser would scroll on back and forward before the list is there; this page does it. Left as
 * "auto", whatever it was: the browser keeps the setting with each history entry and hands it on
 * to the next, so another page would lose the browser's own restoration.
 */
function useManualScrollRestoration(): void {
  useEffect(() => {
    window.history.scrollRestoration = "manual";
    return () => {
      window.history.scrollRestoration = "auto";
    };
  }, []);
}
