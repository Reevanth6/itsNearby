import type { Point } from "@/lib/location";
import { entryKeeping, keepPoint, keptEntryState, keptPoint } from "@/lib/search-arrival";

// The results page's history writes (DEC-026). With the History API, which Next.js keeps
// `useSearchParams` in step with, so a filter costs no round trip to the Next.js server. Every
// write of the URL or of the kept point goes through here, so that the page hears of each one
// (`subscribeToEntry`).

const listeners = new Set<() => void>();

function tellListeners(): void {
  listeners.forEach((listener) => listener());
}

/** Calls `listener` on back and forward and after each of the page's own history writes. */
export function subscribeToEntry(listener: () => void): () => void {
  listeners.add(listener);
  window.addEventListener("popstate", listener);
  return () => {
    listeners.delete(listener);
    window.removeEventListener("popstate", listener);
  };
}

/**
 * The current entry as one value, the same until it changes: its path, its query as
 * `URLSearchParams` writes it, and its kept point. Read together, as `history.state` changes
 * before Next.js hands on the URL (design note, section 4a).
 */
export function entrySnapshot(): string {
  const point = keptPoint();
  const { pathname, search } = window.location;
  const query = new URLSearchParams(search).toString();
  return JSON.stringify([pathname, query, point === null ? null : [point.lat, point.lon]]);
}

export type HistoryEntry = { path: string; query: string; point: Point | null };

/** What `entrySnapshot` wrote. */
export function entryOf(snapshot: string): HistoryEntry {
  const [path, query, point] = JSON.parse(snapshot) as [string, string, [number, number] | null];
  return { path, query, point: point === null ? null : { lat: point[0], lon: point[1] } };
}

/**
 * Another search: a new history entry, so Back returns to the one before it. `point` is the saved
 * place's or the fix's that it starts from, kept with the entry and not in its URL.
 */
export function pushSearch(query: string, point: Point | null): void {
  window.history.pushState(entryKeeping(point), "", resultsUrl(query));
  tellListeners();
}

/** The same search asked for again: its entry is as new, without the mark of one that has run. */
export function searchAgain(query: string, point: Point | null): void {
  window.history.replaceState(entryKeeping(point), "", resultsUrl(query));
  tellListeners();
}

/**
 * Another URL for the same search, from an effect: the visitor's named area added, or what can't
 * be used taken out. The entry keeps its mark and its point (`search-arrival.ts`).
 *
 * Next.js starts to follow the History API in an effect of its own, which on the first load runs
 * after the page's: a change made before that would go unnoticed, and the entry would lose
 * Next.js's own fields. A microtask comes after all of them.
 *
 * `from` is the query the effect read (`useSearchParams`). Next.js hands on a new URL in a
 * transition, so an effect can still see the search before it: such a correction is dropped.
 */
export function correctSearchUrl(from: string, query: string): void {
  whileStillAt(from, () => {
    window.history.replaceState(keptEntryState(), "", resultsUrl(query));
  });
}

/**
 * Keeps the visitor's own point with the entry, from an effect: a saved place's or a fix's, which
 * the search then starts from (DEC-026 item 7). Under `correctSearchUrl`'s rules, and only while
 * the entry keeps none: the same query from another point is another entry, with its own.
 */
export function keepSearchOrigin(from: string, point: Point): void {
  whileStillAt(from, () => {
    if (keptPoint() === null) keepPoint(point);
  });
}

/** Writes in a microtask, unless the visitor has left the page or the query meanwhile. */
function whileStillAt(from: string, write: () => void): void {
  const page = window.location.pathname;
  queueMicrotask(() => {
    const { pathname, search } = window.location;
    if (pathname !== page || new URLSearchParams(search).toString() !== from) return;
    write();
    tellListeners();
  });
}

function resultsUrl(query: string): string {
  return query === "" ? window.location.pathname : `${window.location.pathname}?${query}`;
}
