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
| Data access | EF Core 10 (writes and migrations) and Dapper (search and other hot read paths); Npgsql + NetTopologySuite |
| Worker | Separate .NET worker host (outbox dispatch, indexing, jobs, notifications) |
| Database | PostgreSQL 16 + PostGIS 3, `pg_trgm`, `unaccent` |
| Cache / rate limit | Valkey/Redis (OTP throttles, rate limiting, hot profile cache) |
| Web | **Next.js 15 (React, TypeScript)**: customer SSR site, provider dashboard and admin console as separate route groups |
| Mobile | **Flutter** (Android first, then iOS), one app with customer and provider modes |
| Maps rendering | MapLibre (`maplibre_gl` for Flutter, `maplibre-gl` for web) |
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
| Map display | MapLibre + **self-hosted OpenStreetMap vector tiles** (Protomaps PMTiles extract for Karnataka on Spaces/CDN) | MapTiler / Ola Maps tiles via adapter |
| Directions | **Deep link to the native maps app** (Google Maps / Apple Maps URL with lat,lng). No routing API | — |
| Area / landmark search | **Own `localities` table** (Bengaluru wards, areas and landmarks in EN + KN + aliases) + self-hosted **Photon** (OSM geocoder) | Google Places Autocomplete, only in provider onboarding, budget-capped |
| Reverse geocode (GPS → area) | PostGIS point-in-polygon on locality/ward boundaries | — |
| Third-party "may sell" data | OSM POIs + seeded data + provider claims (stored first-party with provenance `OSM`, ODbL attribution) | Google Places only if licensing permits; never cached against terms |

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
    docker-compose.yml         postgres+postgis, valkey, minio, photon, mailpit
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

## Open items carried forward

| Item | Status |
|---|---|
| Brand/domain (OD-01) | Working name "itsNearby" |
| OTP/WhatsApp vendor final choice (OD-05) | Adapter with dev fake until chosen |
| Priority neighbourhoods (OD-02) | Build default: Whitefield, Koramangala, Jayanagar, Indiranagar, HSR Layout (provisional) |
| Exact launch taxonomy (OD-03) | Seed from the four priority clusters in 01 |
| Legal/privacy review (OD-11) | Required before public launch |
