# 07 — Search Architecture: Storage and Location-Based Retrieval

Status: **Approved by product owner on 2026-11-27** in an interactive design review.
Refines: `01 §2–§3` (LOC, SRCH), `03 §3.13` (search tables), `03 §4.7` (search API), `06 ADR-05` (search engine).
Where this file and 01–05 differ on search storage or retrieval, **this file wins**. `06` still overrides everything else.

---

## 1. Scope decisions

| ID | Question | Decision | Consequence |
|---|---|---|---|
| SQ-1 | What does "search for a person with a role" mean? | **Individual service professionals** (plumber, electrician, tutor, mechanic) | Modelled as a one-branch business with `location_type = SERVICE_AREA_ONLY`. Found through category/service intent plus coverage. Their base/home address is never public (LOC-05). Named staff inside shops and general people-search are **out of scope**. |
| SQ-2 | Which distance decides "within 5–10 km" and ranking? | **Straight-line** (great-circle) | Computed in the database with spatial indexes. Shown as `~3.2 km`. Real routes come only from the Directions deep link (ADR-06). |
| SQ-3 | Automatic radius | **Keep 5 → 10 → 20 → 50 km** (D003) | UI always discloses expansion. Manual radius disables expansion (01 §3.4). |
| SQ-4 | How service pros define coverage | **Both: pick localities, or radius from a private base** | Both are stored as one generalised coverage polygon (§3.3). |
| SQ-5 | Doc conflict on ranking weights and stop rule (01 §3.4/§3.6 vs 03 §4.7) | **Doc 01 values** | Weights 0.40 match, 0.20 geo, 0.15 freshness, 0.15 trust, 0.10 quality. Stop expanding at ≥ 10 first-party results or ≥ 3 exact offers with relevance ≥ 0.5. 03 §4.7 corrected. |
| SQ-6 | Cache search results? | **Cache page 1 keyed by geohash-7 (~150 m), 60 s TTL** | Popular searches answer in ~5 ms. Distances may be off by ≤ ~150 m and are shown with `~`. |
| SQ-7 | Grid system for cells | **Geohash** | Built into PostGIS (`ST_GeoHash`), available on DO managed Postgres, native in OpenSearch. |
| SQ-8 | Can a pro pick a locality that has no mapped boundary? | **No. Boundary required** (approved 2026-11-27) | Only localities with a `boundary` polygon can be chosen as coverage. API-40.8 returns `422 locality_boundary_missing` otherwise. All seeded launch localities (≥ 60, 05 §9) must have boundaries before launch (05 §11 checklist). Localities without a boundary can still be used for manual location and query parsing (centroid). |
| SQ-9 | Should a pro with a small, specific coverage rank above a city-wide one? | **Yes, a small specificity bonus** (approved 2026-11-27) | Service-area `f_geo = 0.8 + bonus`. The bonus depends only on coverage size (§4.5), never on money (D010). It is small enough that trust, freshness and rating still dominate. |

## 2. Performance targets

| Path | Target (p95) | Internal budget |
|---|---|---|
| `GET /v1/search` (NFR-01) | ≤ 500 ms end to end | Interpretation ≤ 20 ms (cached) · probe ≤ 60 ms · rank ≤ 150 ms · hydrate ≤ 20 ms · serialisation and network the rest |
| `GET /v1/search/suggestions` (SRCH-01.2) | ≤ 150 ms | Prefix/trigram on vocabulary + localities, ≤ 8 items |
| Cached page-1 hit | ≤ 20 ms | Valkey round trip |
| Index lag after a provider edit (SRCH-X1) | ≤ 60 s | Outbox → `SearchIndexer` |

These are measured by the performance history suite (`Skill/developer/references/performance-testing.md`).

## 3. Storage decisions

### 3.1 SD-1: one narrow search table, display data fetched afterwards

`search.search_documents` holds **only what filtering and ranking need**. One row per offer (`doc_kind = 'OFFER'`) and one per branch (`doc_kind = 'BRANCH'`, which includes service pros). Display data (photos, hours detail, description, contacts) is fetched for the 20 results on the page from the profile cache (Valkey, falling back to `provider.v_public_*` views).

*Why:* narrow rows keep more of the table and its indexes in memory, so latency stays flat as data grows towards 5 crore offers (ADR-02).
*Cost:* one extra lookup for the page, 1–3 ms from cache.

### 3.2 SD-2: storefront location

