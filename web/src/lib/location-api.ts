import { apiBaseUrl } from "@/lib/api";
import { apiFetch } from "@/lib/faults/steps";
import type { Locale } from "@/lib/i18n";
import {
  isApproximateArea,
  isLocality,
  isOptionalServedArea,
  isOptionalText,
  type ApproximateArea,
  type Locality,
  type Point,
  type ServedArea,
} from "@/lib/location";
import { queryString } from "@/lib/query";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

// The location endpoints the browser calls itself (ST-021, ST-024): the approximate area must see
// the visitor's IP address, not the web server's (LOC-01.7), and the picker searches as they type.

/** API-20.8 answer (DEC-014): outside Bengaluru there is no locality (LOC-01.6). */
export type ReverseGeocode = {
  localityId: string | null;
  localityName: string | null;
  isInServiceRegion: boolean;
  /** Outside Bengaluru, the nearest area that is served, when one is near enough (ST-119). */
  nearestServedArea: ServedArea | null;
};

/** The API of the release before leaves the nearest area out. */
type ReverseGeocodeAnswer = Omit<ReverseGeocode, "nearestServedArea"> &
  Partial<Pick<ReverseGeocode, "nearestServedArea">>;

/** API-20.7 refuses a longer `q`, as API-20.6 does (MAX_CATEGORY_QUERY_LENGTH): UTF-16 code units. */
export const MAX_LOCALITY_QUERY_LENGTH = 60;

// A stalled answer must not leave the chip or the picker waiting: each request also has this limit.
const LOCATION_API_TIMEOUT_MS = 10_000;

/** API-20.7: localities matching `query`, likeliest first (DEC-014). Any other shape throws (CS-17). */
export async function searchLocalities(
  query: string,
  locale: Locale,
  signal: AbortSignal,
): Promise<Locality[]> {
  const answer = await getJson<{ items?: unknown } | null>(
    "/v1/localities",
    { q: query, lang: locale },
    signal,
  );
  const items = answer?.items;
  if (!Array.isArray(items) || !items.every(isLocality)) {
    throw new Error("/v1/localities answered an unexpected shape");
  }
  return items;
}

/**
 * API-20.8 for a fix already rounded to 3 decimal places (LOC-01.4). Any other shape throws, so the
 * region is unknown rather than a choice storage would later drop (CS-17).
 */
export async function reverseGeocode(point: Point, locale: Locale): Promise<ReverseGeocode> {
  const answer = await getJson<unknown>("/v1/geocode/reverse", {
    lat: String(point.lat),
    lon: String(point.lon),
    lang: locale,
  });
  if (!isReverseGeocode(answer)) {
    throw new Error("/v1/geocode/reverse answered an unexpected shape");
  }
  const { localityId, localityName, isInServiceRegion, nearestServedArea = null } = answer;
  return { localityId, localityName, isInServiceRegion, nearestServedArea };
}

function isReverseGeocode(value: unknown): value is ReverseGeocodeAnswer {
  const answer = value as Record<string, unknown> | null;
  return (
    isOptionalText(answer?.localityId) &&
    isOptionalText(answer.localityName) &&
    typeof answer.isInServiceRegion === "boolean" &&
    isOptionalServedArea(answer.nearestServedArea)
  );
}

/**
 * LOC-01.7: null when the IP location is unknown or outside Bengaluru. Any other shape throws, for
 * the chip to report (CS-17), as on Android.
 */
export async function getApproximateArea(
  locale: Locale,
  signal: AbortSignal,
): Promise<ApproximateArea | null> {
  const answer = await getJson<{ locality?: unknown } | null>(
    "/v1/geocode/approximate-area",
    { lang: locale },
    signal,
  );
  if (answer?.locality === null) return null;
  if (!isApproximateArea(answer)) {
    throw new Error("/v1/geocode/approximate-area answered an unexpected shape");
  }
  return { locality: answer.locality, attribution: answer.attribution };
}

/** Ends at the caller's `signal` (a newer search, a chip that has gone) or the time limit. */
async function getJson<T>(
  path: string,
  params: Record<string, string>,
  signal?: AbortSignal,
): Promise<T> {
  const limit = timeoutSignal(LOCATION_API_TIMEOUT_MS);
  // Guest endpoints: no cookie needed, so none is sent.
  const response = await apiFetch(`${apiBaseUrl()}${path}${queryString(params)}`, {
    signal: signal === undefined ? limit : firstSignal([signal, limit]),
  });
  if (!response.ok) throw new Error(`${path} answered ${response.status}`);
  return (await response.json()) as T;
}
