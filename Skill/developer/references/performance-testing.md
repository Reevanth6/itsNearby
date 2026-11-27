# Performance testing with history

Goal: every search-affecting change and every nightly build produces a comparable measurement. The history shows whether performance is degrading or improving.

## Layout

```
perf/
├─ k6/
│  ├─ search.js            GET /v1/search: mixed query mix (below)
│  ├─ suggestions.js       GET /v1/search/suggestions
│  ├─ branch_profile.js    GET /v1/branches/{id}
│  └─ offer_update.js      authenticated write path (NFR-02.2)
├─ data/
│  ├─ queries.csv          query mix: text, lang, lat, lon, radiusKm, expected_kind
│  └─ seed.sql             perf dataset (or a generator script); size recorded in each run
├─ history/
│  ├─ search/2026-12-01_ab12cd3.json
│  └─ TRENDS.md            one table row per run, newest first
├─ compare.mjs             regression gate
└─ README.md               how to run locally and in CI
```

## Query mix for `search.js` (keep stable; changing it starts a new series)

| Share | Kind | Examples |
|---|---|---|
| 30 % | Exact product (EN) | `crompton 1200mm fan`, `havells mcb 32a` |
| 20 % | Service (EN) | `tap repair`, `ac service` |
| 15 % | Kannada script | `ನಲ್ಲಿ ರಿಪೇರಿ`, `ಫ್ಯಾನ್` |
| 10 % | Transliterated | `nalli repair`, `fan angadi` |
| 10 % | Typos | `cromptn fan`, `plumbr` |
| 10 % | Location in query | `tap repair near Whitefield` |
| 5 % | Empty-ish / category browse | `q=` + `categoryId` |

Origins are sampled from the priority neighbourhoods (OD-02). 20 % of requests use `autoExpand=true` with sparse areas, so the 10/20/50 km expansion path is measured too.

## Load profiles

| Profile | Use | Shape |
|---|---|---|
| `smoke` | Every PR touching search | 5 VUs × 1 min |
| `baseline` | Nightly | ramp to 50 RPS, hold 10 min |
| `peak` | Before release | ramp to target peak RPS (from the NFR-13 assumptions), hold 15 min |
| `soak` | Before release | peak × 2 h; memory growth ≤ 10 % (NFR-13.2) |

## Run record (`history/<scenario>/<date>_<sha>.json`)

```json
{
  "scenario": "search", "profile": "baseline", "date": "2026-12-01T02:00:00Z", "gitSha": "ab12cd3",
  "environment": "staging-small", "searchEngine": "postgres",
  "dataset": { "branches": 20000, "offers": 2000000, "searchDocuments": 2020000 },
  "latencyMs": { "p50": 120, "p95": 412, "p99": 690 },
  "rps": 50.1, "errorRate": 0.001,
  "byQueryKind": { "exact_en": { "p95": 380 }, "kn": { "p95": 455 }, "translit": { "p95": 430 } }
}
```

Only compare runs with the same `profile`, `environment`, dataset size band and `searchEngine`.

## Gate (`compare.mjs`), provisional thresholds

- **Fail** if p95 > the NFR target (search 500 ms, API 300 ms, suggestions 150 ms).
- **Fail** if p95 regresses > 10 % against the median of the last 5 comparable runs.
- **Warn** if 5–10 % worse, or error rate > 0.5 %.
- **Celebrate** an improvement > 10 %. Note what caused it in `TRENDS.md`.

## TRENDS.md row

```
| 2026-12-01 | ab12cd3 | search | baseline | postgres | p95 412 (median 398, +3.5%) | ok | note |
```

## Also track, per run (from Postgres)

- `EXPLAIN (ANALYZE, BUFFERS)` of the 3 slowest query kinds, saved next to the run JSON.
- Index usage of `gix_sd_tsv`, `ix_sd_trgm`, `gx_sd_point`.
- These feed the ADR-05 switch criteria: p95 > 400 ms sustained for a week, > 2 crore documents, or > ~300 QPS means start the OpenSearch shadow.
