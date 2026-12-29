// GET /v1/search as a guest, for typed searches that find nothing at first (DEC-110; design
// Docs/design/BUG-007-second-look.md section 4): up to two more searches on the same connection and inside the same
// time limit. The queries are in lib/search-queries.js.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import { optionsFor } from "./lib/profiles.js";
import { searchOnce } from "./lib/search-mix.js";
import { secondLookKinds, secondLookQueries } from "./lib/search-queries.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(
  __ENV.PERF_PROFILE || "smoke",
  gate,
  "search-second-look",
  secondLookKinds,
);

export default function () {
  searchOnce(baseUrl, null, secondLookQueries);
}

export const handleSummary = summaryWriter("search-second-look");
