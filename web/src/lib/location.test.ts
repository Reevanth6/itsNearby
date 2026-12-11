import { describe, expect, it } from "vitest";
import * as location from "./location";
import type { ApproximateArea, Choice } from "./location";
import { fix, gym, home, koramangala, NOW, nothingStored } from "@/test/stored-location";

// The rules: which origin a search uses, and what may be saved. The store is in
// location-store.test.ts, reading what storage holds in location-storage.test.ts.

const richmondTown: ApproximateArea = {
  locality: {
    id: "0193a000-0000-7000-8000-000000000099",
    name: "Richmond Town",
    centroid: { lat: 12.963_42, lon: 77.604_61 },
    area: null,
  },
  attribution: "IP Geolocation by DB-IP",
};

describe("origin precedence (LOC-01.9)", () => {
  it("uses a place chosen in this visit, by its own name", () => {
    const origin = location.activeOrigin(
      { lastUsed: koramangala, isChosenThisVisit: true, savedPlaces: [] },
      richmondTown,
      NOW,
    );

    expect(origin).toEqual({
      kind: "CHOSEN",
      choice: koramangala,
      isLastUsed: false,
      isStale: false,
    });
  });

  it("uses a place remembered from an earlier visit as last used (LOC-01.8)", () => {
    const origin = location.activeOrigin(
      { lastUsed: koramangala, isChosenThisVisit: false, savedPlaces: [] },
      richmondTown,
      NOW,
    );

    expect(origin).toMatchObject({ kind: "CHOSEN", isLastUsed: true });
  });

  it("uses the approximate area only when nothing is chosen or remembered (LOC-01.7)", () => {
    expect(location.activeOrigin(nothingStored, richmondTown, NOW)).toEqual({
      kind: "APPROXIMATE",
      area: richmondTown,
    });
  });

  it("asks for the approximate area only while nothing is chosen or remembered (DEC-016)", () => {
    expect(location.needsApproximateArea(nothingStored)).toBe(true);
    expect(location.needsApproximateArea({ ...nothingStored, lastUsed: koramangala })).toBe(false);
  });

  it("asks for the approximate area exactly when the precedence would use it (LOC-01.9)", () => {
    const states: location.StoredLocation[] = [
      nothingStored,
      { ...nothingStored, savedPlaces: [home, gym] },
      { ...nothingStored, lastUsed: koramangala },
      { ...nothingStored, lastUsed: koramangala, isChosenThisVisit: true },
      { ...nothingStored, lastUsed: fix(30) },
      {
        ...nothingStored,
        lastUsed: { ...koramangala, source: "SAVED", place: { label: "OTHER", customName: "Gym" } },
      },
    ];

    for (const stored of states) {
      const usesIt = location.activeOrigin(stored, richmondTown, NOW).kind === "APPROXIMATE";
      expect(location.needsApproximateArea(stored), JSON.stringify(stored)).toBe(usesIt);
    }
  });

  it("has no origin when nothing is known: there is no default (owner, DEC-016)", () => {
    expect(location.activeOrigin(nothingStored, null, NOW)).toEqual({ kind: "NONE" });
  });

  it.each([
    [23, false],
    [25, true],
  ])("calls a fix %i hours old stale: %s (LOC-01.8, 24 h)", (hoursAgo, isStale) => {
    const origin = location.activeOrigin(
      { lastUsed: fix(hoursAgo), isChosenThisVisit: false, savedPlaces: [] },
      null,
      NOW,
    );

    expect(origin).toMatchObject({ isStale });
  });

  it("never calls a chosen locality stale: it doesn't move", () => {
    const old = { ...koramangala, chosenAt: "2026-01-01T00:00:00.000Z" };

    const origin = location.activeOrigin(
      { lastUsed: old, isChosenThisVisit: false, savedPlaces: [] },
      null,
      NOW,
    );

    expect(origin).toMatchObject({ isStale: false });
  });
});

