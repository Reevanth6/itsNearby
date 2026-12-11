"use client";

import { useEffect, useState, useSyncExternalStore } from "react";
import type { Point } from "@/lib/location";
import {
  entryOf,
  entrySnapshot,
  rereadEntry,
  restoreEntryState,
  subscribeToEntry,
  type HistoryEntry,
} from "@/lib/results-history";

/**
 * The point kept with the history entry of the search on screen (DEC-026 item 7), or undefined
 * until it is known. `path` and `query` are the URL's, from Next.js.
 *
 * `history.state` changes before Next.js hands on the URL, so the entry is read as one value and a
 * new point is taken only once the entry's URL is the one Next.js gives. Until then the page goes
 * on with the point it had, which belongs to the search still on screen. A point that someone
 * else's write drops is gone on with too, and written back (design note, section 4a).
 */
export function useKeptPoint(path: string, query: string): Point | null | undefined {
  const snapshot = useSyncExternalStore(subscribeToEntry, entrySnapshot, () => null);
  const [agreed, setAgreed] = useState<HistoryEntry | null>(null);
  const isHere = (one: HistoryEntry): boolean => one.path === path && one.query === query;

  const entry = snapshot === null ? null : entryOf(snapshot);
  const known = agreed !== null && isHere(agreed) ? agreed : null;
  // Next.js writes the entry in the very commit that first shows it, after this render read it: it
  // may drop the point and the mark, or push the entry of its own link. The effect looks at the
  // entry as it is by then, and writes back what Next.js dropped, also what the store kept from
  // Back (design note, sections 4a and 4b).
  useEffect(() => {
    restoreEntryState(known);
    if (snapshot !== null) rereadEntry(snapshot);
  });

  if (entry === null) return undefined;
  const isLost =
    isHere(entry) &&
    entry.point === null &&
    known?.revision === entry.revision &&
    known.point !== null;
  if (!isHere(entry) || isLost) return known?.point;
  if (known?.revision !== entry.revision || !isSamePoint(known.point, entry.point))
    setAgreed(entry);
  return entry.point;
}

export function isSamePoint(one: Point | null, other: Point | null): boolean {
  return one?.lat === other?.lat && one?.lon === other?.lon;
}
