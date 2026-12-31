// GET /v1/search as a guest, for a product by its brand and model (SRCH-02; ST-060 design §23.14 and §23.16 item 4):
// the read of exact models beside the text's, and a model nobody sells. Over the stocked shops only
// (perf/data/stocked-shops.sql, PERF_STOCKED_SHOPS=1), as the other shape has no brands. The queries are in
// lib/search-queries.js, apart from search's own mix, which stays as it is.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import { sleep } from "k6";
import http from "k6/http";
import { optionsFor } from "./lib/profiles.js";
import { startsWithModel } from "./lib/search-answer.js";
import { searchOnce } from "./lib/search-mix.js";
import { cityOrigins, modelKinds, modelQueries, searchUrlOf } from "./lib/search-queries.js";
import { summaryWriter, timedSetup } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "search-models", modelKinds);

// The first searches of an API just started can be slower than the probe's time, and then look 10 km around only
// (07 SR-7), so each query has a few tries, a second apart.
const maxTries = 5;
const secondsBetweenTries = 1;

function checkThatModelIsFirst(query) {
  let response;
  for (let tries = 0; tries < maxTries; tries++) {
    response = http.get(searchUrlOf(baseUrl, query, cityOrigins[0]));
    if (startsWithModel(query.firstCard, response)) return;
    sleep(secondsBetweenTries);
  }
  throw new Error(
    `"${query.q}" didn't start with its model in ${maxTries} tries: ${response.status} ${response.body}`,
  );
}

/**
 * Stops the run when a model on sale isn't the first card: it would measure searches by text alone under this name.
 * Its requests carry no kind, so the kinds' own figures leave them out.
 */
export const setup = timedSetup(() => {
  modelQueries.filter((query) => query.firstCard).forEach(checkThatModelIsFirst);
  return {};
});

export default function () {
  searchOnce(baseUrl, null, modelQueries);
}

export const handleSummary = summaryWriter("search-models");
