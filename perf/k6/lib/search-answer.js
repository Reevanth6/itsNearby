// What search-filters.js reads from a search's 200 (DEC-026 item 5). No k6 imports, so node tests it.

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
