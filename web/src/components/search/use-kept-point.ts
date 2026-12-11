"use client";

import { useState, useSyncExternalStore } from "react";
import type { Point } from "@/lib/location";
import { entryOf, entrySnapshot, subscribeToEntry, type HistoryEntry } from "@/lib/results-history";

/**
 * The point kept with the history entry of the search on screen (DEC-026 item 7), or undefined
 * until it is known. `path` and `query` are the URL's, from Next.js.
 *
 * `history.state` changes before Next.js hands on the URL, so the entry is read as one value and a
 * new point is taken only once the entry's URL is the one Next.js gives. Until then the page goes
 * on with the point it had, which belongs to the search still on screen (design note, section 4a).
 */
export function useKeptPoint(path: string, query: string): Point | null | undefined {
  const snapshot = useSyncExternalStore(subscribeToEntry, entrySnapshot, () => null);
  const [agreed, setAgreed] = useState<HistoryEntry | null>(null);
  if (snapshot === null) return undefined;

  const isAt = (entry: HistoryEntry | null) => entry?.path === path && entry.query === query;
  const entry = entryOf(snapshot);
  if (!isAt(entry)) return agreed !== null && isAt(agreed) ? agreed.point : undefined;
  if (!isAt(agreed) || !isSamePoint(agreed?.point ?? null, entry.point)) setAgreed(entry);
  return entry.point;
}

export function isSamePoint(one: Point | null, other: Point | null): boolean {
  return one?.lat === other?.lat && one?.lon === other?.lon;
}
