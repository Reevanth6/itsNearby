import { useSyncExternalStore } from "react";

// Where searches start from (LOC-01, ST-024). What the visitor chooses stays on this device
// (LOC-01.8, LOC-02 for guests, ARC-07.2) and leaves it only as a search origin.

export type Point = { lat: number; lon: number };

/** API-20.7 item (DEC-014): `area` tells same-named localities apart. */
export type Locality = { id: string; name: string; centroid: Point; area: string | null };

/** LOC-01.7: the suburb or town nearest the visitor's IP location, never kept. */
export type ApproximateArea = { locality: Locality; attribution: string | null };

/** The suburb or town nearest to a fix outside Bengaluru, and about how far it is (ST-119). */
export type ServedArea = { locality: Locality; distanceKm: number };

/** SCR-MC-02 (LOC-01.4): a fix less accurate than this is shown as "Approximate location". */
export const APPROXIMATE_FIX_METRES = 1_000;

/** LOC-02.1 (provisional): saved places per visitor, Home and Work included. */
export const MAX_SAVED_PLACES = 10;

/** LOC-02.1 (owner, DEC-015): an Other place's name is 1–40 characters. */
export const MAX_PLACE_NAME_LENGTH = 40;

/** LOC-01.8 (provisional): a remembered fix older than this may no longer be where the visitor is. */
const STALE_FIX_MS = 24 * 60 * 60 * 1_000;

// 3 decimal places is about 100 m: enough for a search origin, too coarse to pinpoint a home.
const KEPT_DECIMAL_PLACES = 3;

const STORAGE_KEY = "itsnearby.location";
const STORAGE_VERSION = 1;
// Per tab: tells a choice made in this visit from one remembered from an earlier visit (LOC-01.9).
const VISIT_KEY = "itsnearby.location.chosenAt";

/** LOC-02.1 `label` (API-30.1, `engagement.saved_locations.label`). */
export type SavedLocationLabel = "HOME" | "WORK" | "OTHER";

/**
 * LOC-02.1: Home and Work are named by their label; an Other place needs a `customName`. The API
 * names (API-30.1) are kept, so ST-072 can send these places to `POST /v1/me/sync` as they are.
 */
export type PlaceName =
  { label: "HOME" | "WORK"; customName: null } | { label: "OTHER"; customName: string };

type ChoiceBase = {
  /** Rounded to 3 decimal places before it is kept or sent. */
  point: Point;
  localityId: string | null;
  chosenAt: string;
};

/** LOC-01.8: the last origin the visitor chose, as kept on this device; the chip names its source. */
export type Choice =
  | (ChoiceBase & {
      source: "CURRENT";
      /** The fix was less accurate than 1 km. */
      isApproximate: boolean;
      /**
       * False outside Bengaluru (LOC-01.6), where searching is still allowed; null when reverse
       * geocoding failed, so it is neither called outside nor saved (LOC-02.1).
       */
      isInServiceRegion: boolean | null;
      /** Outside Bengaluru, when one is near enough; missing from a choice an older page kept. */
      nearestServedArea?: ServedArea | null;
    })
  | (ChoiceBase & { source: "LOCALITY"; label: string })
  | (ChoiceBase & { source: "SAVED"; place: PlaceName });

/** LOC-02 for guests: kept on this device only; synced places are ST-072. */
export type SavedPlace = PlaceName & {
  id: string;
  point: Point;
  localityId: string | null;
  /** The locality it was saved from, shown under its name (API-30.1 `localityName`). */
  localityName: string | null;
};

export type StoredLocation = {
  lastUsed: Choice | null;
  /** True when `lastUsed` was chosen in this visit rather than remembered from an earlier one. */
  isChosenThisVisit: boolean;
  savedPlaces: readonly SavedPlace[];
};

/**
 * The origin a search uses now, by LOC-01.9 precedence. NONE: nothing is known, and there is no
 * default (owner, DEC-016), so a search asks for an area first (ST-035).
 */
export type Origin =
  | { kind: "CHOSEN"; choice: Choice; isLastUsed: boolean; isStale: boolean }
  | { kind: "APPROXIMATE"; area: ApproximateArea }
  | { kind: "NONE" };

