// GET /v1/search (API-20.1, ST-032): where the searcher stands and what they search, over the synthetic documents
// perf/data/search-documents.sql loads across Bengaluru (40 000 for smoke, 5 lakh for baseline). Keyword queries
// and category browses take one probe, a query of only a place the other, so the mix has both. Shared by search.js
// (guests) and search-signed-in.js. Keep it stable: the gate compares runs of one scenario, so a changed mix needs
// new scenario names or a new dataset version (the shape-version line of that SQL), as the zero kind
// (ST-034, version 2) and the place queries with filters below had (version 3).
import http from "k6/http";
import exec from "k6/execution";
import { check } from "k6";
import { planPassIterations, planPassProfileName } from "./profiles.js";
import { bearer } from "./session.js";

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
  // A query of only a place matches everything in reach, so it takes the other probe, nearest first
  // (PlaceSearchSql.PlaceProbeSql, DEC-024); a category browse matches through the category index.
  { kind: "place", q: "whitefield" },
  { kind: "place", q: "jayanagar" },
  // Its worst case: a filter nothing matches (synthetic prices are 50-5,000), so a nearest-first read
  // finds nothing to stop at (ix_sd_price serves it, DEC-024).
  { kind: "place", q: "whitefield", extraParameters: "&minPrice=6000" },
  // Filters almost nothing passes, as at launch when few providers are rated or verified, and a kind
  // filter (the read for the kind left out found nothing): uncapped nearest-first probes walked the
  // whole city for these (up to 5 s on 5 lakh documents, DEC-024).
  { kind: "place", q: "whitefield", extraParameters: "&minRating=5&verifiedOnly=true" },
  { kind: "place", q: "whitefield", extraParameters: "&resultKinds=PROVIDER" },
  { kind: "browse", categoryId: "0193b000-0000-7000-8000-000000000021" }, // fans (a leaf)
  { kind: "browse", categoryId: "0193b000-0000-7000-8000-000000005082" }, // sports coaching group
  // Typed searches with no results, counted in search.zero_result_searches (ST-033, DEC-020): the
  // insert, its filters key and the "Could not count a search" guard are then measured. A word
  // nothing resembles reads the whole ladder to 50 km; a real query under a filter nothing meets
  // (synthetic prices are 50-5,000) is stored with MIN_PRICE.
  { kind: "zero", q: "zqxwvplk" },
  { kind: "zero", q: "ceiling fan", extraParameters: "&minPrice=6000" },
];
export const queryKinds = [...new Set(queries.map((query) => query.kind))];

function pick(items) {
  return items[Math.floor(Math.random() * items.length)];
}

// A mix longer than the plan pass stops every profile at start, so the warm-up fails the scenario
// instead of the pass quietly losing plans.
if (queries.length > planPassIterations)
  throw new Error(
    `The plan pass sends ${planPassIterations} searches, fewer than the mix's ${queries.length}: ` +
      "raise planPassIterations in profiles.js",
  );

// The plan pass takes the queries in order from origins in turn, so every kind's plans are kept
// each run; measured runs pick at random.
const isPlanPass = __ENV.PERF_PROFILE === planPassProfileName;

function nextSearch() {
  if (!isPlanPass) {
    const query = pick(queries);
    return { query, origin: query.origin || pick(cityOrigins) };
  }
  const iteration = exec.scenario.iterationInTest;
  const query = queries[iteration % queries.length];
  return { query, origin: query.origin || cityOrigins[iteration % cityOrigins.length] };
}

export function searchOnce(baseUrl, token) {
  const { query, origin } = nextSearch();
  const location = `lat=${origin.lat}&lon=${origin.lon}`;
  const what = query.q ? `q=${encodeURIComponent(query.q)}` : `categoryId=${query.categoryId}`;
  const url = `${baseUrl}/v1/search?${what}&${location}${query.extraParameters || ""}`;
  const headers = token ? bearer(token) : {};
  const response = http.get(url, { headers, tags: { kind: query.kind, name: "GET /v1/search" } });
  check(response, { "status is 200": (result) => result.status === 200 });
}