- `public_point geography(Point, 4326)` with a GiST index. Present only for `STOREFRONT` and `HYBRID`.
- Distance predicate: `ST_DWithin(public_point, :origin, :radius_m, false)`. The final `false` means a spherical model: about 2× cheaper than the spheroid, with < 0.3 % error at 50 km.
- Distance value: `ST_Distance(public_point, :origin, false)`.
- *Rejected:* projected metric geometry (UTM 43N). Slightly faster, but valid for one UTM zone only. India spans zones 42–47 and ADR-02 plans to go India-wide.

### 3.3 SD-3: service-area coverage (service pros)

- Whatever the provider chooses, localities (union of locality boundaries) or a radius from a private base (`ST_Buffer` of the base), the result is stored as **one coverage polygon**:
  - generalised with `ST_SimplifyPreserveTopology` to a tolerance of ≥ 500 m (LOC-05.1);
  - clipped to the service region;
  - kept as `coverage geography(MultiPolygon, 4326)` with a GiST index.
- The base point lives **only** in `provider.branch_private_addresses` (encrypted, separate DB role). It is never copied to `search_documents`.
- Localities used for coverage must have a mapped `boundary` (SQ-8). A centroid-only locality is rejected for coverage.
- `coverage_area_km2` is computed once at index time from the generalised polygon (`ST_Area(coverage) / 1e6`) and stored on the document for the specificity bonus (SQ-9).
- Match: `ST_Covers(coverage, :origin)`. Radius is irrelevant. Geo score is 0.8 plus the coverage-specificity bonus (§4.5).
- Public output: `coversYourArea: true` and locality names. **Never** a distance, point or polygon centred on the base (LOC-05.1/05.2).
- `HYBRID` branches match either way, and are scored by distance when the storefront point is within the radius.

### 3.4 SD-4: geohash cells

| Column | Precision | Cell size (Bengaluru) | Used for |
|---|---|---|---|
| `geohash6 text` | 6 | ~1.2 × 0.6 km | Privacy-coarsened search logs (LOC-01.4), demand analytics, regional partitioning later |
| `geohash7 text` | 7 | ~150 × 150 m | Page-1 result cache key (SQ-6) |

For service-area documents these columns are derived from the **coverage centroid of the generalised polygon**, never from the base point. Geohash is **never** used for distance maths; that is always PostGIS.

### 3.5 SD-5: text representations

| Column | Content | Index | Serves |
|---|---|---|---|
| `tsv tsvector` | Weighted: **A** title, brand, model · **B** category names + aliases (EN/KN) · **C** description, attributes. Config `itsnearby_simple` | GIN | Keyword relevance |
| `trigram_text text` | Lower-cased title + brand + model (+ transliteration) | GIN `gin_trgm_ops` | Typos (`cromptn` → Crompton), spelling suggestions (similarity ≥ 0.4) |
| `search_text_translit text` | App-generated Kannada ↔ Latin transliteration of title/aliases (DB-00.13) | covered by `trigram_text` / `tsv` | `ನಲ್ಲಿ` ↔ `nalli` |
| `identity_key text` | Normalised `brand|model|key-attributes` (e.g. `crompton|highspeed|sweep_mm=1200`) | B-tree | Exact-model fast path (SR-4) |

Kannada text is stored NFKC-normalised with ZWJ/ZWNJ normalisation (01 §3.2).

### 3.6 SD-6: freshness stored as timestamps

`price_confirmed_at`, `stock_confirmed_at`, `service_confirmed_at` and `valid_until` are stored as raw timestamps. Fresh, aging, stale and expired are **computed at query time** against `taxonomy.freshness_policies`. Expired rows are excluded with `valid_until IS NULL OR valid_until > now()`.

*Why:* a stored label goes wrong as time passes and would need constant rewrites.

### 3.7 SD-7: scale readiness

- `region_code text NOT NULL DEFAULT 'BLR'`. The table can be list-partitioned by region when the product expands beyond Bengaluru, with no query changes.
- Upserts from the outbox are idempotent and ordered by `(id, source_version)`. An older version never overwrites a newer one.
- Rows are inserted in geohash order during `ReindexAll`, which helps physical locality on disk (rows near each other on the map sit on the same pages).
- `fillfactor = 90` on `search_documents` leaves room for HOT updates on frequent freshness/stock changes.

### 3.8 Schema delta to `03 §3.13`

Additive changes; implement as a new migration:

