// GET /v1/search signed in (API-20.1, ENG-02, ST-033): the same mix as search.js, plus what a signed-in search adds:
// the gate's checks (a live session and the consents, DEC-006), the deeper page cap, and, on a first page, the
// history write and the zero-result count (best effort, bounded by Search:RecordTimeoutMs).
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
import { optionsFor } from "./lib/profiles.js";
import { queryKinds, searchOnce } from "./lib/search-mix.js";
import { signIn } from "./lib/session.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "search-signed-in", queryKinds);

export function setup() {
  return { token: signIn(baseUrl) };
}

export default function (data) {
  searchOnce(baseUrl, data.token);
}

export const handleSummary = summaryWriter("search-signed-in");
