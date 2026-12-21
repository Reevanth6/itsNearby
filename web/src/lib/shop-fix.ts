// The storefront's GPS fix (ST-053 slice c1; design §33.3, §33.10 item 5; D029, 01 §4.4). Apart
// from the customer site's `currentFix`, which rounds to 3 places and is remembered: a shop's point
// is kept at full precision and only in the form's state, never in storage, the URL or a log
// (security S-56, Q4). Asked for only inside the owner's tap.

/** 01 §4.4: a fix worse than this isn't saved; the API refuses it too (accuracy too low). */
export const MAX_SHOP_ACCURACY_M = 100;

/** §33.3: a fix that takes longer fails, and the owner can use the address instead. */
const SHOP_FIX_TIMEOUT_MS = 20_000;

// GeolocationPositionError.PERMISSION_DENIED.
const PERMISSION_DENIED = 1;

/** The phone's point and how far off it may be, in whole metres rounded up (§33.8 m3). */
export type ShopFix = { lat: number; lon: number; accuracyM: number };

/** `blocked`: the owner or the browser refused; `failed`: no fix in time, or no GPS at all. */
export type ShopFixOutcome =
  { status: "fixed"; fix: ShopFix } | { status: "blocked" } | { status: "failed" };

/** One fresh, high-accuracy fix; it never rejects, so the page always hears how it ended. */
export function takeShopFix(): Promise<ShopFixOutcome> {
  return new Promise((resolve) => {
    if (!("geolocation" in navigator)) {
      resolve({ status: "failed" });
      return;
    }
    navigator.geolocation.getCurrentPosition(
      ({ coords }) =>
        resolve({
          status: "fixed",
          fix: {
            lat: coords.latitude,
            lon: coords.longitude,
            // The API takes whole metres: 100.4 m is 101, so it is refused here as there.
            accuracyM: Math.ceil(coords.accuracy),
          },
        }),
      (error) => resolve({ status: error.code === PERMISSION_DENIED ? "blocked" : "failed" }),
      { enableHighAccuracy: true, timeout: SHOP_FIX_TIMEOUT_MS, maximumAge: 0 },
    );
  });
}

/** Whether a fix is close enough to save (AC-c2). */
export function isCloseEnough(fix: ShopFix): boolean {
  return fix.accuracyM <= MAX_SHOP_ACCURACY_M;
}