/**
 * LOC-01.9 on the web: chosen in this visit, then last used, then the approximate area; any choice
 * overrides the approximate area (DEC-016). A place named in the query comes before all of these:
 * the API finds it (SRCH-03.1). The default saved place joins with synced places (ST-072).
 */
export function activeOrigin(
  stored: StoredLocation,
  approximate: ApproximateArea | null,
  now: number,
): Origin {
  const { lastUsed } = stored;
  if (lastUsed !== null) {
    const isStale =
      lastUsed.source === "CURRENT" && now - Date.parse(lastUsed.chosenAt) > STALE_FIX_MS;
    return { kind: "CHOSEN", choice: lastUsed, isLastUsed: !stored.isChosenThisVisit, isStale };
  }
  return approximate === null ? { kind: "NONE" } : { kind: "APPROXIMATE", area: approximate };
}

/**
 * LOC-01.7: the approximate area is asked for only while nothing is chosen or remembered, as any
 * choice overrides it (DEC-016). Kept next to `activeOrigin`, whose precedence it follows.
 */
export function needsApproximateArea(stored: StoredLocation): boolean {
  return stored.lastUsed === null;
}

/** A locality chosen by its name: in the picker, or as the served area nearest to a fix. */
export function localityChoice(locality: Locality): Choice {
  return {
    source: "LOCALITY",
    point: roundedPoint(locality.centroid),
    localityId: locality.id,
    label: locality.name,
    chosenAt: new Date().toISOString(),
  };
}

/** A saved place's or a fix's point says where the visitor is; a named area's is its centre. */
export function isPersonal(choice: Choice): boolean {
  return choice.source !== "LOCALITY";
}

/** The point the visitor chose to search from, or null. Not for a URL: that is `urlPoint`. */
export function ownPoint(origin: Origin): Point | null {
  return origin.kind === "CHOSEN" ? origin.choice.point : null;
}

/**
 * The point that may go into a URL, or null: only a named area's. A saved place's or a fix's is
 * kept with the history entry (DEC-026 item 7), and an approximate area's is only sent (LOC-01.7).
 */
export function urlPoint(origin: Origin): Point | null {
  return origin.kind === "CHOSEN" && !isPersonal(origin.choice) ? origin.choice.point : null;
}

export function roundedPoint(point: Point): Point {
  const scale = 10 ** KEPT_DECIMAL_PLACES;
  return { lat: Math.round(point.lat * scale) / scale, lon: Math.round(point.lon * scale) / scale };
}

/**
 * The origin the picker offers to save (LOC-02): a fix inside Bengaluru (LOC-02.1) or a locality,
 * chosen by the visitor; a saved place is saved already.
 */
export function savableChoice(origin: Origin | null): Choice | null {
  if (origin?.kind !== "CHOSEN") return null;
  const { choice } = origin;
  if (choice.source === "LOCALITY") return choice;
  return choice.source === "CURRENT" && choice.isInServiceRegion === true ? choice : null;
}

export type SavePlaceProblem = "nameRequired" | "nameTaken" | "tooMany";

/**
 * LOC-02.1 for a new place: an Other place needs a name no other place has, and Home or Work
 * replaces the one already saved, so only a new place counts against the limit.
 */
export function savePlaceProblem(
  places: readonly SavedPlace[],
  label: SavedLocationLabel,
  customName: string,
): SavePlaceProblem | null {
  const trimmed = customName.trim();
  if (label === "OTHER" && trimmed === "") return "nameRequired";
  const folded = trimmed.toLocaleLowerCase();
  const isTaken = places.some((place) => place.customName?.toLocaleLowerCase() === folded);
  if (label === "OTHER" && isTaken) return "nameTaken";
  const isReplacing = label !== "OTHER" && places.some((place) => place.label === label);
  return !isReplacing && places.length >= MAX_SAVED_PLACES ? "tooMany" : null;
}

// --- the store, for React (useSyncExternalStore) ----------------------------------------------

const NOTHING: StoredLocation = { lastUsed: null, isChosenThisVisit: false, savedPlaces: [] };

const listeners = new Set<() => void>();
let stored: StoredLocation | null = null;
// The storage `stored` was read from: reading the same again keeps the same snapshot object.
let readFrom: { kept: string | null; chosenAt: string | null } | null = null;

