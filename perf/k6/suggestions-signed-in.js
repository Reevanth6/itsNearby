// GET /v1/search/suggestions signed in (API-20.2, ENG-02, ST-033): per keystroke the gate's checks (a live session
// and the consents, DEC-006) and a read of the user's recent searches, which setup() makes with a few searches.
// Suggestions target: p95 ≤ 150 ms (NFR-13; value in perf/gate.json).
import http from "k6/http";
import { optionsFor } from "./lib/profiles.js";
import { bearer, signIn } from "./lib/session.js";
import { summaryWriter } from "./lib/summary.js";
import { recentSearches, suggestionKinds, suggestOnce } from "./lib/suggestion-mix.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "suggestions-signed-in", suggestionKinds);

export function setup() {
  const token = signIn(baseUrl);
  for (const q of recentSearches)
    http.get(`${baseUrl}/v1/search?q=${encodeURIComponent(q)}&lat=12.9352&lon=77.6245`, { headers: bearer(token) });
  return { token };
}

export default function (data) {
  suggestOnce(baseUrl, data.token);
}

export const handleSummary = summaryWriter("suggestions-signed-in");
