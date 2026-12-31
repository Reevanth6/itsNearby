# Performance testing with history

Goal: every search-affecting change and every weekly baseline (DEC-023) produces a comparable measurement. The history shows whether performance is degrading or improving.

## Layout

```
perf/
├─ run.sh                  run scenarios against the compose stack; record and gate each run
├─ record.mjs              k6 summary → history record → gate → TRENDS.md row (logic in lib/)
├─ steady-rates.mjs        the table of a `run.sh --rates` run, from its records
├─ gate.json               gate thresholds and p95 targets (provisional; k6 thresholds read it too)
├─ compose.perf.yml        perf-only compose override (guest per-IP rate limit raised)
├─ k6/
│  ├─ localities.js        GET /v1/localities (built, ST-003)
│  ├─ categories.js        GET /v1/categories (built, ST-003)
│  ├─ search.js            GET /v1/search: mixed query mix (below) (ST-032)
│  ├─ suggestions.js       GET /v1/search/suggestions (ST-033)
│  ├─ branch-profile.js    GET /v1/branches/{id} (ST-040)
│  ├─ search-models.js, offer-pages.js  over shops with full catalogs (ST-060)
│  ├─ provider-offer-update.js  authenticated write path (NFR-02.2)
│  └─ lib/                 profiles and summary writer
├─ data/                   perf dataset generator and query mix (ST-034)
├─ lib/  test/             gate, records, history: node:test, 100 % covered
├─ history/
│  ├─ search/2026-12-01_ab12cd3.json
│  └─ TRENDS.md            one table row per run, newest first
└─ README.md               how to run locally and in CI
```

One k6 script per scenario, named in lowercase words joined by hyphens. k6 runs from the pinned `grafana/k6` Docker image on the compose network; nothing is installed locally.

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
| `baseline` | Weekly (DEC-023) | ramp to 50 RPS, hold 10 min |
| `steady-<rate>` | `run.sh --rates 10,20,30`: before and after a change meant to let a scenario hold more load | each rate held 45 s, lowest first; prints the highest rate held and the CPU time per request |
| `peak` | Before release | ramp to target peak RPS (from the NFR-13 assumptions), hold 15 min |
| `soak` | Before release | peak × 2 h; memory growth ≤ 10 % (NFR-13.2) |

## Run record (`history/<scenario>/<date>T<HHMMSS>Z_<sha>.json`; older records `<date>_<sha>.json`)

```json
{
  "scenario": "search", "profile": "baseline", "date": "2026-12-01T02:00:00Z", "gitSha": "ab12cd3",
  "environment": "staging-small", "searchEngine": "postgres",
  "dataset": { "branches": 20000, "offers": 2000000, "searchDocuments": 2020000 },
  "latencyMs": { "p50": 120, "p95": 412, "p99": 690 },
  "rps": 50.1, "errorRate": 0.001, "droppedIterationRate": 0,
  "cpuMsPerRequest": { "postgres": 90.2, "api": 20.4 },
  "byQueryKind": { "exact_en": { "p95": 380 }, "kn": { "p95": 455 }, "translit": { "p95": 430 } }
}
```

Latency, rate and errors are of the requests the profile sends, never of a script's `setup()` (ST-034). `cpuMsPerRequest` is the CPU time of the Postgres and API containers over the run, divided by those requests. At one rate it varied far less than p95 from run to run (DEC-024), so use it to judge a change to what a statement costs; it rises with the load and includes the containers' idle work, so compare runs of one profile.

Only compare runs with the same `profile`, `environment`, dataset size band and `searchEngine`.

## Gate (`perf/lib/gate.mjs`, thresholds in `perf/gate.json`), provisional

- **Fail** if p95 > the NFR target (search 500 ms, API 300 ms, suggestions 150 ms), for the run or for one query kind.
- **Fail** if p95 regresses > 10 % against the median of the last 5 comparable runs.
- **Fail** if the error rate is > 1 %. Failed requests are fast, so their latency would mislead.
- The baseline never includes failed runs or `-dirty` runs (uncommitted code). The first run of a series has no baseline and is checked against the NFR targets and the error rate only.
- **Warn** if 5–10 % worse, or the error rate is > 0.5 % (up to 1 %).
- **Celebrate** an improvement > 10 %. Note what caused it in `TRENDS.md`.

## TRENDS.md row

```
| 2026-12-01 | ab12cd3 | search | baseline | postgres | p95 412 (median 398, +3.5%) | ok | note |
```

## Also track, per run (from Postgres)

- The plans every statement ran with (07 SR-3): `run.sh`'s plan pass logs them with `auto_explain` (ANALYZE and BUFFERS, JSON, no parameter values) after each phase's measured runs, and the record's `plans` keeps, per statement, its slowest run, its most shared buffers and each plan shape (node types, tables, indexes). Compare a record's shapes with the run before it when search SQL or indexes change (`perf/README.md`).
- Index usage of `gix_sd_tsv`, `ix_sd_trgm`, `gx_sd_point`.
- These feed the ADR-05 switch criteria: p95 > 400 ms sustained for a week, > 2 crore documents, or > ~300 QPS means start the OpenSearch shadow.
