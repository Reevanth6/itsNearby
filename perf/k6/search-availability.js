// GET /v1/search as a guest with Open now, Available now or both turned on (ST-040 slice 2; design
// note ST-040-slice2-search-hydration section 6): the search mix with one filter set each
// (lib/filtered-search.js). The filters only remove results inside the radius probe, so the fewer
// branches open (run.sh's PERF_OPEN_PERCENT), the further the ladder reads: run it at 10, 50 and 90.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import { searchWithAFilterSet } from "./lib/filtered-search.js";
import { optionsFor } from "./lib/profiles.js";
import {
  availabilityFilterSetNames,
  availabilityFilterSets,
  queryKinds,
} from "./lib/search-queries.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(
  __ENV.PERF_PROFILE || "smoke",
  gate,
  "search-availability",
  queryKinds,
  availabilityFilterSetNames,
);

export default function () {
  searchWithAFilterSet(baseUrl, availabilityFilterSets);
}

export const handleSummary = summaryWriter("search-availability");
