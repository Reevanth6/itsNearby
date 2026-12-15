// GET /v1/search as a guest with In stock only, Verified only or both turned on (DEC-026 item 5,
// DEC-024 item 6; design note ST-035 section 4d): the search mix with one filter set each
// (lib/filtered-search.js). Under inStockOnly every service query passes nothing and reads the
// whole ladder to 50 km: the expensive path, kept on purpose.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import { searchWithAFilterSet } from "./lib/filtered-search.js";
import { optionsFor } from "./lib/profiles.js";
import { filterSetNames, filterSets, queryKinds } from "./lib/search-queries.js";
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

export default function () {
  searchWithAFilterSet(baseUrl, filterSets);
}

export const handleSummary = summaryWriter("search-filters");
