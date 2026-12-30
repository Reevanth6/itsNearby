// GET /v1/search (API-20.1, ST-032): one search of the mix in lib/search-queries.js, picked at random, or in
// order in the plan pass. Keyword queries and category browses take one probe, a query of only a place the other,
// so the mix has both. Shared by search.js (guests), search-signed-in.js and, with a mix of its own,
// search-second-look.js.
import http from "k6/http";
import exec from "k6/execution";
import { check } from "k6";
import { planPassIterations, planPassProfileName } from "./profiles.js";
import { cityOrigins, queries, searchUrlOf } from "./search-queries.js";
import { bearer } from "./session.js";

export { queryKinds } from "./search-queries.js";

function pick(items) {
  return items[Math.floor(Math.random() * items.length)];
}

// A mix longer than the plan pass stops every profile at start, so the warm-up fails the scenario
// instead of the pass quietly losing plans.
if (queries.length > planPassIterations)
  throw new Error(
    `The plan pass sends ${planPassIterations} searches, fewer than the mix's ${queries.length}: ` +
      "raise planPassIterations in profiles.js",
  );

// The plan pass takes the queries in order from origins in turn, so every kind's plans are kept
// each run; measured runs pick at random.
const isPlanPass = __ENV.PERF_PROFILE === planPassProfileName;

export function nextSearch(mix = queries) {
  if (!isPlanPass) {
    const query = pick(mix);
    return { query, origin: query.origin || pick(cityOrigins) };
  }
  const iteration = exec.scenario.iterationInTest;
  const query = mix[iteration % mix.length];
  return { query, origin: query.origin || cityOrigins[iteration % cityOrigins.length] };
}

export function searchOnce(baseUrl, token, mix = queries) {
  const { query, origin } = nextSearch(mix);
  const headers = token ? bearer(token) : {};
  const response = http.get(searchUrlOf(baseUrl, query, origin), {
    headers,
    tags: { kind: query.kind, name: "GET /v1/search" },
  });
  check(response, { "status is 200": (result) => result.status === 200 });
}
