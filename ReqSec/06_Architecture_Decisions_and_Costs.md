# 06 — Architecture Decisions, Launch Scope & Costs

Status: **Approved by product owner on 2026-11-27.** This file **overrides** files 01–05 where they conflict. Where 01–05 say ".NET 8" or "Postgres FTS search", read this file.

---

## ADR-01 Launch target and scope (Jan 1 2027 MVP)

The architecture is designed for the full V1 and V2 scope. Delivery happens in phases.

| Release | Date (target) | Scope |
|---|---|---|
| **R0 MVP** | **2027-01-01** | **Guest search:** English, Kannada and transliterated input, typo-tolerant, list and map, 5/10/20/50 km radius expansion<br>**Profiles:** public business and branch profiles, hours, holidays, live status with expiry, Call and Directions<br>**Accounts and claiming:** OTP login, create or claim a business, admin verification queue<br>**Catalog:** manual entry, price types, independent freshness timestamps<br>**Trust and engagement:** basic reviews, basic reports, saved businesses and recent searches<br>**Roles:** owner and branch manager<br>**Admin:** taxonomy and verification consoles, audit log<br>**Clients:** Flutter Android app and Next.js web |
| R1 | Jan 2027 | iOS release, staff roles and invitations, report moderation workflow, provider replies |
| R2 | Feb 2027 | CSV/XLSX import, templates, image pipeline and optional AI, provider analytics |
| R3 | Mar 2027 | Availability alerts, push, SMS and WhatsApp orchestration, appeals, entitlements |
| R4 | Q2 2027 | V2: wallet, metering, invoicing, refunds, lifecycle and ownership transfer (behind feature flags, shadow ledger first) |

R0 cut rule: schema and API contracts for later features may exist, but their UI stays behind feature flags.

## ADR-02 Scale target and sizing approach

- **Long-term design goal:** 10 crore registered users (India-wide) and 5 lakh businesses with about 5 crore offers.
- **Launch sizing:** small. Every tier must scale **horizontally without a rewrite**:
  - stateless API and worker containers
  - Postgres primary first, then read replicas, then partitioning of the search/analytics tables
  - search moved to OpenSearch (ADR-05)
  - CDN for all media and tiles
- **Things to avoid until load is measured:** microservices, Kafka, Kubernetes.
- **Partition-ready tables:** `analytics_events`, `search_events`, `outbox_events` and `notification_deliveries` are partitioned by month (native Postgres partitioning) from day one.
- **IDs:** UUIDv7 (time-ordered), for index locality at scale.

## ADR-03 Technology stack (fixed)

| Layer | Decision |
|---|---|
| API | **ASP.NET Core on .NET 10 LTS**, modular monolith, REST + OpenAPI, Minimal APIs grouped by module |
| Data access | ~~EF Core 10 (writes and migrations) and Dapper (search and other hot read paths)~~ **Amended 2026-11-29 (owner, DEC-004):** forward-only SQL migrations (`infra/db/migrations`) and Dapper for reads and writes; EF Core only by a new ADR. Npgsql + NetTopologySuite |
| Worker | Separate .NET worker host (outbox dispatch, indexing, jobs, notifications) |
| Database | PostgreSQL 16 + PostGIS 3, `pg_trgm`, `unaccent` |
| Cache / rate limit | Valkey/Redis (OTP throttles, rate limiting, hot profile cache) |
| Web | **Next.js 15 (React, TypeScript)**: customer SSR site, provider dashboard and admin console as separate route groups |
| Mobile | **Flutter** (Android first, then iOS), one app with customer and provider modes |
| Maps rendering | ~~MapLibre~~ **No in-app map anywhere (ADR-13) and no Google Maps Platform APIs (ADR-13.3).** Directions open the user's external maps app. |
| Containers / IaC | Docker images, Terraform; GitHub Actions for CI/CD |
| Observability | OpenTelemetry → Grafana Cloud (free tier at launch) |
| Edge | Cloudflare (DNS, TLS, WAF, DDoS protection, bot rules against scraping) |

