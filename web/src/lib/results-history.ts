import { searchedMark } from "@/lib/search-arrival";

// The results page's URL changes (DEC-026). With the History API, which Next.js keeps
// `useSearchParams` in step with, so a filter costs no round trip to the Next.js server.

/** Another search: a new history entry, so Back returns to the one before it. */
export function pushSearch(query: string): void {
  window.history.pushState(null, "", resultsUrl(query));
}

/** The same search asked for again: its entry is as new, without the mark of one that has run. */
export function searchAgain(query: string): void {
  window.history.replaceState(null, "", resultsUrl(query));
}

/**
 * Another URL for the same search, from an effect: the visitor's origin added, or what can't be
 * used taken out. An entry whose search has run stays marked (`search-arrival.ts`).
 *
 * Next.js starts to follow the History API in an effect of its own, which on the first load runs
 * after the page's: a change made before that would go unnoticed, and the entry would lose
 * Next.js's own fields. A microtask comes after all of them.
 */
export function correctSearchUrl(query: string): void {
  const page = window.location.pathname;
  queueMicrotask(() => {
    if (window.location.pathname !== page) return;
    window.history.replaceState(searchedMark(), "", resultsUrl(query));
  });
}

function resultsUrl(query: string): string {
  return query === "" ? window.location.pathname : `${window.location.pathname}?${query}`;
}
