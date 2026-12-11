import { roundedPoint, type Point } from "@/lib/location";

// What the results page keeps with a history entry (SRCH-06, DEC-026). The browser keeps a state
// object with every entry, across back, forward, a reload and an unloaded document.
// - A mark on an entry whose search has run: coming to a marked entry is a return
//   (`arriveAtSearch` in `results-history.ts`). A submit, a suggestion, a link or a typed address
//   makes a new entry, which has no mark: a new search.
// - The point of a saved place or of a fix, which says where the visitor is and so never goes into
//   the URL (DEC-026 item 7).

const SEARCHED = "itsnearbySearched";
const ORIGIN = "itsnearbyOrigin";

/** The entry's state when it is an object, as Next.js's and this page's are; else nothing. */
function entryFields(): Record<string, unknown> {
  const state: unknown = window.history.state;
  return typeof state === "object" && state !== null ? (state as Record<string, unknown>) : {};
}

/** Whether the current entry has the mark of a search that has run. */
export function isMarkedEntry(): boolean {
  return entryFields()[SEARCHED] === true;
}

/** The point kept with the current entry, or null: none, or what is there can't be one. */
export function keptPoint(): Point | null {
  const kept = entryFields()[ORIGIN] as Partial<Point> | null | undefined;
  if (typeof kept?.lat !== "number" || typeof kept.lon !== "number") return null;
  const isOnEarth = Math.abs(kept.lat) <= 90 && Math.abs(kept.lon) <= 180;
  return isOnEarth ? roundedPoint({ lat: kept.lat, lon: kept.lon }) : null;
}

/** The state of a new entry, or of this one made new, that keeps this point; null without one. */
export function entryKeeping(point: Point | null): Record<string, Point> | null {
  return point === null ? null : { [ORIGIN]: roundedPoint(point) };
}

/**
 * The entry's mark and its kept point, for a change of its URL that leaves its search the same;
 * empty without either.
 */
export function keptEntryState(): Record<string, unknown> {
  const point = keptPoint();
  return { ...(isMarkedEntry() ? { [SEARCHED]: true } : {}), ...entryKeeping(point) };
}

/**
 * Adds a point, the mark, or both to the current entry in one write, beside what is there: Next.js
 * keeps its own fields in it, and reloads the document on the way back to an entry that has lost
 * them. Without `shouldMark` a mark that is there stays.
 */
export function keepWithEntry(point: Point | null, shouldMark: boolean): void {
  const mark = shouldMark ? { [SEARCHED]: true } : {};
  window.history.replaceState({ ...entryFields(), ...entryKeeping(point), ...mark }, "");
}

/** Keeps the point with the current entry, beside what is there. */
export function keepPoint(point: Point): void {
  keepWithEntry(point, false);
}

/** Marks the current entry as one whose search has run, beside what is there. */
export function keepMark(): void {
  keepWithEntry(null, true);
}
