// What discovery-home.js reads from the home's 200 (API-20.5). No k6 imports, so node tests it.

/**
 * How many businesses the answer's "Nearby" holds, or null when the body isn't a home answer. The script stops
 * before it measures when a home in the city holds none: an empty answer is quick, and the gate judges only time and
 * errors, so a run over it would pass having measured nothing.
 */
export function nearbyCountOf(response) {
  try {
    const nearby = response.json()?.nearby;
    return Array.isArray(nearby) ? nearby.length : null;
  } catch {
    return null;
  }
}
