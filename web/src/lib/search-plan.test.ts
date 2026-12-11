import { describe, expect, it } from "vitest";
import type { Origin, Point } from "@/lib/location";
import { isAnotherPlace, planSearch } from "./search-plan";
import { EMPTY_SEARCH, type SearchState } from "./search-url";

// ST-035 (DEC-026, LOC-01.9 on the results page): the origin of a search is what its URL says;
// the visitor's own origin decides only where a search without one starts.

const CATEGORY_ID = "0193b000-0000-7000-8000-000000000011";
const guest = { status: "guest", user: null } as const;
const user = { status: "signed-in", user: { id: "user-1" } } as const;

const fanSearch: SearchState = { ...EMPTY_SEARCH, q: "fan" };
const fromKoramangala: SearchState = { ...fanSearch, origin: { lat: 12.935, lon: 77.624 } };

const chosen: Origin = {
  kind: "CHOSEN",
  isLastUsed: false,
  isStale: false,
  choice: {
    source: "LOCALITY",
    label: "Indiranagar",
    point: { lat: 12.97161, lon: 77.64119 },
    localityId: "loc-2",
    chosenAt: "2026-12-10T10:00:00Z",
  },
};
const approximate: Origin = {
  kind: "APPROXIMATE",
  area: {
    locality: {
      id: "loc-3",
      name: "Whitefield",
      centroid: { lat: 12.96981, lon: 77.74998 },
      area: null,
    },
    attribution: "IP Geolocation by DB-IP",
  },
};
const none: Origin = { kind: "NONE" };

const HOME = { lat: 12.912, lon: 77.638 };
const savedHome: Origin = {
  ...chosen,
  choice: {
    source: "SAVED",
    place: { label: "HOME", customName: null },
    point: { lat: 12.91234, lon: 77.63849 },
    localityId: null,
    chosenAt: "2026-12-10T10:00:00Z",
  },
};
const fix: Origin = {
  ...chosen,
  choice: {
    source: "CURRENT",
    isApproximate: false,
    isInServiceRegion: true,
    point: { lat: 12.9716, lon: 77.5946 },
    localityId: null,
    chosenAt: "2026-12-10T10:00:00Z",
  },
};

/** The plan for an entry that keeps no point, unless the test gives one. */
const plan = (
  state: SearchState,
  origin: Origin | null,
  session: typeof guest | typeof user,
  keptPoint: Point | null = null,
) => planSearch({ locale: "en", state, keptPoint, origin, session });

describe("before there is anything to run", () => {
  it("has nothing to search without a query or a category", () => {
    expect(plan({ ...EMPTY_SEARCH, origin: fromKoramangala.origin }, chosen, guest)).toEqual({
      kind: "nothing",
    });
  });

  it("waits for the session: a returning user's search must carry their token", () => {
    const unknown = { status: "unknown", user: null } as const;

    expect(
      planSearch({
        locale: "en",
        state: fromKoramangala,
        keptPoint: null,
        origin: chosen,
        session: unknown,
      }),
    ).toEqual({ kind: "waiting" });
  });

  it("waits for the history entry's kept point when the URL has no place", () => {
    const notKnownYet = {
      locale: "en",
      keptPoint: undefined,
      origin: chosen,
      session: guest,
    } as const;

    expect(planSearch({ ...notKnownYet, state: fanSearch })).toEqual({ kind: "waiting" });
    // A URL with a place doesn't need it.
    expect(planSearch({ ...notKnownYet, state: fromKoramangala })).toMatchObject({
      kind: "search",
    });
  });

  it("waits for the visitor's origin when the URL has none", () => {
    expect(plan(fanSearch, null, guest)).toEqual({ kind: "waiting" });
  });
});