## ADR-04 Hosting: DigitalOcean Bangalore (BLR1) first, portable to AWS/Azure

- **Region:** BLR1, for the lowest latency to users, and data stays in India.
- **Services:**
  - DigitalOcean Managed PostgreSQL with PostGIS
  - Managed Valkey
  - Spaces (S3-compatible) + CDN
  - App Platform, or Droplets with Docker
- **Portability rules:**
  - Only S3-compatible storage APIs.
  - No vendor-specific queues; the outbox and job tables live in Postgres.
  - Everything is defined in Terraform and containerised.
  - Moving to AWS Mumbai or Azure Central India = new Terraform target, `pg_dump`/logical replication, a DNS cutover.
- **Environments:** local (Docker Compose), staging (smallest sizes), production.
- **Go-live gate:** production is opened to the public only when `Docs/launch-readiness.md` shows READY, including legal sign-off (05 §11; product owner rule 2026-11-27).

## ADR-05 Search: Postgres at launch, switchable to OpenSearch

**Abstraction.** `ISearchService` has two providers:
- `PostgresSearchProvider` (R0)
- `OpenSearchProvider` (later)

Both must pass the same contract and relevance test suite (bilingual corpus, see 05).

**One denormalised document model from day one.** The table `search.search_documents` is the single source for both engines. Each row holds:
- ids
- `result_kind`
- name and text fields in EN, KN and transliterated form
- category ids and aliases
- brand and model
- price type and amount
- stock status and freshness timestamps
- trust and quality scores
- `public_point` (geography)
- `coverage` (geography polygon, for service-area providers; **no private address ever**)
- `is_published`
- `updated_at`

**Sync.**
1. A domain write creates an outbox event in the same transaction.
2. The `SearchIndexer` worker upserts the `search_documents` row.
3. If `search.opensearch.enabled` is on, it also bulk-indexes the row into OpenSearch.
4. Indexing is idempotent by `(doc_id, version)`.

**Engine switch.** The feature flag `search.engine` takes the value `postgres`, `shadow` or `opensearch`.
- `shadow` serves Postgres results, also queries OpenSearch asynchronously, and logs overlap@10 and latency.
- Cutover happens when shadow metrics pass the relevance gate (≥ 90 % on the corpus) and p95 ≤ 500 ms.
- Rollback = flip the flag back.

**Enable procedure.**
1. Provision OpenSearch: self-hosted on Droplets, or managed after the move to AWS.
2. Run the `ReindexAll` job, which streams `search_documents` into the bulk API in batches of 5k.
3. Live sync continues through the outbox.
4. Set the flag to `shadow`, then to `opensearch`.

**Postgres R0 implementation:**
- Generated `tsvector` (simple + unaccent) plus a GIN index.
- `pg_trgm` GIN indexes on names and models for typos.
- A transliteration column built by the app (Kannada script → Latin, plus the reverse for common terms).
- Synonym and alias tables expanded at query time.
- Geo:
  - `ST_DWithin(public_point, origin, r)` with a GiST index
  - `ST_Covers(coverage, origin)` for service areas
- Ranking SQL: `text_score × w1 + distance_decay × w2 + freshness × w3 + trust × w4`. The weights are in configuration and **never** use plan or payment fields.

**When to switch:** any of these sustained over a week:
- search p95 > 400 ms
- `search_documents` > 2 crore rows
- search QPS > ~300
- relevance gaps that need advanced analyzers

## ADR-06 Maps and location: cost-optimised plan

