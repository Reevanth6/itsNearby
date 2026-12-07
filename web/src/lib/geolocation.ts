import { APPROXIMATE_FIX_METRES, roundedPoint, type Point } from "@/lib/location";

/** SCR-MC-02: a fix that takes longer fails with "Couldn't get location". */
const FIX_TIMEOUT_MS = 10_000;

// GeolocationPositionError.PERMISSION_DENIED.
const PERMISSION_DENIED = 1;

/** Rounded to 3 decimal places before anything keeps or sends it (LOC-01.4, LOC-01.8). */
export type Fix = { point: Point; isApproximate: boolean };

/** `denied`: the visitor or the browser refused (LOC-01.2 screen); `failed`: no fix in time. */
export class FixError extends Error {
  constructor(readonly reason: "denied" | "failed") {
    super(reason);
    this.name = "FixError";
  }
}

/**
 * One fresh foreground fix (LOC-01.1, D029), asked for only when the visitor taps "Use current
 * location"; a remembered location is never refreshed on its own (LOC-01.8).
 */
export function currentFix(): Promise<Fix> {
  return new Promise((resolve, reject) => {
    if (!("geolocation" in navigator)) {
      reject(new FixError("failed"));
      return;
    }
    navigator.geolocation.getCurrentPosition(
      ({ coords }) =>
        resolve({
          point: roundedPoint({ lat: coords.latitude, lon: coords.longitude }),
          isApproximate: coords.accuracy > APPROXIMATE_FIX_METRES,
        }),
      (error) => reject(new FixError(error.code === PERMISSION_DENIED ? "denied" : "failed")),
      { enableHighAccuracy: false, timeout: FIX_TIMEOUT_MS, maximumAge: 0 },
    );
  });
}