```sql
ALTER TABLE search.search_documents
  ADD COLUMN region_code text NOT NULL DEFAULT 'BLR',
  ADD COLUMN geohash6 text,
  ADD COLUMN geohash7 text,
  ADD COLUMN search_text_translit text,
  ADD COLUMN service_confirmed_at timestamptz,
  ADD COLUMN doc_version bigint NOT NULL DEFAULT 1,
  ADD COLUMN coverage_area_km2 real;             -- SERVICE_AREA_ONLY / HYBRID coverage size (SQ-9)
ALTER TABLE search.search_documents SET (fillfactor = 90);
CREATE INDEX ix_sd_identity  ON search.search_documents (identity_key) WHERE is_searchable AND identity_key IS NOT NULL;
CREATE INDEX ix_sd_geohash6  ON search.search_documents (region_code, geohash6) WHERE is_searchable;
-- Existing (03 §3.13): gix_sd_tsv (GIN tsv), ix_sd_trgm (GIN trigram), gx_sd_point (GiST public_point),
--                      gx_sd_coverage (GiST coverage), ix_sd_categories (GIN category_ids).
```

## 4. Retrieval decisions

### 4.1 SR-1: cached query interpretation

Normalise → script detect → transliterate → location extraction → alias/synonym expansion → intent (01 §3.2). The output is cached in Valkey per normalised query + `lang` (TTL 10 min, invalidated by `TaxonomyChanged`).

The interpretation includes resolved category ids, the `identity_key` if any, the location (if confidence ≥ 0.7) and the expanded tsquery.

### 4.2 SR-2: probe, then rank (two bounded queries)

```
1. PROBE  one query, four capped counts:
          for r in (5, 10, 20, 50) km:
             n_r     = count(first-party matches within r, relevance ≥ MIN_REL)   LIMIT MIN_COUNT (10)
             exact_r = count(EXACT_OFFER matches within r)                         LIMIT MIN_EXACT (3)
          (service-area docs count in every ring when ST_Covers(coverage, origin))
2. CHOOSE usedKm = smallest r with n_r ≥ 10 OR exact_r ≥ 3; else 50 (+ empty-state notice)
          a query that asks for shops counts no offers: 10 branches or 3 shops within r are enough (01 §3.4, DEC-110)
          manual radius → skip the probe, usedKm = chosen radius
3. RANK   candidates within usedKm:
            exact-identity path (SR-4) ∪ top 1,000 by place, then text score (ts_rank_cd / trigram similarity)
          → compute features (match, geo, freshness, trust, quality) → place → score → tiebreak
          → page of 20
4. HYDRATE the 20 ids from the profile cache; apply the privacy projection.
5. THIRD PARTY (flag `third_party_places`) once, at usedKm, only if first-party exact < limit;
          ≤ 40 % of page and ≤ 20 per query, always labelled (01 §3.3).
```

*Why:* each ring count stops after at most 10 rows, so the probe stays cheap even for a broad word in a dense area. Ranking only ever scores ≤ 1,000 candidates.
*Rejected:* running the full search at each radius in turn (up to 4 expensive queries), or one 50 km query with ring bucketing (scans the whole city for broad words).

### 4.3 SR-3: combined index use

Queries are written so the planner can `BitmapAnd` the GIN text index and the GiST location index. It then reads only rows that match **both**. This is verified by `EXPLAIN (ANALYZE, BUFFERS)` plans saved with each perf run. A plan regression that drops the BitmapAnd fails the perf gate.

### 4.4 SR-4: exact-model fast path

When the interpretation has an `identity_key`, exact offers are fetched first via `ix_sd_identity` + `ST_DWithin`. They name what was asked for, so they have the first place (01 §3.3, D002, SRCH-01.1), at B-tree cost.

### 4.5 Ranking (doc 01 values, configurable)

```
place  : EXACT_OFFER that names it > PROVIDER of the kind > EXACT_OFFER of the kind > the rest > POTENTIAL_SELLER
                                        (01 §3.3, D002, DEC-114; third-party never above equal first-party)
         PROVIDER with premises within usedKm > other PROVIDER > the offers in the order above
                                        for a query that asks for shops   (01 §3.3, DEC-110)
score  = 0.40·f_match + 0.20·f_geo + 0.15·f_fresh + 0.15·f_trust + 0.10·f_quality
f_geo  = storefront: 1 − distance/usedRadius
         service-area covering origin: 0.8 + specificity_bonus(coverage_area_km2)     (SQ-9)
order  : place, score DESC, distance ASC, branch_id ASC      (deterministic)
```