| Need | R0 choice | Paid fallback (capped) |
|---|---|---|
| Map display | **Not needed: no in-app map (ADR-13)** | — |
| Directions | **Deep link to the native maps app** (Google Maps / Apple Maps URL with lat,lng). No routing API | — |
| Area / landmark search | **Own `localities` table** (Bengaluru wards, areas and landmarks in EN + KN + aliases) + self-hosted **Photon** (OSM geocoder) | None: no Google (ADR-13.3). If needed later, a non-Google vendor via `IGeocoder` after legal review |
| Reverse geocode (GPS → area) | PostGIS point-in-polygon on locality/ward boundaries | — |
| Third-party "may sell" data | OSM POIs + seeded data + provider claims (stored first-party with provenance `OSM`, ODbL attribution) | None: no Google (ADR-13.3) |

**Trade-offs.**
- Pros:
  - near-zero variable cost
  - no per-load billing
  - full control and the ability to index the data
  - the Kannada aliases are ours
- Cons:
  - map detail is less polished than Google's
  - OSM house-level addresses in Bengaluru are patchy (acceptable at area/landmark level)
  - we maintain tiles and the geocoder: a monthly extract refresh job
  - lower starting POI coverage, which provider claims fill in

Every maps dependency sits behind an `IMapTiles`, `IGeocoder` or `IPlacesSource` adapter, so switching to a vendor is a configuration change.

## ADR-07 OTP and messaging cost (to optimise further)

- **OTP channel order (configurable):**
  1. WhatsApp authentication template (cheapest per message where available)
  2. SMS via a DLT-registered gateway (MSG91 or similar) as fallback
- Truecaller/one-tap verification can be evaluated later.
- **Hard limits:**
  - per-number, per-IP and per-device OTP throttles
  - daily spend cap per channel, with an alert at 80 %
  - no OTP for guest browsing (D011)
- Push (FCM) is free and is the first channel for all non-OTP notifications. SMS/WhatsApp are used only for high-value provider events (NOT-01).

## ADR-08 Security baseline (R0 must-haves)

- Cloudflare WAF and bot rules, plus API rate limits (Valkey token bucket) per IP, per user and per route group.
- Sessions:
  - short-lived JWT access token (15 min)
  - rotating refresh token, stored hashed
  - step-up OTP for sensitive actions
- Resource-scoped authorization policy on every write. BOLA/IDOR tests run in CI.
- Public DTOs are allowlists. Private addresses live in a separate table with a separate DB role; an automated privacy-leak test suite runs in CI.
- Secrets in DigitalOcean/GitHub encrypted secrets; TLS everywhere; daily backups plus point-in-time restore (managed Postgres).

## ADR-09 Repository layout (monorepo)

```
itsNearby/
  ReqSec/                      requirements (this folder)
  backend/
    ItsNearby.sln
    src/Host.Api/              ASP.NET Core host
    src/Host.Worker/           background worker host
    src/BuildingBlocks/        outbox, jobs, auth, errors, observability
    src/Modules/<Module>/      Identity, Provider, Taxonomy, Catalog, Media, Search,
                               Trust, Engagement, Notifications, Analytics,
                               Entitlements, Admin, Billing(V2)
    tests/                     unit, integration (Testcontainers), architecture, contract
  web/                         Next.js (customer, provider, admin route groups)
  mobile/                      Flutter app
  infra/
    docker-compose.yml         postgres+postgis, valkey, object storage (SeaweedFS), photon, mailpit
    terraform/digitalocean/
  .github/workflows/
```

## ADR-10 Cost estimate (indicative; verify current prices before purchase)

### Monthly running cost

| Item | Dev/Staging | R0 launch | Growth (≈5 lakh DAU) |
|---|---|---|---|
| App compute (API, worker, web) | $12–24 | $40–60 | $400–800 |
| Managed Postgres (+standby / replicas) | $15 | $60 | $500–1,000 |
| Valkey | — (local) | $15 | $60–120 |
| Spaces + CDN (media, tiles) | $5 | $5–10 | $50–150 |
| OpenSearch | — | — | $300–700 (3-node self-hosted or managed) |
| Photon geocoder droplet | — | $12–24 | $48 |
| Cloudflare / Grafana | $0 | $0 | $20–200 |
| **Infra subtotal** | **≈$30–45** | **≈$130–190 (₹11–16k)** | **≈$1.4–3k** |
| OTP / SMS / WhatsApp | ~₹0 (fakes) | ₹5–25k (volume-dependent, capped) | main variable cost |
| Maps | ₹0 | ₹0–2k | ₹0–20k |

