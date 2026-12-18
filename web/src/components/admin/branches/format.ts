import type { BranchPoint, ProposedPoint } from "@/lib/branch-review-api";
import { SOURCE_LABELS, SOURCE_NOT_RECORDED, labelOf } from "./labels";

// How the branch pages write dates, points and distances (ST-051 slice 5, UX §29). No map
// (ADR-13): a point is text, and a link opens OpenStreetMap's own site (security S-20).

const WHEN = new Intl.DateTimeFormat("en-IN", {
  timeZone: "Asia/Kolkata",
  dateStyle: "medium",
  timeStyle: "short",
});

/** Five decimals of a degree are about 1 m (§29). */
const COORDINATE_DECIMALS = 5;
const METRES_PER_KM = 1000;
const OSM_ZOOM = 18;

export function when(value: string): string {
  return WHEN.format(new Date(value));
}

/** "12.97160, 77.59460": invariant digits, whatever the browser's locale. */
export function coordinatesOf(point: BranchPoint): string {
  return `${point.lat.toFixed(COORDINATE_DECIMALS)}, ${point.lon.toFixed(COORDINATE_DECIMALS)}`;
}

/** "250 m" under 1 000 m, "1.3 km" from it (§29). */
export function distanceOf(metres: number): string {
  const rounded = Math.round(metres);
  if (rounded < METRES_PER_KM) return `${rounded} m`;
  return `${(metres / METRES_PER_KM).toFixed(1)} km`;
}

/**
 * S-20: the point on openstreetmap.org, built from the two numbers only (no address text and no
 * search query), so nothing else about the branch leaves the console.
 */
export function osmHrefOf(point: BranchPoint): string {
  const lat = point.lat.toFixed(COORDINATE_DECIMALS);
  const lon = point.lon.toFixed(COORDINATE_DECIMALS);
  return `https://www.openstreetmap.org/?mlat=${lat}&mlon=${lon}#map=${OSM_ZOOM}/${lat}/${lon}`;
}

/** "Owner's phone GPS (±12 m)" when the accuracy is known (§29). */
export function sourceOf(point: BranchPoint | ProposedPoint): string {
  if (point.source === null) return SOURCE_NOT_RECORDED;
  const label = labelOf(SOURCE_LABELS, point.source);
  const accuracyM = "accuracyM" in point ? point.accuracyM : null;
  if (point.source !== "OWNER_GPS" || accuracyM === null) return label;
  return `${label} (±${Math.round(accuracyM)} m)`;
}
