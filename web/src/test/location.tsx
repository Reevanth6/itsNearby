import { fireEvent, render, screen } from "@testing-library/react";
import { vi } from "vitest";
import type { Locale } from "@/lib/i18n";
import type { ApproximateArea, Choice, Locality, SavedPlace, ServedArea } from "@/lib/location";

// Shared by the location chip and picker tests (ST-024). The tests mock `@/lib/location-api` and
// `@/lib/geolocation`; the store (`@/lib/location`) is real, over jsdom's storage.

export const STORAGE_KEY = "itsnearby.location";

export const koramangala: Locality = {
  id: "0193a000-0000-7000-8000-000000000001",
  name: "Koramangala",
  centroid: { lat: 12.935_24, lon: 77.624_48 },
  area: null,
};

export const vinayakaLayout: Locality = {
  id: "0193a000-0000-7000-8000-000000000051",
  name: "Vinayaka Layout",
  centroid: { lat: 12.97, lon: 77.64 },
  area: "Halasuru",
};

export const richmondTown: ApproximateArea = {
  locality: {
    id: "0193a000-0000-7000-8000-000000000099",
    name: "Richmond Town",
    centroid: { lat: 12.9634, lon: 77.6046 },
    area: null,
  },
  attribution: "IP Geolocation by DB-IP",
};

/** What API-20.8 answers for a fix in Hosur, outside Bengaluru (ST-119 slice 5). */
export const nearSarjapura: ServedArea = {
  locality: {
    id: "0193a000-0000-7000-8000-000000000077",
    name: "Sarjapura",
    centroid: { lat: 12.860_64, lon: 77.785_93 },
    area: null,
  },
  distanceKm: 14,
};

export const hsrLayout: Choice = {
  source: "LOCALITY",
  point: { lat: 12.912, lon: 77.638 },
  localityId: "0193a000-0000-7000-8000-000000000004",
  label: "HSR Layout",
  chosenAt: "2026-12-06T18:00:00.000Z",
};

export const home: SavedPlace = {
  id: "place-home",
  label: "HOME",
  customName: null,
  point: { lat: 12.912, lon: 77.638 },
  localityId: hsrLayout.localityId,
  localityName: "HSR Layout",
};

/** What an earlier visit left on this device (LOC-01.8). */
export function remember(lastUsed: Choice | null, savedPlaces: SavedPlace[] = []): void {
  localStorage.setItem(STORAGE_KEY, JSON.stringify({ version: 1, lastUsed, savedPlaces }));
}

export function remembered(): { lastUsed: Choice | null; savedPlaces: SavedPlace[] } {
  return JSON.parse(localStorage.getItem(STORAGE_KEY)!) as {
    lastUsed: Choice | null;
    savedPlaces: SavedPlace[];
  };
}

/**
 * The chip after the search form it belongs to, as on the home. The module registry is reset
 * first, so the store reads this test's storage as a new page would.
 */
export async function renderChip(locale: Locale = "en") {
  vi.resetModules();
  const { LocationChip } = await import("@/components/location/LocationChip");
  const { useOrigin } = await import("@/components/location/use-origin");
  function OwnChip() {
    return <LocationChip locale={locale} visitor={useOrigin(locale)} formId="site-search" />;
  }
  return render(
    <>
      <form id="site-search" role="search" />
      <OwnChip />
    </>,
  );
}

/** The `lat` and `lon` the search form would submit (SCR-WC-02 URL). */
export function searchOrigin(): Record<string, string> {
  const form = screen.getByRole<HTMLFormElement>("search");
  return Object.fromEntries(new FormData(form)) as Record<string, string>;
}

export function chip(name: string | RegExp = /search location/) {
  return screen.getByRole("button", { name });
}

/** Renders the chip and opens the picker from it. */
export async function openPicker(locale: Locale = "en") {
  await renderChip(locale);
  fireEvent.click(await screen.findByRole("button", { name: /Richmond Town|HSR Layout|Home/ }));
}

export function searchBox() {
  return screen.getByRole("searchbox", { name: "Search for an area" });
}

export function typeArea(text: string) {
  fireEvent.change(searchBox(), { target: { value: text } });
}
