// GET /v1/geocode/reverse?lat&lon (API-20.8, LOC-01.6): runs on every device location fix (ST-021).
// Other-API target: p95 ≤ 300 ms (NFR-02; value in perf/gate.json).
// Point mix: inside Bengaluru (polygon check, then the nearest of 1,632 centroids) and outside it (region check
// only). Keep it stable: changing the mix starts a new series.
import http from "k6/http";
import { check } from "k6";
import { optionsFor } from "./lib/profiles.js";
import { summaryWriter } from "./lib/summary.js";

const baseUrl = __ENV.BASE_URL || "http://api:8080";
const gate = JSON.parse(open("../gate.json"));

const points = [
  { kind: "inside", lat: 12.9352, lon: 77.6245, lang: "en" }, // Koramangala
  { kind: "inside", lat: 12.9698, lon: 77.75, lang: "en" }, // Whitefield
  { kind: "inside", lat: 12.8452, lon: 77.6602, lang: "en" }, // Electronic City, inside the 10 km buffer
  { kind: "inside", lat: 13.1007, lon: 77.5963, lang: "kn" }, // Yelahanka
  { kind: "inside", lat: 12.991, lon: 77.553, lang: "kn" }, // Rajajinagar
  { kind: "outside", lat: 12.2958, lon: 76.6394, lang: "en" }, // Mysuru
  { kind: "outside", lat: 13.3409, lon: 77.101, lang: "en" }, // Tumakuru
];
const pointKinds = [...new Set(points.map((point) => point.kind))];

export const options = optionsFor(
  __ENV.PERF_PROFILE || "smoke",
  gate,
  "reverse-geocode",
  pointKinds,
);

export default function () {
  const point = points[Math.floor(Math.random() * points.length)];
  const url = `${baseUrl}/v1/geocode/reverse?lat=${point.lat}&lon=${point.lon}&lang=${point.lang}`;
  const response = http.get(url, { tags: { kind: point.kind, name: "GET /v1/geocode/reverse" } });
  check(response, { "status is 200": (result) => result.status === 200 });
}

export const handleSummary = summaryWriter("reverse-geocode");
