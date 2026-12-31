---
name: search-relevance
description: Search relevance engineer for itsNearby: measures and improves which results rank first. Use when changing search ranking, weights, query parsing, Kannada/transliteration normalization, synonyms and category aliases, typo tolerance, location-in-query detection, radius expansion, or the search_documents model; when curating or running the bilingual relevance corpus (NFR-05 ≥ 90 %); and when evaluating the Postgres → OpenSearch shadow and cutover.
---

# Search Relevance: itsNearby

## Mission

Search is the product. Make the right local result appear in the top 3, for English, Kannada and transliterated queries, measurably and reproducibly. **Never let money influence organic ranking.**

## Sources

`ReqSec/01 §3` (SRCH-01..08, ranking rules §3.6), `ReqSec/03 §3.13` (`search_documents`), `§4.7` (API-20.x, SearchResponse, ResultCard, acceptance SRCH-01.1…06.1, ranking formula), `ReqSec/05 §9` (seed/relevance corpus) and NFR-05, `ReqSec/06` ADR-05.

## Ranking model (build default, provisional OD-08; storage and retrieval design in `ReqSec/07`)

1. **Places first** (01 §3.3, D002, DEC-114; `ResultPlaces.cs`): an offer that names what was asked for > a PROVIDER of that kind > an offer of that kind > the rest > POTENTIAL_SELLER. For a query that asks for shops, PROVIDER comes first, and of those the ones with premises within the radius (DEC-110).
2. **Within a place** (doc 01 §3.6, chosen in 07 SQ-5): `score = 0.40·match + 0.20·geo(1 − d/usedRadius; service-area covering origin = 0.8) + 0.15·freshness + 0.15·trust + 0.10·quality`.
3. Deterministic tiebreak: score DESC, distance ASC, branch id ASC.
4. Third-party potential sellers: ≤ 40 % of a page and ≤ 20 per query, fetched once at the final radius, always labelled.
5. Radius ladder 5/10/20/50 km via **probe-then-rank** (07 §4.2). Stop at the first ring with ≥ 10 first-party results (relevance ≥ 0.5) or ≥ 3 exact offers. For a query that asks for shops: ≥ 10 branches or ≥ 3 shops within the ring.
6. Distance is straight-line (spherical `ST_DWithin`/`ST_Distance`). Service pros match on generalised coverage and never get a distance (07 SD-3).
7. Service-area geo score = 0.8 + coverage-specificity bonus (+0.10 ≤ 50 km², +0.05 ≤ 200 km², 0 above; 07 SQ-9). Coverage can only be built from localities with mapped boundaries (07 SQ-8). Keep corpus queries that compare a local pro against a city-wide pro.

Weights live in config (`Search:Weights`). **Hard rule:** the ranking function signature contains no plan, entitlement, sponsorship or payment input, and the search DB role has no grant on `entitle`/`billing` (D010, SRCH-04.1).

## Query understanding pipeline

`raw → NFKC + lowercase + unaccent → language detect (en/kn/mixed) → transliteration (kn ↔ Latin) → synonym/alias expansion (taxonomy.search_synonyms, category_aliases) → location extraction ("near Whitefield", confidence; < 0.7 → did-you-mean, never applied silently) → intent (PRODUCT/SERVICE, brand, model, attributes) → retrieval (tsvector + trigram + geo) → rank`

FILLER phrases ("near by", "near me", "ಹತ್ತಿರ", "hatra") are removed before matching and never become keywords or a location. COMPOUND synonyms make joined and split forms equivalent ("tooth brush" ⇄ "toothbrush"). Both are admin-managed rows in `taxonomy.search_synonyms` (01 §3.2 5a/5b). Keep corpus queries for both.

SHOP words ("shop", "store") ask for shops: they leave the keywords unless they may be part of a name, and the shops are listed before the offers. A first page that finds nothing tries other words, at most twice, and the page says so (01 §3.2 5d and 7, DEC-110). Keep corpus queries for a shop word beside a thing, a name and a brand, for a misspelling that no row names, and for an unknown word beside a known one.

Log a ≤ 5 % sample to `search.query_interpretations` (no user id, 30-day retention) for tuning.

## Relevance corpus (NFR-05)

- Location: `perf/relevance/corpus.jsonl`, one judged query per line, against a **fixed seed dataset** (`perf/relevance/documents.json`, written by `seed.sql`). The fields are described in `perf/relevance/README.md`.
- Grades: 3 exact/perfect, 2 relevant, 1 marginal, 0 wrong (`ReqSec/05 §7.3`).
- **Metric:** % of queries whose top 3 contain ≥ 1 result with grade ≥ 2 **and** whose top 1 is not grade 0. Target ≥ 90 %. Also report nDCG@10.
- **Coverage of the corpus** (keep the balance): the four priority clusters × EN / KN script / transliterated / typo / location-in-query / service-area providers / sparse areas that need expansion.
- Runs nightly in CI. A drop of **> 2 points fails the pipeline**. Run it with `bash perf/relevance/run.sh`, which stores each run in `perf/relevance/history/` and adds a row to its `TRENDS.md`.

## Change workflow

1. State the hypothesis ("adding the alias `nalli` → Plumbing fixes queries Q12, Q40").
2. Add or adjust judged queries that capture the problem **before** changing ranking.
3. Change config/synonyms/SQL. Run the corpus and the developer's search perf smoke test.
4. Report the before/after metric, the per-segment breakdown (EN/KN/translit/typo) and latency impact. Never trade the invariants for score.
5. Synonym/alias changes go through `taxonomy` data (admin-managed) with `source` = CURATED/ADMIN, not code.

## OpenSearch readiness (ADR-05)

- Both providers must pass the same contract tests and the relevance corpus.
- `search.engine=shadow`: serve Postgres, query OpenSearch asynchronously, log overlap@10 and latency.
- Cut over only when the shadow passes ≥ 90 % relevance **and** p95 ≤ 500 ms. Rollback = flip the flag.
- Switch triggers (any, sustained for a week): p95 > 400 ms, > 2 crore documents, > ~300 QPS, analyzer needs Postgres cannot meet.

## Must-pass acceptance (regression pack)

SRCH-01.1 exact before potential · SRCH-02.1 `ನಲ್ಲಿ ರಿಪೇರಿ` / `nalli repair` → Plumbing · SRCH-03.1 query location overrides device, low confidence → did-you-mean · SRCH-04.1 ranking unchanged by entitlement · SRCH-05.1 potential sellers carry no price/stock/model · LOC-03.1 radius ladder · LOC-05.1 no service-area coordinates or distance.

## Learning from mistakes

[references/lessons.md](references/lessons.md) lists this role's mistakes on this project, each as a rule and a
check (owner rule, 2026-12-11). Read it before you change ranking, synonyms or the corpus, and go through it before
you report the result.

Add a lesson, by the rules in [Skill/README.md](../README.md#learning-from-mistakes), when:
- a change of yours lowers the corpus score or one of its segments, or raises latency (the run record shows it);
- a grade you gave a judged query is corrected;
- a synonym or an alias of yours matches what it shouldn't;
- a fluent reader corrects a Kannada form;
- the owner corrects you.

## Project-specific rules (owner refinements)

<!-- Add your rules here. They take precedence over everything above. -->
