import { apiBaseUrl } from "@/lib/api";
import type { Locale } from "@/lib/i18n";
import type { ApproximateArea, Locality, Point } from "@/lib/location";
import { queryString } from "@/lib/query";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

// The location endpoints the browser calls itself (ST-021, ST-024): the approximate area must see
// the visitor's IP address, not the web server's (LOC-01.7), and the picker searches as they type.

/** API-20.8 answer (DEC-014): outside Bengaluru there is no locality (LOC-01.6). */
export type ReverseGeocode = {
  localityId: string | null;
  localityName: string | null;
  isInServiceRegion: boolean;
};

/** API-20.7 refuses a longer `q`, as API-20.6 does (MAX_CATEGORY_QUERY_LENGTH): UTF-16 code units. */
export const MAX_LOCALITY_QUERY_LENGTH = 60;

// A stalled answer must not leave the chip or the picker waiting: each request also has this limit.
const LOCATION_API_TIMEOUT_MS = 10_000;

/** API-20.7: localities matching `query`, likeliest first (DEC-014). */
export async function searchLocalities(
  query: string,
  locale: Locale,
  signal: AbortSignal,
): Promise<Locality[]> {
  const answer = await getJson<{ items: Locality[] }>(
    "/v1/localities",
    { q: query, lang: locale },
    signal,
  );
  return answer.items;
}

/** API-20.8 for a fix already rounded to 3 decimal places (LOC-01.4). */
export function reverseGeocode(point: Point, locale: Locale): Promise<ReverseGeocode> {
  return getJson<ReverseGeocode>("/v1/geocode/reverse", {
    lat: String(point.lat),
    lon: String(point.lon),
    lang: locale,
  });
}

/**
 * LOC-01.7: null when the IP location is unknown or outside Bengaluru. Any other shape throws, for
 * the chip to report (CS-17), as on Android.
 */
export async function getApproximateArea(
  locale: Locale,
  signal: AbortSignal,
): Promise<ApproximateArea | null> {
  const answer = await getJson<{ locality?: unknown; attribution?: unknown } | null>(
    "/v1/geocode/approximate-area",
    { lang: locale },
    signal,
  );
  if (answer?.locality === null) return null;
  const { locality, attribution } = answer ?? {};
  const isAttribution = typeof attribution === "string" || attribution === null;
  if (typeof locality !== "object" || locality === null || !isAttribution) {
    throw new Error("/v1/geocode/approximate-area answered an unexpected shape");
  }
  return { locality: locality as Locality, attribution };
}

/** Ends at the caller's `signal` (a newer search, a chip that has gone) or the time limit. */
async function getJson<T>(
  path: string,
  params: Record<string, string>,
  signal?: AbortSignal,
): Promise<T> {
  const limit = timeoutSignal(LOCATION_API_TIMEOUT_MS);
  // Guest endpoints: no cookie needed, so none is sent.
  const response = await fetch(`${apiBaseUrl()}${path}${queryString(params)}`, {
    signal: signal === undefined ? limit : firstSignal([signal, limit]),
  });
  if (!response.ok) throw new Error(`${path} answered ${response.status}`);
  return (await response.json()) as T;
}
