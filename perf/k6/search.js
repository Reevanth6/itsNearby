// GET /v1/search (API-20.1, ST-032): query understanding, probe-then-rank over the radius ladder
// (07 SR-2) and ranking, over the synthetic documents perf/data/search-documents.sql loads
// (40 000 across Bengaluru). Keyword queries and category browses take one probe, a query of only
// a place the other, so the mix has both.
// Search target: p95 ≤ 500 ms (NFR-01; value in perf/gate.json).
// Keep it stable: the gate compares runs of one scenario, so a changed mix needs a new scenario
// name.
import http from "k6/http";
import { check } from "k6";
import { optionsFor } from "./lib/profiles.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

// Where the searcher stands: the synthetic documents cover the core city, so the edge origin has
// to expand the radius.
const cityOrigins = [
  { lat: 12.9352, lon: 77.6245 }, // Koramangala
  { lat: 12.925, lon: 77.5938 }, // Jayanagar
  { lat: 13.0031, lon: 77.5643 }, // Malleshwaram
  { lat: 12.9698, lon: 77.75 }, // Whitefield
];
const edgeOrigin = { lat: 13.22, lon: 77.7 }; // near the airport, outside the synthetic area

const queries = [
  { kind: "en", q: "plumber" },
  { kind: "en", q: "ceiling fan" },
  { kind: "en", q: "electrician near me" },
  { kind: "en", q: "sarees" },
  { kind: "kn", q: "ಕೊಳಾಯಿ" },
  { kind: "kn", q: "ಸೀರೆ ಅಂಗಡಿ" },
  { kind: "kn", q: "ಎಸಿ ರಿಪೇರಿ" },
  { kind: "transliterated", q: "nalli repair" },
  { kind: "transliterated", q: "seere" },
  { kind: "typo", q: "plumbr" },
  { kind: "typo", q: "electricain" },
  { kind: "location", q: "plumber in whitefield" },
  { kind: "location", q: "sarees near koramangala" },
  { kind: "sparse", q: "ac repair", origin: edgeOrigin },
  { kind: "sparse", q: "electrician", origin: edgeOrigin },
  // A query of only a place matches everything in reach, so it takes the other probe
  // (SearchStore.BrowseProbeSql); a category browse matches through the category index.
  { kind: "place", q: "whitefield" },
  { kind: "place", q: "jayanagar" },
  // Its worst case: a filter nothing matches (synthetic prices are 50-5,000), so the per-ring probe
  // reads every ring to its edge.
  { kind: "place", q: "whitefield", extraParameters: "&minPrice=6000" },
  { kind: "browse", categoryId: "0193b000-0000-7000-8000-000000000021" }, // fans (a leaf)
  { kind: "browse", categoryId: "0193b000-0000-7000-8000-000000005082" }, // sports coaching group
];
const queryKinds = [...new Set(queries.map((query) => query.kind))];

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "search", queryKinds);

function pick(items) {
  return items[Math.floor(Math.random() * items.length)];
}

export default function () {
  const query = pick(queries);
  const origin = query.origin || pick(cityOrigins);
  const location = `lat=${origin.lat}&lon=${origin.lon}`;
  const what = query.q ? `q=${encodeURIComponent(query.q)}` : `categoryId=${query.categoryId}`;
  const url = `${baseUrl}/v1/search?${what}&${location}${query.extraParameters || ""}`;
  const response = http.get(url, { tags: { kind: query.kind, name: "GET /v1/search" } });
  check(response, { "status is 200": (result) => result.status === 200 });
}

export const handleSummary = summaryWriter("search");
