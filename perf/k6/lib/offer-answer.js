// What provider-offer-update.js reads from an offer answer (API-50.4 to API-50.6). No k6 imports, so node tests it.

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

/** The id of a created offer, business or branch (a 201's `id`), or null. */
export function createdIdOf(response) {
  try {
    const created = response.json();
    return typeof created?.id === "string" && created.id.length > 0 ? created.id : null;
  } catch {
    return null;
  }
}

/** The id of the first item of a list answer (`items[0].id`, API-01.4), or null. */
export function firstItemIdOf(response) {
  try {
    const id = response.json()?.items?.[0]?.id;
    return typeof id === "string" && id.length > 0 ? id : null;
  } catch {
    return null;
  }
}
