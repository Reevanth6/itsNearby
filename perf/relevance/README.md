# Relevance corpus (NFR-05, ST-034)

NFR-05: at least 90 % of queries have a result graded 2 or 3 in their top 3, and their top 1 is not graded 0. This folder holds a fixed seed of search documents and about 200 judged queries over it. `run.sh` runs every query against the local stack and records the pass rate and nDCG@10, overall and per language, cluster and tag (DEC-022).

## Run it

```bash
perf/relevance/run.sh --note "what changed" [--require-reference]
```

It needs bash, Docker and Node 24. It builds and starts the compose stack with the perf settings (as `perf/run.sh` does, and under the same run lock), loads `documents.json` through `seed.sql`, then:

1. **Warms up:** sends every query once and keeps nothing (`evaluate.mjs measure`), so a cold API or database doesn't slow the first searches.
2. **Measures:** marks the API log, sends every query again one at a time to the API on this machine (port `API_HOST_PORT`, 5080 when unset), and writes what each returned to `perf/out/relevance/results.json` (`evaluate.mjs measure --output`).
3. **Counts probe fallbacks** in the API log after the mark, as `perf/run.sh` does. A probe slower than `Search:ProbeTimeoutMs` makes a search fall back to 10 km (07 SR-7), where a sparse-area query can't find what it should, so the pass rate would measure the machine, not the ranking.
4. **Records** the run (`evaluate.mjs record`), unless a search fell back: then it records nothing and exits 1; run it again on a quieter machine. It also exits 1 when the API log can't be read.

It removes the seed on exit, and a seed a killed run left before loading. It refuses to load next to any other search documents, such as a perf run's synthetic ones (ids `00000000-0000-7000-9000-*`), and exits 3: they may belong to a perf run from another shell, which the run lock doesn't see, so delete them only when none is running. `perf/run.sh` likewise refuses to run next to the seed. Both loads check under one advisory lock held until they commit, so two loads at the same moment can't both pass.

Run it on every change to ranking, query understanding, synonyms and aliases, taxonomy terms or the search SQL (search-relevance skill, change workflow): once before the change and once after, both on clean commits, and commit the history file in a separate commit, as for perf runs. The nightly CI job runs it with `--require-reference` against the committed history, so every new corpus version needs a clean run's record committed with it.

## The gate (`gate.json`)

- **Fail:** the pass rate is more than `dropFailPoints` (2) under the reference: the best clean, unfailed run of the same corpus version (the latest of equal ones). The best, not the latest, so drops of 2 points or less can't add up run after run. The run exits 1.
- **Fail with `--require-reference`:** the history holds no reference of the corpus version. Without the option, a first run of a version has nothing to compare with and passes.
- A deliberate drop (a fair judgment that a ranking change trades away) has no way to be accepted yet: change the corpus (a new version, a new series) or raise it with the owner.
- **Warn:** the pass rate is under `targetPercent` (90). While the judgments are drafts this only warns: launch item A6 needs 500 queries judged by a person.
- A run with uncommitted changes to the search code, the database, this folder or `perf/lib` is recorded as `-dirty` and never becomes a reference.
- Any change to the seed or the corpus is a new corpus version (a hash of both), which starts a new series: nothing is compared across versions.

## Files

| File | What it holds |
|---|---|
| `documents.json` | The seed: branches and offers, each with a `key` the judgments name. Ids follow the position in the file, so append new documents at the end. Left-out fields default as `seed.sql` says (managed, active, unverified, an offer confirmed 2 days ago, a 3 km service area, a product in stock). What feeds the score is written as the two document sources write it: a business confirms nothing, an offer has its business's badge, a service has no stock, and the quality score is the listing's completeness. Only a business's `rating` is ahead of them: no review is indexed yet. Stock is fresh for 1 day (01 §5.4), so an offer that an `inStockOnly` query is judged by has a `confirmedDaysAgo` under that. An offer's `descriptionKn` and `attributes` (codes, as the catalog keeps them) join its description in the detail text, as the indexer's do (`RelevanceSeedTests`). |
| `seed.sql` | Writes the documents the way `SearchDocumentWriter` does (07 SD-2..6). Categories are active slugs from the launch catalog. Coverage is a circle around the point, where a real provider's is built from locality boundaries (07 SQ-8). |
| `corpus.jsonl` | One query per line: `id`, `query`, `lang` (`en`, `kn`, `kn-Latn`, `mixed`), `cluster`, `tags`, `origin {lat, lon}` (where the person searches from), optional `filters` (search API parameters such as `verifiedOnly`, `maxPrice`), `status` (`DRAFT` or `JUDGED`) and `judgments` (`docKey`, `grade` 0–3). |
| `gate.json` | The gate above. |
| `evaluate.mjs` | Entry point; the logic is in `perf/lib/relevance.mjs` and `perf/lib/relevance-cli.mjs` (100 % covered). |
| `history/` | One record per run (`<date>T<time>Z_<sha>.json`) and `TRENDS.md`. A record lists the failing queries with their top 3, so a drop explains itself. |

## Judging

Grades (05 §7.3): 3 exact or perfect, 2 relevant, 1 marginal, 0 wrong. An unjudged result counts as 0. Every query needs at least one result graded 2 or 3.

The first corpus was drafted by the build, not by a person (`status: DRAFT`), with these rules:

- **Category queries** ("plumber", "ಬೇಕರಿ"): a provider in the category scores by reach, its storefront distance or 0 km when its service area covers the origin: up to 5 km is 3, up to 12 km 2, up to 25 km 1. In sparse areas (tag `sparse`) the bands are 10, 25 and 50 km. A city-wide service pro gets at most 2, so a local pro covering the origin should come first (07 SQ-9). An offer in the category gets at most 2.
- **Product and brand queries** ("ceiling fan", "havells fan"): an offer naming the item (and the brand) scores by reach; other offers in the category get at most 1; a shop in the category scores one grade below its reach.
- **Name queries**: the named branch is 3 and its offers 2.
- **Related categories** (an electrician for "fan repair") get 1 within 12 km.
- An unmanaged listing gets at most 2.

A person checking a query sets its `status` to `JUDGED`. The record counts those (`judgedByPersonCount`).

## Keeping the balance

About 30 % `en`, 25 % `kn`, 25 % `kn-Latn` and 20 % `mixed`, spread over the four priority clusters, beside a few `RENTALS` queries (ST-113, English only while Kannada is on hold). Tags mark what a query exercises: `typo`, `location` (a place in the query), `service-area`, `sparse`, `filler` ("near me", "ಹತ್ತಿರ"), `compound` ("tooth brush"), `brand`, `category`, `filter`, `unknown-word` (a word that no document holds) and `shop-word` ("shop", "store"). Ids are `hs-` (home services), `ar-` (appliance repair), `eh-` (electrical and hardware), `er-` (everyday retail) and `rn-` (rentals) with a number. Add the queries that show a problem before changing ranking.
