// Whether the visitor came back to a search or started one (SRCH-06, DEC-026). The browser keeps a
// state object with every history entry, across back, forward, a reload and an unloaded document.
// An entry whose search has run is marked there, so coming to a marked entry is a return. A submit,
// a suggestion, a link or a typed address makes a new entry, which has no mark: a new search.

export type SearchArrival = "return" | "new";

const SEARCHED = "itsnearbySearched";

/** The entry's mark, for a change of its URL that leaves its search the same; empty without one. */
export function searchedMark(): Record<string, true> {
  const state = window.history.state as Record<string, unknown> | null;
  return state?.[SEARCHED] === true ? { [SEARCHED]: true } : {};
}

/** How the visitor arrived at the current history entry, which is marked from now on. */
export function arriveAtSearch(): SearchArrival {
  const state = window.history.state as Record<string, unknown> | null;
  if (state?.[SEARCHED] === true) return "return";
  // With what is there: Next.js keeps its own fields in it, and reloads the document on the way
  // back to an entry that has lost them.
  window.history.replaceState({ ...state, [SEARCHED]: true }, "");
  return "new";
}
