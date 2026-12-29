import type { Point } from "@/lib/location";
import {
  entryKeeping,
  isMarkedEntry,
  keepMark,
  keepPoint,
  keepWithEntry,
  keptEntryState,
  keptPoint,
  whenPointsAreForgotten,
} from "@/lib/search-arrival";

// The results page's history writes (DEC-026). With the History API, which Next.js keeps
// `useSearchParams` in step with, so a filter costs no round trip to the Next.js server. Every
// write of the URL or of the kept point goes through here, so that the page hears of each one
// (`subscribeToEntry`).

/**
 * The current entry as the page reads it. `revision` counts what may change an entry's kept point:
 * the page's own writes, and back and forward. A point that goes without a new revision was dropped
 * by someone else's write (design note, section 4a).
 */
export type HistoryEntry = { revision: number; path: string; query: string; point: Point | null };

/** A return restores the search's list and place; a new search asks again from the top. */
export type SearchArrival = "return" | "new";

/** An entry Back or Forward came to, with its point and whether it had the mark of a search run. */
type CameBack = HistoryEntry & { isSearched: boolean };

const listeners = new Set<() => void>();
let revision = 0;

/**
 * The entry Back or Forward last came to, with the point and the mark the browser gave it, until
 * the site shows another URL. After a reload, Next.js writes that entry's state anew with its own
 * fields only, also before the results page is there to read it (design note, sections 4a, 4b).
 */
let cameBackTo: CameBack | null = null;

function tellListeners(): void {
  listeners.forEach((listener) => listener());
}

function entryChanged(): void {
  revision += 1;
  tellListeners();
}

function cameBack(): void {
  revision += 1;
  cameBackTo = { ...currentEntry(), isSearched: isMarkedEntry() };
  tellListeners();
}

// Not with a listener: the page first reads an entry before React lets it listen. Every page of
// the site loads this module (`HistoryWatch`), so it hears Back to results from any of them.
if (typeof window !== "undefined") window.addEventListener("popstate", cameBack);

// A sign-out (LOC-01.8): the entry on screen counts as another one, so nothing puts its point back.
whenPointsAreForgotten(entryChanged);

/** The current entry, with the point of the one Back came to if Next.js has dropped it. */
function currentEntry(): HistoryEntry {
  const { pathname, search } = window.location;
  const query = new URLSearchParams(search).toString();
  const entry = { revision, path: pathname, query, point: keptPoint() };
  return { ...entry, point: entry.point ?? entryCameBackTo(entry)?.point ?? null };
}

/**
 * The entry Back or Forward came to, while it is still the current one and the page hasn't written
 * it since.
 */
function entryCameBackTo(here: HistoryEntry): CameBack | null {
  return cameBackTo !== null && isSameEntry(cameBackTo, here) ? cameBackTo : null;
}

function isSameEntry(one: HistoryEntry, other: HistoryEntry): boolean {
  return one.revision === other.revision && one.path === other.path && one.query === other.query;
}

/**
 * The site shows another URL (`HistoryWatch`, on every page). Once the browser has left the entry
 * Back came to, that entry is forgotten: a later one with its URL, from a Next.js link, is another.
 * The browser is asked and not the page: after a reload, the page that Back leaves can still say
 * its own URL, as a part of it goes live after the rest (BUG-072).
 */
export function urlShown(): void {
  cameBackTo = entryCameBackTo(currentEntry());
}

/** Calls `listener` on back and forward and after each of the page's own history writes. */
export function subscribeToEntry(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/**
 * The current entry as one value, the same until it changes: its path, its query as
 * `URLSearchParams` writes it, and its kept point. Read together, as `history.state` changes
 * before Next.js hands on the URL (design note, section 4a).
 */
export function entrySnapshot(): string {
  const { path, query, point } = currentEntry();
  const kept = point === null ? null : [point.lat, point.lon];
  return JSON.stringify([revision, path, query, kept]);
}

/** What `entrySnapshot` wrote. */
export function entryOf(snapshot: string): HistoryEntry {
  type Written = [number, string, string, [number, number] | null];
  const [written, path, query, point] = JSON.parse(snapshot) as Written;
  const kept = point === null ? null : { lat: point[0], lon: point[1] };
  return { revision: written, path, query, point: kept };
}

/**
 * Another search: a new history entry, so Back returns to the one before it. `point` is the saved
 * place's or the fix's that it starts from, kept with the entry and not in its URL.
 */
export function pushSearch(query: string, point: Point | null): void {
  window.history.pushState(entryKeeping(point), "", resultsUrl(query));
  entryChanged();
}

/** The same search asked for again: its entry is as new, without the mark of one that has run. */
export function searchAgain(query: string, point: Point | null): void {
  window.history.replaceState(entryKeeping(point), "", resultsUrl(query));
  entryChanged();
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

/**
 * How the visitor arrived at the current entry, which is marked from now on: a return if it has the
 * mark, or had it when Back or Forward came to it, before Next.js dropped it (section 4b).
 */
export function arriveAtSearch(): SearchArrival {
  const returnedTo = entryCameBackTo(currentEntry());
  const isReturn = isMarkedEntry() || returnedTo?.isSearched === true;
  if (!isMarkedEntry()) keepMark();
  // Searched from now on: a mark Next.js drops after this is put back too.
  if (returnedTo !== null) cameBackTo = { ...returnedTo, isSearched: true };
  return isReturn ? "return" : "new";
}

/**
 * Puts back the point and the mark the entry on screen lost without a change of the page's or back
 * and forward. Next.js writes an entry's state anew, with its own fields only, whenever it had to
 * ask the server for the page. `known` is the entry as the page last agreed on it; the entry Back
 * came to has the point and the mark the browser gave it, before the page was there.
 */
export function restoreEntryState(known: HistoryEntry | null): void {
  const here = currentEntry();
  const returnedTo = entryCameBackTo(here);
  const lostPoint = keptPoint() === null ? pointOf(here, [known, returnedTo]) : null;
  const isMarkLost = returnedTo?.isSearched === true && !isMarkedEntry();
  if (lostPoint === null && !isMarkLost) return;
  keepWithEntry(lostPoint, isMarkLost);
  // What the page shows depends on the point; the mark matters only to the next arrival.
  if (lostPoint !== null) tellListeners();
}

/** The point one of `entries` knew for `here`, if any. */
function pointOf(here: HistoryEntry, entries: (HistoryEntry | null)[]): Point | null {
  const knowing = entries.find(
    (one) => one !== null && one.point !== null && isSameEntry(one, here),
  );
  return knowing?.point ?? null;
}

/**
 * Tells the page again when the entry is no longer the one it read (`entrySnapshot`). Next.js
 * writes the entry of its own link in the commit that hands on the URL, after the page's render,
 * and tells nobody.
 */
export function rereadEntry(snapshot: string): void {
  if (entrySnapshot() !== snapshot) tellListeners();
}

/** Writes in a microtask, unless the visitor has left the page or the query meanwhile. */
function whileStillAt(from: string, write: () => void): void {
  const page = window.location.pathname;
  queueMicrotask(() => {
    const { pathname, search } = window.location;
    if (pathname !== page || new URLSearchParams(search).toString() !== from) return;
    write();
    entryChanged();
  });
}

function resultsUrl(query: string): string {
  return query === "" ? window.location.pathname : `${window.location.pathname}?${query}`;
}
