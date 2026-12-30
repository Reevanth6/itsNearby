// GET /v1/search as a guest, for typed searches that find nothing at first (DEC-110; design
// Docs/design/BUG-007-second-look.md section 4): up to two more searches on the same connection and inside the same
// time limit. The queries are in lib/search-queries.js.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import { sleep } from "k6";
import http from "k6/http";
import { optionsFor } from "./lib/profiles.js";
import { lookedAgainAsExpected } from "./lib/search-answer.js";
import { searchOnce } from "./lib/search-mix.js";
import {
  cityOrigins,
  searchUrlOf,
  secondLookKinds,
  secondLookQueries,
} from "./lib/search-queries.js";
import { summaryWriter, timedSetup } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(
  __ENV.PERF_PROFILE || "smoke",
  gate,
  "search-second-look",
  secondLookKinds,
);

// The first searches of an API just started can take longer to count than their 200 ms, and then nothing is searched
// again (07 SR-7), so each query has a few tries, a second apart.
const maxTries = 5;
const secondsBetweenTries = 1;

function checkThatItLooksAgain(query) {
  let response;
  for (let tries = 0; tries < maxTries; tries++) {
    response = http.get(searchUrlOf(baseUrl, query, cityOrigins[0]));
    if (lookedAgainAsExpected(query, response)) return;
    sleep(secondsBetweenTries);
  }
  throw new Error(
    `"${query.q}" didn't look again as expected in ${maxTries} tries: ${response.status} ${response.body}`,
  );
}

/**
 * Stops the run when a query no longer looks again, as after a new alias in the catalog: it would measure a plain
 * search under this name. Its requests carry no kind, so the kinds' own figures leave them out.
 */
export const setup = timedSetup(() => {
  secondLookQueries.forEach(checkThatItLooksAgain);
  return {};
});

export default function () {
  searchOnce(baseUrl, null, secondLookQueries);
}

export const handleSummary = summaryWriter("search-second-look");
