// GET /v1/search as a guest (API-20.1, ST-032): query understanding, probe-then-rank over the radius ladder
// (07 SR-2) and ranking; the query mix is in lib/search-mix.js.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import { optionsFor } from "./lib/profiles.js";
import { queryKinds, searchOnce } from "./lib/search-mix.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "search", queryKinds);

export default function () {
  searchOnce(baseUrl, null);
}

export const handleSummary = summaryWriter("search");
