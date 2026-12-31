# Performance harness (ST-003)

This harness load-tests the API with [k6](https://k6.io/) and keeps a history of every recorded run, so a search slowdown (or speed-up) shows up over time. It covers NFR-01/02/13, and the method is in `Skill/developer/references/performance-testing.md`.

## Run it locally

Requires Docker Desktop (running) and Node 24+. k6 runs from the pinned `grafana/k6:2.4.0` image, so there's nothing to install.

```bash
bash perf/run.sh localities categories category-search reverse-geocode search search-signed-in discovery-home suggestions \
  suggestions-signed-in                                 # smoke: 5 VUs × 1 min each
bash perf/run.sh localities --profile baseline          # weekly CI shape: 50 req/s for 10 min, 5 lakh documents
bash perf/run.sh localities --note "new trigram index"  # the note goes into TRENDS.md
bash perf/run.sh search --rates 10,20,30,40,50          # the rate search gives out at, over 5 lakh documents (see below)
# judge this checkout against the API it branched from (see below)
bash perf/run.sh search search-signed-in --control "$(git merge-base main HEAD)"
bash perf/run.sh search --accept-regression "DEC-123: the new filter costs 12 %"  # one scenario at a time
PERF_SEARCH_DOCUMENTS=2000000 bash perf/run.sh search --profile baseline  # the 05 §9 scale
PERF_STOCKED_SHOPS=1 bash perf/run.sh search search-models offer-pages  # shops with up to 999 offers (see step 2)
```

A run replaces the containers of the shared stack, and stops its worker for the plan pass and while it removes shop
owners. To leave them alone, give it a project and ports of its own, and
take that project down with `-v` afterwards (ST-060 design §23.16):

```bash
COMPOSE_PROJECT_NAME=perf-own API_HOST_PORT=5460 POSTGRES_HOST_PORT=0 VALKEY_HOST_PORT=0 OBJECT_STORAGE_HOST_PORT=0 \
  MAILPIT_WEB_HOST_PORT=0 MAILPIT_SMTP_HOST_PORT=0 bash perf/run.sh search
```

A port of 0 takes any free one; the API's must be a number, as the scripts call it. The two stacks still share the
machine, so a run beside a busy one measures that too: say so in its `--note`.

`run.sh` does the following:
1. Starts the compose stack from this checkout with `perf/compose.perf.yml`, so its migrations run before the load. That file raises the guest per-IP rate limit, because all load comes from one IP. The limiter stays on, so its cost is still measured.
2. Loads the synthetic search documents from `data/search-documents.sql` (ST-032), then runs `VACUUM (ANALYZE)` so the measured run sees fresh statistics and a set visibility map. It removes them again when it exits, and before loading in case a killed run left them, then runs `VACUUM` on the table, so the local database is left as it was and repeated loads don't grow its indexes. Without them `search` would measure an empty read model. They are loaded for every run, whatever the scenarios, so all records of a run count the same dataset. How many depends on the profile (DEC-022): 40 000 for smoke, 5 lakh for `baseline` and `--rates`; `PERF_SEARCH_DOCUMENTS` overrides it. Their shape follows 05 §9: providers 60 % storefront, 25 % service area, 15 % hybrid; offers in all four price types, 15 % from hybrid shops, confirmations from fresh to stale, 10 % already expired and 30 % expiring later. The shape has a version: the SQL's `-- shape-version: <n>` line (now 4), which `run.sh` puts in the dataset as `version`. Runs over another version are never compared, so change the line with the shape, or with the queries of `k6/lib/search-mix.js`. Then it puts a public business and branch behind every document (`data/provider-branches.sql`, ST-040 slice 2): a search fills its cards from the Provider module and drops a card whose branch isn't public, so without them every page would come back empty. Every branch has weekly hours, and `PERF_OPEN_PERCENT` of them (default 50) are open now and live AVAILABLE, with their `search.branch_availability` rows written directly so the filters don't wait for the worker's daily refresh. A run with another share has the dataset version `<n>-open-<percent>` and is compared only with runs at that share. `PERF_SPECIAL_PERCENT` (default 0) of the branches also have special hours today, equal to their weekly hours, so their documents read the open periods instead of the shared weekly pattern (design §11); a run with special hours adds `-special-<percent>` to the version. The seed writes each document's pattern, override dates and live expiry in one update, then runs `VACUUM (FULL, ANALYZE)` on the documents: an update of every row doubles the table, which slowed searches by about 40 % in the lab. Both are removed on exit with the documents. The relevance run (`relevance/run.sh`) loads the same branches behind its seed.

   `PERF_STOCKED_SHOPS=1` loads `data/stocked-shops.sql` in that file's place: shops that list 5 to 999 offers, with their catalog rows, brands and models, as after launch, where the first shape has about as many branches as offers, as at launch (ST-060 design §23.16). It has a shape version of its own; its runs carry the dataset version `stocked-<n>` and are never compared with the others. `PERF_SEARCH_DOCUMENTS` must then be a multiple of 10,000. `search-models`, `offer-pages` and `provider-offer-update` run over it only, and for the last `run.sh` also loads 100 shop owners (`data/provider-owners.sql`). Their offers are published and indexed by the worker, so run that scenario by itself. All of it is removed on exit but the owners' user accounts, whose consents can't be deleted.
3. Runs each scenario in a k6 container on the compose network: first a 15-second warm-up (2 VUs, `warmup` profile, `--summary-mode=disabled`) that records nothing, then the measured run. A warm-up that can't run fails the scenario instead of measuring it cold. Without the warm-up, the first scenario after an image rebuild paid for JIT and the connection pool (ST-023: 13 ms cold, 9–10 ms warm). Around the measured run it reads the CPU time the Postgres and API containers have used (`cpu.stat`), and the record keeps each one's CPU time per request as `cpuMsPerRequest` (ST-034). No gate reads it. It is what a request costs, where p95 also has its waiting. Compare it within one profile only: it rises as the CPUs fill (a search took 90 ms of Postgres at 10 req/s and 283 ms at 50, DEC-024), and it includes what the containers do when idle, mostly Postgres's health check and the worker's polling: 0.06 CPUs in Postgres on the laptop, which is 6 ms a request at 10 req/s and 1 ms at 50. A run whose CPU time can't be read is recorded without it, with a warning. The signed-in scenarios' records never have it, as their setup's requests would count in it.
4. Keeps the plans after each phase's measured runs (07 SR-3, the plan pass). `compose.perf.yml` loads `auto_explain` into every Postgres session, logging nothing; `run.sh` stops the worker (its polling would fill the log), switches the logging on with `ALTER SYSTEM` (JSON plans with actual rows and buffers, no per-node timing, no parameter values), and sends each measured scenario's requests once more with one virtual user (`plans` profile, 24 iterations; `search` takes its mix in order, so every query kind's plans are kept, and refuses a mix longer than the pass) between two marker lines it writes into the Postgres log. A signed-in scenario's k6 setup (sign-in and consents; for `suggestions-signed-in` also its searches and history clear) runs inside that window, so its statements are among the plans. It then switches the logging off and starts the worker; an interrupted pass is switched off on exit, and a run that can't switch it off stops, since the next phase would measure it. `lib/plans.mjs` summarises the plans between the markers into the record's `plans`: per statement (`statementId` from its whitespace-normalised text, `sql` the start of the text, calls, slowest run, most shared buffers) each plan `shape` it ran with, as one line of node types, tables and indexes, leaving out subplans that read no data; an entry it can't read is counted in `unreadablePlans`. One statement has no text of its own, and its `sql` says so: the body of our SQL function `search.reach_box`, which Postgres runs on constants while it plans a query of only a place (until DEC-025's fourth step also `search.ring_cells`, for every search). A pass that fails leaves the record without plans: no gate reads them yet (07 SR-3's "a plan that drops the BitmapAnd fails the gate" is still open, ST-034). The measured runs never pay for the logging. `perf/out/<phase>/<scenario>.plans.log` keeps the raw plans until the next run.
5. Writes a run record to `history/<scenario>/<YYYY-MM-DD>T<HHMMSS>Z_<sha>.json` (UTC), so a rerun keeps its own file. Each record carries its verdict, its reasons and its `baseline`: the median, the change and the runs (sha, date, p95) it was compared with, so a verdict explains itself. Older records are named `<date>_<sha>.json`.
6. Gates the run and adds a row to `history/TRENDS.md`, with the reasons behind a warning or failure and your `--note`.

It exits non-zero when any scenario fails. Every checkout and worktree shares the compose project, its database and the synthetic documents (unless `COMPOSE_PROJECT_NAME` names another, with a database and ports of its own, as above), so only one run goes at a time: `run.sh` holds the lock directory `$TMPDIR/itsnearby-perf-run.lock` (`/tmp/...` without `TMPDIR`; `PERF_RUN_LOCK` overrides it) with its process id inside. A killed run leaves it; remove it once no run is going. The lock covers one shell environment: Git Bash and WSL on one Docker engine, or users with their own `TMPDIR`, don't see each other's lock, so don't start runs from both. Scenario names are lowercase words joined by hyphens, each with its `k6/<name>.js`; `run.sh` refuses others before starting.

**Committing results:**
1. Commit the code change.
2. Run perf. The sha is now clean.
3. Commit `perf/history` as a follow-up commit on the same PR.

**Removing a committed record:** don't. Since ST-034 every run keeps its own file, and a rerun is simply another
record. Explain an environmental failure in its `TRENDS.md` note, and use `--control` to show it (below).

A run gets a `-dirty` sha when `backend/`, `infra/` or `perf/` has uncommitted changes. That covers scripts, `gate.json` and gate code, but not `perf/history`, `perf/out` or docs. A `-dirty` run is never mistaken for a commit's result, and it never joins a baseline. Failed runs never join a baseline either. Otherwise re-running a regression over a few days would pull the median up until the gate passed.

**Judging a change against its parent (`--control <ref>`, DEC-022):** local runs drift about 30 % between days and about 9 % within a session, more than the 10 % fail, and the median of past runs follows the fastest of them (failed runs drop out). `<ref>` must be an ancestor of this checkout (`run.sh` refuses anything else): the commit the branch started from, `"$(git merge-base main HEAD)"`, or `HEAD~1` for the last commit alone. With `--control`, `run.sh` checks `<ref>` out in a worktree beside this one (`<repo>-perf-control`), loads the documents with this checkout's stack, then measures `<ref>`'s API, this checkout's API, and `<ref>`'s again (only the API and worker containers are swapped, so Postgres keeps this checkout's settings and its warm cache), on one stack and one loaded dataset, with this checkout's k6 scripts. The compose project name is fixed, so every build shares the one database. The two control runs are recorded with `role: control` and the session id. They are never gated and never join a baseline. This checkout's run (`role: change`) is judged against the median of the two control runs, not the history, on every other rule as usual. A control that didn't measure the full work is left out: error rate, probe fallbacks or skipped work over its fail limit (fast answers that did less, so its p95 means nothing). A change with no usable control isn't recorded. At the end the stack runs this checkout's code again and the worktree is removed. A control older than this branch's migrations runs on their schema (ST-033: the parent's zero-result count failed on 0024). TRENDS.md shows `control` and `control median` in the p95 column.

**Finding the rate a scenario gives out at (`--rates`, ST-034):** `baseline` says whether a scenario holds 50 req/s; `--rates 10,20,30` says how much it does hold and what a request costs on the way there. It loads the documents once (5 lakh, as for `baseline`), then for each rate, lowest first, warms up, holds the rate for 45 s and records it as the profile `steady-<rate>`, so each rate has its own history. At the end it prints a Markdown table for each scenario (what went out of the rate, p95, errors, probe fallbacks, skipped work, CPU time per request, the CPUs Postgres kept busy, the verdict) and the highest rate held: the one before the first that failed. DEC-024's "Under load" has such a table from before this option.
- A step (`role: step`) is judged on the limits alone. Its change from earlier steps at the same rate is shown, not judged: near the rate a scenario gives out at, p95 swings from run to run (365 ms to 3.1 s in three steps at one rate, DEC-024).
- One kind of query over the target fails a step, as it fails any run. At 10 req/s a step sends only about 40 requests of most kinds, so two or three slow ones decide a kind's p95: before reading much into a step that failed on one kind alone, check whether that kind is also the slowest at the other rates (`byQueryKind` in the records).
- A step that fails doesn't fail the run, since finding it is the point. A step that couldn't be recorded does.
- There is no plan pass: the plans don't depend on the rate.
- It takes no `--profile`, `--control` or `--accept-regression`. To compare two commits, run it on each, the same day.
- The steps of a run share its `session` id, printed above the table. To print a table again: `node perf/steady-rates.mjs --scenario search --session <id> --rates 10,20,30`.

**Accepting a deliberate slowdown (`--accept-regression "DEC-nnn: reason"`, DEC-022):** say a needed change makes p95 12 % slower but still within the NFR target. Every later run would then fail against the old median. First the product owner decides and the decision goes in `Docs/decision-log.md`. Then run the one slowed scenario with `--accept-regression` naming it. `record.mjs` refuses text without a `DEC-nnn`, a decision that isn't in `Docs/decision-log.md` with `Status: APPROVED` (`--decision-log` names another file), a decision without an `Accepts perf slowdown:` line naming the scenario as code (`` Accepts perf slowdown: `search` ``; the product-owner skill's format; scenario names are everyday words in other decisions), and an acceptance in a `--control` session. That run's relative regression becomes a warning, its verdict is `accepted`, and later baselines start from it. A run that carried the option without needing it (its verdict isn't `accepted`) moves nothing. Every absolute rule (the NFR target, errors, probe fallbacks, skipped work) still fails it. Never hand-edit history JSON.

