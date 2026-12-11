"use client";

import { useEffect, useState, useSyncExternalStore } from "react";
import type { Point } from "@/lib/location";
import {
  entryOf,
  entrySnapshot,
  restoreSearchOrigin,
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
  const isHere = (one: HistoryEntry | null): one is HistoryEntry =>
    one?.path === path && one.query === query;

  const entry = snapshot === null ? null : entryOf(snapshot);
  const known = isHere(agreed) ? agreed : null;
  // Next.js may drop the point in the very commit that first shows this entry, after this render
  // read it: the effect looks at the entry as it is by then.
  useEffect(() => {
    if (known !== null) restoreSearchOrigin(known);
  });

  if (entry === null) return undefined;
  const isLost =
    isHere(entry) && entry.point === null && known?.change === entry.change && known.point !== null;
  if (!isHere(entry) || isLost) return known?.point;
  if (known?.change !== entry.change || !isSamePoint(known.point, entry.point)) setAgreed(entry);
  return entry.point;
}

export function isSamePoint(one: Point | null, other: Point | null): boolean {
  return one?.lat === other?.lat && one?.lon === other?.lon;
}
