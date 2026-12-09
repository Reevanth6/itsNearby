// GET /v1/search/suggestions as a guest (API-20.2, ST-033): the suggestion index and "Did you mean", no recents.
// k6 keeps no HTTP cache, so every request reaches the API despite the guest answer's max-age.
// Suggestions target: p95 ≤ 150 ms (NFR-13; value in perf/gate.json).
import { optionsFor } from "./lib/profiles.js";
import { summaryWriter } from "./lib/summary.js";
import { suggestionKinds, suggestOnce } from "./lib/suggestion-mix.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(
  __ENV.PERF_PROFILE || "smoke",
  gate,
  "suggestions",
  suggestionKinds,
);

export default function () {
  suggestOnce(baseUrl, null);
}

export const handleSummary = summaryWriter("suggestions");
