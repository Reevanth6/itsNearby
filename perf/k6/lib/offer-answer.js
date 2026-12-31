// What provider-offer-update.js (API-50.4 to API-50.6) and offer-pages.js (API-21.2, API-21.3) read from an offer
// answer. No k6 imports, so node tests it.

/**
 * The offer's version (its ETag, API-01.3) from a provider offer answer, or null. A 2xx whose body isn't an offer
 * would otherwise throw in the iteration, or send the next write with a wrong If-Match and measure 412s; the caller
 * counts the null as a failed check (developer lesson "a load script checks the shape of an answer").
 */
export function offerVersionOf(response) {
  try {
    const offer = response.json();
    return Number.isInteger(offer?.version) && offer.version > 0 && typeof offer.id === "string"
      ? offer.version
      : null;
  } catch {
    return null;
  }
}

/** The id an offer's own page answers (API-21.3), or null. */
export function offerIdOf(response) {
  try {
    const id = response.json()?.id;
    return typeof id === "string" ? id : null;
  } catch {
    return null;
  }
}

/** How many offers a page of a shop's list holds and whether more follow (API-21.2, API-01.4), or null. */
export function offerPageOf(response) {
  try {
    const page = response.json();
    return Array.isArray(page?.items)
      ? { offerCount: page.items.length, hasMore: typeof page.nextCursor === "string" }
      : null;
  } catch {
    return null;
  }
}
