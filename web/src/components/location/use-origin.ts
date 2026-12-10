"use client";

import { useEffect, useState } from "react";
import type { Locale } from "@/lib/i18n";
import {
  activeOrigin,
  needsApproximateArea,
  useStoredLocation,
  type ApproximateArea,
  type Origin,
  type StoredLocation,
} from "@/lib/location";
import { getApproximateArea } from "@/lib/location-api";

export type VisitorOrigin = {
  /** What this device remembers; null on the server and until it is read. */
  stored: StoredLocation | null;
  /** Where the visitor's searches start from (LOC-01.9); null until it is known. */
  origin: Origin | null;
};

/**
 * The visitor's own origin, with at most one lookup of their approximate area. Called once per page
 * and passed down: a second owner would ask again, and could be answered differently.
 */
export function useOrigin(locale: Locale): VisitorOrigin {
  const stored = useStoredLocation();
  const isApproximateNeeded = stored !== null && needsApproximateArea(stored);
  const approximate = useApproximateArea(locale, isApproximateNeeded);
  if (stored === null) return { stored, origin: null };
  if (!isApproximateNeeded) return { stored, origin: activeOrigin(stored, null, Date.now()) };
  // Until the approximate area answers, it isn't known which source will be used.
  const origin = approximate === "loading" ? null : activeOrigin(stored, approximate, Date.now());
  return { stored, origin };
}

/**
 * LOC-01.7: asked once per page, only while nothing is chosen or remembered. The answer is never
 * kept; on failure nothing is known and the chip asks for an area (DEC-016).
 */
function useApproximateArea(locale: Locale, isNeeded: boolean): ApproximateArea | null | "loading" {
  const [area, setArea] = useState<ApproximateArea | null | "loading">("loading");

  useEffect(() => {
    if (!isNeeded) return;
    // Aborted when the page goes (or StrictMode remounts it): nobody needs the answer then.
    const request = new AbortController();
    getApproximateArea(locale, request.signal)
      .catch((error: unknown) => {
        if (!request.signal.aborted) console.warn("Approximate area request failed", error);
        return null;
      })
      .then((found) => {
        if (!request.signal.aborted) setArea(found);
      });
    return () => request.abort();
  }, [locale, isNeeded]);

  return area;
}
