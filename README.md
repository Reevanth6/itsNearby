# itsNearby

**Bengaluru-first discovery platform for local products, shops and services.** Customers search in English, Kannada or transliterated Kannada ("nalli repair") and find exact products, services and nearby businesses. They then **call or get directions** directly. The platform handles **no transactions** in V1: no payments, booking, checkout, delivery or chat (D001).

> The name people see is *PeekNear* for now (DEC-103, not confirmed; domain still open, OD-01). itsNearby stays the name of the repo, the code and the database.
> First release target **R0 MVP: 2027-01-01** (ADR-01).

---

## Table of contents

1. [Product summary](#1-product-summary)
2. [Requirements set (ReqSec)](#2-requirements-set-reqsec)
3. [Product invariants](#3-product-invariants-never-break-these)
4. [Release plan and scope](#4-release-plan-and-scope)
5. [Functional requirements overview](#5-functional-requirements-overview)
6. [V2: monetization and lifecycle](#6-v2-monetization-and-lifecycle)
7. [Non-functional requirements](#7-non-functional-requirements)
8. [Architecture](#8-architecture)
9. [Repository layout](#9-repository-layout)
10. [Getting started](#10-getting-started)
11. [What the base project contains today](#11-what-the-base-project-contains-today)
12. [Conventions for contributors](#12-conventions-for-contributors)
13. [Open decisions (provisional build defaults)](#13-open-decisions-provisional-build-defaults)
14. [Glossary](#14-glossary)

---

## 1. Product summary

| Area | What it means |
|---|---|
| **Discovery** | Search products, services and shops across all of Bengaluru. The radius starts at **5 km** and expands to **10, 20 and 50 km**; the user can override it (D003). Results are a **list only**, with no in-app map (ADR-13). Directions open Google/Apple Maps. |
| **Trust** | Provider-confirmed **exact catalog matches** rank and are labelled ahead of "may carry" potential sellers and third-party listings (D002). Price, stock, service details and live status each carry their **own freshness timestamp** (D017). |
| **Contact** | Anyone can search and view listings, but **Call and Directions require OTP sign-in** (ADR-12, supersedes D011). A guest who taps Call is signed in and then the call starts. Directions deep-link to the native maps app. |
| **Location** | Device location, manual locality or a saved location. **No background tracking** (D029). Service-area-only providers' private addresses are **never exposed** (D008, LOC-05). |
| **Providers** | Claim or create a listing, with ownership verification and anti-hijack controls (D004, D016). Multi-branch businesses with owner/staff roles (D005). Catalog by manual entry, templates or CSV/XLSX import (D026). Optional AI image help (D027). Notifications (D021) and privacy-preserving analytics (D022). |
| **Fair ranking** | Organic ranking is relevance-based and **never** depends on subscription tier or payment (D010, D023). The free tier is permanent. |
| **Languages & clients** | English + Kannada (D013). Android, iOS and web (D014). One mobile app with Customer and Provider modes, plus a provider web dashboard (D015). |

## 2. Requirements set (ReqSec)

The source requirement documents are the three `.docx` files in [Docs/](Docs/). They are expanded into testable, ID-traceable Markdown in [ReqSec/](ReqSec/):

| File | Use it for |
|---|---|
| [00_README_Index_and_Traceability.md](ReqSec/00_README_Index_and_Traceability.md) | Index, glossary, traceability matrix (source ID → section), consolidated open-decision register |
| [01_Functional_Requirements_V1.md](ReqSec/01_Functional_Requirements_V1.md) | V1 behaviour and business rules: ID, LOC, SRCH, PROV, CAT, IMG, REV, RPT, ENG, NOT, ANA, ENT, OPS; journeys J01–J10 |
| [02_UX_Screens_and_Clients.md](ReqSec/02_UX_Screens_and_Clients.md) | Design system, i18n, analytics events, screens (`SCR-MC-*` mobile customer, `SCR-MP-*` mobile provider, `SCR-WC-*` web customer, `SCR-WP-*` web provider, admin), UI state machines, accessibility |
| [03_Architecture_Data_API.md](ReqSec/03_Architecture_Data_API.md) | **Authoritative** for schema (DDL), table/field names, REST endpoints (`API-xx.y`), error codes, enums, events, state machines (`SM-xx`) |
| [04_V2_Monetization_and_Lifecycle.md](ReqSec/04_V2_Monetization_and_Lifecycle.md) | V2 (D031–D038): wallet, credits, payments, postpaid, refunds, account vs business closure, unmanaged listings, ownership transfer |
| [05_NFR_Security_Testing_Operations.md](ReqSec/05_NFR_Security_Testing_Operations.md) | NFR-01..14, threat model, authZ matrix, DPDP data inventory/retention, observability, CI/CD, test strategy, go/no-go checklist |
| [06_Architecture_Decisions_and_Costs.md](ReqSec/06_Architecture_Decisions_and_Costs.md) | **Approved ADRs (2026-11-27). Overrides 01–05 on conflict**: release plan, .NET 10 stack, DigitalOcean BLR1, search strategy, maps, OTP cost, costs |

| [08_Taxonomy_Catalog.md](ReqSec/08_Taxonomy_Catalog.md) | **Approved category catalog (2026-11-27)**: 26 admin-managed groups, ~400 business types, category behaviour rules, restricted and blocked categories |
| [07_Search_Architecture.md](ReqSec/07_Search_Architecture.md) | **Approved search design (2026-11-27)**: how search data is stored and how location-based retrieval and ranking run |

**Precedence when documents disagree:** `06` (ADRs) > invariants in `01 §0.1`, `02 §0.2`, `04 §0` > `03` (data/API names) > everything else.
Enums are stored in `UPPER_SNAKE` (e.g. `PENDING_OWNER_APPROVAL`); PascalCase names in 02/04 are the same values.

**Definition of done for any requirement** (PRD §15, 05 §8/§11): implementation + automated tests + API contract + observability + accessibility/localization + documentation.

## 3. Product invariants (never break these)

1. **Discovery only in V1.** No payments, booking, checkout, delivery or chat (D001).
2. **Ranking ignores money.** The ranking function takes no plan, payment or entitlement input. The Search module must not depend on `Entitlements` or `Billing` (D010, SRCH-04.1); an architecture test enforces this.
3. **Exact before potential.** Offers that name what was asked for > businesses of that kind > related results > `POTENTIAL_SELLER` (D002, DEC-117). Potential-seller cards are always last and **never** show price, stock, model or "availability confirmed" (SRCH-01.1, SRCH-05.1). A search that asks for a shop ("grocery store") lists the shops before the offers, and a business that only comes to you between them (DEC-110).
4. **Private addresses never leak.** For `SERVICE_AREA_ONLY` branches, no public endpoint returns coordinates, address text or distance; only `coversYourArea` (LOC-05.1).
5. **Public DTOs are allowlists.** Persistence entities are never serialized (ARC-02.5).
6. **Third-party data is labelled unverified**, kept separately with provenance and cache expiry, and never copied into first-party columns (ARC-06.5).
7. **Freshness is per field.** Price, stock and service details have independent timestamps and Fresh → Aging/Stale → Expired policies (CAT-06, OD-07).
8. **Privileged actions are audited synchronously** in the same transaction, in append-only tables (ARC-05).
9. **V2 is behind feature flags, default OFF.** Real-money wallet stays off until legal/GST sign-off (04 §13).
10. **Ownership transfer requires the existing owner's approval**; the only alternative is a support-reviewed exception (D038 revised).

## 4. Release plan and scope

| Release | Target | Scope (ADR-01) |
|---|---|---|
| **R0 MVP** | **2027-01-01** | Guest search (EN/KN/transliterated, typo-tolerant, list + map, 5/10/20/50 km); public business/branch profiles, hours, holidays, live status with expiry, Call and Directions; OTP login; create/claim business; admin verification queue; manual catalog entry, price types, freshness timestamps; basic reviews and reports; saved businesses and recent searches; owner and branch-manager roles; taxonomy + verification admin consoles, audit log; **Flutter Android + Next.js web** |
| R1 | Jan 2027 | iOS, staff roles and invitations, report moderation workflow, provider replies |
| R2 | Feb 2027 | CSV/XLSX import, templates, image pipeline + optional AI, provider analytics |
| R3 | Mar 2027 | Availability alerts, push/SMS/WhatsApp orchestration, appeals, entitlements |
| R4 | Q2 2027 | V2: wallet, metering, invoicing, refunds, lifecycle, ownership transfer (flags, shadow ledger first) |

**Cut rule:** schema and API contracts for later releases may exist early, but their UI stays behind feature flags.

## 5. Functional requirements overview

Full detail, acceptance criteria and edge cases are in [01](ReqSec/01_Functional_Requirements_V1.md); APIs are in [03 §4](ReqSec/03_Architecture_Data_API.md).

| Group | IDs | Summary | Key APIs |
|---|---|---|---|
| Identity & access | ID-01..05 | Guests browse freely. Phone OTP login (6 digits, 5 min TTL, 5 attempts, resend limits). Opaque/JWT sessions with rotating refresh and step-up OTP. Roles: Customer, Owner, Branch Manager, Catalog Editor, Moderator, Support, Admin. Consents, account deletion/export. | `POST /v1/auth/otp/challenges`, `POST /v1/auth/otp/verify`, `GET /v1/me` |
| Location | LOC-01..05 | Device, manual locality or saved location; adaptive radius; Bengaluru boundary; private-address protection. | `GET /v1/localities`, `GET /v1/geocode/reverse` |
| Search | SRCH-01..08 | Hybrid text + geo search; EN/KN/transliteration normalization and synonyms; location parsed from query ("near Whitefield") with confidence; tiered relevance ranking; filters; "did you mean". | `GET /v1/search`, `/v1/search/suggestions`, `/v1/search/filters`, `/v1/discovery/home` |
| Providers | PROV-01..07 | Create or claim a business; verification with evidence; physical / service-area / hybrid branches; public contacts; hours, special hours, emergency availability; live status with automatic expiry; category proposals. | `/v1/provider/businesses`, `/v1/provider/branches/{id}/hours`, claims |
| Catalog | CAT-01..07 | Products and services; price types (FIXED, STARTING_AT, RANGE, QUOTE…); stock status; independent freshness; templates; CSV/XLSX import with validation and preview. | `/v1/provider/.../offers`, `/v1/catalog/templates`, imports |
| Images | IMG-01..03 | Signed uploads, malware scan, variants via CDN, optional AI cleanup/classification that the provider must accept. | `/v1/media` |
| Reviews | REV-01..03 | Structured reviews (stars + dimensions), one per user per branch, provider replies, platform and third-party ratings never merged. | `/v1/branches/{id}/reviews` |
| Reports | RPT-01..02 | Structured reports (wrong info, closed, fake…), moderation cases and decisions, appeals. | `/v1/reports`, `/v1/admin/...` |
| Engagement | ENG-01..04 | Unified home; saved businesses and locations; recent searches; availability alerts; contact-click events. | `/v1/me/locations`, `/v1/me/favorites`, `/v1/events/contact-click` |
| Notifications | NOT-01..02 | Preferences; channel order push → in-app → WhatsApp → SMS; templates; delivery tracking. | `/v1/me/push-devices`, provider notification settings |
| Analytics | ANA-01..02 | Privacy-preserving provider analytics (views, calls, directions, demand) from aggregates only. | provider analytics endpoints |
| Entitlements | ENT-01..02 | Permanent free tier; feature/quota entitlements that never affect ranking. | — |
| Operations | OPS-01 | Admin/moderator consoles with least privilege, strong authentication and full audit. | `/v1/admin/*` |

User journeys **J01–J10** are described step by step in [01 §14](ReqSec/01_Functional_Requirements_V1.md).

## 6. V2: monetization and lifecycle

All V2 features are flag-gated (`v2_*`, default OFF) and return `404 feature_disabled` while off. See [04](ReqSec/04_V2_Monetization_and_Lifecycle.md).

| Group | IDs | Summary |
|---|---|---|
| Monetization | V2-MON-01..03 | Usage-based premium features from a versioned price catalog (1 credit = ₹1, provisional) |
| Wallet | V2-WAL-01..04 | Prepaid credit lots (purchased / promotional / adjustment), reservations, double-entry ledger, promotional expiry |
| Billing | V2-BIL-01..03 | Approved postpaid accounts, monthly invoices, credit limits |
| Refunds | V2-REF-01..03 | Refund requests, decisions and transactions |
| Lifecycle | V2-LIF-01..04 | Account closure ≠ business closure; orphaned listings become **Unmanaged** and can be reclaimed (D036, D037) |
| Ownership | V2-OWN-01..04 | Transfers need existing-owner approval with step-up; support exception with two-person review (D038) |
| Audit | V2-AUD-01 | Financial and security audit trail |

## 7. Non-functional requirements

Measurement methods are in [05 §1](ReqSec/05_NFR_Security_Testing_Operations.md).

| ID | Requirement | Target |
|---|---|---|
| NFR-01 | Search latency | p95 ≤ 500 ms |
| NFR-02 | API latency (non-search) | p95 ≤ 300 ms |
| NFR-03 | Availability | 99.9 % monthly |
| NFR-04 | Mobile cold launch | p95 ≤ 3 s on mid/low-end Android |
| NFR-05 | Search relevance | ≥ 90 % on curated bilingual set (nightly in CI) |
| NFR-06 | Critical alerts | fire within 5 min |
| NFR-07 | Backup/recovery | RPO ≤ 1 h, RTO ≤ 4 h |
| NFR-08 | Security | TLS 1.2+, secrets manager, encryption at rest + column encryption, least privilege, OTP limits, upload scanning |
| NFR-09 | Observability | OpenTelemetry logs/traces/metrics with PII redaction |
| NFR-10 | Deployment safety | CI/CD, expand/contract migrations, flags, rollback ≤ 15 min |
| NFR-11 | Accessibility & localization | WCAG 2.1 AA, ≥ 48 dp targets, Kannada font bundled, all strings externalized |
| NFR-12 | Cost discipline | budget alarms, per-provider quotas, cheapest channel first |
| NFR-13 | Scalability | load-tested; horizontal scale without rewrite (long-term goal 10 crore users, ADR-02) |
| NFR-14 | Privacy/compliance | India DPDP, retention, consent; legal sign-off is a go/no-go item |

**Security baseline for R0 (ADR-08):** Cloudflare WAF and bot rules; rate limits per IP, user and route group; 15 min access tokens + rotating hashed refresh tokens; step-up OTP for sensitive actions; resource-scoped authorization with BOLA/IDOR tests in CI; private addresses in a separate table with a separate DB role; a privacy-leak test suite in CI.

## 8. Architecture

| Layer | Choice (ADR-03) |
|---|---|
| API | ASP.NET Core **.NET 10**, **modular monolith**, REST + OpenAPI, Minimal APIs grouped per module |
| Data access | Forward-only SQL migrations (`infra/db/migrations`) and **Dapper** for reads and writes (DEC-004); Npgsql + NetTopologySuite |
| Worker | Separate .NET worker: transactional **outbox** dispatch, jobs, indexing, notifications |
| Database | **PostgreSQL 16 + PostGIS 3**, `pg_trgm`, `unaccent`, `citext`, `pgcrypto` |
| Cache / rate limits | Valkey (Redis-compatible) |
| Search | `ISearchService`: Postgres provider at launch, switchable to **OpenSearch** via the `search.engine` flag (`postgres` → `shadow` → `opensearch`) (ADR-05) |
| Web | **Next.js 15** (React, TypeScript): customer SSR site, provider dashboard, admin console |
| Mobile | **Flutter**: one app with Customer and Provider modes (Android first) |
| Maps | **No in-app map** (ADR-13). Own `localities` table, Photon geocoder, PostGIS distances, and native-maps deep links for directions (ADR-06) |
| Hosting | DigitalOcean **Bangalore (BLR1)**: managed Postgres, Valkey, Spaces + CDN. Portable to AWS/Azure through Terraform and S3-compatible APIs (ADR-04) |
| Observability / edge | OpenTelemetry → Grafana Cloud; Cloudflare DNS/TLS/WAF |

**Module rules (ARC-02):**
- Each module owns one Postgres schema.
- Other modules may reference only a module's `*.Contracts` assembly.
- No module writes another module's tables. Cross-module reads use `v_public_*` views.
- Side effects travel through in-process contracts or **outbox events written in the same transaction**.

| Module | Schema | Responsibility |
|---|---|---|
| Identity | `identity` | Users, OTP, sessions, step-up, roles, invitations, consents |
| Provider | `provider` | Businesses, branches, claims, verification, hours, live status, service areas |
| Taxonomy | `taxonomy` | Categories, translations, aliases, synonyms, localities, freshness policies |
| Catalog | `catalog` | Items, offers, price/stock confirmations, templates, imports |
| Media | `media` | Uploads, variants, AI suggestions |
| Search | `search` | Denormalised `search_documents`, query interpretation, ranking |
| Trust | `trust` | Reviews, replies, reports, moderation, appeals |
| Engagement | `engagement` | Saved locations, favorites, history, alerts |
| Notifications | `notify` | Preferences, templates, deliveries, push devices |
| Analytics | `analytics` | Event ingest and daily aggregates |
| Entitlements | `entitle` | Plans, entitlements, feature flags |
| Admin | `admin` | Audit events, admin actions |
| Billing (V2) | `billing` | Wallet, ledger, payments, invoices, refunds |
| *(shared)* | `platform` | Outbox, inbox, jobs, dead letters, idempotency keys, rate limits, third-party cache |

**External services** (OTP, SMS, WhatsApp, push, geocoder, places, AI, storage, malware scan, payment gateway) sit behind adapter interfaces with **local fakes**. Fakes refuse to start in Production (ARC-06.3).

## 9. Repository layout

```
itsNearby/
├─ ReqSec/                         requirements (00–06)
├─ Docs/                           source .docx: PRD, system architecture, V2 decisions
├─ Skill/                          role skills for agents (PO, developer, tester, architect, devops, security, UX, relevance)
├─ backend/
│  ├─ ItsNearby.slnx               solution
│  ├─ Directory.Build.props        net10.0, nullable, warnings as errors
│  ├─ Directory.Packages.props     central package versions
│  ├─ Dockerfile                   builds API or worker image
│  ├─ src/
│  │  ├─ Host.Api/                 ASP.NET Core host (pipeline, health, OpenAPI, module wiring)
│  │  ├─ Host.Worker/              outbox dispatcher (+ jobs later)
│  │  ├─ BuildingBlocks/
│  │  │  ├─ ItsNearby.SharedKernel/   ids (UUIDv7), clock, errors, Result, paging, geo
│  │  │  ├─ ItsNearby.Contracts/      integration event envelope + handler interface
│  │  │  ├─ ItsNearby.Infrastructure/ IModule, DB, SQL migrator, outbox writer, flags, problem+json, correlation
│  │  │  └─ ItsNearby.Adapters/       external-service interfaces + Fakes/
│  │  └─ Modules/<Name>/ItsNearby.Modules.<Name>[.Contracts]/   13 modules
│  └─ tests/
│     ├─ ItsNearby.UnitTests/
│     └─ ItsNearby.ArchitectureTests/  module-boundary + ranking-independence rules
├─ web/                            Next.js 15 (src/app/[locale] customer, /provider, /admin)
├─ mobile/                         Flutter app (lib/core, lib/features/{customer,provider})
├─ infra/
│  ├─ docker-compose.yml           postgis, valkey, object storage (SeaweedFS), mailpit; api/worker, photon (opt profiles)
│  ├─ scripts/local-stack-smoke.sh  cold-start smoke test of the compose stack (ST-002)
│  ├─ db/migrations/               ordered SQL migrations (0001 bootstrap … 0006)
│  └─ terraform/digitalocean/      BLR1 baseline (skeleton)
├─ .github/workflows/ci.yml        backend, migrations, local-stack, perf, web, mobile, mobile-device jobs
├─ .github/workflows/nightly.yml   the NFR-05 relevance corpus (ST-034)
├─ .github/workflows/weekly-perf.yml  the 5-lakh perf baseline (ST-034, DEC-023)
├─ .github/dependabot.yml          weekly SHA-pinned action updates (14-day cooldown)
└─ .env.example
```

## 10. Getting started

### Prerequisites (ADR-11)

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js 22 LTS](https://nodejs.org/) with pnpm (`corepack enable`)
- [Flutter stable](https://docs.flutter.dev/get-started/install) + Android Studio (SDK and emulator)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (running)
- Git

### 1. Start dependencies

```bash
cp .env.example .env
docker compose -f infra/docker-compose.yml up -d     # postgres+postgis, valkey, object storage, mailpit
```

### 2. Run the API and worker

```bash
cd backend
dotnet build ItsNearby.slnx
dotnet test ItsNearby.slnx
dotnet run --project src/Host.Api       # http://localhost:5080, applies migrations in Development
dotnet run --project src/Host.Worker    # in another terminal
```

Check it works:

| URL | Expect |
|---|---|
| http://localhost:5080/health/live | `{"status":"live"}` |
| http://localhost:5080/health/ready | `{"status":"ready","migrations":N}`, where N is the number of files in `infra/db/migrations` |
| http://localhost:5080/v1/categories?lang=kn | the root categories, with their Kannada names |
| http://localhost:5080/v1/localities?q=kora | Koramangala with its centroid |
| http://localhost:5080/openapi/v1.json | OpenAPI document |
| http://localhost:5080/v2/billing/wallet | `404` problem+json `feature_disabled` |

Or run everything in containers: `docker compose -f infra/docker-compose.yml --profile app up -d --build`.
To check the whole stack from an empty database (what CI's `local-stack` job runs): `bash infra/scripts/local-stack-smoke.sh`.
Object storage is SeaweedFS with an S3 API on http://localhost:9000 (ADR-15; dev credentials in `infra/seaweedfs/s3.json`).

### 3. Run the web app

```bash
cd web
pnpm install
pnpm dev            # http://localhost:3000 → redirects to /en ; /kn for Kannada ; /provider ; /admin
pnpm test && pnpm build && pnpm e2e   # Playwright; first time: pnpm exec playwright install chromium
```

If `next dev` creates `web/src/app/layout.tsx` ("Generated by Next.js"), delete it: the root layouts live in the
`[locale]` and `(console)` route groups, and the generated one makes every page `lang="en"`. The web test
`src/app/no-root-layout.test.ts` fails while it exists.

### 4. Run the mobile app

The repo contains `lib/`, `test/` and `pubspec.yaml`. Generate the platform folders once:

```bash
cd mobile
flutter create --org app.itsnearby --platforms android,ios .
flutter pub get
flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5080   # Android emulator → host API
```

`WEB_BASE_URL` (default `http://10.0.2.2:3000`, the web's `pnpm dev`) is where the sign-in screen opens the Terms and
Privacy Notice. A release build refuses to start unless both URLs are `https://` (ST-005, ST-014).

After generating, keep `AndroidManifest.xml` free of background-location permissions (D029, ARC-07.6). Add only `ACCESS_FINE_LOCATION`/`ACCESS_COARSE_LOCATION` and `INTERNET`.

## 11. What the base project contains today

| Area | Done | Next (R0 backlog, see 05 §10) |
|---|---|---|
| Backend structure | Solution, 2 hosts, 4 building blocks, 13 modules × (impl + Contracts), central packages | The modules not built yet, story by story ([backlog](Docs/delivery/backlog.md)) |
| Request pipeline | Correlation id, problem+json errors, guest rate limit, health, OpenAPI, dev OTP inbox, JWT authentication (ST-010); the default policy needs a live session and the required consents (ST-016, ST-033); a staff policy for admin endpoints (moderator or platform admin, ST-033) | Business role policies (ST-050), idempotency, localization, Valkey limiter |
| Database | Bootstrap (extensions, 14 schemas, search config, triggers), `platform` tables, full `taxonomy` DDL with category behaviour profiles (0013) and home shortcuts (0014), the 08 launch catalog (0015: 375 categories under 25 clusters with EN and draft KN names, aliases, behaviour profiles, saree and class attributes, grocery and class freshness), the Bengaluru gazetteer and service region (0016: 1,632 OSM localities with EN, KN where OSM has it, aliases, pincodes and area; region `BLR`), the search read model (0017: `search.search_documents` with the 07 §3.8 delta and `search_index_state`, the search text normaliser, Taxonomy's `v_public_category_terms` view), query vocabulary the 01 §3.2 examples name (0018: the `pakka` filler, the `ನಲ್ಲಿ` / `nalli` Plumbing aliases), search retrieval (0019: tsquery aggregates and the `search.query_interpretations` sample), JIT off for the database (0020, ADR-16), search history and its recording setting (0021), staff role assignments (0022: `identity.role_assignments`), zero-result counts (0023, filter names 0024), location cells on search documents and the GIN indexes that include them (0025, DEC-024), the reach box and filter indexes for place queries (0026), fewer planner statistics of the search titles (0027, DEC-025), when a session signed in (0028, BUG-014), one spelling for the phone of a sign-in code (0029, BUG-015), anonymous counts of searched catalog names (0031, ST-037), the provider read tables of 03 §3.2 with `provider.v_public_branches` (0032, ST-040: public branches only, no private or service-area location), claims on a business with their append-only status history (0033, ST-050), branch availability for the open-now and live-status filters (0034, with the zero-result filter names widened in 0034 and 0035, ST-040) ST-041 adds `analytics.analytics_events` partitioned by month (0036, 03 §3.9); ST-050 adds uploaded files and their scan (0037, `media.media_assets`) and claim evidence with verification cases (0038), claim appeals and responses (0039), claim evidence retention (0040) and the files an appeal sends (0066, ST-093), and the daily count of sign-in codes (0067, ST-094); ST-051 adds branch locations, the sealed private address and the append-only location changes (0051), and the append-only phone changes with the branch's contact review flag (0052); ST-060 slice 1 adds the Catalog tables (0056: `catalog.catalog_items`, `offers` with a free-text price unit, MRP, minimum hours, attributes and class batches, the price history and the stock and service confirmations, append-only except the purge's and retention's own cases, checked by trigger on the rows) and `category_profiles.are_batches_allowed`; ST-060 slice 2 adds `catalog.v_public_offers` (0059: published, current offers of a public branch under their own business, with no SKU, quantity, actor or location) and `management_changed_at` in `provider.v_public_branches`; ST-060 slice 3 adds the offer card's price columns on `search.search_documents` and `search.branch_offer_reindex`, which coalesces a branch's offer reindexes (0060). Starter listings from OpenStreetMap behind a switch that is off (ST-083, 0094). | the provider claim and private-address DDL (ST-050, ST-051), catalog, trust and the rest of the identity and engagement DDL from 03 §3 |
| Endpoints | `GET /v1/categories` (with `cluster` and search `q`), `GET /v1/categories/{id}` (behaviour profile; ENUM attributes with EN/KN labels, DEC-062), `GET /v1/category-clusters` (with `shortcuts=true` for the home), these three from an in-memory taxonomy cache; `GET /v1/localities` (ranked, with area), `GET /v1/geocode/reverse` (with the outside-Bengaluru check) and `GET /v1/geocode/approximate-area` (web IP hint), OTP sign-in, refresh and logout (API-10.1–10.5), `GET /v1/search` (ST-032), `GET /v1/discovery/home` (the verified businesses nearby, ST-119), `GET /v1/search/suggestions`, `GET`/`DELETE /v1/me/search-history` with its recording setting, `GET /v1/admin/search/zero-results` (ST-033; `/v1/me` lists roles), `GET /v1/branches/{id}` and `GET /v1/businesses/{id}` (ST-040: public profiles with hours, open now and its next change, live status with expiry, the guest contact variant, `no-store`), flag-gated `/v2` ST-041: a branch profile and search cards carry contacts and Directions for signed-in users with consents (API-21.0), and `POST /v1/events/contact-click` (API-21.6); `POST /v1/events/client-error` takes a fault in the web from anyone's browser, or in the Android app (ST-088). Sitemap data for the web (ST-042, DEC-042, DEC-043, guest, cached an hour): `GET /v1/sitemap/branches` (public branches by cursor), `GET /v1/sitemap/category-localities` (the counted category × locality pairs) and `GET /v1/sitemap/category-localities/{categorySlug}` (one category's areas, busiest first, named in the page language). Branches of a business (ST-051 slice 1): `POST /v1/provider/branches` and `GET`/`PATCH /v1/provider/branches/{id}` with the shop's GPS or geocoded point checked against its address, its locality and Bengaluru, a pending point for a published shop moved far, and a service-area provider's sealed private address; `POST /v1/provider/geo/geocode-address`, an address preview for whoever may set a shop's location, counted with address saves (ST-051); `PUT /v1/provider/branches/{id}/service-areas` (a radius the server centres, localities with boundaries, or a simplified polygon, all clipped to Bengaluru) and `PUT …/contacts` (a verified branch's phone changes audited, the 4th in 30 days flagged for staff), ST-051 slice 3; `POST …/publish` (the owner, every failing check listed in `errors[]`, a DRAFT business published with its first branch), `POST …/unpublish` and `POST …/archive` (reason codes, an archived branch 404 everywhere and its private address deleted), each audited and sending `BranchUpdated` for a public branch, ST-051 slice 4a; the staff lists of flagged branches, ST-051 slice 5: `GET /v1/admin/branch-locations` and `GET /v1/admin/branch-contacts` (oldest flag first, 50 a page, the last 5 changes with the role their maker holds now), one item each at `…/{branchId}`, and `POST …/{branchId}/decision` (moderators and platform admins with the staff factor, Idempotency-Key and If-Match, reason codes and a note, refused to staff tied to the business, audited). For the provider dashboard (ST-053 slice a1): `GET /v1/provider/businesses/{id}/branches` (the branches the caller may see, with publish blockers, hours present and live status), the branch read with its hours, special hours and live status, and `GET /v1/provider/branches/{id}/public-preview` (exactly the public profile, for a draft too); ST-053 slice a2: `PUT …/branches/{id}/hours`, `POST`/`DELETE …/special-hours`, `PUT`/`DELETE …/live-status` (1, 2 or 4 h or until closing, history kept, EVT-11; the PUT Idem, both with an optional live-status tag `If-Match`, ST-054) and `POST /v1/provider/businesses/{id}/operational-status` (owner only, permanently closed one-way, EVT-13), each with its limits and audit; for the phone (ST-054), `GET /v1/provider/branches/{id}/schedule` (no address; open now and "until closing") and `GET /v1/provider/live-status-options` and MeDto `hasProviderOnboarding`; branch contacts take `isPublic` (an email private unless chosen); ST-053 slice b0a: `GET /v1/provider/businesses` and `GET`/`PATCH /v1/provider/businesses/{id}` for everyone with a role on the business (only the owner edits, and a verified business's new name waits for staff review, DEC-055); ST-053 slice b0b: `GET /v1/admin/business-renames`, one item at `…/{businessId}` and `POST …/{businessId}/decision` (moderators and platform admins with the staff factor, Idempotency-Key, `requestedAt` as the fencing token, approve or reject with a reason code and note, refused to staff tied to the business, audited, the replaced names kept for staff, DEC-056), with the console page `/admin/business-renames`; a business's website (ST-121, DEC-107): the link an owner saves waits for staff, who read it at `GET /v1/admin/business-websites` and `…/{businessId}`, and approve, refuse or stop showing it with `POST …/{businessId}/decision` and `…/removal` (the same roles and key, naming the link they read); a branch's public read says `hasWebsite` to a guest and gives `website` to a signed-in customer. Draft offers (ST-060 slice 1): `POST /v1/provider/offers`, `GET`/`PATCH /v1/provider/offers/{id}` and `GET /v1/provider/branches/{id}/offers` for a branch's owner, manager, catalog editor or open draft's creator (404 to anyone else, first), with price types, unit, stock, batches and attributes checked against the category, no phone, email or link in public text, item find-or-create by identity key, per-branch and per-business limits, freshness in five states, and a per-user limit of 120 writes a minute on every `/v1/provider/` write. Offer status and confirmations (ST-060 slice 2): `POST …/offers/{id}/publish` and `…/pause` and `DELETE …/offers/{id}` at the version read (every failing publish check in `errors[]`; only an owner or staff publishes; a suspended offer stays), `POST …/offers/{id}/confirm` (price, stock or service details, Idempotency-Key, optional If-Match), `publish: true` on create, and PATCH of published, paused and expired offers, each write to a published offer sending `OfferingChanged` (EVT-15) in its transaction. Search's offer cards (ST-060 slice 3) carry the price's range, unit and minimum hours, no stock for a business that isn't managed, and no distance once the profile says the branch is service-area-only. Public offers (ST-060 slice 4, guest, `no-store`): `GET /v1/branches/{id}/offers` (a public branch's offers by title in the request's language, then id, by cursor, up to 50 a page) and `GET /v1/offers/{id}` (the detail with description, attributes, class batches, a product's MRP, when a service's details were confirmed and the branch's public names, slug, location type and locality, never its place), and the branch profile's `offersPreview` (the 10 newest confirmations, also in the provider's public preview); freshness at read time, with confirmations before the last management change read as none and no stock for a business that isn't managed. Copy to branches (ST-060 slice 5): `POST /v1/provider/offers/copy` makes up to 50 of a branch's offers drafts of the same items in another branch of the business, without SKU, stock or confirmations, checked by create's rules, all or nothing, with an Idempotency-Key. For the claim wizard (ST-053 slice f0): `DELETE /v1/provider/claims/{id}/evidence/{evidenceId}` (a DRAFT's file, or one added since an information request or since a rejection that can still be appealed, never one staff opened; audited); files on a rejected, appealable claim, 5 new per submission, sent with the appeal as `evidenceIds` (ST-093, DEC-066), a claim's read with `respondBy`, `appealBy` and why an appeal is closed, `claimType` optional on a new claim, and upload URLs signed for the browser's storage host (`PublicServiceUrl`); `PUT` and `DELETE /v1/provider/claims/{id}/listing-draft`, a claimant's private draft of an existing listing, which the owner finds with their business after the approval (ST-119, DEC-105); for the branch pages (ST-053 slice c1): `appealable` on the claims list, `lookupsLeft` on the address check, the locality's name on a branch and its service areas, and replays of a create or publish stored without the private address; "Report wrong info" on a shop or an item, its owner's answers and the staff's queue (ST-071). | the exact-model path (ST-060 slice 6), reviews (ST-070), guest analytics events (API-21.7), provider/claims, the rest of admin |
| Search | Query understanding in the API (ST-031, 01 §3.2 steps 2–6 and 8): normalisation, Kannada ↔ Latin transliteration and spelling-tolerant sound keys, the place in the query with its markers ("near", "alli", "ಹತ್ತಿರ", Kannada locative suffixes), filler and joined/split phrases, synonym and alias expansion to categories, brand, intent and locale, each with a confidence and a "Did you mean" below the threshold, against Taxonomy's in-memory vocabulary (prepared at startup behind `/health/ready`, then in the background once per taxonomy snapshot). `GET /v1/search` (ST-032, DEC-019): the first ring of the 5/10/20/50 km ladder that holds enough, or a manual radius (rings up to 10 km read at once through their location cells and wider ones counted first, a query of only a place nearest first, each read ending at its radius, with an index per filter that can pass few documents; ST-034, DEC-024, DEC-025), tiers then the configured weights with the service-area specificity bonus, filters and sorts, signed keyset cursors and `searchStateId`, the guest (200) and signed-in (1,000) depth caps, a 5 % interpretation sample with 30-day retention; cards carry what the search documents hold plus the branch's name, locality, today's hours, open now and live status from the public profile, a branch no longer public dropped (ST-040), and the `openNow` and `liveStatus=AVAILABLE` filters read `search.branch_availability`, which the worker rewrites daily from the profile's hours (0033, ST-040). A card is named by its business and branch, and a distance to a point found from an address is marked approximate, shown as "~2.4 km" on web and Android (ST-051 slice 4b). `GET /v1/search/suggestions` (ST-033, DEC-020): up to 8 from the vocabulary (categories, brands, places) and the user's recent searches, with "Did you mean", guest answers cached 5 minutes; signed-in history (last 50, 90 days, a do-not-record setting); anonymous zero-result counts by day, query, locality and filter names with an admin report that shows a locality only for 10 searches over 7 days or more; anonymous counts of the categories and brands searched, by day and locality, once a day per address (ST-037); a query's brand and model ("havells hs 1200") also finds the offers keyed with them, nearest first, ranked above a title match, and `hs1200` never finds `hs12000` (ST-060 slice 6, migrations 0062–0064 with a curated brand vocabulary) | Phones and photos on cards (ST-041, ST-051), availability updated by provider events (ST-050..053); NFR-01 on production-like hardware (ST-084; on the laptop, search over 5 lakh documents holds 50 req/s since DEC-025's round, the baseline's rate); the page-one cache (later, DEC-025) |
| Worker | Outbox dispatcher with SKIP LOCKED that queues one delivery job per consumer (ARC-04.5); job runners per queue with their own concurrency (ARC-04.7), inbox dedup, exponential backoff, dead letters; recurring jobs, including the daily DB-IP database refresh; the search indexer (ST-030): writes search documents from their sources on the `search-index` queue, ordered by source version, reindexes changed categories and rebuilds a kind in batches, with the Kannada title in Latin letters (`search_text_translit`, ST-031); the BRANCH source (ST-051 slice 4b): a published branch's document from `provider.v_public_branches` on `BranchUpdated` and `ProviderVerified`, its coverage simplified at 500 m and clipped to Bengaluru, and its open-now row rewritten on `BranchUpdated`; the web profile refresh (ST-051 slice 4c): on the same events, a job on its own `web-revalidate` queue asks the web's `POST /api/revalidate` to drop the branch's cached profile; the search history purges (90 days, and at an account deletion request, ST-033) and the zero-result and searched-name count purges The raw analytics events' monthly partitions (ST-041: three months ahead, 90-day retention); the scan of each upload, the purge of uploads never completed and the hourly expiry of unanswered claim information requests, the daily purge of claim evidence past its retention with the deletion of its files, a deleted account's open claims and drafts, and the deletion of claim evidence files no claim holds (ST-050); the audit log's monthly partitions, 3 years (ST-090). Offers (ST-060 slice 2): `catalog.expire-offers` every 5 minutes moves published offers past their end date to EXPIRED with `OfferingChanged`, and the daily `catalog.purge-offers` removes archived branches' offers, deletes offers removed 180 days ago with their histories (never one ever suspended), unreferenced provider items, confirmations older than 365 days, and the actor of older price history. The daily `search.sitemap-pairs-refresh` that counts each category's first-party places per locality, 3 or more to be listed (ST-042). The OFFER source (ST-060 slice 3): a public offer's document from `catalog.v_public_offers` on `OfferingChanged`, with its branch's public place; a branch's place or status change, a verification or an operational status change rewrites its offers through `search.reindex-branch-offers` jobs, coalesced a branch, hiding them meanwhile after a place or status change; a deleted document takes its index state with it. Three commands for operators: `staff-role`, `staff-factor` and `starter-listings` (ST-083). | Live-status expiry, scheduled jobs |
| Adapters | Interfaces + fakes for OTP, push, geocoder, object storage, malware scan, IP geolocation; production guard; DB-IP Lite IP geolocator (offline MMDB); S3 object storage (SeaweedFS locally, ST-050) and a ClamAV scanner over clamd TCP (DEC-032); a Photon geocoder (ST-051, DEC-046) and the web refresh call (ST-051 slice 4c) behind `ExternalCall`: a deadline per attempt, one retry, a circuit breaker and `external_calls_total` (ARC-06). The fake storage lives in one process's memory, so uploads scanned by a separately run worker need `Adapters:ObjectStorage:Provider=S3` (compose's `app` profile sets it) | Real WhatsApp/SMS OTP, FCM; Photon's deployment (ST-084); Spaces credentials in staging and production |
| Tests | Unit, API pipeline, architecture (module boundaries by assembly, module SQL through other modules' `v_public_*` views only, search ⟂ entitlements/billing, unique schemas) and Testcontainers integration tests; 100 % line and branch coverage gate in CI; perf harness (`perf/`: k6 scenarios with run history, a regression gate, a plan pass and a run at rising rates that shows how much load search holds; ST-003, ST-034) and the NFR-05 relevance corpus (`perf/relevance/`: a fixed seed and 217 draft-judged queries, gated on a drop; ST-034) | Contract/privacy-leak, BOLA/IDOR, the corpus's ≥ 500 queries judged by two Kannada-fluent people (05 §9) |
| Web | Next.js 15 with `/en` `/kn` home (SSR cluster shortcuts and All categories), All-categories page `/{locale}/categories` (clusters, sub-categories, search within categories), the page for businesses `/{locale}/for-business` (what a free listing is and how to start; BUG-051), provider and admin shells, EN/KN dictionary, "Your data" at `/{locale}/account` (download it, or delete the account; ST-115), OTP sign-in (ST-013, DEC-009 cookie session), the location chip and picker on the home and search pages (current location on a tap, area search, saved places for guests, last used, the approximate area from the IP, "Choose your area" with no default; ST-024, DEC-016); the search input with grouped suggestions and "Did you mean", recent searches on the home with Clear or one by one (a guest's on the device, the account's when signed in), the verified businesses nearby on the home and the typed place under the box (ST-119) and the admin zero-result report page (ST-033); the results page `/{locale}/search` (list only, more as you scroll, radius, sort, price, rating and Verified only filters (In stock only off for R0, DEC-026 item 5), Back to the same place, a place the words name taken off or an offered one taken (`queryPlace`, DEC-026 item 4), and the home's shortcuts and recent searches while nothing is typed; ST-035, DEC-026, DEC-027); server-rendered profiles `/{locale}/b/{slug}-{id}` (hours, open now, live status, JSON-LD without a service area's location, Call and Directions after sign-in, ST-042), category pages `/{locale}/c/{category}` with its areas and `/{locale}/c/{category}/{locality}` (DEC-043), each with further pages (`?page=2`) and four common questions (ST-119), `/sitemap.xml` in parts and `/robots.txt` (ST-042); `POST /api/revalidate`, which the worker calls with a shared secret to refresh a branch's cached profile after an edit (ST-051 slice 4c); the admin pages `/admin/branches` (flagged locations and phone changes) with an item page for each, where staff clear or reject (ST-051 slice 5); the staff reviews of a business's new name `/admin/business-renames` (ST-053 slice b0b) and of its website `/admin/business-websites`, with "Website" beside Call and Directions on the shop's page once approved, and "Stop showing it" on the staff's page of a business (ST-121); the provider dashboard's `/provider` home, a business's overview `/provider/b/{id}` and its profile `…/profile` with the operational status, in English or Kannada from the account (ST-053 slice b); the claim wizard `/provider/onboarding` (find, claim or create, relationship), the claim page `/provider/claims/{id}` with evidence upload, reply, appeal and withdraw (each reply and appeal with its own 5 new files, and the case page marking the files an appeal sent, ST-093), and a Content-Security-Policy on every page, per-request nonces on `/provider` and `/admin` (ST-053 slice f); a business's branches `/provider/b/{id}/branches`, Add branch and a branch's page with its name, shop location (GPS at the shop or a checked address) and a service-area branch's private address, and a `Permissions-Policy` on every page (ST-053 slice c1); on a branch's page its service area, contacts, publish, hide and archive, and what customers will see, with the overview's attention rows linking to their branch (ST-053 slice c2); a branch's weekly hours, holidays and special hours (added to several branches at once) `…/branches/{branchId}/hours`, and its live status `…/status` (ST-053 slice d); a branch's products and services `…/catalog` (filters, Show more, and each row's price, stock and service-details confirms, stock, publish, pause and delete), and the customer card's price with its unit, range, minimum hours and each provider text isolated (ST-053 slice e1); adding a product or service at `…/catalog/new` (ST-053 slice e2); editing one at `…/catalog/{offerId}`, read-only as text when it can't be changed, with the list's title as the link (ST-053 slice e3a), its brand, model and identity details, and the list's "Change price" and "Renew" for an ended offer (ST-053 slice e3b); a business's products and services on its profile and in their list `/{locale}/b/{branch}/offers` (ST-066 slice s1), and a page for each, `/{locale}/b/{branch}/o/{offer}`, which its search card opens (ST-066 slice s2); an error screen for every page, and faults told to our API and Grafana (ST-088); "Report wrong info", the owner's answers on the overview, and the staff's reports (ST-071) | A business's products and services on Android (ST-066 slice s3); reviews on profiles (ST-070) |
| Mobile | Riverpod app with Customer/Provider mode switch, Dio client, home cluster shortcuts and All-categories screens, EN/KN locales, OTP sign-in and sign-out with the session kept in the Android Keystore / iOS Keychain and restored at start, provider mode from the signed-in user's role, draft or open claim, with its Today screen (verification, live status, what needs attention, the free-tier line; the rest opens the web; ST-054 m1) and the live-status screen with an offline queue that sends a change once the API answers again (ST-054 m2a), the weekly hours editor (each kind's days, up to 3 ranges, Midnight and overnight, copying with Undo, the API's checks before saving, a 412 that keeps the edits; ST-054 m2b1), holidays and special hours (the rows from today on, Delete with Undo, an add form with the API's checks first; ST-054 m2b2), the claim's status screen (the timeline, the files' reviews, Withdraw and Appeal; ST-054 m3a) with files added from the phone's files or camera, a document photo's location removed first, and the reply to a request (ST-054 m3b), a file added since the request removed again (m3c) and "Sign out of all devices" in the account menu, `ensureSignedIn` for actions that need a session (ST-014, ADR-12), the location chip and picker on the home (one foreground fix on a tap, area search, saved places for guests, last used, kept in secure storage, the approximate area from the IP; ST-024, DEC-016); the search screen with grouped suggestions and "Did you mean", and recent searches on the home with Clear or one by one (a guest's kept on the phone, the account's when signed in; ST-033), the verified businesses nearby on the home and the typed place above the suggestions (ST-119); the results list (a search or a category opens it, the area asked first when there is none; cards grouped as exact offers, providers and potential sellers with price, stock, distance or "Serves your area", confirmed time and trust labels; 20 a page loaded about 5 before the end, a signed-in list capped at 1,000 and a guest's offering sign-in; the 5/10/20/50 km chips and "Widen search"; skeletons, a "still searching" line, busy and rate-limited countdowns, offline and error panels with Try again; ST-036 slice 1); results filters (price type, price range, rating, Verified only), sort, active filter chips, "Use my location instead" and a "Did you mean" that can be taken (ST-036 slice 2); the last results kept for offline (the first page of the last 5 searches for 24 hours, shown under an offline banner when the same search finds no connection, a signed-in user's removed with the session; ST-036 slice 3a); the results and the screens under them coming back after Android ends the app, with their cards and place for 30 minutes (SRCH-06.1; ST-036 slice 3b); a session that came back without the required consents asks only for them, and the token's expiry is taken from the API's clock (ST-043); the branch profile opened from every result card (SCR-MC-07: names, categories, verified, closed and unmanaged notices, open now, live status, a storefront's address or a service area's localities, the week and special days, restorable; ST-043), with Call, WhatsApp and Directions (sign-in on tap, then the dialer, WhatsApp or the phone's maps app; contact-click events) on the profile and as Call and Directions on result cards, the website that staff approved on the profile (ST-121), and Share with the web profile's link (ST-043) | Account screen, provider screens, offline profiles (DEC-044, proposed) |
| Observability | ST-082 slice 1: OpenTelemetry in the API and the worker (ASP.NET Core, HttpClient, Npgsql, runtime) exported over OTLP once `Telemetry:OtlpEndpoint` is set; JSON logs outside Development with correlation, trace and hashed user ids; one log redaction for the console and OTLP; route-only spans; traceparent through the outbox and jobs (0053); local Grafana in the `observability` compose profile. Slice 2: ARC-04.10/ARC-06.1 metrics. Slice 3: alert rules, notification policy and dashboards as Grafana provisioning in `infra/observability/` (checked in CI), [alert runbook](Docs/ops/runbooks/alerts.md), the privacy canary job (0054) | Grafana Cloud, contact points and the probe with ST-084; DB saturation and cost alerts ([design](Docs/design/ST-082-observability.md)) |
| Infra / CI | Docker Compose, Dockerfile, Terraform DO skeleton, GitHub Actions (backend, migrations, web, mobile, and a check that the Android release asks only for the allowed permissions, D029); a nightly workflow (the relevance corpus) and a weekly one (the 5-lakh perf baseline gated on the NFR targets; ST-034, DEC-023) | Image publish, staging deploy, OpenAPI drift check, SAST |

## 12. Conventions for contributors

- **Traceability:** reference requirement IDs (e.g. `SRCH-05.1`, `ARC-04.4`, `D010`) in code comments, tests and PR titles.
- **Names come from 03.** Table, column, endpoint, error-code and enum names must match [03](ReqSec/03_Architecture_Data_API.md) exactly.
- **IDs** are UUIDv7 (`Guid.CreateVersion7()`); timestamps are UTC `timestamptz`; business-local time uses `Asia/Kolkata`.
- **Enums** are `text` + `CHECK` constraints in `UPPER_SNAKE`.
- **Migrations** are additive (expand/contract) and live in `infra/db/migrations/NNNN_name.sql`. Never edit an applied migration; add a new one.
- **Errors** use problem+json with a stable `code` (03 §4.2). Cross-tenant ids return `404 not_found`, not `403`.
- **Provisional values** (marked *Build default (provisional)*) go in configuration or flags, never hard-coded.
- **Logs** never contain OTP codes; phones are masked to the last 4 digits; coordinates are rounded to 3 dp.
- **New external service:** add an interface + fake in `ItsNearby.Adapters`; select it via `Adapters:<Name>:Provider`.
- **New module endpoint:** implement it in the module's `MapEndpoints`. Never reference another module's implementation project.
- **Things to know:** read [Docs/guides/developer-notes.md](Docs/guides/developer-notes.md) before a task and keep it current: environment gotchas, migration caveats, how to check work like CI, and each story's open items.

## 13. Open decisions (provisional build defaults)

These values let development proceed but are **not confirmed**. The full register is in [00 §7](ReqSec/00_README_Index_and_Traceability.md).

| Item | Topic | Build default |
|---|---|---|
| OD-01 | Brand, domain | "PeekNear", provisional (DEC-103); no domain yet |
| OD-02 | Priority neighbourhoods | Whitefield, Koramangala, Jayanagar, Indiranagar, HSR Layout |
| OD-03 | Launch taxonomy | Home services, electrical/hardware, appliance repair, everyday retail |
| OD-04 | Maps/places vendor | OSM/self-hosted; third-party ≤ 40 % and ≤ 20 per query, always labelled |
| OD-05 | OTP vendor | WhatsApp template first, DLT SMS fallback; 6 digits / 5 min / 5 attempts |
| OD-07 | Freshness windows | Price 30 d, stock 72 h, service details 90 d; live status 2 h |
| OD-08 | Ranking weights | 0.40 text, 0.20 identity, 0.15 geo, 0.10 freshness, 0.10 trust, 0.05 quality |
| OD-11 | Retention | Account deletion ≤ 30 d; audit 3 y; V2 financial 8 y |
| V2 legal | Wallet classification | **Launch blocker:** `wallet.live_payments` stays OFF until legal/GST sign-off |

**Indicative running cost (ADR-10):** ≈ $30–45/month dev/staging; ≈ $130–190/month (₹11–16k) at R0 launch, plus OTP/SMS spend (capped).

## 14. Glossary

| Term | Meaning |
|---|---|
| Guest | Unauthenticated user; can search, view and contact |
| Owner / Branch Manager / Catalog Editor | Provider roles on an account, scoped to a business or branch |
| Business / Branch | Brand or legal entity, and its location or service unit (physical, service-area or hybrid) |
| Service-area-only | Covers an area without publishing a location; private address hidden |
| Verified provider | Ownership approved by the platform (not a verification of each offer) |
| Exact catalog match | Provider-published offering matching the requested product/service |
| Potential seller | Business inferred to maybe stock an item; never shown as confirmed |
| Freshness | Per-field confirmation timestamp moving Fresh → Stale → Expired |
| Live status | Temporary provider status that expires automatically |
| Outbox | Transactional event table relayed by the worker |
| Unmanaged listing | Listing with no active owner; reduced-trust labels; reclaimable (V2) |
| P0 / P1 / P2 | Launch-blocking / V1 target / later |
