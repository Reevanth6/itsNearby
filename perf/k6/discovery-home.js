// GET /v1/discovery/home?lat&lon (API-20.5, ENG-01, ST-119): the home's "Nearby", asked each time a customer opens
// the home. The search reads it as a browse with neither words nor a category: every verified business within
// Search:Nearby:RadiusKm, so its target is a search's: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
// Origins: the search mix's four in the city, and its edge origin, where no synthetic listing is near. Keep them
// stable: changing the mix starts a new series.
import http from "k6/http";
import { check } from "k6";
import { nearbyCountOf } from "./lib/home-answer.js";
import { optionsFor } from "./lib/profiles.js";
import { cityOrigins, edgeOrigin } from "./lib/search-queries.js";
import { summaryWriter, timedSetup } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

const homes = [
  ...cityOrigins.map((origin) => ({ kind: "city", ...origin })),
  { kind: "edge", ...edgeOrigin },
];
const homeKinds = [...new Set(homes.map((home) => home.kind))];

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "discovery-home", homeKinds);

function openHome(home, tags) {
  return http.get(`${baseUrl}/v1/discovery/home?lat=${home.lat}&lon=${home.lon}`, { tags });
}

/**
 * Stops the run when a home in the city shows no shop (lib/home-answer.js says why). Its requests carry no kind, so
 * the kinds' own figures leave them out.
 */
export const setup = timedSetup(() => {
  for (const home of homes.filter(({ kind }) => kind === "city")) {
    const response = openHome(home, {});
    if (!nearbyCountOf(response))
      throw new Error(`No shop near ${home.lat},${home.lon}: ${response.status} ${response.body}`);
  }
  return {};
});

export default function () {
  const home = homes[Math.floor(Math.random() * homes.length)];
  const response = openHome(home, { kind: home.kind, name: "GET /v1/discovery/home" });
  check(response, {
    "status is 200": (result) => result.status === 200,
    "answer is a home": (result) => nearbyCountOf(result) !== null,
  });
}

export const handleSummary = summaryWriter("discovery-home");