### One-time / annual cost

| Item | Cost |
|---|---|
| Google Play developer account | $25 (one-time) |
| Apple Developer Program | $99/year (needed for R1 iOS) |
| Domain | ~₹1–2k/year |
| DLT registration (SMS) | small one-time fees, per gateway |

## ADR-11 Local development prerequisites

These must be installed on the developer machine:
- .NET 10 SDK
- Node.js 22 LTS (with pnpm)
- Flutter stable SDK + Android Studio (SDK and emulator)
- Docker Desktop running
- Git

## ADR-12 Call and Directions require sign-in (supersedes D011)

Status: **Approved by product owner on 2026-11-27.** Supersedes D011 ("public contacts for guests") and every rule derived from it (ID-01 contact part, UX-INV-05, AC-UX-09, SCR-MC-07 ID-01.1, T-06 last sentence).

| Area | Rule |
|---|---|
| Still open to guests | Search, suggestions, categories, branch and offer profiles (name, categories, hours, live status, prices, stock, freshness, ratings, reviews, photos), storefront address text and distance, reports. (No in-app map, ADR-13.) |
| Signed-in only | **Call** (phone numbers) and **Directions**. |
| Phone numbers | Never sent to guests. Public DTOs (`PublicBranchDto.contacts`, `ResultCard.primaryPhone`, SSR HTML, JSON-LD, share text) omit them for unauthenticated requests and return `contactAccess: "SIGN_IN_REQUIRED"`. Signed-in requests get `contactAccess: "AVAILABLE"` and the numbers. |
| Guest taps Call / Directions | OTP sign-in sheet (SCR-MC-18) opens with the copy "Sign in to call or get directions". After success the app returns to the same screen with state preserved and **completes the action** (opens the dialer or maps). Cancel returns with no action. |
| Contact-click analytics | `POST /v1/events/contact-click` requires a session (Auth C). Clicks are still labelled "clicks" (ENG-04). |
| Service-area pros | Unchanged: no Directions at all (LOC-05). Call requires sign-in like everyone else. |
| Unchanged | No booking, payment or chat (D001). Ranking unaffected (D010). |

**Consequences:**
- \+ Stronger anti-scraping of provider phone numbers (T-06).
- \+ Every contact click comes from a verified phone, which makes analytics and abuse detection cleaner.
- − Friction on the core journey: first-time users must complete OTP before contacting anyone. Expect a lower search-to-contact rate. This is a key metric to watch (PRD §10).
- − OTP volume and cost rise (ADR-07, ADR-10). OTP spend caps and alerts matter more.
- − Phone numbers are no longer in SSR/JSON-LD, so search engines can't show "call" rich results.

**Revisit when:** search-to-contact conversion or OTP spend is measured after launch.

## ADR-13 No map display and no "Pick on map" (supersedes D019 map parts, SRCH-06 map toggle, SRCH-07)

Status: **Approved by product owner on 2026-11-27.**

| Area | Rule |
|---|---|
| Removed (customer) | Results map view (SCR-MC-06), list↔map toggle, map pins/clusters, "Search this area", map preview on branch profiles, "Pick on map" in the location picker. |
| Removed (API) | `GET /v1/search/map` (API-20.3) and its rate-limit bucket. |
| Removed (stack) | MapLibre (`maplibre-gl`, `maplibre_gl`), map tiles (PMTiles on Spaces/CDN), map style config. |
| Kept | Results **list only** (still list-first, D019). Distance on storefront cards ("1.2 km"). "Serves your area" for service pros. **Directions** as a deep link that opens Google/Apple Maps outside our app (ADR-06, ADR-12; no map inside our app). Location by GPS, area search, saved places, query text. Shop **address text** on profiles. |
| Provider shop location | Providers still need a precise shop point for distance. It is captured **without a map**; see ADR-13.1 below. |

