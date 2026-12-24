import { apiBaseUrl } from "@/lib/api";
import { isObject, isText } from "@/lib/branches-api";
import { apiFetch } from "@/lib/faults/steps";
import type { Locale } from "@/lib/i18n";
import { timeoutSignal } from "@/lib/timeout";

// The catalog's category names (ST-053 slice e1; design §38.10, D-E8): `GET /v1/categories/{id}`
// once per distinct id and language. It is public (Taxonomy), so it goes without the session. A
// hidden category is 404 ("no longer available"); a directory-only or restricted one takes no
// offers, so its offers can only be confirmed, paused or deleted.

const TIMEOUT_MS = 5_000;

export type CategoryFacts =
  | { status: "found"; name: string; takesOffers: boolean }
  | { status: "gone" }
  | { status: "unavailable" };

export async function readCategoryFacts(id: string, locale: Locale): Promise<CategoryFacts> {
  const path = `/v1/categories/${encodeURIComponent(id)}?lang=${locale}`;
  try {
    const response = await apiFetch(`${apiBaseUrl()}${path}`, {
      signal: timeoutSignal(TIMEOUT_MS),
    });
    if (response.status === 404) return { status: "gone" };
    if (!response.ok) return { status: "unavailable" };
    return factsOf(await response.json());
  } catch {
    // Unreachable or too slow: the card shows no category name, and nothing else changes.
    return { status: "unavailable" };
  }
}

function factsOf(body: unknown): CategoryFacts {
  if (!isObject(body) || !isText(body.name) || !isObject(body.profile))
    return { status: "unavailable" };
  const { isDirectoryOnly, isRestricted } = body.profile;
  if (typeof isDirectoryOnly !== "boolean" || typeof isRestricted !== "boolean")
    return { status: "unavailable" };
  return { status: "found", name: body.name, takesOffers: !isDirectoryOnly && !isRestricted };
}
