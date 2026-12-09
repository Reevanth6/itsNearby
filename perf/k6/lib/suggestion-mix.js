// GET /v1/search/suggestions (API-20.2, SRCH-01.2, ST-033): what a person types, a keystroke at a time, in English,
// Kannada script and Kannada in Latin letters, place names, and misspellings that take the "Did you mean" path.
// Shared by suggestions.js (guests) and suggestions-signed-in.js (with the user's recent searches). Keep it stable:
// the gate compares runs of one scenario, so a changed mix needs new scenario names.
import http from "k6/http";
import { check } from "k6";
import { bearer } from "./session.js";

const prefixes = [
  { kind: "en", q: "pl" },
  { kind: "en", q: "plum" },
  { kind: "en", q: "plumber" },
  { kind: "en", q: "ceiling f" },
  { kind: "en", q: "ele" },
  { kind: "en", q: "sare" },
  { kind: "en", q: "medical sh" },
  { kind: "kn", q: "ಕೊ", lang: "kn" },
  { kind: "kn", q: "ಕೊಳಾ", lang: "kn" },
  { kind: "kn", q: "ಸೀ", lang: "kn" },
  { kind: "kn", q: "ಸೀರೆ", lang: "kn" },
  { kind: "kn", q: "ಎಸಿ ರಿ", lang: "kn" },
  { kind: "transliterated", q: "na" },
  { kind: "transliterated", q: "nalli" },
  { kind: "transliterated", q: "seer", lang: "kn" },
  { kind: "locality", q: "kora" },
  { kind: "locality", q: "white" },
  { kind: "locality", q: "jayanag" },
  { kind: "locality", q: "ಕೋರ", lang: "kn" },
  { kind: "typo", q: "plumbr" },
  { kind: "typo", q: "electricain" },
  { kind: "typo", q: "koramangla" },
];

export const suggestionKinds = [...new Set(prefixes.map((prefix) => prefix.kind))];

/** Searches a signed-in user made, so their recent searches answer too. */
export const recentSearches = ["plumber", "ceiling fan", "nalli repair", "sarees", "ಎಸಿ ರಿಪೇರಿ"];

export function suggestOnce(baseUrl, token) {
  const prefix = prefixes[Math.floor(Math.random() * prefixes.length)];
  const url = `${baseUrl}/v1/search/suggestions?q=${encodeURIComponent(prefix.q)}&lang=${prefix.lang || "en"}`;
  const headers = token ? bearer(token) : {};
  const response = http.get(url, {
    headers,
    tags: { kind: prefix.kind, name: "GET /v1/search/suggestions" },
  });
  check(response, { "status is 200": (result) => result.status === 200 });
}