**Consequences:**
- \+ Simpler apps, smaller downloads, faster cold start (NFR-04).
- \+ No tile hosting or vendor cost: removes ~$5–10/month at launch and the tile refresh job.
- − Users can't see results spatially or browse an area visually. The distance figure and locality name carry that job.
- − Providers can't fine-tune their shop pin on a map. That needs a non-map method (ADR-13.1).

**ADR-13.1 Shop location without a map (approved by product owner on 2026-11-27):** the provider enters the address (line, locality, pincode). The point is captured by **"I'm at this branch now – use my location"** (one-shot GPS, recommended; its words: DEC-112), or by geocoding the typed address (`IGeocoder`) when they are not at the shop. The 300 m address-vs-point check (PROV-04) still applies, and a mismatch goes to moderator review instead of a map confirmation.

~~**ADR-13.2 Google Maps in business registration**~~: **withdrawn on 2026-11-27** by the product owner, because Google's terms restrict storing Google-derived coordinates (legal risk).

**ADR-13.3 No Google Maps Platform anywhere (approved by product owner on 2026-11-27):**

- No Google Maps, Places or Geocoding API is used by any client or server. The only Google touchpoint is the customer's **Directions** deep link, which opens the user's own maps app (no API, no key, no data stored from it).
- No map is shown anywhere in the app, including registration (ADR-13).
- Shop location in registration uses ADR-13.1 with these accuracy safeguards:

| # | Safeguard |
|---|---|
| 1 | **GPS first.** The registration screen leads with "I'm at this branch now – use my location". Points are stored with `location_source = OWNER_GPS` and the GPS accuracy (m). Accuracy worse than 100 m asks the owner to retry outdoors or near the entrance. |
| 2 | **Address fallback.** Not at the shop → type the address (line, landmark, locality, pincode). The point comes from our `IGeocoder` (self-hosted Photon on OpenStreetMap + `localities`), with `location_source = GEOCODED_ADDRESS`. |
| 3 | **Confirm later.** A branch with `GEOCODED_ADDRESS` can be published, but the owner gets a "Confirm this branch's location" task: open the app there and tap once. Until then, the customer card shows distance as "~1.2 km". |
| 4 | **Sanity checks.** Inside the Bengaluru boundary; not (0,0); GPS point > 300 m from the geocoded address → moderator review flag (PROV-04). |
| 5 | **Customer correction.** "Wrong location" reports (RPT-01) raise the branch for review. 3 independent reports → the owner is asked to reconfirm (RPT-02.1). |

All of this is OpenStreetMap (ODbL, attribution required) or owner-supplied data, so we may store it indefinitely.

## ADR-14 India-wide scaling plan (multi-city, then multi-region)

Status: **Proposed (2026-11-27).** Recorded at the product owner's request. Stages 1–2 follow existing approved ADRs. Stages 3–5 need approval when their triggers are reached.

**Principle:** keep one simple system as long as possible and grow in stages without rewrites (ADR-02). Searches are local, so the search workload splits naturally by city. Accounts, businesses, billing and audit stay national.

### 14.1 What is national vs per city

| Data | Placement | Scaling method |
|---|---|---|
| Users, sessions, consents, roles | National (one primary database) | Read replicas; few writes per user |
| Businesses, branches, offers (source of truth) | National, every row tagged with `region_code` | Small, infrequent writes |
| `search.search_documents` | **Per city**: `region_code` (07 SD-7) → Postgres list partitions, later one OpenSearch index per city or city group | A search touches only its city |
| Search events, analytics, notifications, outbox | Monthly partitions (ADR-02) | Aggregate, archive; raw search logs 90 d |
| Media | Object storage + CDN | Served at the edge, never through the API |
| Caches (Valkey) | Per region; keys already include location | No cross-city mixing |
| Localities, boundaries, aliases, categories | Per city as **data** (08 §1) | Adding a city needs no code |

