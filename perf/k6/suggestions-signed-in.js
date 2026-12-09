// GET /v1/search/suggestions signed in (API-20.2, ENG-02, ST-033): per keystroke the gate's checks (a live session
// and the consents, DEC-006) and a read of the user's recent searches, which setup() makes with a few searches for
// each virtual user's own user, then checks are kept (so the run can't quietly measure suggestions without them).
// A phone reused from an earlier run may hold that run's searches, so setup() clears the history first.
// Suggestions target: p95 ≤ 150 ms (NFR-13; value in perf/gate.json).
import http from "k6/http";
import { maxVusOf, optionsFor } from "./lib/profiles.js";
import { bearer, signInSetupTimeout, signInUsers, tokenOfThisUser } from "./lib/session.js";
import { summaryWriter, timedSetup } from "./lib/summary.js";
import { recentSearches, suggestionKinds, suggestOnce } from "./lib/suggestion-mix.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));
const profile = __ENV.PERF_PROFILE || "smoke";

export const options = {
  ...optionsFor(profile, gate, "suggestions-signed-in", suggestionKinds),
  setupTimeout: signInSetupTimeout,
};

function expectStatus(response, step, status = 200) {
  if (response.status !== status)
    throw new Error(`${step} answered ${response.status}: ${response.body}`);
  return response;
}

export const setup = timedSetup(() => {
  const tokens = signInUsers(baseUrl, maxVusOf(profile));
  for (const token of tokens) {
    const signedIn = { headers: bearer(token) };
    expectStatus(
      http.del(`${baseUrl}/v1/me/search-history`, null, signedIn),
      "Clearing history",
      204,
    );
    for (const q of recentSearches) {
      const url = `${baseUrl}/v1/search?q=${encodeURIComponent(q)}&lat=12.9352&lon=77.6245`;
      expectStatus(http.get(url, signedIn), "Search");
    }
    const kept = expectStatus(http.get(`${baseUrl}/v1/me/search-history`, signedIn), "History")
      .json()
      .items.map((item) => item.queryText.toLowerCase());
    const missing = recentSearches.filter((q) => !kept.includes(q.toLowerCase()));
    if (missing.length > 0) throw new Error(`History did not keep: ${missing.join(", ")}`);
  }
  return { tokens };
});

export default function (data) {
  suggestOnce(baseUrl, tokenOfThisUser(data.tokens));
}

export const handleSummary = summaryWriter("suggestions-signed-in");
