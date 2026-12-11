import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import type { Choice, Point } from "@/lib/location";
import { keptPoint } from "@/lib/search-arrival";
import { EMPTY_SEARCH, type SearchState } from "@/lib/search-url";
import { freshHistoryEntry, HOME, KORAMANGALA } from "@/test/search-results";
import { useSearchActions } from "./use-search-actions";

// ST-035 (DEC-026 item 7; design note, section 4a): a control asks for a search from the point
// its entry keeps. Between two entries that point isn't known, and nothing is pushed.

const fanHere: SearchState = { ...EMPTY_SEARCH, q: "fan" };
const QUERY = "q=fan";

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
});