## The gate (`gate.json`, provisional)

| Rule | Result |
|---|---|
| p95 over the NFR target (search 500 ms, suggestions 150 ms, other APIs 300 ms), of the run or of one query kind | **fail** |
| p95 more than 10 % worse than the median of the last 5 comparable runs | **fail** |
| Error rate over 1 % (failed requests are fast, so their latency would mislead) | **fail** |
| More than 1 % (`droppedIterationRateFail`) of the profile's iterations dropped: an arrival-rate profile (`baseline`, `steady-<rate>`) whose k6 ran out of virtual users sent less than its rate, so its latency measured a lighter load (ST-034: the first 5-lakh search baseline sent 13.8 of 50 req/s). Each record keeps `droppedIterationRate`; records from before carry none and are judged as before | **fail** |
| The scenarios of `probeFallbackScenarios` only: more than 1 % (`probeFallbackRateFail`) of the measured requests fell back to 10 km after a probe slower than `Search:ProbeTimeoutMs` (07 SR-7). `run.sh` counts them in the API log after a marker line it writes there just before the measured run (no clock involved; a log rotated past the marker, or a recreated container, fails the scenario rather than pass it with a short count) and passes `--probe-fallbacks`; the record keeps `probeFallbackRate`. The fallback keeps p95 under the target while measuring the wrong search. `probeFallbackScenarios` (a list, required) names the scenarios whose runs must carry the count: the gate refuses their runs without it | **fail** |
| The scenarios of `skippedWorkScenarios` only: more than 1 % (`skippedWorkRateFail`) of the measured requests skipped best-effort work that failed or was cut off by its timeout: recents left out of suggestions, a search not kept in the history or not counted as a zero-result search (ST-033). `run.sh` counts the API log lines "…suggestions answer without…", "Could not keep a search" and "Could not count a search" (failures and timeouts alike: the work is skipped either way) the same way and passes `--skipped-work`; the record keeps `skippedWorkRate`. Skipping the work keeps p95 under the target while measuring less. `skippedWorkScenarios` (a list, required) names the scenarios whose runs must carry the count. Change a log line's wording and `run.sh` together | **fail** |
| p95 5–10 % worse, or error rate over 0.5 % | warn |
| p95 more than 10 % better | improved (note the cause in TRENDS.md) |