### 14.2 Request path

Cloudflare edge (TLS, WAF, bot rules, CDN) → stateless API servers (auto-scaled) → Valkey caches → **search: resolve `region_code` from the search origin and query only that city** → reads from replicas → writes to the primary → outbox → workers update search within ~60 s (SRCH-X1). Searches (~95 % of traffic) never hit the primary.

### 14.3 Stages and triggers

| Stage | Trigger | Change |
|---|---|---|
| 1 Bengaluru launch (R0) | — | 1 managed Postgres (DO BLR1), 2–3 API, 1 worker, Valkey, Postgres search (ADR-04/05) |
| 2 Bengaluru growth | ~2M offers or ~150 searches/s peak | Read replicas, more API/worker replicas, index tuning |
| 3 Additional cities | Product decision to launch a city | City data (localities, boundaries, aliases, taxonomy), `search_documents` partitioned by `region_code`, city selector UI. Single region (Indian cities are ~20–50 ms from BLR) |
| 4 Heavy search | Any ADR-05 trigger for a week: p95 > 400 ms, > 2 crore docs, > ~300 searches/s | OpenSearch, an index per city or city group, shadow → cutover by flag. Optionally split Search, Notifications and Analytics into separate deployments (module boundaries allow it) |
| 5 National scale | Multi-crore users, or a resilience requirement for a second region | Second Indian region (north/west + south). Requires moving from DigitalOcean (BLR1 only) to AWS or Azure (multiple Indian regions) via ADR-04 portability: new Terraform target, logical replication, DNS cutover |

Sizing reference: 1 crore DAU × 4 searches ≈ 450 searches/s average, ~1,500/s peak.

### 14.4 Two-region model (stage 5)

- **Search and caches are regional:** each region serves its nearby cities from its own search indexes.
- **Single primary database** for accounts and writes. The other region holds a live replica for reads and disaster recovery (RPO ≤ 1 h, RTO ≤ 4 h, NFR-07). **No multi-primary writes.** Writes are rare enough that one primary suffices.
- **Routing:** Cloudflare load balancing to the nearest healthy region, with automatic failover.
- **Data residency:** both regions in India (05 §4).

### 14.5 Invariants at every stage

Ranking never uses money (D010). Private addresses never enter search data (LOC-05). Each city has its own locality data, aliases and language support. Performance history and relevance are measured **per city**. The launch gate (05 §11) applies to each new city's public launch.

### 14.6 Prerequisites before stage 3+ (not needed for R0)

1. **More languages** beyond EN + KN (Tamil, Telugu, Hindi, Marathi…) in the search pipeline and UI (extends D013).
2. **City selector** in the location picker (deferred until a second city).
3. **Cloud provider choice** for stage 5 (AWS vs Azure), decided by stage 4.
4. Per-city launch checklist derived from `Docs/launch-readiness.md`.

**Revisit when:** stage-2 metrics are reached, or a second city is planned.

## ADR-15 Local object storage: SeaweedFS replaces MinIO   (APPROVED 2026-11-29)

Local dev and CI only; staging/production keep Spaces (ADR-04). MinIO stopped publishing images. Full record: [`Docs/adr/ADR-15-local-object-storage.md`](../Docs/adr/ADR-15-local-object-storage.md).

## Open items carried forward

| Item | Status |
|---|---|
| Brand/domain (OD-01) | Working name "itsNearby" |
| OTP/WhatsApp vendor final choice (OD-05) | Adapter with dev fake until chosen |
| Priority neighbourhoods (OD-02) | Build default: Whitefield, Koramangala, Jayanagar, Indiranagar, HSR Layout (provisional) |
| Exact launch taxonomy (OD-03) | Seed from the four priority clusters in 01 |
| Legal/privacy review (OD-11) | Required before public launch |
