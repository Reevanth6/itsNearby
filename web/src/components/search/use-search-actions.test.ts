import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import type { Choice, Origin, Point } from "@/lib/location";
import { offeredCategoryName } from "@/lib/offered-categories";
import type { DidYouMean } from "@/lib/search-answer";
import { keptPoint } from "@/lib/search-arrival";
import { EMPTY_SEARCH, type SearchState } from "@/lib/search-url";
import { freshHistoryEntry, HOME, KORAMANGALA } from "@/test/search-results";
import { useSearchActions } from "./use-search-actions";

// ST-035 (DEC-026 item 7; design note, section 4a): a control asks for a search from the point
// its entry keeps. Between two entries that point isn't known, and nothing is pushed.

const fanHere: SearchState = { ...EMPTY_SEARCH, q: "fan" };
const QUERY = "q=fan";
const CATEGORY_ID = "0193a9c2-7d4e-7000-8000-000000000042";
const LOCALITY_ID = "0193a000-0000-7000-8000-000000000001";

const savedHome: Choice = {
  source: "SAVED",
  place: { label: "HOME", customName: null },
  point: { lat: 12.91234, lon: 77.63789 },
  localityId: null,
  chosenAt: "2026-12-12T00:00:00.000Z",
};

function actionsWith(kept: Point | null | undefined) {
  return renderHook(() =>
    useSearchActions({ locale: "en", state: fanHere, query: QUERY, keptPoint: kept }),
  ).result;
}
const shownQuery = () => window.location.search.slice(1);

beforeEach(freshHistoryEntry);

describe("a search asked for from the results page", () => {
  it("goes on from the point its entry keeps", () => {
    const actions = actionsWith(HOME);

    act(() => actions.current.search({ ...fanHere, radiusKm: 10 }));

    expect(shownQuery()).toBe("q=fan&r=10");
    expect(keptPoint()).toEqual(HOME);
  });

  it("isn't pushed while the point its entry keeps isn't known", () => {
    const actions = actionsWith(undefined);
    const entries = window.history.length;

    act(() => actions.current.search({ ...fanHere, radiusKm: 10 }));

    expect(window.history.length).toBe(entries);
    expect(shownQuery()).toBe(QUERY);
  });

  it("is pushed meanwhile when its URL names a place, or the visitor chose one", () => {
    const actions = actionsWith(undefined);

    act(() => actions.current.search({ ...fanHere, origin: KORAMANGALA }));
    expect(shownQuery()).toBe("q=fan&lat=12.935&lon=77.624");
    expect(keptPoint()).toBeNull();

    act(() => actions.current.searchFrom(savedHome));
    expect(shownQuery()).toBe(QUERY);
    expect(keptPoint()).toEqual({ lat: 12.912, lon: 77.638 });
  });

  it("from an approximate area of the visitor's own neither writes nor keeps it (LOC-01.7)", () => {
    const actions = actionsWith(HOME);
    const approximate: Origin = {
      kind: "APPROXIMATE",
      area: {
        locality: { id: "loc-1", name: "Koramangala", centroid: KORAMANGALA, area: null },
        attribution: null,
      },
    };

    act(() => actions.current.searchFromOwn(approximate));

    expect(shownQuery()).toBe(QUERY);
    expect(keptPoint()).toBeNull();
  });

  it("for a category offered keeps the place and the offer's name (DEC-026 item 12)", () => {
    const actions = actionsWith(HOME);
    const offered: DidYouMean = { kind: "CATEGORY", id: CATEGORY_ID, name: "Ceiling fans" };

    act(() => actions.current.searchOffered(offered));

    expect(shownQuery()).toBe(`categoryId=${CATEGORY_ID}`);
    expect(keptPoint()).toEqual(HOME);
    expect(offeredCategoryName("en", CATEGORY_ID)).toBe("Ceiling fans");
  });

  it("for a place offered runs the same words with that place taken (DEC-026 item 4)", () => {
    const actions = actionsWith(HOME);
    const offered: DidYouMean = { kind: "LOCATION", id: LOCALITY_ID, name: "Whitefield" };

    act(() => actions.current.searchOffered(offered));

    expect(shownQuery()).toBe(`q=fan&queryPlace=${LOCALITY_ID}`);
    expect(keptPoint()).toEqual(HOME);
    expect(offeredCategoryName("en", LOCALITY_ID)).toBeNull();
  });

  it("without the place in the words goes from the visitor's own origin (SRCH-03.1)", () => {
    const fanInWhitefield: SearchState = { ...fanHere, origin: KORAMANGALA, radiusKm: 10 };
    const actions = renderHook(() =>
      useSearchActions({ locale: "en", state: fanInWhitefield, query: QUERY, keptPoint: null }),
    ).result;
    const own: Origin = { kind: "CHOSEN", choice: savedHome, isLastUsed: false, isStale: false };

    act(() => actions.current.searchWithoutQueryPlace(own));

    expect(shownQuery()).toBe("q=fan&queryPlace=OFF");
    expect(keptPoint()).toEqual({ lat: 12.912, lon: 77.638 });
  });

  it("for words just typed without their place starts anew from the visitor's own origin", () => {
    const filtered: SearchState = { ...fanHere, origin: KORAMANGALA, verifiedOnly: true };
    const actions = renderHook(() =>
      useSearchActions({ locale: "en", state: filtered, query: QUERY, keptPoint: null }),
    ).result;
    const own: Origin = { kind: "CHOSEN", choice: savedHome, isLastUsed: false, isStale: false };

    act(() => actions.current.searchTypedWithoutPlace("plumber in whitefield", own));

    expect(shownQuery()).toBe("q=plumber+in+whitefield&queryPlace=OFF");
    expect(keptPoint()).toEqual({ lat: 12.912, lon: 77.638 });
  });
});
