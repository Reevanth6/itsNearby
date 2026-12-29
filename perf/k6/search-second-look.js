// GET /v1/search as a guest, for typed searches that find nothing at first (DEC-110; design
// Docs/design/BUG-007-second-look.md section 4): up to two more searches on the same connection and inside the same
// time limit. The queries are in lib/search-queries.js.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import http from "k6/http";
import { optionsFor } from "./lib/profiles.js";
import { lookedAgainAsExpected } from "./lib/search-answer.js";
import { searchOnce } from "./lib/search-mix.js";
import { cityOrigins, searchUrlOf, secondLookKinds, secondLookQueries } from "./lib/search-queries.js";
import { summaryWriter, timedSetup } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(
  __ENV.PERF_PROFILE || "smoke",
  gate,
  "search-second-look",
  secondLookKinds,
);

/**
 * Stops the run when a query no longer looks again, as after a new alias in the catalog: it would measure a plain
 * search under this name. Its requests carry no kind, so the kinds' own figures leave them out.
 */
export const setup = timedSetup(() => {
  for (const query of secondLookQueries) {
    const response = http.get(searchUrlOf(baseUrl, query, cityOrigins[0]));
    if (!lookedAgainAsExpected(query, response))
      throw new Error(`"${query.q}" didn't look again as expected: ${response.status} ${response.body}`);
  }
  return {};
});

export default function () {
  searchOnce(baseUrl, null, secondLookQueries);
}

export const handleSummary = summaryWriter("search-second-look");
