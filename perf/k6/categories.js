// GET /v1/categories?lang= (API-20.6). Other-API target: p95 ≤ 300 ms (NFR-02; perf/gate.json).
import http from "k6/http";
import { check } from "k6";
import { optionsFor } from "./lib/profiles.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));
const languages = ["en", "kn"];

export const options = optionsFor(__ENV.PERF_PROFILE || "smoke", gate, "categories", languages);

export default function () {
  const lang = languages[Math.floor(Math.random() * languages.length)];
  const response = http.get(`${baseUrl}/v1/categories?lang=${lang}`, {
    tags: { kind: lang, name: "GET /v1/categories" },
  });
  check(response, { "status is 200": (result) => result.status === 200 });
}

export const handleSummary = summaryWriter("categories");