export function getStoredLocation(): StoredLocation {
  return stored ?? refresh();
}

export function subscribeToLocation(listener: () => void): () => void {
  if (listeners.size === 0) {
    // Another tab's choice arrives as a storage event (LOC-01.8 is per device, not per tab). While
    // nothing listened, another tab may have written: read again, and React re-checks after this.
    window.addEventListener("storage", reloadFromOtherTab);
    refresh();
  }
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
    if (listeners.size === 0) window.removeEventListener("storage", reloadFromOtherTab);
  };
}

/** What this device remembers; the server render always sees null (nothing known yet). */
export function useStoredLocation(): StoredLocation | null {
  return useSyncExternalStore(subscribeToLocation, getStoredLocation, () => null);
}

// Each change starts from what storage holds now, not from this page's copy, so it can't write an
// older list of saved places over another tab's (CS-47).

export function chooseOrigin(choice: Choice): void {
  const { savedPlaces } = refresh();
  write("sessionStorage", VISIT_KEY, choice.chosenAt);
  update({ lastUsed: choice, isChosenThisVisit: true, savedPlaces });
}

/**
 * Saves a place unless `savePlaceProblem` refuses it against what storage holds now (another tab
 * may have saved one since this page last rendered); Home or Work replaces the one saved before.
 */
export function savePlace(place: SavedPlace): SavePlaceProblem | null {
  const before = stored;
  const current = refresh();
  const problem = savePlaceProblem(current.savedPlaces, place.label, place.customName ?? "");
  if (problem !== null) {
    // Show what was just read with the refusal: the place another tab saved explains it.
    if (current !== before) notifyListeners();
    return problem;
  }
  const others = current.savedPlaces.filter(
    (saved) => place.label === "OTHER" || saved.label !== place.label,
  );
  update({ ...current, savedPlaces: [...others, place] });
  return null;
}

export function removePlace(id: string): void {
  const current = refresh();
  update({ ...current, savedPlaces: current.savedPlaces.filter((place) => place.id !== id) });
}

/** Nothing chosen and no saved place, as on a new browser; or, at a sign-out, the area alone. */
export const forgetLocation = (): void => update(NOTHING);
export const forgetArea = (): void => update({ ...NOTHING, savedPlaces: refresh().savedPlaces });

function update(next: StoredLocation): void {
  stored = next;
  const persisted = {
    version: STORAGE_VERSION,
    lastUsed: next.lastUsed,
    savedPlaces: next.savedPlaces,
  };
  write("localStorage", STORAGE_KEY, JSON.stringify(persisted));
  // `stored` now stands for what storage holds. After a failed write storage is as it was, so
  // `stored` stays this page's own until storage changes.
  const kept = read("localStorage", STORAGE_KEY);
  const chosenAt = read("sessionStorage", VISIT_KEY);
  if (kept !== undefined && chosenAt !== undefined) readFrom = { kept, chosenAt };
  notifyListeners();
}

function reloadFromOtherTab(event: StorageEvent): void {
  // A null key means another tab cleared the whole storage.
  if (event.key !== null && event.key !== STORAGE_KEY) return;
  const before = stored;
  if (refresh() !== before) notifyListeners();
}

function notifyListeners(): void {
  listeners.forEach((listener) => listener());
}

/**
 * What storage holds now. Blocked storage keeps what this page chose, for this visit only; storage
 * unchanged since the last read keeps the same snapshot (useSyncExternalStore).
 */
function refresh(): StoredLocation {
  const kept = read("localStorage", STORAGE_KEY);
  const chosenAt = read("sessionStorage", VISIT_KEY);
  if (kept === undefined || chosenAt === undefined) return (stored ??= NOTHING);
  if (stored !== null && readFrom?.kept === kept && readFrom.chosenAt === chosenAt) return stored;
  const { lastUsed, savedPlaces } = parse(kept);
  readFrom = { kept, chosenAt };
  stored = {
    lastUsed,
    isChosenThisVisit: lastUsed !== null && lastUsed.chosenAt === chosenAt,
    savedPlaces,
  };
  return stored;
}

/**
 * Storage a visitor or an older version wrote may hold anything: what doesn't fit this version is
 * dropped, never trusted (a chosen Bengaluru centre, which DEC-016 removed, among it). The limits,
 * 10 places (provisional) and 40 characters (DEC-015), are checked when saving, not here: a build
 * with other limits sharing this storage (another tab, a rollback) must not delete the places the
 * other allowed.
 */
