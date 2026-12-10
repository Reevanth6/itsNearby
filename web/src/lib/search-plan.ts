import type { Session } from "@/lib/auth";
import type { Locale } from "@/lib/i18n";
import { originPoint, roundedPoint, type Origin, type Point } from "@/lib/location";
import { progressKeyOf, searchKeyOf, type SearchKeyParts } from "@/lib/search-store";
import { hasSomethingToSearch, writeSearchState, type SearchState } from "@/lib/search-url";

// What the results page does for a URL, a visitor's origin and a session (DEC-026, LOC-01.9 on
// this page): the origin of a search is what its URL says; the visitor's own origin decides only
// where a search without one starts.

export type SearchPlan =
  /** No query and no category: nothing to search. */
  | { kind: "nothing" }
  /** The origin or the session is not known yet: the skeleton. */
  | { kind: "waiting" }
  /** A category browse with no origin at all: ask for an area first (DEC-016). */
  | { kind: "needsArea" }
  /** The visitor's chosen origin goes into the URL first, then the search runs from it. */
  | { kind: "adoptOrigin"; point: Point }
  | RunnableSearch;

export type RunnableSearch = {
  kind: "search";
  /** The URL's search: `key` names it too, so a run never changes its search. */
  state: SearchState;
  /**
   * The point the API gets: the URL's, or the centre of the approximate area, which is sent
   * and never written anywhere (LOC-01.7). Null for a query with no origin at all: the API
   * answers it only if the query names a place (LOC-01.9), else the page asks for an area.
   */
  originSent: Point | null;
  /** The signed-in user's id, whose token the search carries; null for a guest. */
  userId: string | null;
  /** What `key` is made of: another asker's same search differs only in the user's id. */
  parts: SearchKeyParts;
  key: string;
  progressKey: string;
};

type PlanInput = {
  locale: Locale;
  state: SearchState;
  /** The visitor's own origin; null until storage and the area lookup have answered. */
  origin: Origin | null;
  session: Pick<Session, "status"> & { user: { id: string } | null };
};

export function planSearch({ locale, state, origin, session }: PlanInput): SearchPlan {
  if (!hasSomethingToSearch(state)) return { kind: "nothing" };
  // A guest's session is known without a request; a returning user's after one refresh.
  if (session.status === "unknown") return { kind: "waiting" };
  if (state.origin !== null) return searchFrom(state.origin);
  if (origin === null) return { kind: "waiting" };

  const chosen = originPoint(origin);
  if (chosen !== null) return { kind: "adoptOrigin", point: roundedPoint(chosen) };
  if (origin.kind === "APPROXIMATE") return searchFrom(roundedPoint(origin.area.locality.centroid));
  return state.q === "" ? { kind: "needsArea" } : searchFrom(null);

  function searchFrom(originSent: Point | null): SearchPlan {
    const userId = session.user?.id ?? null;
    const parts = { locale, query: writeSearchState(state), origin: originSent, userId };
    return {
      kind: "search",
      state,
      originSent,
      userId,
      parts,
      key: searchKeyOf(parts),
      progressKey: progressKeyOf(parts),
    };
  }
}

/**
 * Whether the URL's place is not the visitor's own (an old history entry, a link from someone
 * else, another tab changed the area): the results are the URL's, and the page says so
 * (LOC-01.9: the visitor is always told where a search starts from). Compared at 3 decimals.
 */
export function isAnotherPlace(state: SearchState, origin: Origin | null): boolean {
  if (state.origin === null || origin === null) return false;
  const own = originPoint(origin);
  if (own === null) return true;
  const rounded = roundedPoint(own);
  return rounded.lat !== state.origin.lat || rounded.lon !== state.origin.lon;
}
