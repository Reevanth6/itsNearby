# Performance harness (ST-003)

This harness load-tests the API with [k6](https://k6.io/) and keeps a history of every recorded run, so a search slowdown (or speed-up) shows up over time. It covers NFR-01/02/13, and the method is in `Skill/developer/references/performance-testing.md`.

## Run it locally

Requires Docker Desktop (running) and Node 24+. k6 runs from the pinned `grafana/k6:2.4.0` image, so there's nothing to install.

```bash
bash perf/run.sh localities categories category-search reverse-geocode search search-signed-in suggestions \
  suggestions-signed-in                                 # smoke: 5 VUs × 1 min each
bash perf/run.sh localities --profile baseline          # nightly shape: 50 req/s for 10 min
bash perf/run.sh localities --note "new trigram index"  # the note goes into TRENDS.md
```

`run.sh` does the following:
1. Starts the compose stack with `perf/compose.perf.yml`. That file raises the guest per-IP rate limit, because all load comes from one IP. The limiter stays on, so its cost is still measured.
2. Loads the synthetic search documents from `data/search-documents.sql` (ST-032) and removes them again when it exits, so the local database is left as it was. No module writes branch or offer documents yet (ST-051, ST-060), so without them `search` would measure an empty read model. They are loaded for every run, whatever the scenarios, so all records of a run count the same dataset.
3. Runs each scenario in a k6 container on the compose network: first a 15-second warm-up (2 VUs, `warmup` profile, `--summary-mode=disabled`) that records nothing, then the measured run. A warm-up that can't run fails the scenario instead of measuring it cold. Without the warm-up, the first scenario after an image rebuild paid for JIT and the connection pool (ST-023: 13 ms cold, 9–10 ms warm).
4. Writes a run record to `history/<scenario>/<date>_<sha>.json`.
5. Gates the run and adds a row to `history/TRENDS.md`.

It exits non-zero when any scenario fails.

**Committing results:**
1. Commit the code change.
2. Run perf. The sha is now clean.
3. Commit `perf/history` as a follow-up commit on the same PR.

**Removing a committed record:** only when the environment was at fault (a cold API after an image rebuild, a
loaded host), only when the record is slower than its reruns on the same code, and only before the PR merges. Keep
its `TRENDS.md` row and give the reason there. Removing a fast run would loosen the gate, which is what the
failed-run and `-dirty` exclusions below prevent.

A run gets a `-dirty` sha when `backend/`, `infra/` or `perf/` has uncommitted changes. That covers scripts, `gate.json` and gate code, but not `perf/history`, `perf/out` or docs. A `-dirty` run is never mistaken for a commit's result, and it never joins a baseline. Failed runs never join a baseline either. Otherwise re-running a regression over a few days would pull the median up until the gate passed.

**Accepting a deliberate slowdown:** this isn't supported yet. Say a needed change makes p95 12 % slower but still within the NFR target. Every later run then fails against the old median. Until an owner-approved, traceable way to accept it exists (follow-up in ST-034), raise it with the product owner and record the decision in `Docs/decision-log.md`. Never hand-edit history JSON.

## The gate (`gate.json`, provisional)

| Rule | Result |
|---|---|
| p95 over the NFR target (search 500 ms, suggestions 150 ms, other APIs 300 ms) | **fail** |
| p95 more than 10 % worse than the median of the last 5 comparable runs | **fail** |
| Error rate over 1 % (failed requests are fast, so their latency would mislead) | **fail** |
| `search` and `search-signed-in` only: more than 1 % (`probeFallbackRateFail`) of the measured requests fell back to 10 km after a probe slower than `Search:ProbeTimeoutMs` (07 SR-7). `run.sh` counts them in the API log after a marker line it writes there just before the measured run (no clock involved; a log rotated past the marker, or a recreated container, fails the scenario rather than pass it with a short count) and passes `--probe-fallbacks`; the record keeps `probeFallbackRate`. The fallback keeps p95 under the target while measuring the wrong search. `probeFallbackScenarios` (a list, required) names the scenarios whose runs must carry the count: the gate refuses a `search` or `search-signed-in` run without it | **fail** |
| `search`, `search-signed-in` and `suggestions-signed-in` only: more than 1 % (`skippedWorkRateFail`) of the measured requests skipped best-effort work that failed or was cut off by its timeout: recents left out of suggestions, a search not kept in the history or not counted as a zero-result search (ST-033). `run.sh` counts the API log lines "…suggestions answer without…", "Could not keep a search" and "Could not count a search" (failures and timeouts alike: the work is skipped either way) the same way and passes `--skipped-work`; the record keeps `skippedWorkRate`. Skipping the work keeps p95 under the target while measuring less. `skippedWorkScenarios` (a list, required) names the scenarios whose runs must carry the count. Change a log line's wording and `run.sh` together | **fail** |
| p95 5–10 % worse, or error rate over 0.5 % | warn |
| p95 more than 10 % better | improved (note the cause in TRENDS.md) |

Runs are comparable only if all of these match:
- scenario;
- profile;
- environment (`PERF_ENVIRONMENT`: `local` by default, `ci-github` in CI);
- search engine;
- dataset size: every table `run.sh` counts (`searchDocuments`, `offers`, `categories`, `localities`) in the same order-of-magnitude band. A table an older record didn't count is taken as empty.

So a seed that changes a table's order of magnitude starts a new series in every scenario. ST-023 did this: the launch catalog took `categories` from 9 to 379. ST-032 did it again: the synthetic documents took `searchDocuments` from 0 to 40 000.

The first run in a series has no baseline and is checked against the NFR targets only.

## Scenarios

| Scenario | Endpoint | Query mix | Target |
|---|---|---|---|
| `localities` | `GET /v1/localities?q=` (API-20.7) | English, Kannada script, typos | p95 ≤ 300 ms |
| `categories` | `GET /v1/categories?lang=` (API-20.6): every root category | `en`, `kn` | p95 ≤ 300 ms |
| `category-search` | `GET /v1/categories?q=` (API-20.6, SCR-MC-12) over the launch catalog (ST-023) | English, Kannada script, transliterated, typos (trigram path) | p95 ≤ 300 ms |
| `reverse-geocode` | `GET /v1/geocode/reverse?lat&lon` (API-20.8, LOC-01.6) over the gazetteer (ST-021) | Points inside Bengaluru (EN and KN names) and outside it | p95 ≤ 300 ms |
| `search` | `GET /v1/search?q&lat&lon` and `?categoryId&lat&lon` (API-20.1, ST-032) over the 40 000 synthetic documents, as a guest | English, Kannada script, transliterated, typos, location in the query, a sparse edge origin that expands the radius, category browses (a leaf, the largest tree) and queries of only a place (one with a filter nothing matches, the per-ring probe's worst case), which take the other probe (`k6/lib/search-mix.js`) | p95 ≤ 500 ms; probe fallbacks ≤ 1 %; skipped work ≤ 1 % |
| `search-signed-in` | The same, signed in with the consents (ST-033): adds the gate's session and consent checks and the history write (the mix makes almost no counted zero-result search, so that write goes unmeasured: ST-034) | As `search` | p95 ≤ 500 ms; probe fallbacks ≤ 1 %; skipped work ≤ 1 % |
| `suggestions` | `GET /v1/search/suggestions?q&lang` (API-20.2, ST-033), as a guest (k6 keeps no HTTP cache, so every request reaches the API) | Prefixes of 2 to 11 characters in English, Kannada script and Kannada in Latin letters, place names, misspellings ("Did you mean") (`k6/lib/suggestion-mix.js`) | p95 ≤ 150 ms |
| `suggestions-signed-in` | The same, signed in: adds the gate's checks and the user's recent searches (setup makes five per user) | As `suggestions` | p95 ≤ 150 ms; skipped work ≤ 1 % |

Each request is tagged with its query kind, so the record has a p95 for each kind (`byQueryKind`).

The signed-in scenarios sign in one user per virtual user (the profile's most) during k6's `setup()` through the Development OTP inbox and give the consents (`k6/lib/session.js`), so recordings don't all queue on one user's history lock. Phones are in the test range `+9199999xxxxx`, so a stack with a real SMS sender never texts a real number. `suggestions-signed-in` first clears each user's history (a run after another starts from the same five), then makes five searches per user and checks the history kept them. These setup requests count in the run's metrics. `compose.perf.yml` raises the per-IP and per-phone OTP send limits for them, and k6 allows the setup 5 minutes (`signInSetupTimeout`): the `baseline` profile signs in 100 users. Tokens are not refreshed, so `compose.perf.yml` makes an access token last 30 minutes, enough for the setup and the `baseline` profile (5 + 12 minutes). An expired token would not fail anything (search and suggestions answer it as a guest, so the run would quietly measure guest requests), so setup refuses a token with under 25 minutes left; a longer profile must raise both.

**Still to come:**
- `branch_profile.js` (ST-040);
- the 5-lakh-offer perf dataset with the `peak` and `soak` profiles (ST-034).

## Layout

```
perf/
├─ run.sh               run scenarios against the compose stack, record and gate each run
├─ record.mjs           entry point: k6 summary → history record → gate → TRENDS.md row
├─ gate.json            gate thresholds (provisional)
├─ compose.perf.yml     perf-only compose override (rate and OTP limits, 30-minute tokens, Npgsql at
│                       Warning until BUG-005)
├─ data/                synthetic search documents run.sh loads for every run (ST-032)
├─ k6/                  scenarios and shared profiles/summary writer
├─ lib/                 record, gate and history logic (100 % covered); gate.mjs and api-timestamp.mjs
│                       are also imported by k6, so they take no node: imports
├─ test/                node:test specs (`npm run test:coverage` in perf/)
└─ history/             committed run records and TRENDS.md
```

## Tests

```bash
cd perf && npm run test:coverage   # node:test, fails below 100 % lines/branches/functions
```

Exclusions are listed in [coverage-exclusions.md](coverage-exclusions.md).