**Coverage-specificity bonus (SQ-9, Build default (provisional), configurable):**

| Coverage area | Typical meaning | Bonus | Service-area `f_geo` |
|---|---|---|---|
| ≤ 50 km² | A few neighbouring localities, or a radius up to ~4 km | +0.10 | 0.90 |
| 50–200 km² | A zone of the city, or a radius up to ~8 km | +0.05 | 0.85 |
| > 200 km² | Large part of the city or all of Bengaluru (~740 km²) | 0 | 0.80 |

With the 0.20 geo weight, the largest possible effect on the final score is 0.02. It reorders pros who are otherwise equal, but cannot lift a poorly rated or stale pro above a well-rated, fresh one. Config keys: `Search:CoverageSpecificity:Tiers` (`[{maxAreaKm2: 50, bonus: 0.10}, {maxAreaKm2: 200, bonus: 0.05}]`).

Config keys are `Search:Weights:{Match,Geo,Freshness,Trust,Quality}` and `Search:Expansion:{MinCount=10,MinExact=3,MinRelevance=0.5}`.

**Forbidden inputs:** plan, tier, entitlement, payment, sponsorship, credits (D010, SRCH-04.1). The search DB role has no grant on `entitle` or `billing`.

### 4.6 SR-5: keyset pagination

The cursor carries the last `(place, score, distance, id)` inside the signed `searchStateId` (30 min TTL, SRCH-06.1). Every page costs the same as page 1. Guests are capped at 10 pages (SRCH-X4).

### 4.7 SR-6: caching layers

| Layer | Key | TTL | Invalidation |
|---|---|---|---|
| Query interpretation | normalised q + lang | 10 min | `TaxonomyChanged` |
| Page-1 results (SQ-6) | hash(normalised q, filters, sort, radius mode, lang) + `geohash7(origin)` | 60 s | TTL only (index lag is already ≤ 60 s) |
| Profile cards (hydration) | branch/offer id + version | 5 min | `BranchUpdated`, `OfferingChanged` |
| Suggestions | prefix + lang | 5 min | `TaxonomyChanged` |

Cached distances may differ from the real origin by ≤ ~150 m and are always shown with `~`. Pages after page 1 are never cached.

### 4.8 SR-7: degradation

- Parser failure → plain keyword search.
- Valkey unavailable → bypass caches (slower, still correct).
- Third-party failure → first-party only + notice `THIRD_PARTY_UNAVAILABLE`.
- Probe timeout (> 200 ms) → search directly at 10 km and log it.

## 5. Privacy guarantees in search (tested in CI)

1. `search_documents` has no private address, base point or user data.
2. Service-area results never contain `distanceKm`, a point, or a geohash derived from a private point.
3. Search logs store `geohash6` of the origin only (≈ 1 km), never raw coordinates linked to a user (LOC-01.4).
4. The page-1 cache key uses `geohash7`, which isn't linked to a user, and cached entries hold public card data only.

## 6. When to move to OpenSearch (unchanged from ADR-05)

The `search_documents` model maps 1:1 to an OpenSearch index:
- `geo_point` for `public_point`, `geo_shape` for `coverage`;
- `text` fields with EN/KN analysers; `keyword` for `identity_key` and geohash.

Switch via `search.engine = shadow → opensearch` when any of these holds for a week: p95 > 400 ms, > 2 crore documents, > ~300 QPS, or analyser needs that Postgres cannot meet. Both engines must pass the same contract and relevance suites.

## 7. Traceability

| Decision | Requirement IDs |
|---|---|
| SD-1, SD-7 | ADR-02, ADR-05, NFR-01, NFR-13 |
| SD-2, SR-2, SQ-2, SQ-3 | D003, LOC-03, 01 §3.4 |
| SD-3, SQ-1, SQ-4, §5 | D008, LOC-05, LOC-05.1/05.2, PROV-04 |
| SD-4, SQ-7 | LOC-01.4 |
| SD-5 | D013, D028, SRCH-02, 01 §3.2 |
| SD-6 | D017, CAT-06 |
| SR-4, §4.5 | D002, D010, SRCH-01.1, SRCH-04 |
| SR-5 | SRCH-06.1, SRCH-X3, SRCH-X4 |
| SR-6, SQ-6 | NFR-01, NFR-12 |