Runs are comparable only if all of these match:
- scenario;
- profile;
- environment (`PERF_ENVIRONMENT`: `local` by default, `ci-github` in CI);
- search engine;
- dataset size: every table `run.sh` counts (`searchDocuments`, `offers`, `categories`, `localities`) in the same order-of-magnitude band. A table an older record didn't count is taken as empty;
- dataset version: the shape of the synthetic documents and the search mix over them (records from before ST-034 are version 1).

So a seed that changes a table's order of magnitude starts a new series in every scenario. ST-023 did this: the launch catalog took `categories` from 9 to 379. ST-032 did it again: the synthetic documents took `searchDocuments` from 0 to 40 000. ST-034 started another: the documents' new shape is version 2, and `baseline` now loads 5 lakh; and then version 3, with two more filtered place queries in the mix (DEC-024).

The first run in a series has no baseline and is checked against the NFR targets only.

## Scenarios

| Scenario | Endpoint | Query mix | Target |
|---|---|---|---|
| `localities` | `GET /v1/localities?q=` (API-20.7) | English, Kannada script, typos | p95 ≤ 300 ms |
| `categories` | `GET /v1/categories?lang=` (API-20.6): every root category | `en`, `kn` | p95 ≤ 300 ms |
| `category-search` | `GET /v1/categories?q=` (API-20.6, SCR-MC-12) over the launch catalog (ST-023) | English, Kannada script, transliterated, typos (trigram path) | p95 ≤ 300 ms |
| `reverse-geocode` | `GET /v1/geocode/reverse?lat&lon` (API-20.8, LOC-01.6) over the gazetteer (ST-021) | Points inside Bengaluru (EN and KN names) and outside it | p95 ≤ 300 ms |
| `search` | `GET /v1/search?q&lat&lon` and `?categoryId&lat&lon` (API-20.1, ST-032) over the 40 000 synthetic documents, as a guest | English, Kannada script, transliterated, typos, location in the query, a sparse edge origin that expands the radius, category browses (a leaf, the largest tree), queries of only a place (one with a price filter nothing matches and one with rating and verified filters almost nothing passes, the nearest-first reads' worst cases), which take the other probe, and zero-result queries counted as zero-result searches (a word in no document; a price filter above every synthetic price) (`k6/lib/search-mix.js`) | p95 ≤ 500 ms; probe fallbacks ≤ 1 %; skipped work ≤ 1 % |
| `search-signed-in` | The same, signed in with the consents (ST-033): adds the gate's session and consent checks and the history write; the mix's zero-result queries also measure the zero-result count (ST-034) | As `search` | p95 ≤ 500 ms; probe fallbacks ≤ 1 %; skipped work ≤ 1 % |
| `search-filters` | As `search`, with In stock only, Verified only or both turned on (DEC-026 item 5), one set per request, tagged `filterSet` | As `search` | p95 ≤ 500 ms, also per filter set; probe fallbacks ≤ 1 %; skipped work ≤ 1 % |
| `search-availability` | As `search`, with Open now (`openNow=true`), Available now (`liveStatus=AVAILABLE`) or both (ST-040 slice 2), one set per request, tagged `filterSet`; run it at `PERF_OPEN_PERCENT` 10, 50 and 90 | As `search` | p95 ≤ 500 ms, also per filter set; probe fallbacks ≤ 1 %; skipped work ≤ 1 % |
| `search-second-look` | As `search`, for typed searches that find nothing at first, so other words are searched too (DEC-110) | A word put right, an unknown word left out, a shop asked for with an unknown word, words only the offers' titles have (BUG-084), and searches that find nothing in all three tries (`k6/lib/search-queries.js`) | p95 ≤ 500 ms; probe fallbacks ≤ 1 %; skipped work ≤ 1 % |
| `search-models` | As `search`, for a product by its brand and model, over the stocked shops only (ST-060). Its setup stops the run when a model on sale isn't the first card | A model many shops sell, one only the largest have, a misspelt brand, a brand alone, and a model nobody sells (`k6/lib/search-queries.js`) | p95 ≤ 500 ms; probe fallbacks ≤ 1 %; skipped work ≤ 1 % |
| `discovery-home` | `GET /v1/discovery/home?lat&lon` (API-20.5, ENG-01, ST-119), as a guest: the search's browse with neither words nor a category, over every verified business within 10 km. Its setup stops the run when a home in the city shows no shop | The search mix's four origins in the city (`city`) and its edge origin, with no synthetic listing near (`edge`) | p95 ≤ 500 ms (its radius is fixed, so there is no probe to fall back from) |
| `suggestions` | `GET /v1/search/suggestions?q&lang` (API-20.2, ST-033), as a guest (k6 keeps no HTTP cache, so every request reaches the API) | Prefixes of 2 to 11 characters in English, Kannada script and Kannada in Latin letters, place names, misspellings ("Did you mean") (`k6/lib/suggestion-mix.js`) | p95 ≤ 150 ms |
| `suggestions-signed-in` | The same, signed in: adds the gate's checks and the user's recent searches (setup makes five per user) | As `suggestions` | p95 ≤ 150 ms; skipped work ≤ 1 % |
| `offer-pages` | `GET /v1/branches/{id}/offers`, the first page (API-21.2), and `GET /v1/offers/{id}` (API-21.3), as a guest, over the stocked shops only (ST-060). Each answer is checked to be the page asked for | A shop with 999 offers (`full_list`), one with 5 (`small_list`) and one offer (`detail`), another each time | p95 ≤ 300 ms, also per kind |
| `provider-offer-update` | `PATCH /v1/provider/offers/{id}` and `POST …/confirm` (API-50.5, API-50.6, ST-060 slice 2; 05 NFR-02.2 "offer update"), signed in as the seeded shop owners, over the stocked shops only: each virtual user writes one published offer of their own, and each write names the version the last answer gave (If-Match) or a fresh Idempotency-Key. The worker indexes the writes meanwhile, as in production. Its record has no CPU time, which would include the sign-ins | Alternating PATCH of the price and a PRICE and STOCK confirmation, tagged `patch` and `confirm` | p95 ≤ 300 ms |

Each request is tagged with its query kind, so the record has a p95 for each kind (`byQueryKind`).

The signed-in scenarios sign in one user per virtual user (the profile's most) during k6's `setup()` through the Development OTP inbox and give the consents (`k6/lib/session.js`), so recordings don't all queue on one user's history lock. Phones are in the test range `+9199999xxxxx`, so a stack with a real SMS sender never texts a real number. `suggestions-signed-in` first clears each user's history (a run after another starts from the same five), then makes five searches per user and checks the history kept them. A record leaves out these setup requests and the time they took (ST-034): k6 tags only the requests the profile sends with its scenario, which every profile names `default`, so latency, rate, errors and the number of requests behind each share are read from the metrics with that tag (`ownRequestsTag` in `lib/run-record.mjs`), and a script with a `setup()` wraps it in `timedSetup` (`k6/lib/summary.js`). Skipped work itself is counted in the API log from just before k6 starts, so what `suggestions-signed-in`'s setup searches skip still counts: its share can come out too high, never too low. What setup returns, the users' access tokens, isn't written to `perf/out`, which CI uploads. `compose.perf.yml` raises the per-IP and per-phone OTP send limits and the per-IP verification limit for them, `record.mjs` refuses a run whose setup stopped (no iteration finished, and k6 gives the profile's latency as 0), and k6 allows the setup 5 minutes (`signInSetupTimeout`): the `baseline` profile signs in 100 users. Tokens are not refreshed, so `compose.perf.yml` makes an access token last 30 minutes, enough for the setup and the `baseline` profile (5 + 12 minutes). An expired token would not fail anything (search and suggestions answer it as a guest, so the run would quietly measure guest requests), so setup refuses a token with under 25 minutes left; a longer profile must raise both.

**Still to come:**
- `branch-profile.js` (`GET /v1/branches/{id}`, ST-040 slice 1's profile; the seeded branches above make it possible);
- the `peak` and `soak` profiles (ST-034).

## Layout

```
perf/
├─ run.sh               run scenarios against the compose stack, record and gate each run
├─ record.mjs           entry point: k6 summary → history record → gate → TRENDS.md row
├─ steady-rates.mjs     entry point: the table of a --rates run, from its records
├─ load-lock-check.sh   two loads against Postgres: the lock the search-document loads share (CI)
├─ gate.json            gate thresholds (provisional)
├─ compose.perf.yml     perf-only compose override (rate and OTP limits, 30-minute tokens,
│                       auto_explain loaded for the plan pass, 512 MB of /dev/shm for Postgres's
│                       parallel VACUUM on 5 lakh documents)
├─ data/                synthetic search documents run.sh loads for every run (ST-032): the shape of the launch, or
│                       shops with full catalogs, and shop owners for the offer updates (ST-060)
├─ k6/                  scenarios and shared profiles/summary writer
├─ lib/                 record, gate, history, plan-summary, steady-rate and relevance logic (100 %
│                       covered); gate.mjs, run-record.mjs, steady-rates.mjs and api-timestamp.mjs are
│                       also imported by k6, so they take no node: imports; the shell libraries, shared
│                       by run.sh and relevance/run.sh, are log-readers.sh (the API and Postgres log
│                       readers, tested in bash), run-lock.sh (the run lock) and stack.sh (the compose
│                       stack, what a run removes, the wait for the worker's index, the API log marker); cpu-time.sh reads the
│                       containers' CPU time for run.sh (tested in bash); trends-summary.sh writes a
│                       run's TRENDS rows to the CI job summary (tested in bash); coprocess.sh writes
│                       to a coprocess for load-lock-check.sh (tested in bash)
├─ relevance/           the NFR-05 relevance corpus, its fixed seed and its history (relevance/README.md)
├─ test/                node:test specs (`npm run test:coverage` in perf/)
└─ history/             committed run records and TRENDS.md
```

## Tests

```bash
cd perf && npm run test:coverage   # node:test, fails below 100 % lines/branches/functions
```

Exclusions are listed in [coverage-exclusions.md](coverage-exclusions.md).
