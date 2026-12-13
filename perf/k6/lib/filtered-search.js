// GET /v1/search as a guest with one of a scenario's filter sets turned on: the search mix
// (search-queries.js) with one set each, tagged `filterSet`, so the decision per toggle reads its own
// p95, its share of answers with no results and the radius the answer used. Shared by
// search-filters.js (DEC-026 item 5) and search-availability.js (ST-040 slice 2).
import http from "k6/http";
import exec from "k6/execution";
import { check } from "k6";
import { Rate, Trend } from "k6/metrics";
import { planPassProfileName } from "./profiles.js";
import { searchAnswerOf } from "./search-answer.js";
import { nextSearch } from "./search-mix.js";
import { searchUrlOf } from "./search-queries.js";

const noResults = new Rate("search_no_results");
const radiusKm = new Trend("search_radius_km");

// The plan pass takes each query once, with the filter set turning with the iteration, so every
// query and every set has plans (profiles.js's planPassIterations is shared and stays 24).
const isPlanPass = __ENV.PERF_PROFILE === planPassProfileName;

function nextFilterSetOf(filterSets) {
  const index = isPlanPass
    ? exec.scenario.iterationInTest % filterSets.length
    : Math.floor(Math.random() * filterSets.length);
  return filterSets[index];
}

/** One iteration's search against `baseUrl` with a set from `filterSets`, checked and measured. */
export function searchWithAFilterSet(baseUrl, filterSets) {
  const { query, origin } = nextSearch();
  const filterSet = nextFilterSetOf(filterSets);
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
