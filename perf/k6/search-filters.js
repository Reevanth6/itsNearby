// GET /v1/search as a guest with In stock only, Verified only or both turned on (DEC-026 item 5,
// DEC-024 item 6; design note ST-035 section 4d): the search mix (lib/search-queries.js) with one
// filter set each, tagged `filterSet`, so the decision per toggle reads its own p95, its share of
// answers with no results and the radius the answer used. Under inStockOnly every service query
// passes nothing and reads the whole ladder to 50 km: the expensive path, kept on purpose.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import http from "k6/http";
import exec from "k6/execution";
import { check } from "k6";
import { Rate, Trend } from "k6/metrics";
import { optionsFor, planPassProfileName } from "./lib/profiles.js";
import { searchAnswerOf } from "./lib/search-answer.js";
import { nextSearch } from "./lib/search-mix.js";
import { filterSetNames, filterSets, queryKinds, searchUrlOf } from "./lib/search-queries.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(
  __ENV.PERF_PROFILE || "smoke",
  gate,
  "search-filters",
  queryKinds,
  filterSetNames,
);

const noResults = new Rate("search_no_results");
const radiusKm = new Trend("search_radius_km");

// The plan pass takes each query once, with the filter set turning with the iteration, so every
// query and every set has plans (profiles.js's planPassIterations is shared and stays 24).
const isPlanPass = __ENV.PERF_PROFILE === planPassProfileName;

function nextFilterSet() {
  const index = isPlanPass
    ? exec.scenario.iterationInTest % filterSets.length
    : Math.floor(Math.random() * filterSets.length);
  return filterSets[index];
}

export default function () {
  const { query, origin } = nextSearch();
  const filterSet = nextFilterSet();
  const tags = { kind: query.kind, filterSet: filterSet.name, name: "GET /v1/search" };
  const response = http.get(searchUrlOf(baseUrl, query, origin, filterSet.parameters), { tags });
  const isAnswered = check(response, { "status is 200": (result) => result.status === 200 });
  if (!isAnswered) return;
  const answer = searchAnswerOf(response);
  const hasSearchAnswer = check(
    answer,
    { "answer has results and a radius": (body) => body !== null },
    tags,
  );
  if (!hasSearchAnswer) return;
  const metricTags = { filterSet: filterSet.name };
  noResults.add(answer.results.length === 0, metricTags);
  radiusKm.add(answer.location.radiusKm, metricTags);
}

export const handleSummary = summaryWriter("search-filters");
