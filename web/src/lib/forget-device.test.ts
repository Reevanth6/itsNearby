import { beforeEach, expect, it } from "vitest";
import { forgetThisDevice } from "./forget-device";
import { chooseOrigin, getStoredLocation, savePlace } from "./location";
import { guestRecentSearches, rememberGuestSearch } from "./recent-searches";

// ST-115, security review S-9: who uses this device next learns nothing from it.

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
});

it("forgets the area, the saved places and the searches kept in this browser", () => {
  const locality = { localityId: "l1", name: "Koramangala", lat: 12.935, lon: 77.625 };
  chooseOrigin({ kind: "LOCALITY", locality, chosenAt: "2026-12-26T06:00:00Z" } as never);
  savePlace({ id: "p1", label: "HOME", customName: null, point: null, locality } as never);
  rememberGuestSearch("tailor near me");
  expect(getStoredLocation().savedPlaces).toHaveLength(1);
  expect(guestRecentSearches()).toHaveLength(1);

  forgetThisDevice();

  expect(getStoredLocation()).toMatchObject({ lastUsed: null, savedPlaces: [] });
  expect(guestRecentSearches()).toEqual([]);
  expect(JSON.stringify({ ...localStorage, ...sessionStorage })).not.toMatch(
    /Koramangala|tailor|HOME/,
  );
});