function parse(raw: string | null): Pick<StoredLocation, "lastUsed" | "savedPlaces"> {
  const nothing = { lastUsed: null, savedPlaces: [] };
  if (raw === null) return nothing;
  try {
    const value = JSON.parse(raw) as {
      version?: unknown;
      lastUsed?: unknown;
      savedPlaces?: unknown;
    };
    if (value.version !== STORAGE_VERSION) return nothing;
    const savedPlaces = Array.isArray(value.savedPlaces) ? value.savedPlaces : [];
    return {
      lastUsed: isChoice(value.lastUsed) ? value.lastUsed : null,
      savedPlaces: savedPlaces.filter(isSavedPlace),
    };
  } catch {
    // Not JSON, or JSON null: start afresh.
    return nothing;
  }
}

function isChoice(value: unknown): value is Choice {
  const choice = value as Record<string, unknown> | null;
  if (!isPoint(choice?.point) || !isOptionalText(choice?.localityId)) return false;
  if (typeof choice?.chosenAt !== "string") return false;
  switch (choice.source) {
    case "CURRENT":
      return (
        typeof choice.isApproximate === "boolean" &&
        (typeof choice.isInServiceRegion === "boolean" || choice.isInServiceRegion === null) &&
        isOptionalServedArea(choice.nearestServedArea)
      );
    case "LOCALITY":
      return typeof choice.label === "string";
    case "SAVED":
      return isPlaceName(choice.place);
    default:
      return false;
  }
}

function isSavedPlace(value: unknown): value is SavedPlace {
  const place = value as Record<string, unknown> | null;
  return (
    typeof place?.id === "string" &&
    isPoint(place.point) &&
    isOptionalText(place.localityId) &&
    isOptionalText(place.localityName) &&
    isPlaceName(place)
  );
}

function isPlaceName(value: unknown): value is PlaceName {
  const place = value as Record<string, unknown> | null;
  if (place?.label === "OTHER") return isNamed(place.customName);
  return (place?.label === "HOME" || place?.label === "WORK") && place.customName === null;
}

/** An API-20.7 locality as the API answers it: a wrong shape is the API's fault (CS-17). */
export function isLocality(value: unknown): value is Locality {
  const locality = value as Record<string, unknown> | null;
  return (
    typeof locality?.id === "string" &&
    typeof locality.name === "string" &&
    isPoint(locality.centroid) &&
    isOptionalText(locality.area)
  );
}

/** API-20.8's nearest area, as the API answers it; one of before ST-119 has no such field. */
export function isOptionalServedArea(value: unknown): value is ServedArea | null | undefined {
  if (value === undefined || value === null) return true;
  const area = value as Record<string, unknown>;
  return isLocality(area.locality) && Number.isFinite(area.distanceKm);
}

/** LOC-01.7: an approximate area with its credit, as the API answers it. */
export function isApproximateArea(value: unknown): value is ApproximateArea {
  const area = value as Record<string, unknown> | null;
  return isLocality(area?.locality) && isOptionalText(area.attribution);
}

function isPoint(value: unknown): value is Point {
  const point = value as Record<string, unknown> | undefined;
  return Number.isFinite(point?.lat) && Number.isFinite(point?.lon);
}

/** An Other place needs a name to be shown by (LOC-02.1). */
function isNamed(value: unknown): value is string {
  return typeof value === "string" && value.trim() !== "";
}

/** Null or any text, as the API answers an optional text field. */
export function isOptionalText(value: unknown): value is string | null {
  return value === null || typeof value === "string";
}

// Storage can be blocked (privacy settings) or full: the page then remembers for this visit only.
/** The stored value, null when there is none, undefined when storage can't be read. */
function read(area: "localStorage" | "sessionStorage", key: string): string | null | undefined {
  try {
    return window[area].getItem(key);
  } catch {
    return undefined;
  }
}

function write(area: "localStorage" | "sessionStorage", key: string, value: string): void {
  try {
    window[area].setItem(key, value);
  } catch (error) {
    console.warn("Location could not be kept on this device", error);
  }
}
