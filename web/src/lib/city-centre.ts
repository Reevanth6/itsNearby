import type { Point } from "@/lib/location";

// LOC-01.3 (provisional): the Bengaluru centre a city-wide category page searches from (ST-042
// design §5). A web setting, WEB_CITY_CENTRE as "lat,lon", so the provisional point can change
// without code.

export const DEFAULT_CITY_CENTRE: Point = { lat: 12.9716, lon: 77.5946 };

/** WEB_CITY_CENTRE when it holds a point inside the Bengaluru box, else the default. */
export function cityCentre(): Point {
  const [lat, lon] = (process.env.WEB_CITY_CENTRE ?? "").split(",").map(Number);
  return isNearBengaluru(lat, lon) ? { lat, lon } : DEFAULT_CITY_CENTRE;
}

/** A loose box around the city, so a typo (swapped or missing values, NaN) falls back. */
function isNearBengaluru(lat: number, lon: number): boolean {
  return lat > 12 && lat < 14 && lon > 77 && lon < 78.5;
}
