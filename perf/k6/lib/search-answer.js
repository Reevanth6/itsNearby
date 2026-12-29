// What search-filters.js (DEC-026 item 5) and search-second-look.js (DEC-110) read from a search's 200. No k6
// imports, so node tests it.

/**
 * The answer's body when it has results and a radius, or null. A 200 whose body isn't a search
 * answer would otherwise throw in the iteration and leave the set's measures short without a word;
 * the caller counts the null as a failed check.
 */
export function searchAnswerOf(response) {
  try {
    const answer = response.json();
    const isSearchAnswer =
      Array.isArray(answer?.results) && typeof answer.location?.radiusKm === "number";
    return isSearchAnswer ? answer : null;
  } catch {
    return null;
  }
}

/**
 * Whether a query of `secondLookQueries` was searched again as its row says: the answer names the words searched
 * instead and has results, or, without `searchedFor`, found nothing at all.
 */
export function lookedAgainAsExpected(query, response) {
  const answer = searchAnswerOf(response);
  if (answer === null) return false;
  const hasResults = answer.results.length > 0;
  return (
    hasResults === Boolean(query.searchedFor) && answer.query?.searchedFor === query.searchedFor
  );
}
