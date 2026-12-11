import type { Session } from "@/lib/auth";
import type { Locale } from "@/lib/i18n";
import { isPersonal, ownPoint, roundedPoint, type Origin, type Point } from "@/lib/location";
import { progressKeyOf, searchKeyOf, type SearchKeyParts } from "@/lib/search-store";
import { hasSomethingToSearch, writeSearchState, type SearchState } from "@/lib/search-url";

// What the results page does for a URL, a history entry, a visitor's origin and a session
// (DEC-026, LOC-01.9 on this page): the origin of a search is what its URL says, or else the point
// kept with its history entry; the visitor's own origin decides only where a search without
// either starts.

export type SearchPlan =
  /** No query and no category: nothing to search. */
  | { kind: "nothing" }
  /** The origin or the session is not known yet: the skeleton. */
  | { kind: "waiting" }
  /** A category browse with no origin at all: ask for an area first (DEC-016). */
  | { kind: "needsArea" }
  /** The visitor's named area goes into the URL first, then the search runs from it. */
  | { kind: "adoptOrigin"; point: Point }
  /** The visitor's saved place or fix is kept with the history entry first (DEC-026 item 7). */
  | { kind: "keepOrigin"; point: Point }
  | RunnableSearch;

export type RunnableSearch = {
  kind: "search";
  /** The URL's search: `key` names it too, so a run never changes its search. */
  state: SearchState;
  /**
   * The point the API gets: the URL's, the one kept with the history entry, or the centre of
   * the approximate area, which is sent and never written anywhere (LOC-01.7). Null for a query
   * with no origin at all: the API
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
  /** The point kept with the history entry; undefined until it is known. */
  keptPoint: Point | null | undefined;
  /** The visitor's own origin; null until storage and the area lookup have answered. */
  origin: Origin | null;
  session: Pick<Session, "status"> & { user: { id: string } | null };
};

export function planSearch(input: PlanInput): SearchPlan {
  const { locale, state, keptPoint, origin, session } = input;
  if (!hasSomethingToSearch(state)) return { kind: "nothing" };
  // A guest's session is known without a request; a returning user's after one refresh.
  if (session.status === "unknown") return { kind: "waiting" };
  if (state.origin !== null) return searchFrom(state.origin);
  if (keptPoint === undefined) return { kind: "waiting" };
  if (keptPoint !== null) return searchFrom(keptPoint);
  if (origin === null) return { kind: "waiting" };

  if (origin.kind === "CHOSEN") {
    const point = roundedPoint(origin.choice.point);
    return { kind: isPersonal(origin.choice) ? "keepOrigin" : "adoptOrigin", point };
  }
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
 * Whether a search's place, from its URL or kept with its history entry, is not the visitor's
 * own (an old entry, a link from someone else, another tab changed the area): the results are
 * that place's, and the page says so (LOC-01.9: the visitor is always told where a search starts
 * from). Compared at 3 decimals.
 */
export function isAnotherPlace(searchOrigin: Point | null, origin: Origin): boolean {
  if (searchOrigin === null) return false;
  const own = ownPoint(origin);
  if (own === null) return true;
  const rounded = roundedPoint(own);
  return rounded.lat !== searchOrigin.lat || rounded.lon !== searchOrigin.lon;
}
