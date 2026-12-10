// Whether the visitor came back to a search or started one (SRCH-06, DEC-026). A search is restored
// only on a return: back or forward within the site, a reload, or back to a document that was
// unloaded. A submit, a suggestion, a category link or a typed URL is a new search: it asks again
// and starts at the top.

export type SearchArrival = "return" | "new";

let hasTraversedHistory = false;
let hasShownASearch = false;
let last: { search: string; arrival: SearchArrival } | null = null;

/** Notes back and forward within the site; returns the function that stops listening. */
export function watchHistoryTraversals(): () => void {
  const onTraversal = () => {
    hasTraversedHistory = true;
  };
  window.addEventListener("popstate", onTraversal);
  return () => window.removeEventListener("popstate", onTraversal);
}

/**
 * How the visitor arrived at `search` (its key and the count of searches asked for on this page).
 * Asked again for the search just answered for, it says the same: an effect can run twice for one
 * arrival (React StrictMode), and the second run must not take a return for a new search.
 */
export function searchArrival(search: string): SearchArrival {
  if (last?.search === search) return last.arrival;
  const arrival = hasTraversedHistory || isReturnToDocument() ? "return" : "new";
  hasTraversedHistory = false;
  hasShownASearch = true;
  last = { search, arrival };
  return arrival;
}

/**
 * The document itself was reloaded, or reached by back or forward after it had been unloaded, and
 * this is its first search. Only when the document was loaded at the results page: a reload of the
 * home page followed by a search is a new search.
 */
function isReturnToDocument(): boolean {
  if (hasShownASearch) return false;
  const [entry] = performance.getEntriesByType("navigation") as PerformanceNavigationTiming[];
  if (entry === undefined) return false;
  const isReturn = entry.type === "reload" || entry.type === "back_forward";
  return isReturn && new URL(entry.name).pathname === window.location.pathname;
}
