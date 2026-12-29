"use client";

import { useEffect, useRef, useState } from "react";
import { currentFix, FixError, type Fix } from "@/lib/geolocation";
import { t, type Locale } from "@/lib/i18n";
import type { Choice, Point, ServedArea } from "@/lib/location";
import { reverseGeocode } from "@/lib/location-api";

type FixState = "idle" | "locating" | "denied" | "failed";

const STATUS_KEYS = {
  idle: null,
  locating: "location.locating",
  denied: "location.denied",
  failed: "location.failed",
} as const;

type CurrentLocationProps = {
  locale: Locale;
  onChoose: (choice: Choice) => void;
  /** No fix: the visitor is pointed to the locality search (LOC-01.2 screen). */
  onUnavailable: () => void;
};

/**
 * "Use current location" (LOC-01.1): the browser asks for permission only after this tap, for one
 * foreground fix (D029). The site has no settings to open, so a refusal points to the locality
 * search instead.
 */
export function CurrentLocation({ locale, onChoose, onUnavailable }: CurrentLocationProps) {
  const [state, setState] = useState<FixState>("idle");
  // A fix that arrives after the picker closed is dropped: the visitor has moved on.
  const isOpen = useRef(true);
  useEffect(() => {
    isOpen.current = true;
    return () => {
      isOpen.current = false;
    };
  }, []);

  async function locate() {
    setState("locating");
    let fix: Fix;
    try {
      fix = await currentFix();
    } catch (error) {
      if (!isOpen.current) return;
      setState(error instanceof FixError ? error.reason : "failed");
      onUnavailable();
      return;
    }
    const region = await regionOf(fix.point, locale);
    if (!isOpen.current) return;
    onChoose({
      source: "CURRENT",
      point: fix.point,
      localityId: region.localityId,
      isApproximate: fix.isApproximate,
      isInServiceRegion: region.isInServiceRegion,
      nearestServedArea: region.nearestServedArea,
      chosenAt: new Date().toISOString(),
    });
  }

  const statusKey = STATUS_KEYS[state];
  return (
    <div className="current-location">
      <button type="button" disabled={state === "locating"} onClick={() => void locate()}>
        {t(locale, "location.useCurrent")}
      </button>
      <p role="status" className={state === "locating" ? "muted" : "error"}>
        {statusKey === null ? "" : t(locale, statusKey)}
      </p>
    </div>
  );
}

type Region = {
  localityId: string | null;
  isInServiceRegion: boolean | null;
  nearestServedArea: ServedArea | null;
};

/**
 * LOC-01.6: whether the fix is inside Bengaluru. If that can't be told, the fix is still used,
 * with the region unknown: no notice, and it can't be saved (LOC-02.1).
 */
async function regionOf(point: Point, locale: Locale): Promise<Region> {
  try {
    return await reverseGeocode(point, locale);
  } catch (error) {
    console.warn("Reverse geocoding failed", error);
    return { localityId: null, isInServiceRegion: null, nearestServedArea: null };
  }
}