describe("where a search starts from (LOC-01.9)", () => {
  it("the URL's point, whatever the visitor's own origin is, and before that is known", () => {
    for (const origin of [chosen, approximate, none, null]) {
      expect(plan(fromKoramangala, origin, guest)).toMatchObject({
        kind: "search",
        originSent: { lat: 12.935, lon: 77.624 },
      });
    }
  });

  it("the point kept with the history entry, when the URL has none (DEC-026 item 7)", () => {
    for (const origin of [chosen, savedHome, approximate, none, null]) {
      expect(plan(fanSearch, origin, guest, HOME)).toMatchObject({
        kind: "search",
        originSent: HOME,
        // Neither the URL's query nor sessionStorage's key has the point.
        parts: { query: "q=fan" },
        progressKey: '["en","q=fan","guest"]',
      });
    }
    expect(plan(fromKoramangala, chosen, guest, HOME)).toMatchObject({
      originSent: { lat: 12.935, lon: 77.624 },
    });
  });

  it.each([
    ["a saved place", savedHome, HOME],
    ["a fix", fix, { lat: 12.972, lon: 77.595 }],
  ])("%s is kept with the entry first, at 3 decimals, never in the URL", (_case, origin, point) => {
    expect(plan(fanSearch, origin, guest)).toEqual({ kind: "keepOrigin", point });
  });

  it("a fix outside Bengaluru is still searched from (LOC-01.6)", () => {
    const outside: Origin = {
      ...chosen,
      choice: {
        source: "CURRENT",
        isApproximate: false,
        isInServiceRegion: false,
        point: { lat: 12.296, lon: 76.639 },
        localityId: null,
        chosenAt: "2026-12-10T10:00:00Z",
      },
    };

    expect(plan(fanSearch, outside, guest)).toEqual({
      kind: "keepOrigin",
      point: { lat: 12.296, lon: 76.639 },
    });
  });

  it("the visitor's named area goes into the URL first, at 3 decimals", () => {
    expect(plan(fanSearch, chosen, guest)).toEqual({
      kind: "adoptOrigin",
      point: { lat: 12.972, lon: 77.641 },
    });
  });

  it("an approximate area is sent as its centre, and never written anywhere (LOC-01.7)", () => {
    const search = plan(fanSearch, approximate, user);

    expect(search).toMatchObject({ kind: "search", originSent: { lat: 12.97, lon: 77.75 } });
    // The progress key goes into sessionStorage: nothing of the area is in it.
    expect(search).toMatchObject({ progressKey: '["en","q=fan","user"]' });
  });

  it("a query with no origin at all is sent without one: it may name a place", () => {
    expect(plan(fanSearch, none, guest)).toMatchObject({ kind: "search", originSent: null });
  });

  it("a category browse with no origin asks for an area first (DEC-016)", () => {
    expect(plan({ ...EMPTY_SEARCH, categoryId: CATEGORY_ID }, none, guest)).toEqual({
      kind: "needsArea",
    });
  });
});

describe("a search's keys", () => {
  it("name the search, the origin sent and the asker", () => {
    expect(plan(fromKoramangala, chosen, user)).toEqual({
      kind: "search",
      state: fromKoramangala,
      originSent: { lat: 12.935, lon: 77.624 },
      userId: "user-1",
      parts: {
        locale: "en",
        query: "q=fan&lat=12.935&lon=77.624",
        origin: { lat: 12.935, lon: 77.624 },
        userId: "user-1",
      },
      key: '["en","q=fan&lat=12.935&lon=77.624","12.935,77.624","user-1"]',
      progressKey: '["en","q=fan&lat=12.935&lon=77.624","user"]',
    });
  });

  it("differ between a guest and a user, and between languages", () => {
    const asGuest = plan(fromKoramangala, chosen, guest);
    const asUser = plan(fromKoramangala, chosen, user);
    const inKannada = planSearch({
      locale: "kn",
      state: fromKoramangala,
      keptPoint: null,
      origin: chosen,
      session: guest,
    });

    expect(asGuest).toMatchObject({ userId: null });
    expect(
      new Set([asGuest, asUser, inKannada].map((search) => "key" in search && search.key)).size,
    ).toBe(3);
  });
});

describe("the results are for another place than the visitor's own (LOC-01.9)", () => {
  it.each([
    ["the visitor chose another place", fromKoramangala, chosen, true],
    ["the visitor has only an approximate area", fromKoramangala, approximate, true],
    ["the visitor has no origin", fromKoramangala, none, true],
    [
      "the visitor chose this place, kept with more decimals",
      { ...fanSearch, origin: { lat: 12.972, lon: 77.641 } },
      chosen,
      false,
    ],
    [
      "only the longitude differs",
      { ...fanSearch, origin: { lat: 12.972, lon: 77.7 } },
      chosen,
      true,
    ],
    ["the search names no place", fanSearch, chosen, false],
  ])("%s", (_case, state, origin, expected) => {
    expect(isAnotherPlace(state.origin, origin)).toBe(expected);
  });

  it("holds for a point kept with the entry as for the URL's", () => {
    expect(isAnotherPlace(HOME, savedHome)).toBe(false);
    expect(isAnotherPlace(HOME, chosen)).toBe(true);
  });
});
