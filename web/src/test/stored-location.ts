import { vi } from "vitest";
import type { Choice, SavedPlace, StoredLocation } from "@/lib/location";

// Shared by the location store tests (src/lib/location*.test.ts): fixtures, and the store module
// loaded afresh over empty storage, as a new page would load it.

/** A place the user named; spreading it keeps the name's type. */
type OtherPlace = Extract<SavedPlace, { label: "OTHER" }>;

export const STORAGE_KEY = "itsnearby.location";
export const VISIT_KEY = "itsnearby.location.chosenAt";
export const NOW = Date.parse("2026-12-07T10:00:00Z");
const HOUR_MS = 60 * 60 * 1_000;

export const koramangala: Choice = {
  source: "LOCALITY",
  point: { lat: 12.935, lon: 77.624 },
  localityId: "0193a000-0000-7000-8000-000000000001",
  label: "Koramangala",
  chosenAt: "2026-12-07T09:00:00.000Z",
};

export const fix = (hoursAgo: number, isInServiceRegion: boolean | null = true): Choice => ({
  source: "CURRENT",
  point: { lat: 12.97, lon: 77.59 },
  localityId: null,
  isApproximate: false,
  isInServiceRegion,
  chosenAt: new Date(NOW - hoursAgo * HOUR_MS).toISOString(),
});

export const home: SavedPlace = {
  id: "place-home",
  label: "HOME",
  customName: null,
  point: { lat: 12.912, lon: 77.638 },
  localityId: null,
  localityName: "HSR Layout",
};

export const gym: OtherPlace = {
  ...home,
  id: "place-gym",
  label: "OTHER",
  customName: "Gym",
  localityName: null,
};

export const nothingStored: StoredLocation = {
  lastUsed: null,
  isChosenThisVisit: false,
  savedPlaces: [],
};

/** What another tab, an earlier visit or an older version left in storage. */
export function store(value: unknown): void {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(value));
}

export function kept(): unknown {
  return JSON.parse(localStorage.getItem(STORAGE_KEY)!) as unknown;
}

/** The store module as a new page loads it: fresh state over empty storage. */
export async function freshLocationModule(): Promise<typeof import("@/lib/location")> {
  localStorage.clear();
  sessionStorage.clear();
  vi.resetModules();
  return import("@/lib/location");
}
