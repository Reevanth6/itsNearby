import { apiBaseUrl } from "@/lib/api";
import { apiFetch } from "@/lib/faults/steps";
import type { Locale } from "@/lib/i18n";
import { roundedPoint, type Point } from "@/lib/location";
import { queryString } from "@/lib/query";
import { cardsOf, type ResultCard } from "@/lib/search-answer";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

/** A stalled answer must not leave the home waiting for it. */
const NEARBY_TIMEOUT_MS = 10_000;

/**
 * API-20.5 `GET /v1/discovery/home` (ENG-01): the verified businesses near a point, in the search's
 * order. Asked by the browser, as a search is: the API limits guests by the caller's address, and
 * the point never reaches the web server. Any other answer throws, for the home to leave out.
 */
export async function fetchNearby(
  point: Point,
  locale: Locale,
  signal: AbortSignal,
): Promise<ResultCard[]> {
  // 3 decimals, as everywhere a point leaves the page (LOC-01.4).
  const { lat, lon } = roundedPoint(point);
  const query = queryString({ lat: String(lat), lon: String(lon), lang: locale });
  const response = await apiFetch(`${apiBaseUrl()}/v1/discovery/home${query}`, {
    signal: firstSignal([signal, timeoutSignal(NEARBY_TIMEOUT_MS)]),
  });
  if (!response.ok) throw new Error(`/v1/discovery/home answered ${response.status}`);
  const answer = (await response.json()) as { nearby?: unknown } | null;
  const cards = Array.isArray(answer?.nearby) ? cardsOf(answer.nearby) : null;
  if (cards === null) throw new Error("/v1/discovery/home answered an unexpected shape");
  return cards;
}
