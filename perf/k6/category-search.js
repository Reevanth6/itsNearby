// GET /v1/categories?q= (API-20.6, SCR-MC-12): search within the 08 §3 launch catalog (ST-023).
// Served from the in-memory taxonomy snapshot: every query is compared with every name and
// alias of every category, trigram similarity included.
// Other-API target: p95 ≤ 300 ms (NFR-02; value in perf/gate.json).
// Keep it stable: the gate compares runs of one scenario, so a changed mix needs a new
// scenario name.
import http from "k6/http";
import { check } from "k6";
import { optionsFor } from "./lib/profiles.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

const queries = [
  { kind: "en", q: "plumber", lang: "en" },
  { kind: "en", q: "silk saree", lang: "en" },
  { kind: "en", q: "tuition", lang: "en" },
  { kind: "en", q: "ac repair", lang: "en" },
  { kind: "kn", q: "ಕೊಳಾಯಿ", lang: "kn" },
  { kind: "kn", q: "ಸೀರೆ", lang: "kn" },
  { kind: "kn", q: "ಭರತನಾಟ್ಯ", lang: "kn" },
  { kind: "transliterated", q: "reshme seere", lang: "en" },
  { kind: "transliterated", q: "kirani angadi", lang: "en" },
  { kind: "typo", q: "barathnatyam", lang: "en" },
  { kind: "typo", q: "plumbng", lang: "en" },
  { kind: "typo", q: "pharmcy", lang: "en" },
];
const queryKinds = [...new Set(queries.map((query) => query.kind))];

export const options = optionsFor(
  __ENV.PERF_PROFILE || "smoke",
  gate,
  "category-search",
  queryKinds,
);

export default function () {
  const query = queries[Math.floor(Math.random() * queries.length)];
  const url = `${baseUrl}/v1/categories?q=${encodeURIComponent(query.q)}&lang=${query.lang}`;
  const response = http.get(url, { tags: { kind: query.kind, name: "GET /v1/categories?q=" } });
  check(response, { "status is 200": (result) => result.status === 200 });
}

export const handleSummary = summaryWriter("category-search");
