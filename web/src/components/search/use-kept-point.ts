"use client";

import { useState, useSyncExternalStore } from "react";
import type { Point } from "@/lib/location";
import { entryOf, entrySnapshot, subscribeToEntry } from "@/lib/results-history";

type Kept = { query: string; point: Point | null };

/**
 * The point kept with the history entry of the search on screen (DEC-026 item 7), or undefined
 * until it is known. `query` is the URL's, from `useSearchParams`.
 *
 * `history.state` changes before Next.js hands on the URL, so the entry is read as one value and a
 * new point is taken only once the entry's query is `query`. Until then the page goes on with the
 * point it had, which belongs to the search still on screen (design note, section 4a).
 */
export function useKeptPoint(query: string): Point | null | undefined {
  const snapshot = useSyncExternalStore(subscribeToEntry, entrySnapshot, () => null);
  const [agreed, setAgreed] = useState<Kept | null>(null);
  if (snapshot === null) return undefined;

  const entry = entryOf(snapshot);
  if (entry.query !== query) return agreed?.query === query ? agreed.point : undefined;
  if (agreed === null || agreed.query !== query || !isSamePoint(agreed.point, entry.point)) {
    setAgreed(entry);
  }
  return entry.point;
}

export function isSamePoint(one: Point | null, other: Point | null): boolean {
  return one?.lat === other?.lat && one?.lon === other?.lon;
}
