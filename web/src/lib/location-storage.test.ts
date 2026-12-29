import { beforeEach, describe, expect, it } from "vitest";
import {
  fix,
  freshLocationModule,
  gym,
  home,
  kept,
  koramangala,
  nothingStored,
  store,
  STORAGE_KEY,
} from "@/test/stored-location";
import type { Choice } from "./location";

// What this version reads from storage that a visitor, another version or a bug may have written:
// anything that doesn't fit is dropped, never trusted.

let location: Awaited<ReturnType<typeof freshLocationModule>>;

beforeEach(async () => {
  location = await freshLocationModule();
});

describe("storage written by someone else", () => {
  const validCurrent = fix(1);
  const nearestServedArea = {
    locality: {
      id: "sarjapura",
      name: "Sarjapura",
      centroid: { lat: 12.861, lon: 77.786 },
      area: null,
    },
    distanceKm: 14,
  };
  const validSaved: Choice = {
    source: "SAVED",
    point: home.point,
    localityId: null,
    place: { label: "OTHER", customName: "Gym" },
    chosenAt: "2026-12-07T09:00:00.000Z",
  };

  it.each([
    ["a locality", koramangala],
    ["a fix", validCurrent],
    ["a fix whose region is unknown", fix(1, null)],
    ["a fix with the nearest area it is served from", { ...fix(1, false), nearestServedArea }],
    ["a fix with none near enough", { ...fix(1, false), nearestServedArea: null }],
    ["a saved place", validSaved],
  ])("reads %s it understands", (_, choice) => {
    store({ version: 1, lastUsed: choice, savedPlaces: [] });

    expect(location.getStoredLocation().lastUsed).toEqual(choice);
  });

  it.each([
    ["not JSON", "{"],
    ["JSON null", "null"],
    ["another version", JSON.stringify({ version: 2, lastUsed: koramangala, savedPlaces: [home] })],
    ["no version", JSON.stringify({ lastUsed: koramangala })],
  ])("starts afresh from %s", (_, raw) => {
    localStorage.setItem(STORAGE_KEY, raw);

    expect(location.getStoredLocation()).toEqual(nothingStored);
  });

  it.each([
    ["no choice", null],
    ["a choice that isn't an object", "Koramangala"],
    ["an unknown source", { ...koramangala, source: "MAP_PIN" }],
    // Kept by a build before DEC-016 removed the centre; never released, but never trusted.
    ["the Bengaluru centre", { ...koramangala, source: "CENTRE" }],
    ["a point that isn't a number", { ...koramangala, point: { lat: "12.9", lon: 77.6 } }],
    ["no point", { ...koramangala, point: undefined }],
    ["a locality id that isn't text", { ...koramangala, localityId: 7 }],
    ["no time", { ...koramangala, chosenAt: 1 }],
    ["a locality without a name", { ...koramangala, label: null }],
    ["a fix without its accuracy", { ...validCurrent, isApproximate: "no" }],
    ["a fix without its region", { ...validCurrent, isInServiceRegion: undefined }],
    [
      "a nearest area without its name",
      {
        ...validCurrent,
        nearestServedArea: { ...nearestServedArea, locality: { id: "sarjapura" } },
      },
    ],
    [
      "a nearest area at no distance",
      { ...validCurrent, nearestServedArea: { ...nearestServedArea, distanceKm: null } },
    ],
    ["a saved place of no kind", { ...validSaved, place: { label: "SCHOOL", customName: "x" } }],
    [
      "a saved Other place without a name",
      { ...validSaved, place: { label: "OTHER", customName: null } },
    ],
    [
      "a saved Home place with a name",
      { ...validSaved, place: { label: "HOME", customName: "Mine" } },
    ],
    ["a saved place without a place", { ...validSaved, place: null }],
  ])("drops a last-used place with %s, keeping the saved places", (_, lastUsed) => {
    store({ version: 1, lastUsed, savedPlaces: [home] });

    expect(location.getStoredLocation()).toEqual({
      lastUsed: null,
      isChosenThisVisit: false,
      savedPlaces: [home],
    });
  });

  it("keeps the saved places it understands and drops the rest", () => {
    store({
      version: 1,
      lastUsed: null,
      savedPlaces: [
        home,
        gym,
        { ...home, label: "WORK" },
        null,
        "Home",
        { ...home, id: 3 },
        { ...home, point: null },
        { ...home, localityId: {} },
        { ...home, localityName: 5 },
        { ...gym, customName: null },
      ],
    });

    expect(location.getStoredLocation().savedPlaces).toEqual([
      home,
      gym,
      { ...home, label: "WORK" },
    ]);
  });

  it.each([
    ["no name", ""],
    ["only spaces", "   "],
  ])("drops an Other place with %s: it couldn't be shown", (_, customName) => {
    store({ version: 1, lastUsed: null, savedPlaces: [home, { ...gym, customName }] });

    expect(location.getStoredLocation().savedPlaces).toEqual([home]);
  });

  it("keeps places beyond today's LOC-02.1 limits, which a build with other limits may have saved", () => {
    const places = Array.from({ length: 12 }, (_, n) => ({
      ...gym,
      id: `p${n}`,
      customName: `Place number ${n}, kept with a name over 40 characters`,
    }));
    store({ version: 1, lastUsed: null, savedPlaces: places });

    expect(location.getStoredLocation().savedPlaces).toEqual(places);
    expect(location.savePlace({ ...gym, id: "p12", customName: "One more" })).toBe("tooMany");
    location.chooseOrigin(koramangala);
    expect((kept() as { savedPlaces: unknown[] }).savedPlaces).toEqual(places);
  });

  it("reads no saved places when they aren't a list", () => {
    store({ version: 1, lastUsed: koramangala, savedPlaces: { home } });

    expect(location.getStoredLocation().savedPlaces).toEqual([]);
  });
});
