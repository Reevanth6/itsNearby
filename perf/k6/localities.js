// GET /v1/localities?q= (API-20.7, manual location LOC-01).
// Other-API target: p95 ≤ 300 ms (NFR-02; value in perf/gate.json).
// Query mix: English names, Kannada script, typos (trigram path).
// Keep it stable: changing the mix starts a new series.
import http from "k6/http";
import { check } from "k6";
import { optionsFor } from "./lib/profiles.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

const queries = [
  { kind: "en", q: "koramangala", lang: "en" },
  { kind: "en", q: "whitefield", lang: "en" },
  { kind: "en", q: "indiranagar", lang: "en" },
  { kind: "en", q: "hsr", lang: "en" },
  { kind: "kn", q: "ಜಯನಗರ", lang: "kn" },
  { kind: "kn", q: "ಕೋರಮಂಗಲ", lang: "kn" },
  { kind: "typo", q: "kormangala", lang: "en" },
  { kind: "typo", q: "jaynagar", lang: "en" },
];
const queryKinds = [...new Set(queries.map((query) => query.kind))];

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "localities", queryKinds);

export default function () {
  const query = queries[Math.floor(Math.random() * queries.length)];
  const url = `${baseUrl}/v1/localities?q=${encodeURIComponent(query.q)}&lang=${query.lang}`;
  const response = http.get(url, { tags: { kind: query.kind, name: "GET /v1/localities" } });
  check(response, { "status is 200": (result) => result.status === 200 });
}

export const handleSummary = summaryWriter("localities");
