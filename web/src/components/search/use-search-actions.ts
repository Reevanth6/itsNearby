"use client";

import { useState } from "react";
import type { Locale } from "@/lib/i18n";
import { isPersonal, roundedPoint, type Choice, type Origin, type Point } from "@/lib/location";
import { rememberOfferedCategory } from "@/lib/offered-categories";
import { pushSearch, searchAgain } from "@/lib/results-history";
import type { DidYouMean } from "@/lib/search-answer";
import {
  withArea,
  withOfferedCategory,
  writeSearchState,
  type SearchState,
} from "@/lib/search-url";
import { isSamePoint } from "./use-kept-point";

type SearchActionsInput = {
  locale: Locale;
  /** The URL's search, and how this page writes it. */
  state: SearchState;
  query: string;
  /** The point kept with the search's history entry; undefined until it is known. */
  keptPoint: Point | null | undefined;
};

export type SearchActions = {
  /** One more for each time the same search is asked for again, which starts it anew. */
  searchCount: number;
  search: (next: SearchState) => void;
  searchFrom: (choice: Choice) => void;
  searchFromOwn: (origin: Origin) => void;
  searchOfferedCategory: (offered: DidYouMean) => void;
};

/**
 * What the results page's controls do (SCR-WC-02, DEC-026): each asks for a search, which pushes
 * a history entry or, for the same search, asks again from the top.
 */
export function useSearchActions(input: SearchActionsInput): SearchActions {
  const { locale, state, query, keptPoint } = input;
  const [searchCount, setSearchCount] = useState(0);

  /**
   * Another search, or the same one again. `kept` is the saved place's or the fix's point it
   * starts from, which stays out of its URL (DEC-026 item 7); a search goes on from the one its
   * entry has unless its URL names a place. While that point isn't known (between two entries,
   * design note section 4a), nothing is pushed: a search from no point would run from the
   * visitor's own place, and would come after the entry about to be shown.
   */
  function search(next: SearchState, kept: Point | null | undefined = keptPoint) {
    const nextKept = next.origin === null ? kept : null;
    if (nextKept === undefined) return;
    const nextQuery = writeSearchState(next);
    const isSameSearch = nextQuery === query && isSamePoint(nextKept, keptPoint ?? null);
    if (!isSameSearch) return pushSearch(nextQuery, nextKept);
    searchAgain(nextQuery, nextKept);
    setSearchCount((count) => count + 1);
  }

  /** The search from a place the visitor chose: a named area in the URL, any other kept. */
  function searchFrom(choice: Choice) {
    if (!isPersonal(choice)) return search(withArea(state, choice.point), null);
    search(withoutArea(state), roundedPoint(choice.point));
  }

  /** The search from the visitor's own origin, in place of the URL's or the entry's place. */
  function searchFromOwn(origin: Origin) {
    if (origin.kind === "CHOSEN") return searchFrom(origin.choice);
    // An approximate area of their own is neither written nor kept (LOC-01.7).
    search(withoutArea(state), null);
  }

  /**
   * "Did you mean" a category: another search from the same place (DEC-026 item 12). The page
   * pushes it itself, which the server never hears of, so the offer's name is kept to name it.
   */
  function searchOfferedCategory(offered: DidYouMean) {
    rememberOfferedCategory(locale, offered.id, offered.name);
    search(withOfferedCategory(state, offered.id));
  }

  return {
    searchCount,
    // Not `search` itself: a control may not pass a kept point, only this hook's actions may.
    search: (next) => search(next),
    searchFrom,
    searchFromOwn,
    searchOfferedCategory,
  };
}

/**
 * The search with no place in its URL: from a kept point, or from the visitor's own origin. A
 * radius the visitor chose goes with the place it was chosen for (SRCH-LOC-03.2).
 */
function withoutArea(state: SearchState): SearchState {
  return { ...state, origin: null, radiusKm: null };
}