describe("the search origin's point", () => {
  const chosen = (choice: Choice): location.Origin => ({
    kind: "CHOSEN",
    choice,
    isLastUsed: false,
    isStale: false,
  });
  const savedHome: Choice = {
    source: "SAVED",
    point: home.point,
    localityId: null,
    chosenAt: koramangala.chosenAt,
    place: { label: "HOME", customName: null },
  };

  it("is the chosen point; none for the approximate area or nothing chosen (LOC-01.7, LOC-01.9)", () => {
    for (const choice of [koramangala, savedHome, fix(1)]) {
      expect(location.ownPoint(chosen(choice))).toEqual(choice.point);
    }
    expect(location.ownPoint({ kind: "APPROXIMATE", area: richmondTown })).toBeNull();
    expect(location.ownPoint({ kind: "NONE" })).toBeNull();
  });

  it("may go into a URL only for an area chosen by name (DEC-026 item 7)", () => {
    expect(location.urlPoint(chosen(koramangala))).toEqual(koramangala.point);
    // A saved place and a fix say where the visitor is.
    expect(location.urlPoint(chosen(savedHome))).toBeNull();
    expect(location.urlPoint(chosen(fix(1)))).toBeNull();
    expect(location.urlPoint({ kind: "APPROXIMATE", area: richmondTown })).toBeNull();
    expect(location.urlPoint({ kind: "NONE" })).toBeNull();
  });

  it("is rounded to 3 decimal places before it is kept or sent (LOC-01.8)", () => {
    expect(location.roundedPoint({ lat: 12.971_649, lon: 77.594_51 })).toEqual({
      lat: 12.972,
      lon: 77.595,
    });
  });
});

describe("what can be saved as a place (LOC-02)", () => {
  const chosen = (choice: Choice) =>
    ({ kind: "CHOSEN", choice, isLastUsed: false, isStale: false }) as const;

  it("is a chosen locality or a fix inside Bengaluru", () => {
    expect(location.savableChoice(chosen(koramangala))).toBe(koramangala);
    const inside = fix(1);
    expect(location.savableChoice(chosen(inside))).toBe(inside);
  });

  it("is never a fix outside or not known inside Bengaluru, a saved place or a place the visitor didn't choose", () => {
    const saved: Choice = {
      ...koramangala,
      source: "SAVED",
      place: { label: "HOME", customName: null },
    };
    expect(location.savableChoice(chosen(fix(1, false)))).toBeNull();
    // Reverse geocoding failed: not known to be near Bengaluru (LOC-02.1).
    expect(location.savableChoice(chosen(fix(1, null)))).toBeNull();
    expect(location.savableChoice(chosen(saved))).toBeNull();
    expect(location.savableChoice({ kind: "APPROXIMATE", area: richmondTown })).toBeNull();
    expect(location.savableChoice({ kind: "NONE" })).toBeNull();
    expect(location.savableChoice(null)).toBeNull();
  });
});

describe("saving a place (LOC-02.1)", () => {
  it("needs a name for an Other place", () => {
    expect(location.savePlaceProblem([], "OTHER", "  ")).toBe("nameRequired");
    expect(location.savePlaceProblem([], "OTHER", "Gym")).toBeNull();
  });

  it("refuses a name another place has, whatever its case", () => {
    expect(location.savePlaceProblem([home, gym], "OTHER", " gym ")).toBe("nameTaken");
  });

  it("names Home and Work by their kind, so any name typed for them is ignored", () => {
    expect(location.savePlaceProblem([gym], "HOME", "Gym")).toBeNull();
  });

  it("keeps at most 10 places, but Home or Work replaces the one already saved", () => {
    const others = Array.from({ length: 9 }, (_, n) => ({
      ...gym,
      id: `o${n}`,
      customName: `Place ${n}`,
    }));
    const full = [home, ...others];

    expect(location.savePlaceProblem(full, "OTHER", "Eleventh")).toBe("tooMany");
    expect(location.savePlaceProblem(full, "WORK", "")).toBe("tooMany");
    expect(location.savePlaceProblem(full, "HOME", "")).toBeNull();
    expect(location.savePlaceProblem(full.slice(1), "OTHER", "Tenth")).toBeNull();
  });
});
