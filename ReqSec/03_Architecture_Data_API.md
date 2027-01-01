# 03 — Architecture, Data Model and API Specification

**Product (working name):** itsNearby — Bengaluru-first local product, shop and service discovery platform
**Document ID:** REQ-03 | **Version:** 1.0 (build baseline) | **Date:** 2026-11-27
**Sources:** `Bengaluru_Local_Discovery_V1_PRD.docx` (D001–D030, ID/LOC/SRCH/PROV/CAT/IMG/REV/RPT/ENG/NOT/ANA/ENT/OPS, J01–J10, NFR-01..14, OD-01..14), `Bengaluru_Local_Discovery_V1_System_Architecture.docx` (A-01..A-14), `Bengaluru_Local_Discovery_V2_Decisions_031-038_Requirements.docx` (D031–D038, V2-MON/WAL/BIL/REF/LIF/OWN/AUD, V2 J1–J7).

> **Authority note.** The architecture document references a companion `Bengaluru_Local_Discovery_V1_Schema.sql`. That file is **not present** in the repository. Section 3 of this document is therefore the **authoritative physical schema** for the build. Anything marked **Build default (provisional)** is a value chosen so development can proceed; it is *not* a confirmed product decision and must be revisited when the referenced open item (OD-xx / A-xx / V2-OI-xx) is closed. Change such values via configuration, not code, wherever the text says "config".

## 0. Conventions used in this document

| Convention | Meaning |
|---|---|
| `ARC-nn.m` | Architecture requirement (new, finer-grained, traceable to source IDs in brackets) |
| `DB-nn.m` | Database requirement / table spec |
| `API-nn.m` | API requirement |
| `EVT-nn` | Event catalog entry |
| `SM-nn` | State machine |
| **MUST / MUST NOT** | Mandatory, testable |
| **Build default (provisional)** | Placeholder value pending an open decision; referenced by ID |
| P0 / P1 / P2 | As PRD: launch blocking / V1 target / post-V1 |

V2 open items referenced in this document (numbered here for traceability from V2 §12):

| ID | V2 open item |
|---|---|
| V2-OI-01 | Credit-to-INR conversion; INR vs abstract credit units |
| V2-OI-02 | Billable feature catalog, units, free allowances, price schedules, monthly caps |
| V2-OI-03 | Top-up denominations, payment gateway, settlement/chargeback |
| V2-OI-04 | Postpaid approval criteria, invoice terms, credit limits, collections |
| V2-OI-05 | Refund windows, account-closure settlement timing, legal eligibility |
| V2-OI-06 | Promotional expiry reminders, grace rules, in-flight reservations at expiry |
| V2-OI-07 | Ownership approval timeout, reauthentication, support exception evidence standard |
| V2-OI-08 | Retention periods, evidence deletion, audit retention, privacy notices |
| V2-OI-09 | Support SLAs/staffing for ownership exceptions |

---

## 1. Architecture

### 1.1 Architecture decision summary

| ID | Decision | Source | Status |
|---|---|---|---|
| ARC-01.1 | Single ASP.NET Core (.NET 8 LTS) **modular monolith** API process; modules are separate assemblies with enforced boundaries. | Arch §1, §5 | Recommended / adopted for build |
| ARC-01.2 | Separate **background worker** process (same solution, .NET Worker Service) consuming outbox + job tables; scaled independently by queue depth. | Arch §1, §4 | Adopted |
| ARC-01.3 | **PostgreSQL 16 + PostGIS 3.4 + pg_trgm + unaccent + citext + pgcrypto** as sole system of record; EF Core 8 migrations (Npgsql + NetTopologySuite); raw SQL for spatial/ranking hot paths. | Arch §1, §7 | Adopted (DB versions: Build default (provisional), A-01) |
| ARC-01.4 | **No Redis, Kafka, read replica, or external search engine** in V1 until a measured bottleneck justifies it. Rate limiting and caching use in-process + Postgres. | Arch §4, §11 | Adopted |
| ARC-01.5 | **Next.js** (App Router, TypeScript) single repo with two apps: `web-customer` (SSR/SEO, public) and `web-provider` (authenticated provider + admin dashboard). | Arch §1, D014, D015 | Adopted |
| ARC-01.6 | **Flutter** single app with unified **Customer mode / Provider mode** switch. | D015 | Adopted (validate prototype, OD-13) |
| ARC-01.7 | Object storage with private originals and CDN-served approved derivatives. | Arch §1, IMG-03 | Adopted |
| ARC-01.8 | All external services (OTP, SMS, WhatsApp, push, maps/places, AI, storage, malware scan, payment gateway V2) behind **adapter interfaces** with **local dev fakes**. | Arch §14, A-04, OD-04/05/10 | Adopted; vendors open |
| ARC-01.9 | REST + OpenAPI 3.1; URL versioning `/v1`, `/v2`; problem+json errors; cursor pagination. | Arch §12 | Adopted |
| ARC-01.10 | Cloud vendor and region: **Build default (provisional)** — containerised, cloud-agnostic (Docker images + Postgres connection string + S3-compatible storage); India region preferred. | A-01, OD-06 | Open |

### 1.2 Repository / solution layout

```
itsNearby/
├─ services/
│  ├─ api/                                  # existing folder; .NET solution root
│  │  ├─ ItsNearby.sln
│  │  ├─ src/
│  │  │  ├─ ItsNearby.Api/                  # host: Program.cs, middleware, OpenAPI, auth, endpoint registration
│  │  │  ├─ ItsNearby.Worker/               # host: outbox dispatcher, job runner, schedulers
│  │  │  ├─ BuildingBlocks/
│  │  │  │  ├─ ItsNearby.SharedKernel/      # Result<T>, Error codes, Clock, Ids (UUIDv7), Money, GeoPoint, paging
│  │  │  │  ├─ ItsNearby.Infrastructure/    # DbContext base, outbox writer, job enqueuer, idempotency store, audit writer
│  │  │  │  ├─ ItsNearby.Contracts/         # integration event records (versioned), shared enums
│  │  │  │  └─ ItsNearby.Adapters/          # interfaces + real impls + Fakes/ for every external service
│  │  │  └─ Modules/
│  │  │     ├─ Identity/        (ItsNearby.Modules.Identity[.Contracts])
│  │  │     ├─ Provider/        (businesses, branches, claims, verification, hours, live status, service areas)
│  │  │     ├─ Taxonomy/
│  │  │     ├─ Catalog/         (items, templates, offers, imports, freshness)
│  │  │     ├─ Media/           (uploads, variants, AI suggestions)
│  │  │     ├─ Search/          (query parsing, ranking, index state, third-party fallback)
│  │  │     ├─ Trust/           (reviews, replies, reports, moderation, appeals)
│  │  │     ├─ Engagement/      (saved locations, favorites, search history, alerts)
│  │  │     ├─ Notifications/   (preferences, templates, messages, deliveries)
│  │  │     ├─ Analytics/       (event ingest, daily aggregates)
│  │  │     ├─ Entitlements/    (plans, entitlements, feature flags, sponsorship guardrails)
│  │  │     ├─ Admin/           (admin cases, audit queries, ops)
│  │  │     └─ Billing/         (V2: billing accounts, wallet, ledger, payments, invoices, refunds) [feature-flagged]
│  │  └─ tests/
│  │     ├─ *.UnitTests/ per module
│  │     ├─ ItsNearby.IntegrationTests/     # Testcontainers postgis/postgis image
│  │     ├─ ItsNearby.ArchitectureTests/    # NetArchTest boundary rules
│  │     ├─ ItsNearby.ContractTests/        # OpenAPI snapshot + public DTO privacy allowlist tests
│  │     └─ ItsNearby.SecurityTests/        # BOLA/IDOR matrix, privacy leak scanners
├─ apps/
│  ├─ web/                                  # pnpm/Turborepo workspace
│  │  ├─ apps/web-customer/                 # Next.js SSR public site (en, kn)
│  │  ├─ apps/web-provider/                 # Next.js provider dashboard + /admin area
│  │  └─ packages/{api-client,ui,i18n,config}/  # api-client generated from OpenAPI
│  └─ mobile/                               # Flutter app (lib/features/{customer,provider}, lib/core)
├─ infra/ (docker-compose.dev.yml, k8s or container-app manifests, db/seed)
└─ ReqSec/ (requirements)
```

| ID | Requirement |
|---|---|
| ARC-02.1 | Each module MUST expose a public `*.Contracts` assembly (commands/queries interfaces, DTOs, integration events). Other modules MAY reference only `*.Contracts`, never the module implementation. Enforced by `ArchitectureTests`. |
| ARC-02.2 | Each module MUST own a Postgres **schema** (`identity`, `provider`, `taxonomy`, `catalog`, `media`, `search`, `trust`, `engagement`, `notify`, `analytics`, `entitle`, `admin`, `platform`, `billing`) and its own EF Core `DbContext` + migration history table `<schema>.__ef_migrations`. |
| ARC-02.3 | No module may **write** another module's tables (Arch §3). Cross-module **reads** for hot paths (search reading provider/catalog/trust) are allowed ONLY via SQL views owned by the source module and named `<schema>.v_public_*` (read-only contract). Architecture test greps SQL/EF mappings for violations. |
| ARC-02.4 | Cross-module side effects MUST be via (a) synchronous in-process call to a `*.Contracts` interface inside the same request, or (b) an integration event written to the outbox in the same DB transaction as the state change. |
| ARC-02.5 | Public DTOs MUST be explicit allowlist records; persistence entities MUST NOT be serialized (Arch §12). Contract test asserts no field named `private*`, `address_line*`, `phone_e164` (of users), `evidence*`, `otp*` appears in any `Public*` DTO. |
| ARC-02.6 | The API host is stateless; sessions are DB-backed tokens (see 3.2), so any replica can serve any request. |

### 1.3 Module ownership and boundaries

| Module | Schema | Owns tables (Section 3) | Publishes events | Consumes events |
|---|---|---|---|---|
| Identity & Access | `identity` | users, user_identities, otp_challenges, sessions, step_up_grants, consents, role_assignments, invitations, deletion_requests | UserRegistered, RoleGranted, RoleRevoked, InvitationAccepted, AccountDeletionRequested, AccountClosed | ProviderVerified (grant owner), OwnershipTransferCompleted |
| Provider | `provider` | businesses, business_categories, branches, branch_private_addresses, service_areas, branch_hours, branch_special_hours, branch_live_status, branch_contacts, claims, claim_evidence, verification_cases, appeals (claim), business_status_history, business_management_history, ownership_transfer_requests (V2), taxonomy_proposals | BusinessCreated, BranchUpdated, BranchPublished, ProviderVerified, ClaimSubmitted, ClaimRejected, ClaimApproved, LiveStatusChanged, BusinessManagementChanged | ReportResolved (apply correction), RoleRevoked (last-owner check) |
| Taxonomy | `taxonomy` | categories, category_translations, category_aliases, attribute_definitions, search_synonyms, freshness_policies | TaxonomyChanged | — |
| Catalog | `catalog` | catalog_items, catalog_templates, offers, offer_price_history, offer_stock_confirmations, offer_service_confirmations, promotions, import_jobs, import_rows | OfferingChanged, OfferPublished, AvailabilityConfirmed (a.k.a. OfferStockConfirmed), PriceReconfirmed, OfferExpired, CatalogImportValidated, CatalogImportCompleted | MediaApproved, TaxonomyChanged, BusinessManagementChanged |
| Media | `media` | media_assets, media_variants, media_links, media_jobs, ai_suggestions, license_sources | MediaUploaded, MediaApproved, MediaRejected, AiSuggestionReady | — |
| Search | `search` | search_documents, search_index_state, query_interpretations (sampled) | SearchIndexUpdated | OfferingChanged, BranchUpdated, ReviewPublished, ProviderVerified, TaxonomyChanged, BusinessManagementChanged |
| Trust | `trust` | reviews, review_revisions, review_dimensions, review_media, review_replies, reports, report_evidence, moderation_cases, moderation_decisions, trust_appeals, abuse_signals | ReviewSubmitted, ReviewPublished, ReviewRemoved, ReportOpened, ReportResolved, ModerationDecisionMade | MediaApproved |
| Engagement | `engagement` | saved_locations, favorites, search_history, alert_subscriptions, alert_matches | AlertMatchFound (AlertTriggered) | AvailabilityConfirmed |
| Notifications | `notify` | notification_preferences, message_templates, messages, notification_deliveries, push_devices, suppression_list | NotificationRequested (consumed internally), MessageDelivered, MessageFailed | NotificationRequested, all user-facing domain events |
| Analytics | `analytics` | analytics_events, analytics_daily, demand_daily | MetricsAggregated | client ingest, OfferingChanged |
| Entitlements | `entitle` | plans, plan_features, entitlements, subscriptions (V1 inert), sponsorships (V1 disabled), feature_flags | EntitlementChanged, FeatureFlagChanged | ProviderVerified (assign FREE) |
| Admin & Audit | `admin` | audit_events, admin_actions, security_audit_events, financial_audit_events | AuditEventRecorded | all audited actions (written synchronously, see ARC-05) |
| Platform (shared infra) | `platform` | outbox_events, inbox_consumptions, jobs, job_attempts, dead_letters, idempotency_keys, rate_limit_buckets, third_party_places, third_party_provenance | — | — |
| Billing (V2) | `billing` | billing_accounts, billable_features, price_schedules, usage_meters, operation_reservations, usage_events, credit_wallets, credit_lots, credit_ledger_entries, promotional_grants, payment_transactions, reconciliation_records, invoices, invoice_lines, refund_requests, refund_decisions, refund_transactions, account_closure_requests, owner_approvals, support_exception_cases, evidence_references | WalletToppedUp, OperationSettled, OperationReleased, InvoiceIssued, InvoiceOverdue, RefundCompleted, RefundFailed | PaymentGatewayWebhookReceived, AccountClosureRequested |

### 1.4 Request pipeline (API host)

| Order | Middleware / filter | Requirement |
|---|---|---|
| 1 | Forwarded headers / HTTPS | Trust only configured proxy CIDRs. |
| 2 | Correlation | Read `X-Correlation-Id` (UUID) or create one; echo in response; push to log scope and OTel trace. ARC-03.1 |
| 3 | Exception → problem+json | Unhandled exceptions become `500 internal_error` with `correlationId`; no stack traces outside Development. |
| 4 | Rate limiting | Partitioned token buckets (IP, device-id header `X-Device-Id`, user-id, phone hash). See 4.3 table. Built after step 5, as it counts a signed-in person by their id (DEC-087). |
| 5 | Authentication | Bearer opaque session token (see `identity.sessions`). Guest requests allowed where endpoint is `[AllowAnonymous]`. |
| 6 | Authorization | Policy-based: `Customer`, `ProviderScope(business/branch, permission)`, `Moderator`, `Admin`, `StepUp`. Resource-scoped checks inside application handlers too (ID-03). |
| 7 | Idempotency | For endpoints flagged `Idempotent` require `Idempotency-Key` header; see API-03. |
| 8 | Localization | `Accept-Language` (`en`, `kn`; default `en`) or `lang` query param. |
| 9 | Endpoint | Minimal API endpoints grouped per module; validation via FluentValidation → `400 validation_failed`. |

### 1.5 Transactional outbox and job design

| ID | Requirement |
|---|---|
| ARC-04.1 | Every domain state change that other modules or async work depend on MUST insert a row in `platform.outbox_events` **in the same transaction** (Arch §7). Unit-of-work commit is a single `SaveChanges` / `NpgsqlTransaction`. |
| ARC-04.2 | Event envelope fields: `id` (UUIDv7), `type`, `version` (int), `aggregate_type`, `aggregate_id`, `occurred_at` (UTC), `correlation_id`, `causation_id`, `actor_user_id?`, `payload` (jsonb), `available_at`. |
| ARC-04.3 | Worker `OutboxDispatcher` polls `SELECT ... WHERE published_at IS NULL AND available_at <= now() ORDER BY id FOR UPDATE SKIP LOCKED LIMIT 100`, dispatches to in-process handlers registered per event type, then sets `published_at`. Poll interval: **Build default (provisional)** 500 ms, plus `LISTEN/NOTIFY outbox` wake-up. |
| ARC-04.4 | Each consumer MUST be idempotent: before applying, insert `(consumer_name, event_id)` into `platform.inbox_consumptions` (PK); on conflict skip. Handler side effects + inbox insert in one transaction. |
| ARC-04.5 | Failure: increment `attempts`, set `available_at = now() + backoff` with exponential backoff `min(2^attempts × 5 s, 30 min)` + jitter; after **Build default (provisional)** 10 attempts move to `platform.dead_letters` and raise alert (Arch §16). Per consumer isolation: a failing consumer records failure in `inbox_consumptions.status='FAILED'` rows and does not block other consumers of the same event (dispatcher fans out to `platform.jobs` per consumer). |
| ARC-04.6 | Long-running or scheduled work uses `platform.jobs` (`queue`, `type`, `payload`, `run_at`, `status`, `attempts`, `max_attempts`, `locked_by`, `locked_until`, `dedup_key` unique-when-active). Workers lease with `FOR UPDATE SKIP LOCKED`, renew lease every 30 s, stale leases reclaimable after `locked_until`. |
| ARC-04.7 | Queues (each with its own concurrency, **Build default (provisional)**): `default`(8), `imports`(2), `media`(4), `ai`(2), `notifications`(8), `alerts`(4), `search-index`(4), `analytics`(2), `billing`(2, V2). |
| ARC-04.8 | Scheduled jobs (cron in worker, single-run guaranteed by `dedup_key = type + window`): live-status expiry sweep (1 min), offer/promotion expiry (5 min), freshness reminders (daily 09:00 IST), analytics daily rollup (01:00 IST), OTP/session/idempotency cleanup (hourly), search index repair/drift check (hourly), third-party cache retention purge (daily), promotional credit expiry (V2, hourly), invoice generation (V2, 1st of month 02:00 IST), reconciliation (V2, every 15 min), ownership transfer expiry (V2, 15 min). |
| ARC-04.9 | Replay tooling: admin endpoint to requeue a dead letter; replay MUST be safe due to ARC-04.4. |
| ARC-04.10 | Observability: metrics `outbox_pending_count`, `outbox_oldest_pending_seconds`, `job_queue_depth{queue}`, `job_oldest_age_seconds{queue}`, `dead_letter_count`. Alert if oldest pending > 5 min (NFR-06). |

### 1.6 Audit

| ID | Requirement |
|---|---|
| ARC-05.1 | Privileged / security-relevant actions MUST write `admin.audit_events` synchronously in the same transaction (not via outbox) so the action cannot commit without audit (OPS-01, V2-AUD-01). |
| ARC-05.2 | Audit rows are append-only: DB role used by the app has `INSERT, SELECT` only on audit tables; an `BEFORE UPDATE OR DELETE` trigger raises exception. |
| ARC-05.3 | Audit fields: actor (user/service id, role used), action code, target type/id, business/branch scope, reason code + free text, before/after diff (redacted), ip hash, user-agent, correlation id, occurred_at. No OTP values, evidence document contents, or payment tokens (V2 §7). |

### 1.7 External adapters and local fakes

All adapters live in `ItsNearby.Adapters` and are chosen by configuration `Adapters:<Name>:Provider` (`Fake` default in Development and in all automated tests).

| Adapter interface | Purpose | Key methods | Real impl | Local dev fake | Open item |
|---|---|---|---|---|---|
| `IOtpSender` | Deliver OTP code | `SendAsync(phoneE164, code, locale, channel)` → `{providerMessageId, status}` | Vendor TBD (SMS/WhatsApp OTP) | `FakeOtpSender`: logs "OTP sent to +91XXXXXX1234" (masked), stores code in in-memory dev inbox readable at `GET /dev/otp-inbox` (Development only); fixed code `123456` for numbers `+9199999000xx` | OD-05, A-04 |
| `ISmsSender` | Transactional SMS (DLT template) | `SendTemplateAsync(phone, templateId, vars)` | TBD | `FakeSmsSender` writes to `notify.dev_outbox` file/console | OD-05 |
| `IWhatsAppSender` | Approved template messages | `SendTemplateAsync(phone, templateName, lang, vars)` | WhatsApp Business API vendor TBD | Fake: console + dev inbox | OD-05 |
| `IPushSender` | FCM/APNs push | `SendAsync(deviceToken, platform, title, body, data)` | FCM HTTP v1 (Build default (provisional)) | Fake: console; marks delivered | OD-05, OD-13 |
| `IPlacesProvider` | Third-party potential sellers | `SearchNearbyAsync(query, categoryHints, point, radiusM, lang)` → list of `{externalPlaceId, source, displayName, licensedFields, attribution, retrievedAt, allowedCacheUntil, rating?, ratingCount?}` | Maps/Places vendor TBD | `FakePlacesProvider` returns deterministic fixtures from `infra/db/seed/places.json` | OD-04, A-03 |
| `IGeocoder` | Address/locality ↔ point for provider onboarding and manual location | `GeocodeAsync(text)`, `ReverseAsync(point)` | TBD | Fake using seeded Bengaluru locality table `taxonomy.localities` | OD-04 |
| `IIpGeolocator` | Web approximate-area hint (LOC-01.7) | `LookupAsync(ipAddress)` → `{countryCode, city?, point?, accuracyKm}` | Offline IP database file refreshed monthly by a worker job (vendor/licence TBD, e.g. a free CC-BY city-level database with attribution); never an external call per request | Fake: maps `127.0.0.1`/private ranges to Bengaluru centre, everything else to unknown | OD-04 |
| `IMapTiles` (client-side config only) | Map rendering in web/mobile | — | TBD | OpenStreetMap tiles dev-only | OD-04 |
| `IAiImageService` | Cleanup, quality guidance, classification, duplicate hint | `AnalyzeAsync(imageRef, tasks[])` → `{suggestions[], confidence, modelVersion, costUnits}` | Vendor TBD via model gateway | Fake: returns category suggestion from filename keywords with confidence 0.5; cleanup = copy | OD-10, A-07 |
| `IObjectStorage` | Blobs | `CreateSignedUploadAsync(key, mime, maxBytes, ttl)`, `GetSignedReadAsync`, `CopyAsync`, `DeleteAsync`, `HeadAsync` | S3-compatible | Fake: SeaweedFS S3 container in docker-compose (ADR-15; was MinIO) (or local filesystem `./.data/blobs`) | A-01 |
| `ICdnUrlBuilder` | Public URLs for approved variants | `PublicUrl(variantKey)` | CDN TBD | Fake: `http://localhost:9000/public/...` | A-01 |
| `IMalwareScanner` | Upload scanning | `ScanAsync(objectKey)` → `CLEAN/INFECTED/ERROR` | ClamAV or vendor | Fake: CLEAN unless filename contains `eicar` | NFR-08 |
| `IPaymentGateway` (V2) | Top-ups, refunds, webhooks | `CreateOrderAsync`, `VerifyWebhook`, `RefundAsync` | TBD | Fake gateway with dev "pay" page; can simulate delayed/duplicate webhooks | V2-OI-03 |
| `IClock`, `IIdGenerator` | Testability | — | system | controllable test clock | — |

| ID | Requirement |
|---|---|
| ARC-06.1 | Every adapter call MUST be wrapped with timeout (**Build default (provisional)**: Places 1.5 s, OTP 5 s, AI 30 s, push/SMS/WA 10 s), retry policy (idempotent calls only), circuit breaker, and cost/usage metric `external_calls_total{adapter,outcome}` (NFR-12). |
| ARC-06.2 | Degradation (Arch §16): Places failure → return first-party results with `meta.thirdPartyStatus="UNAVAILABLE"`; AI failure → original image remains usable; notification failure → in-app message retained; parser failure → plain keyword search. |
| ARC-06.3 | Fakes MUST NOT be selectable when `ASPNETCORE_ENVIRONMENT=Production` (startup fails). Outside Development a fake starts only where the host sets `Adapters:AllowFakes=true` (tightened 2026-12-26, security scan: an environment is not safe for being named something other than Production). |
| ARC-06.4 | OTP values MUST NOT be logged by real or fake adapters except into the Development-only dev inbox. |
| ARC-06.5 | Third-party data from `IPlacesProvider` is stored only in `platform.third_party_places` with `allowed_cache_until`; never copied into `provider.*` first-party columns (Arch §7). |

### 1.8 Web and mobile client architecture

| ID | Client | Requirement |
|---|---|---|
| ARC-07.1 | web-customer | Next.js App Router, SSR for `/`, `/search`, `/b/[slug]-[branchId]`, `/c/[categorySlug]`; locale prefix `/en`, `/kn`; ISR revalidate for profile pages **Build default (provisional)** 300 s plus on-demand revalidation webhook from `BranchUpdated`. *(ST-092, DEC-094:)* no page is stored: each is rendered for its request, as its scripts carry a one-time key. The API's answers are stored for those 300 s, and the webhook drops them. |
| ARC-07.2 | web-customer | Guest local state (recent searches, favorites, saved locations) in `localStorage` with schema version; offered merge on login (ENG-02). |
| ARC-07.3 | web-provider | Client-rendered authenticated dashboard at `/provider/*`; admin/moderator console at `/admin/*` (same app, role-gated routes, and API enforcement is authoritative). |
| ARC-07.4 | web (both) | Typed API client generated from OpenAPI (`packages/api-client`) in CI; build fails if spec and client drift. |
| ARC-07.5 | mobile | Flutter, feature-first folders; state management Riverpod (**Build default (provisional)**, OD-13); `dio` HTTP client generated from OpenAPI; secure storage for session token; Kannada font (Noto Sans Kannada) bundled (NFR-11). |
| ARC-07.6 | mobile | Location: foreground-only, requested on explicit user action; no background location permission declared in manifests (D029). |
| ARC-07.7 | mobile | Mode switch Customer ↔ Provider visible only if user holds any provider role; provider mode screens: branches, offers, stock confirm, live status, imports status (upload via web recommended), reviews/replies, notifications, analytics. |

### 1.9 Environments, configuration, CI/CD

| ID | Requirement |
|---|---|
| ARC-08.1 | Environments: `dev` (local docker-compose: postgis, S3-compatible object storage (SeaweedFS, ADR-15), api, worker, web apps, mailhog-like dev inbox), `staging`, `production`; separate DBs, buckets, secrets, notification credentials (Arch §4). |
| ARC-08.2 | Secrets via environment/secret store only; never committed. `.env.example` lists keys with placeholder values. |
| ARC-08.3 | CI pipeline: lint → unit → integration (Testcontainers) → architecture tests → contract/OpenAPI diff → SAST/dependency scan → migration compatibility check (apply on copy of previous schema; additive-only rule) → build images → staging deploy → smoke → manual promote → prod → rollback ready (NFR-10). |
| ARC-08.4 | Migrations MUST be backward compatible for one release (expand/contract). Destructive changes require a two-release plan. |
| ARC-08.5 | Feature flags (`entitle.feature_flags`) gate: `third_party_places`, `ai_image_processing`, `whatsapp_channel`, `sms_channel`, `sponsored_cards` (default OFF, V1), `v2_billing`, `v2_postpaid`, `v2_support_exceptions`, `v2_ownership_transfer`, `v2_wallet_shadow_mode`. |

### 1.10 Observability

| ID | Requirement |
|---|---|
| ARC-09.1 | OpenTelemetry traces/metrics/logs; Serilog JSON logs with `correlationId`, `traceId`, `userId` (UUID only), module, PII redaction enricher (phone → last 4 digits, OTP never, coordinates rounded to 3 dp in logs) (NFR-09). |
| ARC-09.2 | Dashboards: golden signals per endpoint group; search p95 split first-party vs third-party; index lag; import queue age; OTP send/verify success; AI cost; notification delivery & spend per channel; external quota usage; V2 reconciliation mismatches, negative-balance detector. |
| ARC-09.3 | Health endpoints: `/health/live` (process), `/health/ready` (DB reachable, migrations applied). Not exposed publicly beyond LB. |

---

## 2. Data architecture conventions (apply to every table)

| ID | Rule | Source |
|---|---|---|
| DB-00.1 | Primary keys `id uuid` generated server-side (UUIDv7 via application; DB default `gen_random_uuid()` as fallback). | Arch §7 |
| DB-00.2 | All timestamps `timestamptz` stored in UTC; API serialises ISO-8601 with `Z`. Business-local logic (hours) uses `Asia/Kolkata`. | Arch §7 |
| DB-00.3 | Geography: `geography(Point,4326)` for points; `geography(MultiPolygon,4326)` for coverage; GIST indexes. | Arch §7 |
| DB-00.4 | Mutable first-party records have `created_at timestamptz not null default now()`, `updated_at timestamptz not null default now()` (trigger-maintained), `version int not null default 1` (optimistic concurrency, compared via `If-Match` / DTO `version`). | Arch §7 |
| DB-00.5 | Soft archival for public business objects: `archived_at timestamptz null`; hard delete/anonymise only per retention jobs. | Arch §7 |
| DB-00.6 | Enumerations are stored as `text` with `CHECK (col IN (...))` (easier additive migration than PG enums). | build choice |
| DB-00.7 | Money: `numeric(12,2)` + `currency char(3) default 'INR' check (currency='INR')` in V1. V2 credits: `numeric(18,4)` (see V2-OI-01). | Arch §7 |
| DB-00.8 | Phone numbers stored E.164 `text` with `CHECK (phone ~ '^\+[1-9][0-9]{7,14}$')`; V1 public business phones must be `+91` (`CHECK (phone LIKE '+91%')` on branch contacts) — **Build default (provisional)** (Bengaluru scope). | build |
| DB-00.9 | Sensitive columns (private addresses, evidence references, payment identifiers) encrypted at application layer (AES-GCM, key from KMS/secret, `key_version` column) and stored as `bytea`; plus restrictive DB grants. | Arch §13, V2 §9 |
| DB-00.10 | Tenant scope columns `business_id` / `branch_id` present on all provider-owned rows to allow scoped authorization queries. | Arch §7 |
| DB-00.11 | Naming: snake_case, plural tables, FK `<entity>_id`, indexes `ix_<table>_<cols>`, unique `ux_...`, check `ck_...`. | build |
| DB-00.12 | Extensions required: `postgis`, `pg_trgm`, `unaccent`, `citext`, `pgcrypto`, `btree_gist`. | Arch §11 |
| DB-00.13 | Text search: custom config `itsnearby_simple` = `simple` + `unaccent`; Kannada text stored in NFKC; transliterated forms stored in separate `search_text_translit` column (generated by application). | SRCH-02 |

Common column macro used below: **[std]** = `created_at, updated_at, version`. **[std-ro]** = `created_at` only (immutable/append-only).

## 3. Physical schema (authoritative)

The DDL below is normative for columns, types, nullability, constraints and indexes. EF Core migrations MUST produce an equivalent schema; a CI schema-diff test compares the migrated DB to this spec (exported `pg_dump --schema-only` snapshot checked into `infra/db/schema.snapshot.sql`). `[std]` expands to:

```sql
created_at timestamptz NOT NULL DEFAULT now(),
updated_at timestamptz NOT NULL DEFAULT now(),
version    integer     NOT NULL DEFAULT 1
```

### 3.0 Bootstrap

```sql
CREATE EXTENSION IF NOT EXISTS postgis;
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS unaccent;
CREATE EXTENSION IF NOT EXISTS citext;
CREATE EXTENSION IF NOT EXISTS pgcrypto;
CREATE EXTENSION IF NOT EXISTS btree_gist;
CREATE SCHEMA identity; CREATE SCHEMA provider; CREATE SCHEMA taxonomy; CREATE SCHEMA catalog;
CREATE SCHEMA media; CREATE SCHEMA search; CREATE SCHEMA trust; CREATE SCHEMA engagement;
CREATE SCHEMA notify; CREATE SCHEMA analytics; CREATE SCHEMA entitle; CREATE SCHEMA admin;
CREATE SCHEMA platform; CREATE SCHEMA billing;
CREATE TEXT SEARCH CONFIGURATION public.itsnearby_simple (COPY = simple);
ALTER TEXT SEARCH CONFIGURATION public.itsnearby_simple
  ALTER MAPPING FOR hword, hword_part, word WITH unaccent, simple;
-- generic updated_at/version trigger
CREATE FUNCTION platform.touch_row() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN NEW.updated_at := now(); NEW.version := OLD.version + 1; RETURN NEW; END $$;
-- append-only guard
CREATE FUNCTION platform.forbid_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN RAISE EXCEPTION 'append-only table %', TG_TABLE_NAME; END $$;
```

DB-00.14: every table with `[std]` gets `BEFORE UPDATE ... EXECUTE FUNCTION platform.touch_row()`. Tables marked **append-only** get `BEFORE UPDATE OR DELETE ... EXECUTE FUNCTION platform.forbid_mutation()`.

### 3.1 Identity & Access (`identity`) — ID-01..05, D005, D016

```sql
CREATE TABLE identity.users (
  id              uuid PRIMARY KEY,
  phone_e164      text NOT NULL CHECK (phone_e164 ~ '^\+[1-9][0-9]{7,14}$'),
  phone_verified_at timestamptz,
  display_name    text CHECK (char_length(display_name) BETWEEN 1 AND 60),
  preferred_locale text NOT NULL DEFAULT 'en' CHECK (preferred_locale IN ('en','kn')),
  status          text NOT NULL DEFAULT 'ACTIVE'
                  CHECK (status IN ('ACTIVE','LOCKED','SUSPENDED','DELETION_PENDING','CLOSED','ANONYMISED')),
  is_platform_staff boolean NOT NULL DEFAULT false,   -- moderator/admin candidates
  last_login_at   timestamptz,
  closed_at       timestamptz,
  [std]
);
CREATE UNIQUE INDEX ux_users_phone_active ON identity.users(phone_e164) WHERE status <> 'ANONYMISED';

CREATE TABLE identity.otp_challenges (
  id               uuid PRIMARY KEY,
  phone_e164       text NOT NULL,
  purpose          text NOT NULL CHECK (purpose IN ('LOGIN','STEP_UP','PHONE_CHANGE','BRANCH_PHONE_VERIFY')),
  code_hash        bytea NOT NULL,            -- HMAC-SHA256(code, server pepper); code never stored
  channel          text NOT NULL CHECK (channel IN ('SMS','WHATSAPP')),
  status           text NOT NULL DEFAULT 'PENDING'
                   CHECK (status IN ('PENDING','VERIFIED','EXPIRED','LOCKED','CANCELLED','SEND_FAILED')),
  attempts         smallint NOT NULL DEFAULT 0,
  max_attempts     smallint NOT NULL DEFAULT 5,
  resend_count     smallint NOT NULL DEFAULT 0,
  expires_at       timestamptz NOT NULL,
  verified_at      timestamptz,
  ip_hash          bytea, device_id text,
  provider_message_id text,
  created_at       timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_otp_phone_created ON identity.otp_challenges(phone_e164, created_at DESC);
CREATE INDEX ix_otp_pending_exp   ON identity.otp_challenges(expires_at) WHERE status='PENDING';

CREATE TABLE identity.otp_daily_sends (  -- ADR-07's daily cap, all phones together (ST-094)
  day date NOT NULL,                       -- in Asia/Kolkata
  channel text NOT NULL CHECK (channel IN ('SMS','WHATSAPP')),
  sends integer NOT NULL CHECK (sends >= 0),
  daily_cap integer NOT NULL CHECK (daily_cap > 0),
  PRIMARY KEY (day, channel)
);

CREATE TABLE identity.sessions (
  id              uuid PRIMARY KEY,
  user_id         uuid NOT NULL REFERENCES identity.users(id),
  access_token_hash  bytea NOT NULL,          -- SHA-256 of opaque token
  refresh_token_hash bytea NOT NULL,
  refresh_family_id  uuid NOT NULL,           -- rotation; reuse of old refresh revokes family
  client_type     text NOT NULL CHECK (client_type IN ('WEB','ANDROID','IOS')),
  device_id       text,
  ip_hash         bytea, user_agent text,
  access_expires_at  timestamptz NOT NULL,
  refresh_expires_at timestamptz NOT NULL,
  revoked_at      timestamptz, revoke_reason text,
  last_seen_at    timestamptz,
  staff_verified_at timestamptz,             -- ST-091: TOTP verified on this session; kept by a refresh
  staff_seen_at   timestamptz,               -- ST-091: last staff request (30 min idle limit)
  created_at      timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX ux_sessions_access  ON identity.sessions(access_token_hash);
CREATE UNIQUE INDEX ux_sessions_refresh ON identity.sessions(refresh_token_hash);
CREATE INDEX ix_sessions_user_active ON identity.sessions(user_id) WHERE revoked_at IS NULL;

CREATE TABLE identity.step_up_grants (          -- reauth for ownership transfer approval, closures, admin
  id uuid PRIMARY KEY, session_id uuid NOT NULL REFERENCES identity.sessions(id),
  purpose text NOT NULL, otp_challenge_id uuid REFERENCES identity.otp_challenges(id),
  expires_at timestamptz NOT NULL, used_at timestamptz, created_at timestamptz NOT NULL DEFAULT now());

CREATE TABLE identity.staff_factors (          -- ST-091: staff TOTP (01 §1.4); one live factor per user
  id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES identity.users(id),
  kind text NOT NULL CHECK (kind IN ('TOTP')),
  status text NOT NULL CHECK (status IN ('PENDING','ACTIVE','REVOKED')),
  secret_ciphertext bytea NOT NULL, key_version smallint NOT NULL,   -- AES-GCM (DB-00.9)
  last_used_step bigint, failed_attempts int NOT NULL DEFAULT 0,
  lock_count int NOT NULL DEFAULT 0, locks_counted_from timestamptz, locked_until timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(), confirmed_at timestamptz, revoked_at timestamptz);
CREATE UNIQUE INDEX ux_staff_factors_live ON identity.staff_factors(user_id) WHERE status IN ('PENDING','ACTIVE');

CREATE TABLE identity.staff_enrolment_codes (  -- ST-091: one-time, 24 h, HMAC with the server pepper only
  id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES identity.users(id), code_hash bytea NOT NULL UNIQUE,
  expires_at timestamptz NOT NULL, used_at timestamptz, created_at timestamptz NOT NULL DEFAULT now());

CREATE TABLE identity.consents (               -- append-only
  id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES identity.users(id),
  consent_type text NOT NULL CHECK (consent_type IN ('TERMS','PRIVACY','AGE_18_PLUS','MARKETING','ALERTS_PUSH','ALERTS_SMS','ALERTS_WHATSAPP','PROVIDER_WHATSAPP','PROVIDER_SMS','AI_PROCESSING')),
  granted boolean NOT NULL, policy_version text NOT NULL, source text NOT NULL CHECK (source IN ('WEB','ANDROID','IOS','ADMIN')),
  created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_consents_user_type ON identity.consents(user_id, consent_type, created_at DESC);

CREATE TABLE identity.role_assignments (
  id           uuid PRIMARY KEY,
  user_id      uuid NOT NULL REFERENCES identity.users(id),
  role         text NOT NULL CHECK (role IN ('OWNER','BRANCH_MANAGER','CATALOG_EDITOR','MODERATOR','PLATFORM_ADMIN','SUPPORT_AGENT','BILLING_ADMIN')),
  business_id  uuid,          -- required for OWNER/BRANCH_MANAGER/CATALOG_EDITOR (FK to provider.businesses enforced logically; same DB FK allowed)
  branch_id    uuid,          -- null => all branches of business (OWNER) ; required for BRANCH_MANAGER/CATALOG_EDITOR
  permissions  text[] NOT NULL DEFAULT '{}',   -- delegated fine-grained perms, see 4.2
  status       text NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE','REVOKED','SUSPENDED')),
  granted_by   uuid REFERENCES identity.users(id),
  granted_reason text,
  revoked_at   timestamptz, revoked_by uuid, revoke_reason text,
  [std],
  CONSTRAINT ck_scope CHECK (
    (role IN ('MODERATOR','PLATFORM_ADMIN','SUPPORT_AGENT','BILLING_ADMIN') AND business_id IS NULL AND branch_id IS NULL) OR
    (role = 'OWNER' AND business_id IS NOT NULL AND branch_id IS NULL) OR
    (role IN ('BRANCH_MANAGER','CATALOG_EDITOR') AND business_id IS NOT NULL AND branch_id IS NOT NULL))
);
CREATE UNIQUE INDEX ux_role_scoped_active ON identity.role_assignments
  (user_id, role, coalesce(business_id,'00000000-0000-0000-0000-000000000000'), coalesce(branch_id,'00000000-0000-0000-0000-000000000000'))
  WHERE status='ACTIVE';
CREATE INDEX ix_role_user_role ON identity.role_assignments(user_id, role) WHERE status='ACTIVE';
CREATE INDEX ix_role_business_branch ON identity.role_assignments(business_id, branch_id) WHERE status='ACTIVE';

CREATE TABLE identity.invitations (
  id uuid PRIMARY KEY, business_id uuid NOT NULL, branch_id uuid,
  invitee_phone_e164 text NOT NULL, role text NOT NULL CHECK (role IN ('OWNER','BRANCH_MANAGER','CATALOG_EDITOR')),
  permissions text[] NOT NULL DEFAULT '{}',
  token_hash bytea NOT NULL UNIQUE, invited_by uuid NOT NULL REFERENCES identity.users(id),
  status text NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING','ACCEPTED','DECLINED','REVOKED','EXPIRED')),
  expires_at timestamptz NOT NULL, accepted_by uuid, accepted_at timestamptz, [std]);
CREATE UNIQUE INDEX ux_invite_pending ON identity.invitations(business_id, coalesce(branch_id,'00000000-0000-0000-0000-000000000000'), invitee_phone_e164, role) WHERE status='PENDING';

CREATE TABLE identity.deletion_requests (
  id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES identity.users(id),
  kind text NOT NULL CHECK (kind IN ('ACCOUNT_DELETION','DATA_EXPORT')),
  status text NOT NULL DEFAULT 'REQUESTED' CHECK (status IN ('REQUESTED','BLOCKED','PROCESSING','COMPLETED','CANCELLED')),
  blocked_reason text, scheduled_for timestamptz, completed_at timestamptz, [std]);
```

Rules:
- DB-01.1 OTP code: 6 numeric digits; TTL **Build default (provisional)** 5 min; max 5 verify attempts per challenge; max 3 resends, min 30 s between sends; per phone ≤ 5 challenges/hour and ≤ 10/day, in each of three lanes (DEC-096: asked from a session; a sign-in code from a device that signed in for the phone before; any other sign-in code); per IP ≤ 20/hour; per device ≤ 10/hour (OD-05, ID-02). Verified/expired codes cannot be reused (replay): verify flips status atomically `UPDATE ... WHERE status='PENDING'`.
- DB-01.2 Access token TTL **Build default (provisional)** 30 min; refresh 60 days sliding; refresh rotation per use; reuse of a rotated refresh token revokes the whole family.
- DB-01.3 Invitation TTL **Build default (provisional)** 7 days.
- DB-01.4 Deleting a user anonymises: phone replaced by `anon:<uuid>`-hash marker, display name nulled, status `ANONYMISED`; reviews retained as "Former user" (lawful retention per OD-11); saved locations/history/alerts hard-deleted.

### 3.2 Provider registry (`provider`) — PROV-01..07, D004, D008, D012, D016, D036, D037

```sql
CREATE TABLE provider.businesses (
  id uuid PRIMARY KEY,
  display_name   text NOT NULL CHECK (char_length(display_name) BETWEEN 2 AND 120),
  display_name_kn text CHECK (char_length(display_name_kn) <= 120),
  legal_name     text CHECK (char_length(legal_name) <= 200),
  slug           citext NOT NULL,
  description    text CHECK (char_length(description) <= 2000),
  source         text NOT NULL CHECK (source IN ('FIRST_PARTY','CLAIMED_FROM_THIRD_PARTY','ADMIN_SEEDED')),
  verification_status text NOT NULL DEFAULT 'UNVERIFIED'
                 CHECK (verification_status IN ('UNVERIFIED','PENDING','VERIFIED','REJECTED','REVOKED')),
  verified_at    timestamptz,
  publication_status text NOT NULL DEFAULT 'DRAFT'
                 CHECK (publication_status IN ('DRAFT','PUBLISHED','HIDDEN','ARCHIVED')),
  operational_status text NOT NULL DEFAULT 'ACTIVE'                 -- D036 / V2 §6 business operation
                 CHECK (operational_status IN ('ACTIVE','TEMPORARILY_CLOSED','PERMANENTLY_CLOSED','SUSPENDED')),
  management_status text NOT NULL DEFAULT 'MANAGED'                 -- D036/D037: independent of operational status
                 CHECK (management_status IN ('MANAGED','UNMANAGED','NEVER_MANAGED')),
  management_changed_at timestamptz,
  suspension_reason text,
  primary_category_id uuid NOT NULL,
  website_url    text CHECK (website_url ~* '^https://'),
  created_by     uuid,
  archived_at    timestamptz,
  [std]
);
CREATE UNIQUE INDEX ux_business_slug ON provider.businesses(slug);
CREATE INDEX ix_business_status ON provider.businesses(publication_status, verification_status, operational_status);
CREATE INDEX ix_business_name_trgm ON provider.businesses USING gin (display_name gin_trgm_ops);

CREATE TABLE provider.business_categories (
  business_id uuid NOT NULL REFERENCES provider.businesses(id),
  category_id uuid NOT NULL, is_primary boolean NOT NULL DEFAULT false,
  PRIMARY KEY (business_id, category_id));
CREATE UNIQUE INDEX ux_business_primary_cat ON provider.business_categories(business_id) WHERE is_primary;

CREATE TABLE provider.branches (
  id uuid PRIMARY KEY,
  business_id uuid NOT NULL REFERENCES provider.businesses(id),
  name        text NOT NULL CHECK (char_length(name) BETWEEN 2 AND 120),
  name_kn     text,
  location_type text NOT NULL CHECK (location_type IN ('STOREFRONT','SERVICE_AREA_ONLY','HYBRID')),
  public_point  geography(Point,4326),           -- exact public storefront point
  public_address_text text CHECK (char_length(public_address_text) <= 300),
  locality_id   uuid,                              -- generalized area for SERVICE_AREA_ONLY display
  pincode       text CHECK (pincode ~ '^5[0-9]{5}$'),
  city          text NOT NULL DEFAULT 'Bengaluru',
  private_address_id uuid,                         -- FK provider.branch_private_addresses
  status        text NOT NULL DEFAULT 'DRAFT'
                CHECK (status IN ('DRAFT','PENDING_VERIFICATION','PUBLISHED','HIDDEN','SUSPENDED','ARCHIVED')),
  published_at  timestamptz,
  is_unclaimed_listing boolean NOT NULL DEFAULT false,
  data_stale_since timestamptz,                    -- D037 set when unmanaged
  archived_at   timestamptz,
  [std],
  CONSTRAINT ck_point_by_type CHECK (
     (location_type = 'SERVICE_AREA_ONLY' AND public_point IS NULL AND public_address_text IS NULL) OR
     (location_type IN ('STOREFRONT','HYBRID') AND (status IN ('DRAFT') OR public_point IS NOT NULL)))
);
CREATE INDEX ix_branch_business_status ON provider.branches(business_id, status);
CREATE INDEX gx_branch_public_point ON provider.branches USING gist(public_point) WHERE status='PUBLISHED';

CREATE TABLE provider.branch_private_addresses (   -- restricted grants; never joined into public views
  id uuid PRIMARY KEY, branch_id uuid NOT NULL UNIQUE REFERENCES provider.branches(id),
  address_ciphertext bytea NOT NULL,               -- AES-GCM JSON {line1,line2,landmark,pincode}
  point_ciphertext   bytea,                        -- exact private point, encrypted
  key_version smallint NOT NULL,
  [std]);

CREATE TABLE provider.service_areas (
  id uuid PRIMARY KEY, branch_id uuid NOT NULL REFERENCES provider.branches(id),
  kind text NOT NULL CHECK (kind IN ('RADIUS','LOCALITIES','POLYGON')),
  center_generalized geography(Point,4326),        -- for RADIUS: snapped to ≥ 1 km grid / locality centroid, never private point
  radius_m integer CHECK (radius_m BETWEEN 500 AND 50000),
  locality_ids uuid[],
  coverage geography(MultiPolygon,4326) NOT NULL,  -- materialised coverage used by ST_Covers
  privacy_level text NOT NULL DEFAULT 'GENERALIZED' CHECK (privacy_level IN ('GENERALIZED','LOCALITY_ONLY')),
  [std]);
CREATE INDEX gx_service_area_coverage ON provider.service_areas USING gist(coverage);
CREATE INDEX ix_service_area_branch ON provider.service_areas(branch_id);

CREATE TABLE provider.branch_contacts (
  id uuid PRIMARY KEY, branch_id uuid NOT NULL REFERENCES provider.branches(id),
  kind text NOT NULL CHECK (kind IN ('PHONE','WHATSAPP','EMAIL')),
  value text NOT NULL, is_primary boolean NOT NULL DEFAULT false, is_public boolean NOT NULL DEFAULT true,
  verified_at timestamptz,  source text NOT NULL CHECK (source IN ('PROVIDER','REPORT_CORRECTION','ADMIN')),
  [std],
  CONSTRAINT ck_contact_value CHECK ((kind IN ('PHONE','WHATSAPP') AND value ~ '^\+91[6-9][0-9]{9}$|^\+9180[0-9]{8}$') OR (kind='EMAIL' AND value ~* '^[^@\s]+@[^@\s]+\.[^@\s]+$')));
CREATE UNIQUE INDEX ux_branch_primary_contact ON provider.branch_contacts(branch_id, kind) WHERE is_primary;

CREATE TABLE provider.branch_hours (               -- weekly regular schedule
  id uuid PRIMARY KEY, branch_id uuid NOT NULL REFERENCES provider.branches(id),
  schedule_kind text NOT NULL DEFAULT 'OPENING' CHECK (schedule_kind IN ('OPENING','SERVICE','EMERGENCY')),
  day_of_week smallint NOT NULL CHECK (day_of_week BETWEEN 1 AND 7),   -- ISO, 1=Mon
  opens_at time NOT NULL, closes_at time NOT NULL,                     -- closes_at < opens_at = crosses midnight
  [std],
  CONSTRAINT ck_hours_nonzero CHECK (opens_at <> closes_at));
CREATE INDEX ix_hours_branch ON provider.branch_hours(branch_id, schedule_kind, day_of_week);

CREATE TABLE provider.branch_special_hours (       -- holidays/closures/special openings (overrides weekly)
  id uuid PRIMARY KEY, branch_id uuid NOT NULL REFERENCES provider.branches(id),
  date_from date NOT NULL, date_to date NOT NULL CHECK (date_to >= date_from),
  kind text NOT NULL CHECK (kind IN ('CLOSED','SPECIAL_HOURS','EMERGENCY_ONLY')),
  opens_at time, closes_at time, note text CHECK (char_length(note) <= 200),
  [std],
  CONSTRAINT ck_special_times CHECK ((kind='CLOSED' AND opens_at IS NULL) OR (kind<>'CLOSED' AND opens_at IS NOT NULL AND closes_at IS NOT NULL)));
CREATE INDEX ix_special_branch_dates ON provider.branch_special_hours(branch_id, date_from, date_to);

CREATE TABLE provider.branch_live_status (         -- current; history in live_status_history
  branch_id uuid PRIMARY KEY REFERENCES provider.branches(id),
  status text NOT NULL CHECK (status IN ('AVAILABLE','BUSY','UNAVAILABLE')),
  set_by uuid NOT NULL, set_at timestamptz NOT NULL DEFAULT now(),   -- server timestamp only
  expires_at timestamptz NOT NULL, note text CHECK (char_length(note) <= 140),
  CONSTRAINT ck_live_exp CHECK (expires_at > set_at AND expires_at <= set_at + interval '24 hours'));
CREATE INDEX ix_live_expires ON provider.branch_live_status(expires_at);
CREATE TABLE provider.live_status_history (   -- append-only
  id uuid PRIMARY KEY, branch_id uuid NOT NULL, status text NOT NULL, set_by uuid, set_at timestamptz NOT NULL,
  expires_at timestamptz NOT NULL, cleared_reason text);

CREATE TABLE provider.claims (
  id uuid PRIMARY KEY,
  business_id uuid REFERENCES provider.businesses(id),        -- first-party/unclaimed listing
  third_party_place_id uuid,                                   -- platform.third_party_places when claiming an external listing
  claimant_user_id uuid NOT NULL,
  claim_type text NOT NULL CHECK (claim_type IN ('CLAIM_EXISTING','NEW_BUSINESS_VERIFICATION','RECLAIM_UNMANAGED')),
  status text NOT NULL DEFAULT 'DRAFT' CHECK (status IN
    ('DRAFT','SUBMITTED','IN_REVIEW','INFO_REQUESTED','APPROVED','REJECTED','WITHDRAWN','APPEALED','REVOKED','EXPIRED')),
  conflict_group_id uuid,                                      -- set when concurrent claims on same target
  risk_score smallint CHECK (risk_score BETWEEN 0 AND 100),
  decision_reason_code text, decision_note text,
  decided_by uuid, decided_at timestamptz, submitted_at timestamptz,
  [std],
  CONSTRAINT ck_claim_target CHECK (business_id IS NOT NULL OR third_party_place_id IS NOT NULL));
CREATE INDEX ix_claims_business_status ON provider.claims(business_id, status);
CREATE INDEX ix_claims_claimant ON provider.claims(claimant_user_id, status);
CREATE UNIQUE INDEX ux_claim_one_open_per_user ON provider.claims(claimant_user_id, coalesce(business_id, third_party_place_id))
  WHERE status IN ('DRAFT','SUBMITTED','IN_REVIEW','INFO_REQUESTED','APPEALED');

CREATE TABLE provider.claim_evidence (
  id uuid PRIMARY KEY, claim_id uuid NOT NULL REFERENCES provider.claims(id),
  evidence_type text NOT NULL CHECK (evidence_type IN ('GST_CERTIFICATE','SHOP_ESTABLISHMENT_LICENSE','UTILITY_BILL','TRADE_LICENSE','STOREFRONT_PHOTO','WORK_PHOTO','BUSINESS_PHONE_OTP','UDYAM_REGISTRATION','OTHER')),
  media_asset_id uuid,                 -- stored in restricted bucket prefix evidence/
  reference_ciphertext bytea,          -- e.g. GSTIN, encrypted
  key_version smallint,
  status text NOT NULL DEFAULT 'SUBMITTED' CHECK (status IN ('SUBMITTED','ACCEPTED','INSUFFICIENT','REJECTED')),
  reviewed_by uuid, reviewed_at timestamptz, retention_until timestamptz, created_at timestamptz NOT NULL DEFAULT now(),
  purge_reason text);                  -- SHOWS_AADHAAR when staff deleted the file (DEC-128, 0093), with purged_at
CREATE INDEX ix_claim_evidence_claim ON provider.claim_evidence(claim_id);

CREATE TABLE provider.verification_cases (
  id uuid PRIMARY KEY, claim_id uuid NOT NULL UNIQUE REFERENCES provider.claims(id),
  queue text NOT NULL DEFAULT 'STANDARD' CHECK (queue IN ('STANDARD','CONFLICT','HIGH_RISK','APPEAL','REVERIFICATION')),
  assigned_to uuid, sla_due_at timestamptz, priority smallint NOT NULL DEFAULT 3,
  status text NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN','ASSIGNED','WAITING_ON_CLAIMANT','DECIDED','CLOSED')),
  [std]);
CREATE INDEX ix_vcase_queue ON provider.verification_cases(queue, status, sla_due_at);

CREATE TABLE provider.claim_appeals (
  id uuid PRIMARY KEY, claim_id uuid NOT NULL REFERENCES provider.claims(id), appellant_user_id uuid NOT NULL,
  reason text NOT NULL CHECK (char_length(reason) BETWEEN 20 AND 2000),
  status text NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN','UPHELD','DENIED','WITHDRAWN')),
  decided_by uuid, decided_at timestamptz, decision_note text,
  evidence_ids uuid[] NOT NULL DEFAULT '{}',   -- files the appeal sent, attached since the rejection (ST-093, DEC-066)
  [std]);
CREATE UNIQUE INDEX ux_appeal_one_open ON provider.claim_appeals(claim_id) WHERE status='OPEN';

CREATE TABLE provider.taxonomy_proposals (        -- PROV-07 free text never enters canonical taxonomy
  id uuid PRIMARY KEY, business_id uuid NOT NULL, proposed_by uuid NOT NULL,
  proposed_name text NOT NULL CHECK (char_length(proposed_name) BETWEEN 2 AND 80), locale text NOT NULL,
  parent_category_id uuid, status text NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING','ACCEPTED','MAPPED_TO_EXISTING','REJECTED')),
  resolved_category_id uuid, decided_by uuid, [std]);

CREATE TABLE provider.business_status_history (   -- append-only (V2 §7 lifecycle, D036)
  id uuid PRIMARY KEY, business_id uuid NOT NULL, dimension text NOT NULL CHECK (dimension IN ('OPERATIONAL','MANAGEMENT','PUBLICATION','VERIFICATION')),
  from_status text, to_status text NOT NULL, reason_code text NOT NULL, evidence_ref uuid, actor_user_id uuid,
  occurred_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_bsh_business ON provider.business_status_history(business_id, occurred_at DESC);
```

Rules:
- DB-02.1 (LOC-05, D008) `branch_private_addresses` is accessible only to the `provider_private` DB role used by the Provider module's private repository; public views never join it. Owners see their own decrypted private address in provider APIs only.
- DB-02.2 For `RADIUS` service areas the `center_generalized` MUST be snapped: **Build default (provisional)** to the centroid of the containing locality, or to a 1 km grid cell if no locality; radius ≥ 2 km for SERVICE_AREA_ONLY so the private point cannot be triangulated (radius minimum 500 m allowed only for HYBRID storefront-centred areas).
- DB-02.3 Coverage MUST be within the Bengaluru service boundary (`taxonomy.service_regions` code `BLR`) — partial overlap allowed, fully-outside rejected (`coverage_outside_service_region`, J06 exception).
- DB-02.4 Live status max TTL 24 h; **Build default (provisional)** default TTL 4 h; client selects 1/2/4/8/12/24 h (OD-07).
- DB-02.5 Only one active `APPROVED` claim confers ownership per business at a time unless existing owner approves co-owner invitation.

### 3.3 Taxonomy (`taxonomy`) — D006, D013, D025, PROV-07, OD-03

```sql
CREATE TABLE taxonomy.categories (
  id uuid PRIMARY KEY, parent_id uuid REFERENCES taxonomy.categories(id),
  slug citext NOT NULL UNIQUE CHECK (slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'),
  kind text NOT NULL CHECK (kind IN ('PRODUCT','SERVICE','MIXED')),
  cluster text REFERENCES taxonomy.clusters(code),   -- admin-managed list (migration 0005, ReqSec/08); was a fixed CHECK
  depth smallint NOT NULL CHECK (depth BETWEEN 0 AND 4), path text NOT NULL, -- materialised id path '/root/child/'
  is_active boolean NOT NULL DEFAULT true, sort_order int NOT NULL DEFAULT 0, icon_key text, [std]);
CREATE INDEX ix_categories_parent ON taxonomy.categories(parent_id);

CREATE TABLE taxonomy.category_translations (
  category_id uuid NOT NULL REFERENCES taxonomy.categories(id), locale text NOT NULL CHECK (locale IN ('en','kn')),
  name text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 80), description text,
  PRIMARY KEY (category_id, locale));

CREATE TABLE taxonomy.category_aliases (
  id uuid PRIMARY KEY, category_id uuid NOT NULL REFERENCES taxonomy.categories(id),
  locale text NOT NULL CHECK (locale IN ('en','kn','kn-Latn','mixed')),
  alias text NOT NULL, normalized_alias text NOT NULL,     -- NFKC + lower + unaccent + transliteration-normalized
  weight real NOT NULL DEFAULT 1.0 CHECK (weight > 0 AND weight <= 2), source text NOT NULL CHECK (source IN ('CURATED','ADMIN','ACCEPTED_PROPOSAL')),
  [std]);
CREATE UNIQUE INDEX ux_alias ON taxonomy.category_aliases(locale, normalized_alias, category_id);
CREATE INDEX ix_alias_trgm ON taxonomy.category_aliases USING gin(normalized_alias gin_trgm_ops);

CREATE TABLE taxonomy.attribute_definitions (
  id uuid PRIMARY KEY, category_id uuid NOT NULL REFERENCES taxonomy.categories(id),
  key text NOT NULL CHECK (key ~ '^[a-z][a-z0-9_]{1,40}$'),
  data_type text NOT NULL CHECK (data_type IN ('TEXT','NUMBER','BOOLEAN','ENUM','UNIT_NUMBER')),
  unit text, enum_values text[], is_required boolean NOT NULL DEFAULT false, is_identity boolean NOT NULL DEFAULT false, -- identity attrs used for exact match (e.g. sweep_mm)
  label_en text NOT NULL, label_kn text, [std], UNIQUE (category_id, key));

CREATE TABLE taxonomy.search_synonyms (
  id uuid PRIMARY KEY, locale text NOT NULL, term_normalized text NOT NULL, expands_to text[] NOT NULL,
  kind text NOT NULL CHECK (kind IN ('SYNONYM','TRANSLITERATION','SPELLING','BRAND','UNIT','COMPOUND','FILLER','RENTAL','SHOP')), is_active boolean NOT NULL DEFAULT true, [std]);
-- COMPOUND: joined/split forms ("tooth brush" ⇄ "toothbrush"); FILLER: "near me"-type phrases removed from keywords (01 §3.2 5a/5b; migration 0006); RENTAL: "on rent" (5c; migration 0073); SHOP: "shop", "store" (5d; migration 0088)
CREATE UNIQUE INDEX ux_synonym ON taxonomy.search_synonyms(locale, term_normalized, kind);

CREATE TABLE taxonomy.category_rented_items (     -- ST-113: what people ask to rent from a category (01 §3.2 5c)
  id uuid PRIMARY KEY, category_id uuid NOT NULL REFERENCES taxonomy.categories(id),
  locale text NOT NULL CHECK (locale IN ('en','kn','kn-Latn','mixed')), term_normalized text NOT NULL,
  is_home boolean NOT NULL DEFAULT false,         -- a house, flat or room: never listed one by one (08 §5 Q5)
  is_active boolean NOT NULL DEFAULT true, [std], UNIQUE (category_id, locale, term_normalized));

CREATE TABLE taxonomy.freshness_policies (        -- CAT-07, OD-07
  id uuid PRIMARY KEY, category_id uuid REFERENCES taxonomy.categories(id),  -- null = global default
  field text NOT NULL CHECK (field IN ('PRICE','STOCK','SERVICE_DETAILS')),
  fresh_for interval NOT NULL, reminder_after interval NOT NULL, hide_claim_after interval NOT NULL, [std]);
CREATE UNIQUE INDEX ux_freshness ON taxonomy.freshness_policies(coalesce(category_id,'00000000-0000-0000-0000-000000000000'), field);

CREATE TABLE taxonomy.localities (                -- Bengaluru areas for manual location, generalisation, parsing
  id uuid PRIMARY KEY, name_en text NOT NULL, name_kn text, aliases text[] NOT NULL DEFAULT '{}',
  centroid geography(Point,4326) NOT NULL, boundary geography(MultiPolygon,4326),
  pincodes text[], is_priority_neighborhood boolean NOT NULL DEFAULT false, [std]);
CREATE INDEX gx_localities_boundary ON taxonomy.localities USING gist(boundary);
CREATE INDEX ix_localities_name_trgm ON taxonomy.localities USING gin(name_en gin_trgm_ops);

CREATE TABLE taxonomy.service_regions (code text PRIMARY KEY, name text NOT NULL, boundary geography(MultiPolygon,4326) NOT NULL);
```

**Build default (provisional) freshness (OD-07):** global PRICE fresh 30 d / reminder 25 d / hide "confirmed" label after 60 d; STOCK fresh 72 h / reminder 48 h / hide after 7 d; SERVICE_DETAILS fresh 90 d / reminder 80 d / hide after 180 d.

### 3.4 Catalog (`catalog`) — CAT-01..07, D006, D017, D026

```sql
CREATE TABLE catalog.catalog_items (               -- canonical product/service identity (A-06)
  id uuid PRIMARY KEY, category_id uuid NOT NULL,
  kind text NOT NULL CHECK (kind IN ('PRODUCT','SERVICE')),
  canonical_name text NOT NULL CHECK (char_length(canonical_name) BETWEEN 2 AND 200),
  canonical_name_kn text,
  brand text CHECK (char_length(brand) <= 80), model text CHECK (char_length(model) <= 120),
  gtin text CHECK (gtin ~ '^[0-9]{8,14}$'),
  attributes jsonb NOT NULL DEFAULT '{}'::jsonb,   -- keys validated against attribute_definitions
  identity_key text NOT NULL,                      -- normalized brand|model|identity attrs; dedup
  origin text NOT NULL CHECK (origin IN ('TEMPLATE','PROVIDER','IMPORT','ADMIN')),
  owner_business_id uuid,                          -- null for platform templates/shared items
  search_text_translit text,
  search_vector tsvector GENERATED ALWAYS AS (
     setweight(to_tsvector('itsnearby_simple', coalesce(brand,'')||' '||coalesce(model,'')), 'A') ||
     setweight(to_tsvector('itsnearby_simple', canonical_name), 'A') ||
     setweight(to_tsvector('itsnearby_simple', coalesce(canonical_name_kn,'')||' '||coalesce(search_text_translit,'')), 'B')) STORED,
  is_active boolean NOT NULL DEFAULT true, [std]);
CREATE INDEX gix_items_search ON catalog.catalog_items USING gin(search_vector);
CREATE INDEX ix_items_name_trgm ON catalog.catalog_items USING gin(canonical_name gin_trgm_ops);
CREATE INDEX ix_items_model_trgm ON catalog.catalog_items USING gin(model gin_trgm_ops);
CREATE INDEX ix_items_category ON catalog.catalog_items(category_id);
CREATE UNIQUE INDEX ux_items_identity ON catalog.catalog_items(coalesce(owner_business_id,'00000000-0000-0000-0000-000000000000'), identity_key);

CREATE TABLE catalog.catalog_templates (           -- CAT-03 reusable standard templates
  id uuid PRIMARY KEY, catalog_item_id uuid NOT NULL REFERENCES catalog.catalog_items(id),
  default_description text, default_description_kn text, suggested_price_type text CHECK (suggested_price_type IN ('FIXED','STARTING_AT','HOURLY','QUOTE')),
  representative_media_id uuid,                    -- licensed template image (IMG-01)
  is_published boolean NOT NULL DEFAULT false, [std]);
-- templates NEVER carry price amounts or stock (CAT-03)

CREATE TABLE catalog.offers (                      -- branch-specific offering (BranchOffering)
  id uuid PRIMARY KEY,
  business_id uuid NOT NULL, branch_id uuid NOT NULL,
  catalog_item_id uuid NOT NULL REFERENCES catalog.catalog_items(id),
  title_override text CHECK (char_length(title_override) <= 200),
  description text CHECK (char_length(description) <= 4000), description_kn text,
  sku text CHECK (char_length(sku) <= 64),
  status text NOT NULL DEFAULT 'DRAFT' CHECK (status IN ('DRAFT','PUBLISHED','PAUSED','EXPIRED','REMOVED','SUSPENDED')),
  price_type text NOT NULL CHECK (price_type IN ('FIXED','STARTING_AT','HOURLY','QUOTE')),
  price_amount numeric(12,2) CHECK (price_amount > 0 AND price_amount <= 9999999999.99),
  price_max_amount numeric(12,2),                  -- optional range upper for STARTING_AT display only
  currency char(3) NOT NULL DEFAULT 'INR' CHECK (currency = 'INR'),
  price_unit text CHECK (price_unit IN ('PER_ITEM','PER_HOUR','PER_VISIT','PER_SQFT','PER_METER','PER_KG','PER_LITRE')),
  price_confirmed_at timestamptz,
  stock_status text CHECK (stock_status IN ('IN_STOCK','LOW_STOCK','OUT_OF_STOCK','ON_ORDER','UNKNOWN')),  -- null for services
  stock_quantity integer CHECK (stock_quantity >= 0),
  stock_confirmed_at timestamptz,
  service_details_confirmed_at timestamptz,
  valid_from timestamptz, valid_until timestamptz,             -- offer expiry (CAT-07)
  primary_media_id uuid,
  published_at timestamptz, removed_at timestamptz,
  import_job_id uuid,
  [std],
  CONSTRAINT ck_price_semantics CHECK (
      (price_type = 'QUOTE' AND price_amount IS NULL AND price_max_amount IS NULL) OR
      (price_type IN ('FIXED','STARTING_AT','HOURLY') AND price_amount IS NOT NULL)),
  CONSTRAINT ck_hourly_unit CHECK (price_type <> 'HOURLY' OR price_unit = 'PER_HOUR'),
  CONSTRAINT ck_range CHECK (price_max_amount IS NULL OR (price_type='STARTING_AT' AND price_max_amount > price_amount)),
  CONSTRAINT ck_validity CHECK (valid_until IS NULL OR valid_from IS NULL OR valid_until > valid_from));
CREATE UNIQUE INDEX ux_offer_branch_item_active ON catalog.offers(branch_id, catalog_item_id) WHERE status NOT IN ('REMOVED');
CREATE UNIQUE INDEX ux_offer_branch_sku ON catalog.offers(branch_id, sku) WHERE sku IS NOT NULL AND status <> 'REMOVED';
CREATE INDEX ix_offers_branch_status ON catalog.offers(branch_id, status);
CREATE INDEX ix_offers_item_status ON catalog.offers(catalog_item_id, status);
CREATE INDEX ix_offers_expiry ON catalog.offers(valid_until) WHERE status='PUBLISHED' AND valid_until IS NOT NULL;
CREATE INDEX ix_offers_stock_fresh ON catalog.offers(stock_confirmed_at) WHERE status='PUBLISHED';

CREATE TABLE catalog.offer_price_history (         -- append-only
  id uuid PRIMARY KEY, offer_id uuid NOT NULL, price_type text NOT NULL, price_amount numeric(12,2), price_max_amount numeric(12,2),
  price_unit text, change_kind text NOT NULL CHECK (change_kind IN ('SET','CHANGED','RECONFIRMED')),
  actor_user_id uuid, source text NOT NULL CHECK (source IN ('MANUAL','IMPORT','REPORT_CORRECTION','ADMIN')), occurred_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_price_hist_offer ON catalog.offer_price_history(offer_id, occurred_at DESC);

CREATE TABLE catalog.offer_stock_confirmations (   -- append-only; StockEvidence
  id uuid PRIMARY KEY, offer_id uuid NOT NULL, branch_id uuid NOT NULL, stock_status text NOT NULL, stock_quantity integer,
  actor_user_id uuid NOT NULL, source text NOT NULL CHECK (source IN ('MANUAL','ONE_TAP','IMPORT','ADMIN')),
  confirmed_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_stock_conf_offer ON catalog.offer_stock_confirmations(offer_id, confirmed_at DESC);

CREATE TABLE catalog.promotions (                  -- time-bound "offers/promotions" on an offer (CAT-07)
  id uuid PRIMARY KEY, offer_id uuid NOT NULL REFERENCES catalog.offers(id), branch_id uuid NOT NULL,
  title text NOT NULL CHECK (char_length(title) BETWEEN 3 AND 120), title_kn text,
  promo_price_amount numeric(12,2) CHECK (promo_price_amount > 0), discount_percent numeric(5,2) CHECK (discount_percent > 0 AND discount_percent < 100),
  starts_at timestamptz NOT NULL, ends_at timestamptz NOT NULL CHECK (ends_at > starts_at),
  status text NOT NULL DEFAULT 'SCHEDULED' CHECK (status IN ('SCHEDULED','ACTIVE','EXPIRED','CANCELLED')),
  [std], CONSTRAINT ck_promo_one CHECK (num_nonnulls(promo_price_amount, discount_percent) = 1));
CREATE INDEX ix_promos_offer_window ON catalog.promotions(offer_id, starts_at, ends_at);

CREATE TABLE catalog.import_jobs (                 -- CAT-04, CAT-05
  id uuid PRIMARY KEY, business_id uuid NOT NULL, branch_ids uuid[] NOT NULL CHECK (cardinality(branch_ids) >= 1),
  created_by uuid NOT NULL, file_name text NOT NULL, file_format text NOT NULL CHECK (file_format IN ('CSV','XLSX')),
  object_key text NOT NULL, file_size_bytes bigint CHECK (file_size_bytes > 0), file_sha256 bytea,
  column_mapping jsonb, mode text NOT NULL DEFAULT 'UPSERT' CHECK (mode IN ('ADD_ONLY','UPSERT')),
  partial_apply_policy text NOT NULL DEFAULT 'ALL_OR_NOTHING' CHECK (partial_apply_policy IN ('ALL_OR_NOTHING','APPLY_VALID_ROWS')),
  status text NOT NULL DEFAULT 'AWAITING_UPLOAD' CHECK (status IN
     ('AWAITING_UPLOAD','UPLOADED','SCANNING','REJECTED_FILE','PARSING','VALIDATED','AWAITING_CONFIRMATION','COMMITTING','COMPLETED','COMPLETED_WITH_ERRORS','FAILED','CANCELLED','EXPIRED')),
  total_rows int, valid_rows int, error_rows int, add_count int, update_count int, unchanged_count int, duplicate_count int,
  preview_hash bytea,                      -- hash of staged validated rows; commit must present the same hash
  commit_idempotency_key text, committed_by uuid, committed_at timestamptz, completed_at timestamptz,
  failure_code text, expires_at timestamptz NOT NULL, [std]);
CREATE INDEX ix_import_business ON catalog.import_jobs(business_id, created_at DESC);
CREATE UNIQUE INDEX ux_import_commit_key ON catalog.import_jobs(business_id, commit_idempotency_key) WHERE commit_idempotency_key IS NOT NULL;

CREATE TABLE catalog.import_rows (
  id uuid PRIMARY KEY, import_job_id uuid NOT NULL REFERENCES catalog.import_jobs(id) ON DELETE CASCADE,
  row_number int NOT NULL, raw jsonb NOT NULL, normalized jsonb,
  branch_id uuid, dedup_key text,                    -- branch_id + (sku | identity_key)
  proposed_action text CHECK (proposed_action IN ('ADD','UPDATE','UNCHANGED','REJECT','DUPLICATE_IN_FILE')),
  target_offer_id uuid, errors jsonb NOT NULL DEFAULT '[]'::jsonb, warnings jsonb NOT NULL DEFAULT '[]'::jsonb,
  apply_status text NOT NULL DEFAULT 'PENDING' CHECK (apply_status IN ('PENDING','APPLIED','SKIPPED','FAILED')),
  UNIQUE (import_job_id, row_number));
CREATE INDEX ix_import_rows_action ON catalog.import_rows(import_job_id, proposed_action);
```

Import limits — **Build default (provisional)** (A-13): max file 10 MB, max 5,000 data rows, max 40 columns, max 3 concurrent jobs per business, staged rows retained 7 days, unconfirmed job expires after 72 h. Cells beginning with `= + - @ \t \r` are treated as text, prefixed with `'` on export, never evaluated (formula injection). XLSX: first sheet only, macros rejected (`.xlsm` rejected), external links ignored.

Import template columns (CAT-04): `branch_code?`, `sku?`, `category_slug|category_name`, `kind (PRODUCT|SERVICE)`, `name`, `name_kn?`, `brand?`, `model?`, `gtin?`, `attributes.* ?`, `description?`, `price_type`, `price_amount?`, `price_max_amount?`, `price_unit?`, `stock_status?`, `stock_quantity?`, `valid_until?`. Row validation codes: `missing_required`, `invalid_price_type`, `price_required`, `price_forbidden_for_quote`, `unknown_category` (warn + suggest mapping), `invalid_stock_status`, `stock_not_applicable_to_service`, `duplicate_in_file`, `branch_not_authorized`, `value_too_long`, `invalid_number`, `invalid_date`.

### 3.5 Media & AI (`media`) — IMG-01..03, D027

```sql
CREATE TABLE media.license_sources (
  id uuid PRIMARY KEY, name text NOT NULL, license_type text NOT NULL CHECK (license_type IN ('PROVIDER_OWNED','LICENSED_STOCK','MANUFACTURER_PERMITTED','PLATFORM_CREATED')),
  attribution_text text, terms_url text, valid_until timestamptz, [std]);

CREATE TABLE media.media_assets (
  id uuid PRIMARY KEY,
  owner_type text NOT NULL CHECK (owner_type IN ('BUSINESS','USER','PLATFORM')),
  owner_business_id uuid, owner_user_id uuid,
  purpose text NOT NULL CHECK (purpose IN ('OFFER_IMAGE','BRANCH_IMAGE','LOGO','TEMPLATE_IMAGE','REVIEW_PHOTO','CLAIM_EVIDENCE','REPORT_EVIDENCE','IMPORT_FILE')),
  original_object_key text NOT NULL, bucket text NOT NULL CHECK (bucket IN ('PRIVATE','EVIDENCE','QUARANTINE')),
  mime_type text NOT NULL CHECK (mime_type IN ('image/jpeg','image/png','image/webp','image/heic','application/pdf','text/csv','application/vnd.openxmlformats-officedocument.spreadsheetml.sheet')),
  size_bytes bigint NOT NULL CHECK (size_bytes > 0), content_sha256 bytea, width int, height int,
  rights text NOT NULL CHECK (rights IN ('OWNER_ATTESTED','LICENSED','PLATFORM')),
  rights_attested_by uuid, rights_attested_at timestamptz, license_source_id uuid REFERENCES media.license_sources(id),
  is_representative boolean NOT NULL DEFAULT false,      -- IMG-01 "illustrative" label
  processing_status text NOT NULL DEFAULT 'PENDING_UPLOAD' CHECK (processing_status IN
     ('PENDING_UPLOAD','UPLOADED','SCANNING','BLOCKED','PROCESSING','READY','FAILED')),
  moderation_status text NOT NULL DEFAULT 'PENDING' CHECK (moderation_status IN ('PENDING','APPROVED','REJECTED','NOT_REQUIRED')),
  block_reason text, approved_variant_id uuid, deleted_at timestamptz, [std]);
CREATE INDEX ix_media_owner_status ON media.media_assets(owner_business_id, processing_status);
CREATE INDEX ix_media_hash ON media.media_assets(content_sha256);

CREATE TABLE media.media_variants (
  id uuid PRIMARY KEY, media_asset_id uuid NOT NULL REFERENCES media.media_assets(id),
  kind text NOT NULL CHECK (kind IN ('OPTIMIZED','THUMB_160','CARD_480','FULL_1280','AI_CLEANED')),
  object_key text NOT NULL, mime_type text NOT NULL, width int, height int, size_bytes bigint,
  is_public boolean NOT NULL DEFAULT false,   -- only approved variants are copied to public CDN prefix
  created_at timestamptz NOT NULL DEFAULT now(), UNIQUE (media_asset_id, kind));

CREATE TABLE media.media_links (
  id uuid PRIMARY KEY, media_asset_id uuid NOT NULL REFERENCES media.media_assets(id),
  target_type text NOT NULL CHECK (target_type IN ('OFFER','CATALOG_ITEM','TEMPLATE','BRANCH','BUSINESS','REVIEW','REPORT','CLAIM')),
  target_id uuid NOT NULL, sort_order smallint NOT NULL DEFAULT 0, created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (target_type, target_id, media_asset_id));
CREATE INDEX ix_media_links_target ON media.media_links(target_type, target_id);

CREATE TABLE media.media_jobs (
  id uuid PRIMARY KEY, media_asset_id uuid NOT NULL REFERENCES media.media_assets(id),
  step text NOT NULL CHECK (step IN ('SCAN','DECODE_STRIP_METADATA','DERIVATIVES','AI_ANALYZE','PUBLISH')),
  status text NOT NULL CHECK (status IN ('QUEUED','RUNNING','SUCCEEDED','FAILED','SKIPPED')),
  error_code text, attempts smallint NOT NULL DEFAULT 0, started_at timestamptz, finished_at timestamptz, created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_media_jobs_asset ON media.media_jobs(media_asset_id, step);

CREATE TABLE media.ai_suggestions (
  id uuid PRIMARY KEY, media_asset_id uuid NOT NULL REFERENCES media.media_assets(id), business_id uuid,
  kind text NOT NULL CHECK (kind IN ('CLEANUP','QUALITY_GUIDANCE','CATEGORY','DUPLICATE','ATTRIBUTE')),
  payload jsonb NOT NULL,   -- e.g. {"categoryId":..,"label":..} | {"variantId":..} | {"issues":["blurry"]}
  confidence real CHECK (confidence BETWEEN 0 AND 1), model_name text NOT NULL, model_version text NOT NULL, cost_units numeric(10,4),
  status text NOT NULL DEFAULT 'PENDING_REVIEW' CHECK (status IN ('PENDING_REVIEW','ACCEPTED','REJECTED','SUPERSEDED','BELOW_THRESHOLD')),
  decided_by uuid, decided_at timestamptz, created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_ai_sugg_asset ON media.ai_suggestions(media_asset_id, status);
```

Media limits — **Build default (provisional)** (A-13, OD-10): image ≤ 10 MB, ≥ 300×300 px, ≤ 8000 px each side; review photos ≤ 3 per review; offer images ≤ 8 per offer; AI analyses ≤ 200 images/business/month on FREE tier; category suggestions shown only if confidence ≥ 0.6; EXIF/GPS stripped from all derivatives; originals never public.

### 3.6 Trust (`trust`) — REV-01..03, RPT-01..02, D007, D018

```sql
CREATE TABLE trust.reviews (
  id uuid PRIMARY KEY, branch_id uuid NOT NULL, business_id uuid NOT NULL, author_user_id uuid NOT NULL,
  stars smallint NOT NULL CHECK (stars BETWEEN 1 AND 5),
  title text CHECK (char_length(title) <= 100), body text CHECK (char_length(body) <= 2000),
  context text CHECK (context IN ('PURCHASED_PRODUCT','USED_SERVICE','ENQUIRED','VISITED','OTHER')),   -- self-declared, never "verified"
  language text CHECK (language IN ('en','kn','mixed')),
  status text NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING','PUBLISHED','HIDDEN','REMOVED','DELETED_BY_AUTHOR')),
  current_revision int NOT NULL DEFAULT 1, published_at timestamptz, removed_reason_code text, [std]);
CREATE UNIQUE INDEX ux_review_active_author_branch ON trust.reviews(author_user_id, branch_id) WHERE status IN ('PENDING','PUBLISHED','HIDDEN');
CREATE INDEX ix_reviews_branch_status ON trust.reviews(branch_id, status, published_at DESC);

CREATE TABLE trust.review_revisions (   -- append-only
  id uuid PRIMARY KEY, review_id uuid NOT NULL REFERENCES trust.reviews(id), revision int NOT NULL,
  stars smallint NOT NULL, title text, body text, context text, dimensions jsonb, created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (review_id, revision));

CREATE TABLE trust.review_dimensions (
  review_id uuid NOT NULL REFERENCES trust.reviews(id), dimension text NOT NULL CHECK (dimension IN ('PRICE_ACCURACY','STOCK_ACCURACY','RESPONSIVENESS','QUALITY','PUNCTUALITY','PROFESSIONALISM')),
  score smallint NOT NULL CHECK (score BETWEEN 1 AND 5), PRIMARY KEY (review_id, dimension));

CREATE TABLE trust.review_replies (
  id uuid PRIMARY KEY, review_id uuid NOT NULL UNIQUE REFERENCES trust.reviews(id),  -- one reply per review
  branch_id uuid NOT NULL, author_user_id uuid NOT NULL, body text NOT NULL CHECK (char_length(body) BETWEEN 1 AND 1500),
  status text NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING','PUBLISHED','HIDDEN','REMOVED')), published_at timestamptz, [std]);

CREATE TABLE trust.branch_rating_summary (           -- maintained by consumer of ReviewPublished/Removed
  branch_id uuid PRIMARY KEY, review_count int NOT NULL DEFAULT 0, rating_avg numeric(3,2),
  star_histogram int[] NOT NULL DEFAULT '{0,0,0,0,0}', dimension_avgs jsonb NOT NULL DEFAULT '{}', updated_at timestamptz NOT NULL DEFAULT now());

CREATE TABLE trust.reports (
  id uuid PRIMARY KEY, target_type text NOT NULL CHECK (target_type IN ('BRANCH','OFFER','REVIEW','REVIEW_REPLY','MEDIA','THIRD_PARTY_PLACE')),
  target_id uuid NOT NULL, branch_id uuid, business_id uuid,
  reason text NOT NULL CHECK (reason IN ('WRONG_PRICE','WRONG_STOCK','WRONG_PHONE','PERMANENTLY_CLOSED','WRONG_LOCATION','WRONG_COVERAGE','SUSPICIOUS_BEHAVIOR','FAKE_BUSINESS','ABUSIVE_CONTENT','SPAM','PRIVACY_EXPOSURE','OTHER')),
  details text CHECK (char_length(details) <= 1000), proposed_value jsonb,    -- e.g. {"phone":"+91..."}
  reporter_user_id uuid, reporter_fingerprint bytea,     -- hashed ip+device for anonymous throttling; never exposed
  status text NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN','TRIAGED','PROVIDER_NOTIFIED','IN_REVIEW','RESOLVED_ACTION_TAKEN','RESOLVED_NO_ACTION','DUPLICATE','ESCALATED','REJECTED_ABUSIVE')),
  duplicate_of uuid, resolution_code text, resolution_note text, resolved_by uuid, resolved_at timestamptz, [std]);
CREATE INDEX ix_reports_target_status ON trust.reports(target_type, target_id, status);
CREATE INDEX ix_reports_branch_status ON trust.reports(branch_id, status);

CREATE TABLE trust.report_evidence (id uuid PRIMARY KEY, report_id uuid NOT NULL REFERENCES trust.reports(id), media_asset_id uuid, note text, created_at timestamptz NOT NULL DEFAULT now());

CREATE TABLE trust.moderation_cases (
  id uuid PRIMARY KEY, subject_type text NOT NULL CHECK (subject_type IN ('REVIEW','REVIEW_REPLY','MEDIA','REPORT','BRANCH','OFFER','USER')),
  subject_id uuid NOT NULL, origin text NOT NULL CHECK (origin IN ('AUTO_FILTER','REPORT','PROVIDER_FLAG','ADMIN')),
  queue text NOT NULL DEFAULT 'GENERAL' CHECK (queue IN ('GENERAL','REVIEWS','MEDIA','REPORTS','ESCALATION','APPEALS')),
  priority smallint NOT NULL DEFAULT 3 CHECK (priority BETWEEN 1 AND 5), signals jsonb NOT NULL DEFAULT '{}',
  status text NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN','ASSIGNED','DECIDED','ESCALATED','CLOSED')),
  assigned_to uuid, sla_due_at timestamptz, [std]);
CREATE INDEX ix_modcase_queue ON trust.moderation_cases(queue, status, priority, created_at);
CREATE UNIQUE INDEX ux_modcase_open_subject ON trust.moderation_cases(subject_type, subject_id) WHERE status IN ('OPEN','ASSIGNED','ESCALATED');

CREATE TABLE trust.moderation_decisions (  -- append-only
  id uuid PRIMARY KEY, case_id uuid NOT NULL REFERENCES trust.moderation_cases(id), decided_by uuid NOT NULL,
  decision text NOT NULL CHECK (decision IN ('APPROVE','HIDE','REMOVE','RESTORE','APPLY_CORRECTION','NO_ACTION','ESCALATE','WARN_USER','SUSPEND_USER','SUSPEND_BRANCH')),
  reason_code text NOT NULL, note text, applied_changes jsonb, created_at timestamptz NOT NULL DEFAULT now());

CREATE TABLE trust.trust_appeals (
  id uuid PRIMARY KEY, decision_id uuid NOT NULL REFERENCES trust.moderation_decisions(id), appellant_user_id uuid NOT NULL,
  reason text NOT NULL CHECK (char_length(reason) BETWEEN 20 AND 2000),
  status text NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN','UPHELD','OVERTURNED','WITHDRAWN')), decided_by uuid, decided_at timestamptz, [std]);

CREATE TABLE trust.abuse_signals (
  id uuid PRIMARY KEY, subject_type text NOT NULL, subject_id uuid NOT NULL, signal text NOT NULL, score real NOT NULL, details jsonb,
  created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_abuse_subject ON trust.abuse_signals(subject_type, subject_id, created_at DESC);
```

> **Reports as built (ST-071, DEC-093, 2026-12-26; migration 0075).** In place of `reports`, `report_evidence` and, for reports,
> `moderation_cases`: `trust.report_cases` (one open case for a shop or item and a reason, whose turn it is, the shop's answer, the
> outcome), `trust.reports` (one a person; the words encrypted; no account), `trust.report_case_events` (the history) and
> `trust.report_attempts` (the day's limits, kept one day). `WRONG_HOURS` is a reason; `FAKE_BUSINESS`, `ABUSIVE_CONTENT`, `SPAM` and
> `PRIVACY_EXPOSURE` aren't offered. Limits (`Trust:Reports`): 3 a day for a device, 10 for an internet address, 10 new cases a day for
> a branch, and 300 an hour for everyone (100 more for frauds). The sentence on reports below is replaced by these.

Trust limits — **Build default (provisional)** (A-08): reviews: account age ≥ 0 but phone-verified; ≤ 5 new reviews/user/day; review of own business (any role on business) forbidden (`self_review_forbidden`); auto-publish when no filter hit, else PENDING; review-bombing detector: > 10 reviews on one branch in 1 h → new ones held PENDING. Reports: anonymous ≤ 5/day per fingerprint, ≤ 3 per target per fingerprint per 7 days; signed-in ≤ 20/day.

### 3.7 Engagement (`engagement`) — LOC-01/02, ENG-01..03, D020, D029

```sql
CREATE TABLE engagement.saved_locations (
  id uuid PRIMARY KEY, user_id uuid NOT NULL,
  label text NOT NULL CHECK (label IN ('HOME','WORK','OTHER')), custom_name text CHECK (char_length(custom_name) BETWEEN 1 AND 40),
  point geography(Point,4326) NOT NULL, locality_id uuid, display_text text CHECK (char_length(display_text) <= 200),
  is_default boolean NOT NULL DEFAULT false, [std]);
CREATE UNIQUE INDEX ux_saved_loc_home_work ON engagement.saved_locations(user_id, label) WHERE label IN ('HOME','WORK');
CREATE UNIQUE INDEX ux_saved_loc_default ON engagement.saved_locations(user_id) WHERE is_default;
-- max 10 per user enforced in application (Build default (provisional))

CREATE TABLE engagement.favorites (
  id uuid PRIMARY KEY, user_id uuid NOT NULL, target_type text NOT NULL CHECK (target_type IN ('BRANCH','OFFER')),
  target_id uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now(), UNIQUE (user_id, target_type, target_id));

CREATE TABLE engagement.search_history (           -- user-visible recent searches; privacy minimised
  id uuid PRIMARY KEY, user_id uuid NOT NULL, query_text text NOT NULL CHECK (char_length(query_text) <= 200),
  locale text, locality_id uuid,                   -- no raw coordinates stored
  filters jsonb, searched_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_search_hist_user ON engagement.search_history(user_id, searched_at DESC);
-- retention: keep last 50 per user, purge > 90 days (Build default (provisional), OD-11)

CREATE TABLE engagement.alert_subscriptions (
  id uuid PRIMARY KEY, user_id uuid NOT NULL,
  target_type text NOT NULL CHECK (target_type IN ('CATALOG_ITEM','CATEGORY_QUERY')),
  catalog_item_id uuid, category_id uuid, query_text text,
  origin_point geography(Point,4326) NOT NULL, radius_m integer NOT NULL CHECK (radius_m BETWEEN 1000 AND 50000),
  saved_location_id uuid,
  channels text[] NOT NULL DEFAULT '{PUSH,IN_APP}' CHECK (channels <@ ARRAY['IN_APP','PUSH','SMS','WHATSAPP']),
  status text NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE','PAUSED','EXPIRED','CANCELLED')),
  expires_at timestamptz NOT NULL, last_sent_at timestamptz, sent_count int NOT NULL DEFAULT 0, [std],
  CONSTRAINT ck_alert_target CHECK ((target_type='CATALOG_ITEM' AND catalog_item_id IS NOT NULL) OR (target_type='CATEGORY_QUERY' AND category_id IS NOT NULL)));
CREATE INDEX ix_alert_user_active ON engagement.alert_subscriptions(user_id) WHERE status='ACTIVE';
CREATE INDEX ix_alert_item_active ON engagement.alert_subscriptions(catalog_item_id) WHERE status='ACTIVE';
CREATE INDEX gx_alert_origin ON engagement.alert_subscriptions USING gist(origin_point) WHERE status='ACTIVE';

CREATE TABLE engagement.alert_matches (
  id uuid PRIMARY KEY, alert_id uuid NOT NULL REFERENCES engagement.alert_subscriptions(id), offer_id uuid NOT NULL, branch_id uuid NOT NULL,
  stock_confirmation_id uuid NOT NULL, dedup_key text NOT NULL UNIQUE,   -- alert_id|branch_id|date-window
  outcome text NOT NULL CHECK (outcome IN ('NOTIFIED','SUPPRESSED_DEDUP','SUPPRESSED_NO_CONSENT','SUPPRESSED_STALE','SUPPRESSED_CAP')),
  created_at timestamptz NOT NULL DEFAULT now());
```
Alert rules — **Build default (provisional)** (OD-07): CATALOG_ITEM alerts only in V1 P0 (CATEGORY_QUERY is P1); alert TTL 30 days; max 20 active alerts/user; dedup window per (alert, branch) 7 days; max 3 notifications per alert per day; eligible only when stock confirmation is MANUAL/ONE_TAP/IMPORT by an authorized provider within the last 1 h, status IN_STOCK/LOW_STOCK, offer PUBLISHED, branch PUBLISHED, business MANAGED.

### 3.8 Notifications (`notify`) — NOT-01..02, D021

```sql
CREATE TABLE notify.notification_preferences (
  id uuid PRIMARY KEY, user_id uuid NOT NULL, business_id uuid,      -- null = personal/customer prefs
  topic text NOT NULL CHECK (topic IN ('AVAILABILITY_ALERTS','CLAIM_STATUS','MODERATION','REVIEWS','REPORTS','CATALOG_REMINDERS','IMPORT_RESULTS','ACCOUNT_SECURITY','BILLING')),
  channels_enabled text[] NOT NULL, channel_priority text[] NOT NULL,   -- e.g. {IN_APP,PUSH,WHATSAPP,SMS}
  quiet_hours_start time, quiet_hours_end time, [std]);
CREATE UNIQUE INDEX ux_notif_pref ON notify.notification_preferences(user_id, coalesce(business_id,'00000000-0000-0000-0000-000000000000'), topic);

CREATE TABLE notify.push_devices (
  id uuid PRIMARY KEY, user_id uuid NOT NULL, platform text NOT NULL CHECK (platform IN ('ANDROID','IOS','WEB')),
  token text NOT NULL, app_version text, locale text, last_seen_at timestamptz, revoked_at timestamptz, created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (token));

CREATE TABLE notify.message_templates (
  id uuid PRIMARY KEY, code text NOT NULL, channel text NOT NULL CHECK (channel IN ('IN_APP','PUSH','SMS','WHATSAPP')),
  locale text NOT NULL, body text NOT NULL, title text, external_template_id text,  -- DLT id / WA template name
  approval_status text NOT NULL DEFAULT 'DRAFT' CHECK (approval_status IN ('DRAFT','SUBMITTED','APPROVED','REJECTED')),
  is_active boolean NOT NULL DEFAULT false, [std], UNIQUE (code, channel, locale));

CREATE TABLE notify.messages (                      -- logical message (in-app inbox entry)
  id uuid PRIMARY KEY, user_id uuid NOT NULL, business_id uuid, topic text NOT NULL, template_code text NOT NULL,
  params jsonb NOT NULL,                             -- MUST NOT contain private addresses (privacy test)
  deep_link text, source_event_id uuid, dedup_key text NOT NULL,
  read_at timestamptz, expires_at timestamptz, created_at timestamptz NOT NULL DEFAULT now(), UNIQUE (dedup_key));
CREATE INDEX ix_messages_user ON notify.messages(user_id, created_at DESC);

CREATE TABLE notify.notification_deliveries (
  id uuid PRIMARY KEY, message_id uuid NOT NULL REFERENCES notify.messages(id), event_id uuid,
  channel text NOT NULL, dedup_key text NOT NULL UNIQUE,                 -- message_id|channel
  status text NOT NULL DEFAULT 'QUEUED' CHECK (status IN ('QUEUED','SENDING','SENT','DELIVERED','READ','FAILED','SKIPPED_PREFERENCE','SKIPPED_NO_CONSENT','SKIPPED_FALLBACK_NOT_NEEDED','SKIPPED_QUIET_HOURS','DEAD')),
  attempt_count smallint NOT NULL DEFAULT 0, next_attempt_at timestamptz, provider_message_id text, last_error text, cost_units numeric(10,4),
  [std]);
CREATE INDEX ix_deliveries_status ON notify.notification_deliveries(status, next_attempt_at);

CREATE TABLE notify.delivery_attempts (             -- append-only
  id uuid PRIMARY KEY, delivery_id uuid NOT NULL REFERENCES notify.notification_deliveries(id), attempt smallint NOT NULL,
  outcome text NOT NULL, provider_response_code text, latency_ms int, created_at timestamptz NOT NULL DEFAULT now());

CREATE TABLE notify.suppression_list (phone_or_token_hash bytea PRIMARY KEY, channel text NOT NULL, reason text NOT NULL, created_at timestamptz NOT NULL DEFAULT now());
```

Channel orchestration (NOT-01): IN_APP always written; then attempt first channel in `channel_priority` that is enabled + consented; fallback to next only if prior attempt FAILED or not DELIVERED within **Build default (provisional)** 15 min (push) — SMS/WhatsApp never both sent for one message. Customer availability alerts: IN_APP + PUSH only by default; SMS/WhatsApp only with explicit consent and approved template.

### 3.9 Analytics (`analytics`) — ANA-01..02, ENG-04, D022

```sql
CREATE TABLE analytics.analytics_events (           -- raw ingest; partitioned by month; retention 90 d (Build default (provisional))
  id uuid NOT NULL, occurred_at timestamptz NOT NULL, received_at timestamptz NOT NULL DEFAULT now(),
  event_name text NOT NULL CHECK (event_name IN ('SEARCH_PERFORMED','RESULT_IMPRESSION','PROFILE_VIEW','CALL_CLICK','DIRECTIONS_CLICK','WHATSAPP_CLICK','OFFER_VIEW','MAP_TOGGLE','SEARCH_THIS_AREA','FAVORITE_ADDED','ALERT_CREATED')),
  anon_session_id uuid NOT NULL,                     -- rotating; not user_id
  branch_id uuid, business_id uuid, offer_id uuid, category_id uuid, locality_id uuid,
  result_kind text, rank_position smallint, client text CHECK (client IN ('WEB','ANDROID','IOS')),
  props jsonb NOT NULL DEFAULT '{}', PRIMARY KEY (id, occurred_at)) PARTITION BY RANGE (occurred_at);
CREATE INDEX ix_ae_branch_time ON analytics.analytics_events(branch_id, occurred_at);

CREATE TABLE analytics.analytics_daily (
  date date NOT NULL, branch_id uuid NOT NULL, business_id uuid NOT NULL,
  metric text NOT NULL CHECK (metric IN ('IMPRESSIONS','PROFILE_VIEWS','CALL_CLICKS','DIRECTIONS_CLICKS','WHATSAPP_CLICKS','OFFER_VIEWS','UNIQUE_SEARCH_SESSIONS')),
  count bigint NOT NULL CHECK (count >= 0), PRIMARY KEY (date, branch_id, metric));

CREATE TABLE analytics.demand_daily (               -- aggregate demand insights; k-anonymity
  date date NOT NULL, category_id uuid NOT NULL, locality_id uuid NOT NULL, query_cluster text NOT NULL,
  search_count int NOT NULL, zero_result_count int NOT NULL, PRIMARY KEY (date, category_id, locality_id, query_cluster));
```
ANA rules: provider-facing figures < **Build default (provisional)** k = 10 per cell are shown as "<10" (J09 low-sample privacy); no user ids in analytics tables; metric labels "clicks" never "leads/calls/sales" (ENG-04, ANA-02).

### 3.10 Entitlements & flags (`entitle`) — ENT-01..02, D010, D023, D031

```sql
CREATE TABLE entitle.plans (id uuid PRIMARY KEY, code text NOT NULL UNIQUE CHECK (code ~ '^[A-Z][A-Z0-9_]{1,31}$'), name text NOT NULL, name_kn text, is_default boolean NOT NULL DEFAULT false,
  is_public boolean NOT NULL DEFAULT true, status text NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('DRAFT','ACTIVE','RETIRED')), [std]);   -- seed FREE (default) + PRO (V2, D039); prices in billing.plan_prices
CREATE TABLE entitle.plan_features (plan_id uuid NOT NULL REFERENCES entitle.plans(id), feature_key text NOT NULL, limit_value integer, enabled boolean NOT NULL, PRIMARY KEY (plan_id, feature_key));
CREATE TABLE entitle.entitlements (
  id uuid PRIMARY KEY, business_id uuid NOT NULL, feature_key text NOT NULL, source text NOT NULL CHECK (source IN ('PLAN','ADMIN_GRANT','PROMOTION','V2_USAGE')),
  limit_value integer, starts_at timestamptz NOT NULL, ends_at timestamptz, status text NOT NULL CHECK (status IN ('ACTIVE','EXPIRED','REVOKED')), [std]);
CREATE INDEX ix_entitlements_business ON entitle.entitlements(business_id, feature_key, status);
CREATE TABLE entitle.subscriptions (                -- V1: data model only; V2 lifecycle per 04 §18 (D039); never read by Search
  id uuid PRIMARY KEY, business_id uuid NOT NULL, plan_id uuid NOT NULL,
  status text NOT NULL CHECK (status IN ('PENDING_PAYMENT','TRIALING','ACTIVE','PAST_DUE','CANCEL_SCHEDULED','EXPIRED','CANCELLED')),
  starts_at timestamptz NOT NULL, ends_at timestamptz,
  current_period_start timestamptz, current_period_end timestamptz, grace_until timestamptz,
  auto_renew boolean NOT NULL DEFAULT false, mandate_ref_ciphertext bytea, key_version smallint,
  plan_price_id uuid, source text NOT NULL DEFAULT 'PURCHASE' CHECK (source IN ('PURCHASE','COUPON_TRIAL','ADMIN_GRANT')), [std]);
CREATE UNIQUE INDEX ux_subscription_open ON entitle.subscriptions(business_id)
  WHERE status IN ('PENDING_PAYMENT','TRIALING','ACTIVE','PAST_DUE','CANCEL_SCHEDULED');   -- one live subscription per business
CREATE TABLE entitle.sponsorships (                 -- disabled in V1 (flag sponsored_cards=false); separate from organic
  id uuid PRIMARY KEY, business_id uuid NOT NULL, branch_id uuid, category_id uuid, locality_id uuid,
  label text NOT NULL DEFAULT 'Sponsored', starts_at timestamptz NOT NULL, ends_at timestamptz NOT NULL, status text NOT NULL CHECK (status IN ('DRAFT','ACTIVE','ENDED')), [std]);
CREATE TABLE entitle.feature_flags (
  key text PRIMARY KEY, description text NOT NULL, enabled boolean NOT NULL DEFAULT false, rollout_percent smallint NOT NULL DEFAULT 0 CHECK (rollout_percent BETWEEN 0 AND 100),
  allow_business_ids uuid[] NOT NULL DEFAULT '{}', updated_by uuid, [std]);
```
**Build default (provisional) FREE plan features (OD-12, A-12):** `branches.max`=5 (DEC-072), `offers.max_per_branch`=1000, `imports.per_month`=20, `ai_images.per_month`=200, `staff.max`=10, `analytics.history_days`=90; FREE includes verified listing, catalog, contact, reviews/replies, alerts to customers, notifications (in-app/push; SMS/WA per budget). PREMIUM features empty in V1. DB-10.1: The Search module MUST NOT have SELECT grant on `entitle.*` and `billing.*` (structural guarantee of D010/SRCH-04).

### 3.11 Admin & audit (`admin`) — OPS-01, V2-AUD-01

```sql
CREATE TABLE admin.audit_events (   -- append-only; partition by month; retention per OD-11 (Build default (provisional) 3 years)
  id uuid NOT NULL, occurred_at timestamptz NOT NULL DEFAULT now(),
  actor_type text NOT NULL CHECK (actor_type IN ('USER','SERVICE','SYSTEM')), actor_id uuid, actor_role text,
  action text NOT NULL, target_type text NOT NULL, target_id uuid, business_id uuid, branch_id uuid,
  reason_code text, reason_text text, diff jsonb, ip_hash bytea, user_agent text, correlation_id uuid NOT NULL,
  category text NOT NULL DEFAULT 'GENERAL' CHECK (category IN ('GENERAL','SECURITY','FINANCIAL','PRIVACY','MODERATION','OWNERSHIP')),
  PRIMARY KEY (id, occurred_at)) PARTITION BY RANGE (occurred_at);
CREATE INDEX ix_audit_target ON admin.audit_events(target_type, target_id, occurred_at DESC);
CREATE INDEX ix_audit_actor ON admin.audit_events(actor_id, occurred_at DESC);
CREATE INDEX ix_audit_business ON admin.audit_events(business_id, occurred_at DESC);

CREATE TABLE admin.admin_actions (id uuid PRIMARY KEY, admin_user_id uuid NOT NULL, action text NOT NULL, payload jsonb NOT NULL, audit_event_id uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now());
-- V2 §7: security_audit_events and financial_audit_events are implemented as views over audit_events filtered by category
CREATE VIEW admin.security_audit_events AS SELECT * FROM admin.audit_events WHERE category IN ('SECURITY','OWNERSHIP');
CREATE VIEW admin.financial_audit_events AS SELECT * FROM admin.audit_events WHERE category = 'FINANCIAL';
```
Audit actions (minimum set): `AUTH_LOGIN`, `AUTH_STEPUP`, `ROLE_GRANTED`, `ROLE_REVOKED`, `INVITE_SENT`, `CLAIM_DECIDED`, `CLAIM_APPEAL_DECIDED`, `VERIFICATION_REVOKED`, `BRANCH_PUBLISHED`, `BRANCH_SUSPENDED`, `PRIVATE_ADDRESS_VIEWED` (by staff/admin), `EVIDENCE_VIEWED`, `EVIDENCE_DELETED` (DEC-128), `MODERATION_DECIDED`, `TAXONOMY_CHANGED`, `FLAG_CHANGED`, `ENTITLEMENT_CHANGED`, `IMPORT_COMMITTED`, `DLQ_REPLAYED`, `ACCOUNT_DELETED`; the security, privacy and claim moves added by ST-090 (DEC-038): `SESSION_REVOKED`, `ACCOUNT_DELETION_REQUESTED`, `DATA_EXPORT_REQUESTED`, `DATA_EXPORT_CREATED`, `CLAIM_CREATED`, `CLAIM_SUBMITTED`, `CLAIM_WITHDRAWN`, `CLAIM_RESPONDED`, `CLAIM_APPEALED`, `CLAIM_EXPIRED`, `EVIDENCE_ATTACHED`, `EVIDENCE_REMOVED` (ST-053: the claimant removed an item before review), `EVIDENCE_PURGED`, `BUSINESS_ARCHIVED`; the staff factor's, added by ST-091 (DEC-040): `STAFF_FACTOR_ENROLLED`, `STAFF_FACTOR_LOCKED`, `STAFF_FACTOR_REVOKED` (by the ops command with its reason code, or by the staff member with `REPLACED_BY_NEW_ENROLMENT` when a waiting set-up is replaced), `STAFF_ENROLMENT_CODE_ISSUED`; the verification queue's, added by ST-052: `CASE_ASSIGNED` (a case given to a staff member, moving a SUBMITTED claim to IN_REVIEW); `EVIDENCE_VIEWED` records each file view and each reference reveal (`reveal`: FILE or REFERENCE); `ROLE_GRANT_SKIPPED` (an approved claimant's account was no longer ACTIVE when `ProviderVerified` arrived, so no OWNER role was granted; reason code: the account status); V2: `PRICE_VERSION_CREATED`, `OPERATION_SETTLED`, `REFUND_DECIDED`, `POSTPAID_APPROVED`, `TRANSFER_REQUESTED/APPROVED/REJECTED/EXPIRED/COMPLETED`, `SUPPORT_EXCEPTION_DECIDED`, `ACCOUNT_CLOSED`.

### 3.12 Platform (`platform`) — outbox, jobs, idempotency, rate limits, third-party provenance

```sql
CREATE TABLE platform.outbox_events (
  id uuid PRIMARY KEY, type text NOT NULL, version smallint NOT NULL DEFAULT 1,
  aggregate_type text NOT NULL, aggregate_id uuid NOT NULL, payload jsonb NOT NULL,
  correlation_id uuid NOT NULL, causation_id uuid, actor_user_id uuid,
  occurred_at timestamptz NOT NULL DEFAULT now(), available_at timestamptz NOT NULL DEFAULT now(),
  published_at timestamptz, attempts smallint NOT NULL DEFAULT 0, last_error text);
CREATE INDEX ix_outbox_unpublished ON platform.outbox_events(available_at, id) WHERE published_at IS NULL;

CREATE TABLE platform.inbox_consumptions (
  consumer text NOT NULL, event_id uuid NOT NULL, status text NOT NULL DEFAULT 'DONE' CHECK (status IN ('DONE','FAILED')),
  processed_at timestamptz NOT NULL DEFAULT now(), PRIMARY KEY (consumer, event_id));

CREATE TABLE platform.jobs (
  id uuid PRIMARY KEY, queue text NOT NULL, type text NOT NULL, payload jsonb NOT NULL,
  status text NOT NULL DEFAULT 'QUEUED' CHECK (status IN ('QUEUED','RUNNING','SUCCEEDED','FAILED','DEAD','CANCELLED')),
  run_at timestamptz NOT NULL DEFAULT now(), attempts smallint NOT NULL DEFAULT 0, max_attempts smallint NOT NULL DEFAULT 10,
  locked_by text, locked_until timestamptz, dedup_key text, correlation_id uuid, last_error text, [std]);
CREATE INDEX ix_jobs_due ON platform.jobs(queue, run_at) WHERE status='QUEUED';
CREATE UNIQUE INDEX ux_jobs_dedup_active ON platform.jobs(dedup_key) WHERE dedup_key IS NOT NULL AND status IN ('QUEUED','RUNNING');

CREATE TABLE platform.job_attempts (id uuid PRIMARY KEY, job_id uuid NOT NULL REFERENCES platform.jobs(id), attempt smallint NOT NULL, started_at timestamptz NOT NULL, finished_at timestamptz, outcome text, error text);
CREATE TABLE platform.dead_letters (id uuid PRIMARY KEY, source text NOT NULL CHECK (source IN ('OUTBOX','JOB')), source_id uuid NOT NULL, consumer text, payload jsonb NOT NULL, error text, created_at timestamptz NOT NULL DEFAULT now(), replayed_at timestamptz, replayed_by uuid);

CREATE TABLE platform.idempotency_keys (
  scope text NOT NULL,            -- user_id or 'anon:'+fingerprint
  key text NOT NULL CHECK (char_length(key) BETWEEN 8 AND 128), method text NOT NULL, path text NOT NULL,
  request_hash bytea NOT NULL, status text NOT NULL CHECK (status IN ('IN_PROGRESS','COMPLETED')),
  response_status smallint, response_body jsonb, created_at timestamptz NOT NULL DEFAULT now(), expires_at timestamptz NOT NULL,
  PRIMARY KEY (scope, key));

CREATE TABLE platform.rate_limit_buckets (bucket_key text PRIMARY KEY, tokens real NOT NULL, refilled_at timestamptz NOT NULL);

CREATE TABLE platform.third_party_places (          -- licensed external places cache (OD-04, A-03)
  id uuid PRIMARY KEY, source text NOT NULL, external_place_id text NOT NULL,
  display_name text NOT NULL, licensed_fields jsonb NOT NULL,   -- only fields the license allows caching
  point geography(Point,4326), category_hints text[], rating numeric(2,1), rating_count int,
  attribution jsonb NOT NULL, retrieved_at timestamptz NOT NULL, allowed_cache_until timestamptz NOT NULL,
  linked_business_id uuid, link_status text NOT NULL DEFAULT 'UNLINKED' CHECK (link_status IN ('UNLINKED','LINKED','SUPPRESSED_DUPLICATE')),
  UNIQUE (source, external_place_id));
CREATE INDEX gx_tpp_point ON platform.third_party_places USING gist(point);
CREATE INDEX ix_tpp_cache_exp ON platform.third_party_places(allowed_cache_until);

CREATE TABLE platform.third_party_provenance (     -- generic provenance for any field derived from third party
  id uuid PRIMARY KEY, target_type text NOT NULL, target_id uuid NOT NULL, field text NOT NULL,
  source text NOT NULL, source_ref text NOT NULL, retrieved_at timestamptz NOT NULL, allowed_retention_until timestamptz,
  attribution jsonb, created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_tpprov_target ON platform.third_party_provenance(target_type, target_id);
```
Rules: idempotency keys retained 24 h (**Build default (provisional)**); third-party cache purged at `allowed_cache_until` (default 0 h i.e. no caching beyond request unless license allows — OD-04); dedup linking when a first-party branch is within 75 m and normalized name/phone match ≥ threshold → `SUPPRESSED_DUPLICATE` with first-party shown.

### 3.13 Search (`search`) — SRCH-01..08, D002, D010, D028

```sql
CREATE TABLE search.search_documents (               -- denormalised read model; rebuilt from events
  id uuid PRIMARY KEY,                               -- = offer_id for EXACT_OFFER docs, branch_id for BRANCH docs
  doc_kind text NOT NULL CHECK (doc_kind IN ('OFFER','BRANCH')),
  branch_id uuid NOT NULL, business_id uuid NOT NULL, catalog_item_id uuid, category_ids uuid[] NOT NULL,
  location_type text NOT NULL, public_point geography(Point,4326), coverage geography(MultiPolygon,4326),
  title text NOT NULL, title_kn text, brand text, model text, identity_key text,
  tsv tsvector NOT NULL, trigram_text text NOT NULL,
  price_type text, price_amount numeric(12,2), price_confirmed_at timestamptz,
  stock_status text, stock_confirmed_at timestamptz, valid_until timestamptz,
  is_verified_provider boolean NOT NULL, rating_avg numeric(3,2), review_count int NOT NULL DEFAULT 0,
  management_status text NOT NULL, operational_status text NOT NULL,
  quality_score real NOT NULL DEFAULT 0, is_searchable boolean NOT NULL, indexed_at timestamptz NOT NULL DEFAULT now(), source_version bigint NOT NULL);
CREATE INDEX gix_sd_tsv ON search.search_documents USING gin(tsv) WHERE is_searchable;
CREATE INDEX ix_sd_trgm ON search.search_documents USING gin(trigram_text gin_trgm_ops) WHERE is_searchable;
CREATE INDEX gx_sd_point ON search.search_documents USING gist(public_point) WHERE is_searchable;
CREATE INDEX gx_sd_coverage ON search.search_documents USING gist(coverage) WHERE is_searchable;
CREATE INDEX ix_sd_categories ON search.search_documents USING gin(category_ids);

CREATE TABLE search.search_index_state (aggregate_type text NOT NULL, aggregate_id uuid NOT NULL, last_event_id uuid, source_version bigint NOT NULL, indexed_at timestamptz NOT NULL, PRIMARY KEY (aggregate_type, aggregate_id));
CREATE TABLE search.query_interpretations (          -- sampled (≤ 5%) for relevance tuning; no user id; 30 d retention
  id uuid PRIMARY KEY, raw_query text NOT NULL, normalized text NOT NULL, detected_locale text, interpreted jsonb NOT NULL, confidence real, result_counts jsonb, created_at timestamptz NOT NULL DEFAULT now());
```
`is_searchable` = offer.status='PUBLISHED' AND (valid_until IS NULL OR valid_until > now()) AND branch.status='PUBLISHED' AND business.publication_status='PUBLISHED' AND business.operational_status <> 'SUSPENDED'. Public search additionally applies `valid_until > now()` at query time (index lag safety). `search_documents` contains **no private address fields**; `coverage` for service-area docs is the generalized coverage only.

### 3.14 V2 tables (`billing`, `provider` lifecycle/ownership) — D031–D038

> All V2 tables are created by V2 migrations behind flags `v2_billing`, `v2_postpaid`, `v2_ownership_transfer`, `v2_support_exceptions`. Unit `credit` vs INR is V2-OI-01: **Build default (provisional)** — store both `amount_credits numeric(18,4)` and `credit_to_inr_rate` snapshot; set rate 1 credit = ₹1.00 in config.

```sql
CREATE TABLE billing.billing_accounts (
  id uuid PRIMARY KEY, business_id uuid NOT NULL UNIQUE,
  mode text NOT NULL DEFAULT 'PREPAID' CHECK (mode IN ('PREPAID','POSTPAID')),
  postpaid_status text NOT NULL DEFAULT 'NOT_REQUESTED' CHECK (postpaid_status IN ('NOT_REQUESTED','REQUESTED','APPROVED','REJECTED','SUSPENDED')),
  credit_limit_credits numeric(18,4) NOT NULL DEFAULT 0 CHECK (credit_limit_credits >= 0),
  monthly_spend_cap_credits numeric(18,4) CHECK (monthly_spend_cap_credits > 0),
  restriction_status text NOT NULL DEFAULT 'NONE' CHECK (restriction_status IN ('NONE','PREMIUM_RESTRICTED_OVERDUE','PREMIUM_RESTRICTED_ADMIN')),
  gstin_ciphertext bytea, billing_name text, billing_address_ciphertext bytea, key_version smallint,
  approved_by uuid, approved_at timestamptz, [std],
  CONSTRAINT ck_postpaid CHECK (mode='PREPAID' OR postpaid_status='APPROVED'));

CREATE TABLE billing.billable_features (id uuid PRIMARY KEY, code text NOT NULL UNIQUE, name text NOT NULL, unit text NOT NULL, description text, is_active boolean NOT NULL DEFAULT true, [std]);
CREATE TABLE billing.price_schedules (               -- V2-MON-01 versioned pricing
  id uuid PRIMARY KEY, feature_id uuid NOT NULL REFERENCES billing.billable_features(id), version int NOT NULL,
  unit_price_credits numeric(18,4) NOT NULL CHECK (unit_price_credits >= 0), free_allowance_per_month numeric(18,4) NOT NULL DEFAULT 0,
  effective_from timestamptz NOT NULL, effective_to timestamptz, created_by uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (feature_id, version),
  EXCLUDE USING gist (feature_id WITH =, tstzrange(effective_from, coalesce(effective_to,'infinity')) WITH &&));  -- exactly one active version
CREATE TABLE billing.usage_meters (business_id uuid NOT NULL, feature_id uuid NOT NULL, period_month date NOT NULL, quantity numeric(18,4) NOT NULL DEFAULT 0, free_used numeric(18,4) NOT NULL DEFAULT 0, PRIMARY KEY (business_id, feature_id, period_month));

CREATE TABLE billing.operation_reservations (        -- V2-MON-02/03, V2-WAL-01/04
  id uuid PRIMARY KEY, operation_id text NOT NULL, business_id uuid NOT NULL, billing_account_id uuid NOT NULL,
  feature_id uuid NOT NULL, price_schedule_id uuid NOT NULL, quantity numeric(18,4) NOT NULL CHECK (quantity > 0),
  quoted_credits numeric(18,4) NOT NULL, reserved_credits numeric(18,4) NOT NULL, settled_credits numeric(18,4),
  funding text NOT NULL CHECK (funding IN ('WALLET','POSTPAID')), quote_expires_at timestamptz NOT NULL,
  status text NOT NULL CHECK (status IN ('QUOTED','RESERVED','EXECUTING','SETTLED','FAILED','RELEASED','REVERSED')),
  authorized_by uuid, correlation_id uuid NOT NULL, [std], UNIQUE (business_id, operation_id));
CREATE INDEX ix_res_status ON billing.operation_reservations(status, quote_expires_at);

CREATE TABLE billing.usage_events (                  -- append-only
  id uuid PRIMARY KEY, reservation_id uuid NOT NULL, business_id uuid NOT NULL, feature_id uuid NOT NULL, quantity numeric(18,4) NOT NULL,
  price_schedule_id uuid NOT NULL, credits numeric(18,4) NOT NULL, status text NOT NULL CHECK (status IN ('SETTLED','REVERSED')),
  operation_id text NOT NULL, correlation_id uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now(), UNIQUE (business_id, operation_id, status));

CREATE TABLE billing.credit_wallets (
  id uuid PRIMARY KEY, billing_account_id uuid NOT NULL UNIQUE,
  purchased_available numeric(18,4) NOT NULL DEFAULT 0 CHECK (purchased_available >= 0),
  promotional_available numeric(18,4) NOT NULL DEFAULT 0 CHECK (promotional_available >= 0),
  reserved numeric(18,4) NOT NULL DEFAULT 0 CHECK (reserved >= 0),
  refund_locked numeric(18,4) NOT NULL DEFAULT 0 CHECK (refund_locked >= 0), [std]);   -- updated only with SELECT ... FOR UPDATE

CREATE TABLE billing.credit_lots (
  id uuid PRIMARY KEY, wallet_id uuid NOT NULL REFERENCES billing.credit_wallets(id),
  lot_type text NOT NULL CHECK (lot_type IN ('PURCHASED','PROMOTIONAL')),
  original_credits numeric(18,4) NOT NULL CHECK (original_credits > 0), remaining_credits numeric(18,4) NOT NULL CHECK (remaining_credits >= 0),
  reserved_credits numeric(18,4) NOT NULL DEFAULT 0, refund_locked_credits numeric(18,4) NOT NULL DEFAULT 0,
  expires_at timestamptz, payment_transaction_id uuid, promotional_grant_id uuid,
  status text NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE','DEPLETED','EXPIRED','REFUNDED')), [std],
  CONSTRAINT ck_purchased_never_expire CHECK (lot_type <> 'PURCHASED' OR expires_at IS NULL),            -- D034
  CONSTRAINT ck_lot_source CHECK ((lot_type='PURCHASED' AND payment_transaction_id IS NOT NULL) OR (lot_type='PROMOTIONAL' AND promotional_grant_id IS NOT NULL)),
  CONSTRAINT ck_lot_bal CHECK (reserved_credits + refund_locked_credits <= remaining_credits));
CREATE INDEX ix_lots_consume ON billing.credit_lots(wallet_id, lot_type, expires_at NULLS LAST, created_at) WHERE status='ACTIVE';

CREATE TABLE billing.credit_ledger_entries (         -- append-only, double-entry style
  id uuid PRIMARY KEY, wallet_id uuid NOT NULL, lot_id uuid, entry_type text NOT NULL CHECK (entry_type IN
     ('TOPUP','PROMO_GRANT','RESERVE','RELEASE','SETTLE','REVERSAL','PROMO_EXPIRY','REFUND_LOCK','REFUND_UNLOCK','REFUND_DEBIT','ADJUSTMENT')),
  amount_credits numeric(18,4) NOT NULL,             -- signed
  balance_bucket text NOT NULL CHECK (balance_bucket IN ('PURCHASED','PROMOTIONAL','RESERVED','REFUND_LOCKED')),
  reservation_id uuid, refund_request_id uuid, payment_transaction_id uuid, reverses_entry_id uuid,
  idempotency_key text NOT NULL, correlation_id uuid NOT NULL, actor_id uuid, created_at timestamptz NOT NULL DEFAULT now());
CREATE UNIQUE INDEX ux_ledger_idem ON billing.credit_ledger_entries(wallet_id, idempotency_key, entry_type, balance_bucket, coalesce(lot_id,'00000000-0000-0000-0000-000000000000'));
CREATE INDEX ix_ledger_wallet_time ON billing.credit_ledger_entries(wallet_id, created_at DESC);
CREATE TABLE billing.promotional_grants (id uuid PRIMARY KEY, business_id uuid NOT NULL, credits numeric(18,4) NOT NULL CHECK (credits > 0), expires_at timestamptz, terms_text text NOT NULL, disclosed_at timestamptz NOT NULL, granted_by uuid NOT NULL, campaign_code text, created_at timestamptz NOT NULL DEFAULT now());

CREATE TABLE billing.payment_transactions (
  id uuid PRIMARY KEY, billing_account_id uuid NOT NULL, kind text NOT NULL CHECK (kind IN ('TOPUP','INVOICE_PAYMENT','SUBSCRIPTION')),
  amount_inr numeric(12,2) NOT NULL CHECK (amount_inr > 0), credits numeric(18,4), credit_to_inr_rate numeric(12,6),
  gateway text NOT NULL, gateway_order_id text NOT NULL, gateway_payment_ref_ciphertext bytea, key_version smallint,
  status text NOT NULL CHECK (status IN ('CREATED','PENDING','SUCCEEDED','FAILED','REFUNDED_PARTIAL','REFUNDED_FULL','DISPUTED')),
  invoice_id uuid, idempotency_key text NOT NULL, succeeded_at timestamptz, [std], UNIQUE (gateway, gateway_order_id), UNIQUE (billing_account_id, idempotency_key));
CREATE TABLE billing.gateway_webhook_events (id uuid PRIMARY KEY, gateway text NOT NULL, gateway_event_id text NOT NULL, payload_hash bytea NOT NULL, received_at timestamptz NOT NULL DEFAULT now(), processed_at timestamptz, UNIQUE (gateway, gateway_event_id));
CREATE TABLE billing.reconciliation_records (id uuid PRIMARY KEY, payment_transaction_id uuid, refund_transaction_id uuid, gateway_status text NOT NULL, ledger_status text NOT NULL, outcome text NOT NULL CHECK (outcome IN ('MATCHED','MISMATCH','RESOLVED')), details jsonb, resolved_by uuid, created_at timestamptz NOT NULL DEFAULT now());

-- Subscription prices and allowances (04 §18, D039)
CREATE TABLE billing.plan_prices (
  id uuid PRIMARY KEY, plan_id uuid NOT NULL, version int NOT NULL, price_inr numeric(12,2) NOT NULL CHECK (price_inr >= 0),
  billing_period text NOT NULL DEFAULT 'MONTH' CHECK (billing_period = 'MONTH'),
  effective_from timestamptz NOT NULL, effective_to timestamptz, created_by uuid NOT NULL, reason text, created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (plan_id, version),
  EXCLUDE USING gist (plan_id WITH =, tstzrange(effective_from, coalesce(effective_to,'infinity')) WITH &&));
CREATE TABLE billing.plan_operation_allowances (plan_id uuid NOT NULL, feature_id uuid NOT NULL REFERENCES billing.billable_features(id),
  units_per_period numeric(18,4) NOT NULL CHECK (units_per_period >= 0), PRIMARY KEY (plan_id, feature_id));

-- Provider coupons (04 §19, D040). Plaintext codes are never stored (V2-CPN-04).
CREATE TABLE billing.coupon_campaigns (
  id uuid PRIMARY KEY, name text NOT NULL, purpose text NOT NULL,
  benefit_kind text NOT NULL CHECK (benefit_kind IN ('CREDITS','FEATURE_GRANT','PLAN_TRIAL','PLAN_DISCOUNT')),
  benefit_params jsonb NOT NULL,                     -- validated per kind in the application (04 §19.1)
  starts_at timestamptz NOT NULL, ends_at timestamptz NOT NULL, terms_en text NOT NULL, terms_kn text NOT NULL,
  status text NOT NULL DEFAULT 'DRAFT' CHECK (status IN ('DRAFT','PENDING_APPROVAL','ACTIVE','PAUSED','ENDED')),
  created_by uuid NOT NULL, approved_by uuid, approved_at timestamptz, [std],
  CONSTRAINT ck_campaign_window CHECK (ends_at > starts_at),
  CONSTRAINT ck_campaign_two_person CHECK (approved_by IS NULL OR approved_by <> created_by));
CREATE TABLE billing.coupon_batches (
  id uuid PRIMARY KEY, campaign_id uuid NOT NULL REFERENCES billing.coupon_campaigns(id),
  quantity int NOT NULL CHECK (quantity BETWEEN 1 AND 10000),
  status text NOT NULL DEFAULT 'GENERATING' CHECK (status IN ('GENERATING','READY','EXPORTED','REVOKED')),
  key_version smallint NOT NULL, generated_by uuid NOT NULL, generated_at timestamptz, exported_at timestamptz, exported_by uuid, [std]);
CREATE TABLE billing.coupon_codes (
  id uuid PRIMARY KEY, batch_id uuid NOT NULL REFERENCES billing.coupon_batches(id), campaign_id uuid NOT NULL,
  code_hmac bytea NOT NULL UNIQUE, code_suffix char(4) NOT NULL,
  status text NOT NULL DEFAULT 'ISSUED' CHECK (status IN ('ISSUED','REDEEMED','REVOKED')), redeemed_at timestamptz, [std]);
CREATE INDEX ix_coupon_codes_batch ON billing.coupon_codes(batch_id, status);
CREATE TABLE billing.coupon_redemptions (
  id uuid PRIMARY KEY, code_id uuid NOT NULL UNIQUE REFERENCES billing.coupon_codes(id), campaign_id uuid NOT NULL,
  business_id uuid NOT NULL, redeemed_by uuid NOT NULL, benefit_kind text NOT NULL, benefit_ref uuid NOT NULL,
  idempotency_key text NOT NULL, correlation_id uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (campaign_id, business_id), UNIQUE (business_id, idempotency_key));
CREATE TABLE billing.subscription_discounts (
  id uuid PRIMARY KEY, business_id uuid NOT NULL, subscription_id uuid, redemption_id uuid NOT NULL REFERENCES billing.coupon_redemptions(id),
  percent_off numeric(5,2) CHECK (percent_off > 0 AND percent_off <= 100), flat_inr_off numeric(12,2) CHECK (flat_inr_off > 0),
  periods_total smallint NOT NULL CHECK (periods_total BETWEEN 1 AND 12), periods_used smallint NOT NULL DEFAULT 0,
  status text NOT NULL CHECK (status IN ('PENDING','ACTIVE','USED_UP','EXPIRED')), pending_until timestamptz, [std],
  CONSTRAINT ck_discount_one CHECK (num_nonnulls(percent_off, flat_inr_off) = 1));
CREATE UNIQUE INDEX ux_discount_open ON billing.subscription_discounts(business_id) WHERE status IN ('PENDING','ACTIVE');

CREATE TABLE billing.invoices (
  id uuid PRIMARY KEY, billing_account_id uuid NOT NULL, invoice_number text NOT NULL UNIQUE, period_month date NOT NULL,
  subtotal_inr numeric(12,2) NOT NULL, adjustments_inr numeric(12,2) NOT NULL DEFAULT 0, tax_inr numeric(12,2) NOT NULL DEFAULT 0, total_inr numeric(12,2) NOT NULL,
  status text NOT NULL CHECK (status IN ('DRAFT','ISSUED','PAID','PARTIALLY_PAID','OVERDUE','VOID')),
  issued_at timestamptz, due_at timestamptz, paid_at timestamptz, [std], UNIQUE (billing_account_id, period_month));
CREATE TABLE billing.invoice_lines (id uuid PRIMARY KEY, invoice_id uuid NOT NULL REFERENCES billing.invoices(id), line_type text NOT NULL CHECK (line_type IN ('USAGE','ADJUSTMENT','CREDIT_NOTE')), feature_id uuid, price_schedule_id uuid, quantity numeric(18,4), unit_price_credits numeric(18,4), amount_inr numeric(12,2) NOT NULL, usage_event_ids uuid[], description text NOT NULL);

CREATE TABLE billing.refund_requests (
  id uuid PRIMARY KEY, billing_account_id uuid NOT NULL, payment_transaction_id uuid NOT NULL, requested_by uuid NOT NULL,
  reason text NOT NULL CHECK (reason IN ('DUPLICATE_PURCHASE','DISCONTINUED_SERVICE','ACCOUNT_CLOSURE','OTHER')), details text,
  requested_credits numeric(18,4) NOT NULL CHECK (requested_credits > 0), eligible_credits numeric(18,4), locked_lot_ids uuid[],
  status text NOT NULL CHECK (status IN ('REQUESTED','ELIGIBILITY_REVIEW','RESERVED','INFO_REQUESTED','APPROVED','REJECTED','PROCESSING','COMPLETED','FAILED_RECONCILE','CANCELLED')),
  idempotency_key text NOT NULL, [std], UNIQUE (billing_account_id, idempotency_key));
CREATE UNIQUE INDEX ux_refund_open_per_payment ON billing.refund_requests(payment_transaction_id) WHERE status IN ('REQUESTED','ELIGIBILITY_REVIEW','RESERVED','INFO_REQUESTED','APPROVED','PROCESSING');
CREATE TABLE billing.refund_decisions (id uuid PRIMARY KEY, refund_request_id uuid NOT NULL, decision text NOT NULL CHECK (decision IN ('APPROVE','REJECT','REQUEST_INFO')), approved_credits numeric(18,4), reason_code text NOT NULL, note text, decided_by uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now());
CREATE TABLE billing.refund_transactions (id uuid PRIMARY KEY, refund_request_id uuid NOT NULL, amount_inr numeric(12,2) NOT NULL, gateway_refund_id text, status text NOT NULL CHECK (status IN ('INITIATED','SUCCEEDED','FAILED')), attempt smallint NOT NULL DEFAULT 1, idempotency_key text NOT NULL UNIQUE, [std]);

CREATE TABLE billing.account_closure_requests (      -- J5, V2-LIF-01 (user account closure)
  id uuid PRIMARY KEY, user_id uuid NOT NULL, status text NOT NULL CHECK (status IN ('REQUESTED','BLOCKED_OUTSTANDING','PENDING_ROLE_HANDOVER','PROCESSING','COMPLETED','CANCELLED')),
  blockers jsonb NOT NULL DEFAULT '[]', affected_business_ids uuid[] NOT NULL DEFAULT '{}', step_up_grant_id uuid, completed_at timestamptz, [std]);
-- V2 business_membership is realised by identity.role_assignments (no separate table).
CREATE TABLE provider.ownership_transfer_requests (   -- D038 revised, V2-OWN-01..04
  id uuid PRIMARY KEY, business_id uuid NOT NULL, claimant_user_id uuid NOT NULL, current_owner_user_ids uuid[] NOT NULL,
  transfer_kind text NOT NULL CHECK (transfer_kind IN ('FULL_TRANSFER','ADD_CO_OWNER')),
  reason text CHECK (char_length(reason) <= 1000),
  status text NOT NULL CHECK (status IN ('REQUESTED','PENDING_OWNER_APPROVAL','APPROVED','REJECTED','EXPIRED','ON_SECURITY_HOLD','SUPPORT_EXCEPTION_REVIEW','EXCEPTION_APPROVED','EXCEPTION_DENIED','TRANSFER_COMPLETED','CANCELLED')),
  risk_flags text[] NOT NULL DEFAULT '{}', expires_at timestamptz NOT NULL, completed_at timestamptz, request_nonce bytea NOT NULL UNIQUE, [std]);
CREATE UNIQUE INDEX ux_transfer_open ON provider.ownership_transfer_requests(business_id) WHERE status IN ('REQUESTED','PENDING_OWNER_APPROVAL','APPROVED','ON_SECURITY_HOLD','SUPPORT_EXCEPTION_REVIEW','EXCEPTION_APPROVED');

CREATE TABLE provider.owner_approvals (              -- append-only
  id uuid PRIMARY KEY, transfer_request_id uuid NOT NULL REFERENCES provider.ownership_transfer_requests(id), owner_user_id uuid NOT NULL,
  decision text NOT NULL CHECK (decision IN ('APPROVE','REJECT')), step_up_grant_id uuid NOT NULL, request_nonce bytea NOT NULL,
  ip_hash bytea, created_at timestamptz NOT NULL DEFAULT now(), UNIQUE (transfer_request_id, owner_user_id));

CREATE TABLE provider.support_exception_cases (
  id uuid PRIMARY KEY, transfer_request_id uuid NOT NULL UNIQUE REFERENCES provider.ownership_transfer_requests(id),
  grounds text NOT NULL CHECK (grounds IN ('OWNER_UNREACHABLE','LEGAL_CONTROL_CHANGED','OWNER_DECEASED','COURT_ORDER','OTHER')),
  status text NOT NULL CHECK (status IN ('OPEN','EVIDENCE_REQUESTED','UNDER_REVIEW','APPROVED','DENIED')),
  reviewer_ids uuid[] NOT NULL DEFAULT '{}', required_reviewers smallint NOT NULL DEFAULT 2, decision_note text, decided_at timestamptz, [std]);
CREATE TABLE provider.evidence_references (id uuid PRIMARY KEY, case_type text NOT NULL CHECK (case_type IN ('SUPPORT_EXCEPTION','CLAIM','OPERATIONAL_STATUS')), case_id uuid NOT NULL, media_asset_id uuid NOT NULL, evidence_type text NOT NULL, retention_until timestamptz, created_at timestamptz NOT NULL DEFAULT now());
CREATE TABLE provider.business_management_history (id uuid PRIMARY KEY, business_id uuid NOT NULL, from_status text, to_status text NOT NULL, cause text NOT NULL CHECK (cause IN ('LAST_OWNER_LEFT','ACCOUNT_CLOSED','RECLAIMED','TRANSFER_COMPLETED','ADMIN')), occurred_at timestamptz NOT NULL DEFAULT now());
```
V2 rules: wallet balance mutations MUST lock `credit_wallets` row (`SELECT ... FOR UPDATE`) and relevant lots; invariant check job asserts `wallet.purchased_available = Σ purchased lots (remaining − reserved − refund_locked)` etc. and alerts on mismatch. Ownership request expiry **Build default (provisional)** 7 days (V2-OI-07); step-up grant TTL 5 min (fresh OTP within last 5 min, aligned with 01 / 04); support exception requires 2 distinct reviewers with `SUPPORT_AGENT` + one `PLATFORM_ADMIN` (V2-OI-07/09).

### 3.15 Public read views (cross-module contracts)

| View | Owner | Columns (allowlist) | Notes |
|---|---|---|---|
| `provider.v_public_branches` | Provider | branch id, business id, names (en/kn), slug, location_type, public_point (STOREFRONT/HYBRID only), public_address_text, locality name, generalized coverage, public contacts, verification status, operational/management status, data_stale_since | **No** private address columns; SERVICE_AREA_ONLY → point null. Privacy test asserts column list. |
| `catalog.v_public_offers` | Catalog | offer fields except import ids, actor ids | Only `PUBLISHED`, not expired. |
| `trust.v_public_rating_summary` | Trust | branch_id, review_count, rating_avg, histogram | First-party only. |

---

## 4. REST API specification

### 4.1 Global API rules

| ID | Rule |
|---|---|
| API-01.1 | Base URL `https://api.<domain>/` (OD-01); versions `/v1`, `/v2`. JSON UTF-8, camelCase fields, ISO-8601 UTC timestamps, money as `{ "amount": "2499.00", "currency": "INR" }` (string decimal). |
| API-01.2 | Auth: `Authorization: Bearer <accessToken>`. Guest endpoints accept but do not require it. |
| API-01.3 | Headers: `X-Correlation-Id` (optional in, always out), `X-Device-Id` (stable per install, required on OTP endpoints), `Accept-Language: en|kn`, `Idempotency-Key` (see API-03), `If-Match: "<version>"` on PATCH/PUT of versioned resources (mismatch → `412 version_conflict`). |
| API-01.4 | Pagination: cursor-based. Query `cursor` (opaque base64url), `limit` (default 20, max 50; admin lists max 100). Response `{ "items": [...], "nextCursor": "..." | null }`. Deep offsets not supported. Search depth caps (SRCH-X4): a guest cursor beyond 200 results → `401 sign_in_required`; signed-in beyond 1,000 → `nextCursor: null`. |
| API-01.5 | Public DTOs are allowlists (ARC-02.5). Any field not documented below MUST NOT appear. |
| API-01.6 | OpenAPI 3.1 generated from code at `/openapi/v1.json`, `/openapi/v2.json` (non-prod: Swagger UI). |
| API-01.7 | V2 routes are proposals (V2 §8); implement as listed but keep behind flags; returning `404 feature_disabled` when flag off. |

### 4.2 Error contract (problem+json)

```json
{ "type": "https://errors.itsnearby.app/validation_failed", "title": "Validation failed", "status": 400,
  "code": "validation_failed", "detail": "One or more fields are invalid.", "correlationId": "0193…",
  "errors": [ { "field": "priceAmount", "code": "required_for_price_type", "message": "…" } ] }
```

| HTTP | code | When |
|---|---|---|
| 400 | `validation_failed` | Field validation; `errors[]` populated |
| 400 | `invalid_cursor` | Bad/expired cursor |
| 401 | `unauthenticated` | Missing/expired token |
| 401 | `sign_in_required` | Guest action that needs sign-in: Call/Directions contacts (ADR-12), search beyond 200 results (SRCH-X4) |
| 401 | `otp_invalid` / `otp_expired` / `otp_already_used` | OTP verify failures (ID-02) — same message text shown to user to avoid enumeration |
| 403 | `forbidden` | Role/scope insufficient (ID-03) |
| 403 | `step_up_required` | Action needs fresh reauth (V2-OWN-01, closures, admin) |
| 403 | `ownership_not_verified` | Provider action before claim approval (PROV-02) |
| 404 | `not_found` | Also returned instead of 403 for cross-tenant resource ids (BOLA hardening) |
| 404 | `feature_disabled` | Flag off |
| 409 | `conflict` / `duplicate_business_suspected` / `claim_already_open` / `review_exists` / `import_already_committed` / `transfer_already_open` / `invitation_pending` / `ownership_transfer_required` (a claim on a VERIFIED listing, PROV-01.2, D038; ST-050) | State conflicts |
| 409 | `idempotency_key_reused` | Same key, different body |
| 409 | `idempotency_in_progress` | Concurrent duplicate request |
| 412 | `version_conflict` | `If-Match` mismatch |
| 428 | `precondition_required` | `If-Match` missing or not a version, where API-01.3 requires it |
| 413 | `payload_too_large` | Upload/import too large |
| 415 | `unsupported_media_type` | Bad MIME |
| 422 | `invalid_state_transition` | E.g. commit import not in AWAITING_CONFIRMATION |
| 422 | `insufficient_credits` / `credit_limit_exceeded` / `premium_restricted` / `quote_expired` | V2 |
| 422 | `coverage_outside_service_region`, `self_review_forbidden`, `preview_mismatch`, `contact_details_not_allowed` (phone, email or chat-link text in a business's public text, DEC-032; ST-050), `evidence_required` (a claim submitted without the evidence API-40.20 needs; ST-050), `evidence_not_ready` (a file not scanned clean, or not claim evidence, attached to a claim; ST-050), `appeal_not_allowed` (a rejection already appealed, or past its appeal window; ST-050) | Domain rules |
| 429 | `rate_limited` | `Retry-After` header set |
| 503 | `dependency_unavailable` | External failure with no fallback (e.g. OTP vendor) |
| 500 | `internal_error` | Unhandled |

**Field codes in `errors[]` (provider forms, ST-053).** A business's fields (API-40.3, API-40.4) name each refused
field with one of these codes, which clients switch on: `too_short`, `too_long`, `invalid`, `https_required` (a
website that isn't an `https://` address) and `contact_details_not_allowed` (with the 422 of the same name, which
also names the field for a branch's public texts and a special-hours note). `message` is for developers: it never
repeats the value sent, and clients show their own text per code.

### 4.3 Rate limits (Build default (provisional), OD-05, A-13)

| Bucket | Limit |
|---|---|
| Guest search (IP + device) | 60 req/min, burst 20. Built for each address, on search, shops' pages and all that isn't named here (DEC-087) |
| A signed-in person's own pages (`/v1/provider`, `/v1/admin`, `/v1/me`, `/v1/media`) | 300/min, burst 60, per person (DEC-087) |
| Categories and localities; keeping a session | 300/min, burst 100; 60/min, burst 20; each per address (DEC-087) |
| OTP challenge | see DB-01.1 |
| OTP verify | 10/min per IP; 5 attempts per challenge |
| Anonymous reports | 5/day per fingerprint |
| Writes by authenticated user | 120/min |
| Branch profile GET (anti-scrape) | 120/min per IP; progressive challenge beyond |

### 4.4 Idempotency (API-03)

| ID | Rule |
|---|---|
| API-03.1 | Endpoints marked **Idem** REQUIRE `Idempotency-Key` (UUID recommended). Missing → `400 validation_failed (Idempotency-Key required)`. |
| API-03.2 | Key scoped per user (or anon fingerprint); stored with SHA-256 of normalized body + method + path; replay within 24 h returns the stored status/body with header `Idempotent-Replayed: true`. |
| API-03.3 | Same key + different body → `409 idempotency_key_reused`. In-flight duplicate → `409 idempotency_in_progress`. |
| API-03.4 | Financial V2 operations additionally carry a domain `operationId` uniquely constrained in DB (defence in depth, V2-MON-03). |

### 4.5 Permission model (ID-03, D005)

Fine-grained permissions evaluated by `ProviderScope` policy: `business.profile.edit`, `business.staff.manage`, `branch.profile.edit`, `branch.hours.edit`, `branch.status.set`, `branch.staff.manage`, `catalog.offer.edit`, `catalog.stock.confirm`, `catalog.import`, `media.upload`, `media.approve`, `review.reply`, `analytics.view`, `notifications.manage`, `billing.view` (V2), `billing.spend` (V2), `billing.manage` (V2), `ownership.transfer.approve` (OWNER only, non-delegable).

| Role | Default permissions | Can be delegated |
|---|---|---|
| OWNER | all on business and all branches | grants any except `ownership.transfer.approve` |
| BRANCH_MANAGER | branch.*, catalog.*, media.*, review.reply, analytics.view, branch.staff.manage (CATALOG_EDITOR only) | — |
| CATALOG_EDITOR | catalog.offer.edit, catalog.stock.confirm, catalog.import, media.upload, media.approve | — |
| MODERATOR | moderation, reports, verification queue (decide STANDARD claims) | — |
| SUPPORT_AGENT | read cases, support exceptions (V2) as reviewer | — |
| BILLING_ADMIN (V2) | price catalog, plans and plan prices, coupon campaigns and batches, postpaid and refund decisions, reconciliation; a second admin must approve coupon activation and adjustments | — |
| PLATFORM_ADMIN | all admin; must use step-up for destructive actions | — |

Rule API-04.1: a user MUST NOT grant a permission they do not hold (privilege escalation, J04). API-04.2: cross-business ids return `404 not_found`.

Notation for tables below: **Auth** G = guest allowed, C = signed-in customer (any user), P(perm) = provider scope with permission, M = moderator, A = platform admin, S = support agent; **Idem** ✓ = Idempotency-Key required.

### 4.6 Identity & account — `/v1/auth`, `/v1/me`

| # | Method & path | Auth | Idem | Request | Response 2xx | Errors |
|---|---|---|---|---|---|---|
| API-10.1 | `POST /v1/auth/otp/challenges` | G | — | `{ phone: E.164 (+91 required V1), purpose: LOGIN|STEP_UP|BRANCH_PHONE_VERIFY, channel?: the one in use (WHATSAPP, DEC-061), locale }` | `202 { challengeId, expiresAt, resendAvailableAt, maskedPhone }` | 400, 429 rate_limited, 503 dependency_unavailable |
| API-10.2 | `POST /v1/auth/otp/challenges/{id}/resend` | G | — | — | `202 {resendAvailableAt}` | 404, 422 invalid_state_transition, 429 |
| API-10.3 | `POST /v1/auth/otp/verify` | G | — | `{ challengeId, code: ^\d{6}$, deviceId, clientType }` | `200 { accessToken, accessExpiresAt, refreshToken, refreshExpiresAt, user: MeDto, isNewUser }` | 401 otp_invalid/otp_expired/otp_already_used, 429 |
| API-10.4 | `POST /v1/auth/token/refresh` | G | — | `{ refreshToken }` | `200` same as verify (rotated) | 401 (reuse revokes family) |
| API-10.5 | `POST /v1/auth/logout` | C | — | `{ allDevices?: bool }` | `204` | — |
| API-10.6 | `POST /v1/auth/step-up` | C | — | `{ challengeId, code, purpose }` | `200 { stepUpToken, expiresAt }` (send as `X-Step-Up-Token`) | 401 |
| API-10.7 | `GET /v1/me` | C | — | — | `MeDto { id, phoneMasked, displayName, preferredLocale, roles: [{role, businessId?, branchId?, permissions[]}], hasProviderAccess }` | 401 |
| API-10.8 | `PATCH /v1/me` | C | — | `{ displayName?, preferredLocale? }` | `200 MeDto` | 400 |
| API-10.9 | `GET/PUT /v1/me/consents` | C | — | PUT `{ consents: [{type, granted, policyVersion}] }` | `200 { consents[] }` | 400 |
| API-10.10 | `POST /v1/me/deletion-requests` | C + step-up | ✓ | `{ kind: ACCOUNT_DELETION|DATA_EXPORT }` | `202 { id, status, blockers[] }` (blockers e.g. sole OWNER → must transfer/accept unmanaged) | 403 step_up_required |
| API-10.11 | `GET /v1/me/sessions`, `DELETE /v1/me/sessions/{id}` | C | — | — | list `{id, clientType, lastSeenAt, current}` / `204` | — |
| API-10.12 | `POST /v1/me/push-devices`, `DELETE /v1/me/push-devices/{id}` | C | — | `{ platform, token, appVersion, locale }` | `201 {id}` / `204` | — |

Acceptance (ID-02.1): Given a challenge verified once, When the same code is re-submitted, Then `401 otp_already_used` and attempt counter unchanged for new challenges. (ID-02.2): Given 5 wrong codes, Then challenge becomes LOCKED and further verifies return `401 otp_invalid` with `429` after the IP threshold.

### 4.7 Location & discovery — `/v1/search`, `/v1/locations`, `/v1/categories`

| # | Method & path | Auth | Request | Response | Notes |
|---|---|---|---|---|---|
| API-20.1 | `GET /v1/search` | G | `q` (0–200 chars), `lat`,`lon` (Bengaluru bbox ±; required unless `localityId` or `savedLocationId`), `localityId?`, `savedLocationId?`, `radiusKm?` (5|10|20|50; if supplied disables auto-expansion beyond it — LOC-03), `autoExpand` (default true), `lang`, `categoryId?`, `resultKinds?` (EXACT_OFFER,PROVIDER,POTENTIAL_SELLER), `priceType?[]`, `minPrice?`,`maxPrice?` (applies only to FIXED and STARTING_AT; STARTING_AT labelled "from"), `minRating?`, `openNow?`, `liveStatus?` (AVAILABLE), `inStockOnly?`, `verifiedOnly?`, `sort` (RELEVANCE default | DISTANCE | PRICE_LOW — price sort only among FIXED/STARTING_AT), `cursor`, `limit` | `SearchResponse` (below) | SRCH-01..08 |
| API-20.2 | `GET /v1/search/suggestions` | G | `q` (≥1 char), `lang`, `lat?`,`lon?` | `{ suggestions: [{ text, kind: CATEGORY|BRAND|MODEL|PROVIDER|LOCALITY|RECENT, id?, locale }], didYouMean?, place? }` | `place`: the locality a search of the text would start from (SRCH-03.1, DEC-104). ≤ 10 items; p95 ≤ 150 ms target (Build default (provisional)) |
| ~~API-20.3~~ | ~~`GET /v1/search/map`~~ | — | — | — | **Removed (ADR-13):** no in-app map. |
| API-20.4 | `GET /v1/search/filters` | G | `q`, `categoryId?` | `{ facets: [{ key, type, options[] }] }` | SRCH-08 |
| API-20.5 | `GET /v1/discovery/home` | G | `lat`,`lon` or `localityId`, `lang` | `{ categoryShortcuts[], nearby: [ResultCard], recentlyUpdated: [ResultCard] }` | ENG-01, D009. Built: `nearby` alone (DEC-104 item 4) |
| API-20.6 | `GET /v1/categories` | G | `parentId?`, `lang` | `{ items: [{ id, slug, name, kind, cluster, hasChildren, iconUrl }] }` | |
| API-20.7 | `GET /v1/localities` | G | `q`, `lang` | `{ items: [{ id, name, centroid }] }` | Manual location (LOC-01) |
| API-20.8 | `GET /v1/geocode/reverse` | G | `lat`,`lon` | `{ localityId, localityName, isInServiceRegion, nearestServedArea? }` | No raw point echoed beyond request. `nearestServedArea`: `{ locality, distanceKm }`, outside the service region only, a suburb or town within 50 km (LOC-01.6, DEC-104) |

> **API-20.1 `queryPlace?` (DEC-026 item 4, added 2026-12-12).** Read only with `q`. `OFF` turns off a place the words
> name that would be applied (confidence ≥ 0.7): the search starts from the origin sent (`lat`,`lon` or `localityId`,
> else `400 validation_failed`), and the place's words still leave the keywords. A `localityId` equal to
> `query.didYouMean`'s for the same words applies that offered place (SRCH-03.1: taken, never silently applied); any
> other id changes nothing. Any other value is `400 validation_failed`.

**SearchResponse**
```json
{ "query": { "raw":"tap repair near Whitefield", "normalized":"tap repair", "detectedLocale":"en",
             "interpretedLocation": { "localityId":"…", "name":"Whitefield", "source":"QUERY_TEXT", "confidence":0.92 },
             "interpretedCategory": { "id":"…", "name":"Plumbing", "confidence":0.81 },
             "didYouMean": null, "uncertain": false,
             "rental": "ITEM|HOME",     // only when the query asks to rent something (ST-113, DEC-090)
             "searchedFor": "…" },      // only when "raw" found nothing and these words did (DEC-110); clients say so
  "location": { "origin": {"lat":12.969,"lon":77.750}, "originSource":"QUERY_TEXT|DEVICE|MANUAL|SAVED",
                "radiusKm":10, "radiusExpandedFromKm":5, "autoExpanded":true },
  "results": [ ResultCard ], "nextCursor":"…", "searchStateId":"…",
  "meta": { "thirdPartyStatus":"OK|UNAVAILABLE|DISABLED", "attributions":[{ "source":"…", "text":"…", "logoUrl":"…"}] } }
```
**ResultCard** (discriminated by `resultKind`):

| Field | EXACT_OFFER | PROVIDER | POTENTIAL_SELLER |
|---|---|---|---|
| `resultKind`, `source` (`FIRST_PARTY`/`THIRD_PARTY`) | ✓ FIRST_PARTY | ✓ FIRST_PARTY | ✓ THIRD_PARTY (or FIRST_PARTY branch with category but no exact offer) |
| `group` (DEC-117): the heading it stands under; all of a group come together. A client that gets none, or one it doesn't know, uses the first one named here for the kind | `NAMED` or `RELATED` | `BUSINESS` or `RELATED` | `MAY_SELL` |
| `offerId`, `catalogItemId`, `title`, `brand`, `model` | ✓ | — | — |
| `branchId`, `businessId`, `name`, `locationType`, `localityName` | ✓ | ✓ | `externalPlaceId` or branchId |
| `distanceKm` (STOREFRONT/HYBRID only) / `coversYourArea: true` (SERVICE_AREA_ONLY) | ✓ | ✓ | distance if licensed |
| `price {type, amount?, maxAmount?, unit?, currency, confirmedAt, freshness: FRESH|AGING|STALE}` | ✓ (`QUOTE` → no amount, label "Price on request") | — | **never** |
| `stock {status, confirmedAt, freshness}` | products only | — | **never** |
| `availabilityConfirmed` | true only if stock fresh & IN/LOW_STOCK | — | **false** + `disclaimer: "Product availability not confirmed"` (localized) |
| `rental {state, availableFrom?, confirmedAt?, minimum?, minimumPeriod?, papers[], stay? {for: WOMEN|MEN|ANYONE, included[]}}` (ST-112, ST-114): read when the page is answered, never indexed | offers of a rental category; `stay` for a kind of room, without `for` in a service apartment | — | **never** |
| `isStay` (true or absent, ST-114): a PG, hostel or service apartment, by its first category. With no distance, clients say "Call for the address" | ✓ | ✓ | ✓ |
| `isVerifiedProvider`, `managementStatus` (`UNMANAGED` → `staleDataNotice`) | ✓ | ✓ | false |
| `rating { platform: {avg,count}, thirdParty?: {source, avg, count} }` — never merged (REV-03) | ✓ | ✓ | thirdParty only |
| `liveStatus {status, setAt, expiresAt, isCurrent}` | ✓ | ✓ | — |
| `openNow`, `todayHours` | ✓ | ✓ | — |
| `primaryPhone` (public), `directionsAvailable` | ✓ | ✓ | if licensed |
| `imageUrl`, `imageIsRepresentative` | ✓ | logo | licensed only |
| `isSponsored` | always false in V1 (sponsored cards separate list, flag off) | | |

Search acceptance criteria:

| ID | Given / When / Then |
|---|---|
| SRCH-01.1 | Given a published FIXED offer for "Crompton 1200mm fan" within 5 km and a third-party electrical store at 1 km, When searching "crompton 1200mm fan", Then all EXACT_OFFER cards precede POTENTIAL_SELLER cards regardless of distance. Given a grocer's offer "Tap and pipe fitting" filed under Plumbing and a plumber further away, When searching "plumber", Then the plumber precedes the offer, and an offer titled "Plumber home visit" precedes both (DEC-117). |
| SRCH-02.1 | Given alias "ನಲ್ಲಿ ರಿಪೇರಿ" and transliteration "nalli repair" mapped to Plumbing, When searched with `lang=en`, Then Plumbing providers are returned and `interpretedCategory.id` = Plumbing. |
| SRCH-03.1 | Given device location Koramangala and query "tap repair near Whitefield", Then `location.originSource=QUERY_TEXT` and origin = Whitefield centroid. Given confidence < 0.7 (Build default (provisional)), Then `uncertain=true`, original device location used, and `didYouMean`/"Did you mean Whitefield?" offered — never silently applied. |
| SRCH-04.1 | Given two providers with identical signals and one with ACTIVE premium entitlement, When ranked, Then order is determined by deterministic tiebreak (branch id) and identical with entitlement removed. Implementation test: ranking function signature has no entitlement input; Search DB role lacks grant on `entitle`/`billing`. |
| SRCH-05.1 | POTENTIAL_SELLER cards never contain `price`, `stock`, `model`, or `availabilityConfirmed=true`. Contract test. |
| LOC-03.1 | Given fewer than 10 first-party results with relevance ≥ 0.5 and fewer than 3 exact offers within 5 km (Build default (provisional), OD-08; aligned to 01 §3.4 by 07 SQ-5), When `autoExpand=true`, Then the server checks 10, 20, 50 km in order (probe-then-rank, 07 §4.2), stopping at the first sufficient radius, and returns `radiusExpandedFromKm`; UI shows "Showing results within 10 km". Given `radiusKm=5`, Then no expansion. |
| LOC-05.1 | For any branch with `locationType=SERVICE_AREA_ONLY`, no endpoint in the public API returns lat/lon, address text, pincode-level point, or a distance figure (only `coversYourArea`). Automated scanner over all public responses. |
| SRCH-06.1 | `searchStateId` (signed, 30 min TTL) re-hydrates query, filters, radius, cursor so returning from a profile or reloading preserves state (list only, ADR-13). |

Ranking (SRCH-04, A-09): **Build default (provisional)** weights, configurable, calibrated on the fixture set. They follow 01 §3.6, per 07 SQ-5 (2026-11-27): `score = 0.40·match(identity/brand/model > name/attribute > category) + 0.20·geo(1 − d/usedRadius; service-area covering origin = 0.8) + 0.15·freshness + 0.15·trust(verified, no open high-severity reports) + 0.10·quality(Bayesian rating, completeness, photos)`. Places are applied *before* score (01 §3.3, DEC-117): offers that name what was asked for > businesses of that kind > other offers of that kind > the rest > POTENTIAL_SELLER; for a query that asks for shops, those with premises within the radius and then the other PROVIDERs come before all of these (DEC-110). Clients draw the groups in the order they come. Third-party potential sellers capped at **Build default (provisional)** 10 per page and only fetched when first-party exact results < `limit` (OD-08).

### 4.8 Public business/branch profiles

| # | Method & path | Auth | Response |
|---|---|---|---|
| API-21.1 | `GET /v1/branches/{branchId}` | G | `PublicBranchDto { id, businessId, slug, name, nameKn, businessName, description, categories[], locationType, publicLocation?: {lat, lon, addressText} (STOREFRONT/HYBRID only), serviceArea?: { summary: "Covers Indiranagar, HAL…", localityNames[], approxRadiusKm? } , contacts: [{kind, value}], hours: { regular: [{scheduleKind, dayOfWeek, opensAt, closesAt}], special: [{dateFrom, dateTo, kind, opensAt?, closesAt?, note}], openNow, nextChange }, liveStatus?, isVerifiedProvider, verifiedAt, managementStatus, operationalStatus, staleDataNotice?, ratingSummary {avg, count, histogram}, thirdPartyRating?, media: [{url, isRepresentative}], offersPreview: [OfferCard ≤ 10], lastUpdatedAt }` |
| API-21.2 | `GET /v1/branches/{branchId}/offers` | G | paged `OfferCard { id, slug? (ST-066: from the English title, the same in both languages), title, categoryId, brand, model, price{...}, stock?{...}, validUntil?, promotion?{title, price|discountPercent, endsAt}, images[] }` |
| API-21.3 | `GET /v1/offers/{offerId}` | G | `OfferDetailDto` (OfferCard + description, attributes, priceHistorySummary? (P1), branch summary) |
| API-21.4 | `GET /v1/businesses/{businessId}` | G | `{ id, name, categories[], branches: [branch summary], isVerifiedProvider }` |
| API-21.5 | `GET /v1/branches/{branchId}/reviews` | G | paged `ReviewDto { id, authorDisplay ("Ravi K." or "Former user"), stars, title, body, context, dimensions, edited: bool, publishedAt, reply?: {body, publishedAt, attributedTo: businessName} }`; sort `RECENT|HIGHEST|LOWEST` |
| API-21.0 | Contact visibility (ADR-12) | — | Applies to API-20.x and 21.x responses: unauthenticated requests receive no phone values (`contacts: []`, `primaryPhone` omitted) plus `contactAccess: "SIGN_IN_REQUIRED"` and `directionsAvailable: false`. Authenticated requests receive `contactAccess: "AVAILABLE"` and the public contacts. Caches (07 SR-6) store the guest variant only; contacts are added per request after the session check. |

> **Places to stay (ST-114, DEC-091, 2026-12-26).** API-21.1 carries `isStay: true` for a business whose first category is a
> stay (its attributes include `stay_food`), and is without it for every other. Such a `SERVICE_AREA_ONLY` branch's
> `serviceArea` names only the locality it is in, with no radius: the areas it chose are where a search finds it. API-21.2's
> cards and API-21.3 carry `stay { for?, included[] }` for a kind of room. **A room with `attributes.stay_for = WOMEN` is
> refused, `400 validation_failed` with `needs_area_only` on `attributes.stay_for`, in a branch of any other location type**, at
> a create, an edit and a copy (API-50.x); a branch's location type never changes.
| API-21.6 | `POST /v1/events/contact-click` | C (ADR-12) | `{ branchId, kind: CALL|DIRECTIONS|WHATSAPP, anonSessionId, resultKind?, rankPosition? }` → `202`. Recorded as click only (ENG-04). |
| API-21.7 | `POST /v1/analytics/events` | G | batch ≤ 50 `{ eventName, occurredAt, anonSessionId, branchId?, offerId?, … }` → `202` |

Error/empty states: unpublished/suspended branch → `404 not_found` (suspended shows nothing publicly); `PERMANENTLY_CLOSED` → 200 with `operationalStatus` and UI banner "Permanently closed"; no offers → `offersPreview: []` and UI "No products listed yet. Call to ask."

### 4.9 Engagement — `/v1/me/...`

| # | Method & path | Auth | Idem | Request / Response |
|---|---|---|---|---|
| API-30.1 | `GET /v1/me/locations` | C | — | `[{ id, label, customName, point, localityName, isDefault }]` |
| API-30.2 | `POST /v1/me/locations` | C | ✓ | `{ label: HOME|WORK|OTHER, customName?(≤40), lat, lon, isDefault? }` → `201`; 409 `conflict` if HOME/WORK exists; 422 if > 10 or outside India bbox |
| API-30.3 | `PUT /v1/me/locations/{id}` | C | — | full replace (If-Match) → `200` |
| API-30.4 | `DELETE /v1/me/locations/{id}` | C | — | `204` |
| API-30.5 | `GET /v1/me/favorites`, `POST /v1/me/favorites` `{targetType, targetId}`, `DELETE /v1/me/favorites/{id}` | C | — | POST idempotent by unique constraint → 200 existing |
| API-30.6 | `POST /v1/me/sync` | C | ✓ | ENG-02 guest merge: `{ favorites:[...], recentSearches:[...], savedLocations:[...] , strategy: MERGE }` → `200 { added, skippedDuplicates, conflicts: [{ type:"savedLocation", label:"HOME", existing, incoming }] }` — conflicts are returned, never overwritten silently; resolve via 30.3 |
| API-30.7 | `GET /v1/me/search-history`, `DELETE /v1/me/search-history` (all) / `/{id}` | C | — | |
| API-30.8 | `GET /v1/me/alerts`, `POST /v1/me/alerts`, `PATCH /v1/me/alerts/{id}` (status ACTIVE/PAUSED, radius, channels), `DELETE /v1/me/alerts/{id}` | C | POST ✓ | POST `{ targetType: CATALOG_ITEM, catalogItemId, lat/lon or savedLocationId, radiusKm (1–20, Build default (provisional) OD-07), channels[] }` → `201 AlertDto { id, target{…name}, radiusKm, channels, status, expiresAt }`; 422 `consent_required` if channel lacks consent |
| API-30.9 | `GET /v1/me/notifications` (inbox), `POST /v1/me/notifications/{id}/read`, `POST /v1/me/notifications/read-all` | C | — | `{ id, topic, title, body, deepLink, createdAt, readAt }` |
| API-30.10 | `GET/PUT /v1/me/notification-preferences` | C | — | `[{ businessId?, topic, channelsEnabled[], channelPriority[], quietHours? }]` |

### 4.10 Provider — businesses, branches, claims — `/v1/provider/...`

| # | Method & path | Auth | Idem | Request | Response / errors |
|---|---|---|---|---|---|
| API-40.1 | `GET /v1/provider/businesses` | C | — | — | businesses where caller has any role `{ id, name, nameKn, roles[], verificationStatus, publicationStatus, managementStatus, operationalStatus, branchCount }` (`nameKn` null when the business has no Kannada name; ST-053) |
| API-40.2 | `POST /v1/provider/businesses/duplicate-check` | C | — | `{ name, phone?, lat?, lon?, categoryId }` | `{ candidates: [{ businessId?|externalPlaceId?, name, localityName, matchScore, claimable }] }` (PROV-01) |
| API-40.3 | `POST /v1/provider/businesses` | C | ✓ | `{ displayName(2–120), displayNameKn?, legalName?, primaryCategoryId, categoryIds[] (≤10), description?(≤2000), website?(https), acknowledgeDuplicates?: bool }` | `201 BusinessDto` in DRAFT; creator gets provisional draft-editor access (not OWNER role until verification). `409 duplicate_business_suspected` with candidates unless `acknowledgeDuplicates=true`; a 409 with candidates counts against API-40.2's per-user limit, and once it is used up a create without `acknowledgeDuplicates` is `429 rate_limited` before any lookup (ST-053 S-30, S-40). |
| API-40.4 | `GET/PATCH /v1/provider/businesses/{id}` | P(business.profile.edit) or draft creator | — | PATCH partial + If-Match | Changes on verified published business publish immediately (subject to moderation filters); on unverified business remain draft (PROV-02). GET and PATCH answer `{ id, displayName, displayNameKn, legalName?, primaryCategoryId, categoryIds[], description, website, verificationStatus, publicationStatus, managementStatus, operationalStatus, operationalReasonCode, reopensOn, branchCount, publishedBranchCount, roles[], permissions[], pendingName?, claimDraft?, version }`: `branchCount` counts the branches not archived, `publishedBranchCount` those of them customers can see (`PUBLISHED`); `legalName` and `pendingName` only for a caller who may edit (ST-053, DEC-055); `claimDraft` `{ claimId, displayName, description, website, keptAt }` (API-40.21b) only for the claimant of the approved claim, while they may edit (ST-119, DEC-105). |
| API-40.5 | `POST /v1/provider/businesses/{id}/taxonomy-proposals` | P(business.profile.edit) | — | `{ proposedName, locale, parentCategoryId? }` | `201` — never added to canonical taxonomy (PROV-07) |
| API-40.6 | `POST /v1/provider/branches` | P(business.profile.edit) / draft creator | ✓ | `BranchUpsert { businessId, name, nameKn?, locationType, publicLocation?: {lat, lon, addressText} (required STOREFRONT/HYBRID), privateAddress?: {line1, line2?, landmark?, pincode, lat?, lon?} (required SERVICE_AREA_ONLY), localityId?, pincode? }` | `201 ProviderBranchDto` (DRAFT). Validation: lat/lon inside service region, else `422 coverage_outside_service_region`; SERVICE_AREA_ONLY with publicLocation → `400 public_location_not_allowed`. |
| API-40.6a | `POST /v1/provider/geo/geocode-address` | C, inside an onboarding / branch-location flow | — | `{ line1, landmark?, localityId, pincode }` | `200 { point, confidence, source: "GEOCODED_ADDRESS" }` via `IGeocoder` (Photon/OSM + `localities`; no Google, ADR-13.3). Rate limit 20/user/day. Branch location is saved via API-40.6/40.7 with `locationSource` (`OWNER_GPS` + `accuracyM`, or `GEOCODED_ADDRESS`). |
| API-40.7 | `GET/PATCH /v1/provider/branches/{id}` | P(branch.profile.edit) | — | | `ProviderBranchDto` includes `privateAddress` (decrypted) only for OWNER/BRANCH_MANAGER; viewing writes audit `PRIVATE_ADDRESS_VIEWED` only for platform staff. |
| API-40.8 | `PUT /v1/provider/branches/{id}/service-areas` | P(branch.profile.edit) | — | `{ areas: [{ kind: RADIUS|LOCALITIES|POLYGON, radiusKm?, localityIds?, polygon? (GeoJSON, ≤ 500 vertices) }] }` | `200 { areas, generalizedSummary }`; radius center derived server-side from generalized location — client cannot supply it. |
| API-40.9 | `PUT /v1/provider/branches/{id}/contacts` | P(branch.profile.edit) | — | `{ contacts: [{ kind, value, isPrimary }] }` (≥1 PHONE required before publish) | Primary phone change triggers optional OTP verification (`BRANCH_PHONE_VERIFY`) → `verifiedAt`. |
| API-40.10 | `PUT /v1/provider/branches/{id}/hours` | P(branch.hours.edit) | — | `{ regular: [{scheduleKind, dayOfWeek, opensAt "HH:mm", closesAt "HH:mm"}] }` max 3 intervals/day/kind, non-overlapping | `200` |
| API-40.11 | `POST /v1/provider/branches/{id}/special-hours`, `DELETE …/special-hours/{sid}` | P(branch.hours.edit) | — | `{ dateFrom, dateTo (≤ 365 d ahead), kind, opensAt?, closesAt?, note? }` | PROV-05.1: Given CLOSED for today, `openNow=false` in search and profile regardless of weekly hours. |
| API-40.12 | `PUT /v1/provider/branches/{id}/live-status` | P(branch.status.set) | — | `{ status: AVAILABLE|BUSY|UNAVAILABLE, durationHours: 1|2|4|8|12|24, note? }` | `200 { status, setAt (server), expiresAt }`; `DELETE` clears. PROV-06.1: after expiresAt public `liveStatus.isCurrent=false`, label "Not recently confirmed". Disallowed when management_status=UNMANAGED. |
| API-40.13 | `POST /v1/provider/branches/{id}/publish` | P(business.profile.edit) | ✓ | — | Preconditions: business VERIFIED, ≥1 public phone, location model complete, hours present (warning only). Else `422 invalid_state_transition` with `errors[]` checklist. |
| API-40.14 | `POST /v1/provider/branches/{id}/unpublish`, `/archive` | P(business.profile.edit) | — | `{ reason }` | |
| API-40.15 | `POST /v1/provider/businesses/{id}/operational-status` | P(business.profile.edit) | — | `{ status: ACTIVE|TEMPORARILY_CLOSED|PERMANENTLY_CLOSED, reason, reopensOn? }` | D036: changes `operational_status` only. |
| API-40.16 | `GET /v1/provider/businesses/{id}/staff`, `POST /v1/provider/businesses/{id}/invitations`, `DELETE /v1/provider/invitations/{id}`, `PATCH /v1/provider/role-assignments/{id}` (permissions), `DELETE /v1/provider/role-assignments/{id}` | P(business.staff.manage or branch.staff.manage) | POST ✓ | invite `{ phone, role, branchId?, permissions[] }` | `409 invitation_pending`; `403 forbidden` on escalation. Removing the last OWNER is rejected with `422 last_owner` in V1 (V2: via closure → UNMANAGED). |
| API-40.17 | `GET /v1/invitations/{token}`, `POST /v1/invitations/{token}/accept`, `/decline` | C (phone must match invitee) | — | — | `200 role` / `403` mismatch / `410 expired` |
| API-40.18 | `POST /v1/provider/claims` | C | ✓ | `{ claimType?: CLAIM_EXISTING|NEW_BUSINESS_VERIFICATION|RECLAIM_UNMANAGED, businessId? | externalPlaceId?, relationship: OWNER|AUTHORIZED_REPRESENTATIVE, note? }` | `201 ClaimDto { id, status: DRAFT, requiredEvidence[] }`; `409 claim_already_open`. `claimType` is derived from the business when absent; a value that disagrees with it is refused (ST-053 A1, DEC-059). Concurrent claims on same target → both flagged `conflict_group_id` → CONFLICT queue. |
| API-40.19 | `POST /v1/provider/claims/{id}/evidence` | claimant | — | `{ evidenceType, mediaAssetId? (purpose CLAIM_EVIDENCE), reference? (e.g. GSTIN ^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$) }` | `201`; while the claim is DRAFT, INFO_REQUESTED, or REJECTED and still `appealable` (API-40.21); `422 invalid_transition` otherwise. At most 5 items per submission (PROV-02.3, DEC-066): a DRAFT's every item, an INFO_REQUESTED claim's since the latest request, a REJECTED claim's since the rejection; `409 conflict` beyond. `WORK_PHOTO` (JPG or PNG) only for a business without a shop on record that isn't verified, else `422 invalid_state_transition`: read the claim again (DEC-108). |
| API-40.19b | `DELETE /v1/provider/claims/{id}/evidence/{evidenceId}` | claimant | — | — | `204`; removes an item while the claim is DRAFT, while INFO_REQUESTED for items attached after the latest request, or while REJECTED and `appealable` for items attached after the rejection (ST-093) (`EVIDENCE_REMOVED`, audited). `422 invalid_transition` otherwise; `409 conflict` once a reviewer has viewed it; `404` for another person's claim or an unknown item (ST-053 A9). |
| API-40.20 | `POST /v1/provider/claims/{id}/submit`, `/withdraw` | claimant | ✓ | — | requires ≥1 evidence (Build default (provisional) policy: one document + business-phone OTP or storefront photo, or a `WORK_PHOTO` for a business without a shop on record, DEC-108; A-02/OD-09) |
| API-40.21 | `GET /v1/provider/claims`, `GET /v1/provider/claims/{id}` | claimant | — | — | `ClaimDto { id, status, target, requiredEvidence (`WORK_PHOTO` among them only without a shop on record, and not for a verified business, DEC-108), evidence: [{id, type, status (every one SUBMITTED once the claim was rejected for SUSPECTED_FRAUD, DEC-068)}], decisionReasonCode?, decisionNote? (APPROVED, REJECTED, and IN_REVIEW after an upheld appeal: the reviewer's note to the claimant, never a staff-only note, BUG-045), infoRequested? (INFO_REQUESTED: the note with the request), submitBy? (DRAFT, DEC-099), respondBy? (INFO_REQUESTED), appealable, appealBy? (REJECTED) (each a time in the last day to submit, reply or appeal: all of that day in India counts, BUG-046), appealClosedReason? (REJECTED and not appealable: APPEALED, BUSINESS_VERIFIED or WINDOW_PASSED), history: [{status, at}] }` — reviewer identity hidden (ST-053 f0). The list's item: `{ id, status, claimType, target, createdAt, appealable, hasMessage }`, `hasMessage` while the claim's read has one of the two notes (BUG-045) |
| API-40.21b | `PUT /v1/provider/claims/{id}/listing-draft`, `DELETE …/listing-draft` | claimant | — | PUT `{ displayName(2–120), description?(≤2000), website?(https) }` + If-Match once one is kept | The claimant's private draft of an existing listing (PROV-02.1, ST-119, DEC-105). While the claim is open, on a listing that isn't their own new business, `ClaimDto` holds `listingDraft` `{ displayName, description, website, keptAt?, version? }`: what was kept, else the words customers read. PUT keeps it whole: `200` the draft; field codes as API-40.4; `422 invalid_state_transition` for a claim that takes none; `428` when one is kept and no version was sent; `412` at an old version. DELETE: `204`, also when there is none, in any status. `404` for another person's claim. |
| API-40.22 | `POST /v1/provider/claims/{id}/respond` | claimant | — | `{ note, evidenceIds[] }` (when INFO_REQUESTED) | |
| API-40.23 | `POST /v1/provider/claims/{id}/appeals` | claimant | ✓ | `{ reason (20–2000), evidenceIds?: uuid[] (≤ 5, items attached since the rejection; ST-093, DEC-066) }` (within 30 days of rejection — Build default (provisional)); `400 validation_failed` for any other id, the same for another claimant's item | PROV-03 |

### 4.11 Catalog — `/v1/provider/...`, `/v1/catalog/templates`

| # | Method & path | Auth | Idem | Request | Response / rules |
|---|---|---|---|---|---|
| API-50.1 | `GET /v1/catalog/templates` | C | — | `q?`, `categoryId?`, `kind?` | `[{ id, catalogItemId, name, nameKn, brand?, model?, suggestedPriceType, representativeImageUrl, isRepresentative:true }]` |
| API-50.2 | `GET /v1/catalog/items/match` | P(catalog.offer.edit) | — | `q`, `brand?`, `model?`, `gtin?` | candidate canonical items for dedup (A-06) |
| API-50.3 | `GET /v1/provider/branches/{branchId}/offers` | P(catalog.offer.edit) | — | `status?`, `freshness?` (STALE_PRICE, STALE_STOCK), `q?`, cursor | `ProviderOfferDto` (all fields incl. sku, status, confirmations, freshness flags) |
| API-50.4 | `POST /v1/provider/offers` | P(catalog.offer.edit) on branchId | ✓ | `OfferUpsert { branchId, catalogItemId? | newItem?: {categoryId, kind, name, nameKn?, brand?, model?, gtin?, attributes{}}, templateId?, titleOverride?, description?, sku?, priceType, priceAmount?, priceMaxAmount?, priceUnit?, stockStatus?, stockQuantity?, validFrom?, validUntil?, mediaIds[] (≤8), publish: bool }` | `201 ProviderOfferDto`. Validation: QUOTE ⇒ no amount (`price_forbidden_for_quote`); FIXED/STARTING_AT/HOURLY ⇒ amount > 0; `priceUnit` is optional free text (1–20 chars, moderated; 08 G-1), HOURLY defaults to "hour"; QUOTE ⇒ no unit; `batches[]` optional for class offers (info only, 08 G-3); SERVICE kind ⇒ stock fields forbidden; template ⇒ price & stock MUST be supplied by provider when publish=true (CAT-03); attributes validated vs definitions; `409 conflict` if branch already has active offer for item. Setting price/stock sets respective `*_confirmed_at = now()` (server). |
| API-50.5 | `PATCH /v1/provider/offers/{id}` | P(catalog.offer.edit) | — | partial OfferUpsert + If-Match | Changing price writes price history; changing only description does NOT touch price/stock confirmation (CAT-06). |
| API-50.6 | `POST /v1/provider/offers/{id}/confirm` | P(catalog.stock.confirm) | ✓ | `{ fields: [PRICE, STOCK, SERVICE_DETAILS], stockStatus?, stockQuantity? }` | One-tap reconfirmation (CAT-07); emits `PriceReconfirmed` / `AvailabilityConfirmed`. Blocked (`422`) if business UNMANAGED or user lacks scope. |
| API-50.7 | `POST /v1/provider/offers/bulk-confirm` | P(catalog.stock.confirm) | ✓ | `{ branchId, offerIds[] (≤ 200), fields[] }` | `{ confirmed, skipped: [{id, reason}] }` |
| API-50.8 | `POST /v1/provider/offers/{id}/publish`, `/pause`, `DELETE /v1/provider/offers/{id}` (→ REMOVED) | P(catalog.offer.edit) | — | | state machine SM-05 |
| API-50.9 | `POST /v1/provider/offers/{id}/promotions`, `PATCH/DELETE …/promotions/{pid}` | P(catalog.offer.edit) | ✓ | `{ title, titleKn?, promoPriceAmount? | discountPercent?, startsAt, endsAt (≤ 90 d) }` | expired promotions never shown as current (CAT-07.1) |
| API-50.10 | `GET /v1/provider/branches/{id}/freshness` | P(catalog.offer.edit) | — | — | `{ stalePriceCount, staleStockCount, expiringSoon[], reminders[] }` |
| API-50.11 | `POST /v1/provider/offers/copy` | P(catalog.offer.edit) both branches | ✓ | `{ fromBranchId, toBranchId, offerIds[] }` | copies as DRAFT with confirmations reset to null (CAT-01: branches independent) |

#### Imports (CAT-04/05, J05)

| # | Method & path | Auth | Idem | Request | Response |
|---|---|---|---|---|---|
| API-51.1 | `GET /v1/provider/imports/template?format=CSV|XLSX&kind=PRODUCT|SERVICE` | P(catalog.import) | — | — | `200 { downloadUrl (signed, 10 min) }` — client opens URL (no blob download in page) |
| API-51.2 | `POST /v1/provider/imports` | P(catalog.import) on all branchIds | ✓ | `{ businessId, branchIds[], fileName, fileFormat, fileSizeBytes, mode: ADD_ONLY|UPSERT, partialApplyPolicy: ALL_OR_NOTHING|APPLY_VALID_ROWS }` | `201 { importId, upload: { url, method:"PUT", headers, expiresAt } }`; `413` if size > limit; `429` if > 3 concurrent |
| API-51.3 | `POST /v1/provider/imports/{id}/uploaded` | P(catalog.import) | — | `{ sha256 }` | `202` → SCANNING→PARSING→VALIDATED (async) |
| API-51.4 | `GET /v1/provider/imports/{id}` | P(catalog.import) | — | — | `ImportJobDto { id, status, totals {rows, valid, errors, add, update, unchanged, duplicates}, columnMapping, unmappedColumns[], categorySuggestions[], previewHash, failureCode?, expiresAt }` |
| API-51.5 | `PUT /v1/provider/imports/{id}/mapping` | P(catalog.import) | — | `{ columnMapping: {sourceCol: targetField}, categoryMapping: {sourceValue: categoryId} }` | revalidates → new previewHash |
| API-51.6 | `GET /v1/provider/imports/{id}/rows?action=ADD|UPDATE|REJECT|DUPLICATE_IN_FILE&cursor` | P(catalog.import) | — | — | `[{ rowNumber, proposedAction, normalized, targetOfferId?, errors:[{field, code}], warnings[] }]` |
| API-51.7 | `POST /v1/provider/imports/{id}/commit` | P(catalog.import) | ✓ | `{ previewHash }` | `202 { status: COMMITTING }`; `422 preview_mismatch` if hash differs; `409 import_already_committed` on replay with different key; same key → replayed 202. ALL_OR_NOTHING with error_rows > 0 → `422 invalid_state_transition (has_errors)`. |
| API-51.8 | `POST /v1/provider/imports/{id}/cancel` | P(catalog.import) | — | — | `200` |
| API-51.9 | `GET /v1/provider/imports?businessId&cursor` | P(catalog.import) | — | — | history list |

CAT-05.1: Given commit replay with the same Idempotency-Key, Then no additional offers are created and the same response is returned. CAT-05.2: Given worker crash mid-commit, When job is retried, Then rows with `apply_status=APPLIED` are skipped and final counts equal a single run (apply is per-row upsert keyed by `dedup_key` inside batches of 200 within transactions; ALL_OR_NOTHING uses a single transaction up to the row limit).

### 4.12 Media — `/v1/media`

| # | Method & path | Auth | Idem | Request | Response |
|---|---|---|---|---|---|
| API-60.1 | `POST /v1/media/uploads` | C (purpose-dependent scope: OFFER/BRANCH → P(media.upload); REVIEW_PHOTO → review author; CLAIM_EVIDENCE → claimant; REPORT_EVIDENCE → G with fingerprint) | ✓ | `{ purpose, businessId?, mimeType, sizeBytes, rightsAttestation: bool (required for provider images), licenseSourceId? (platform only) }` | `201 { mediaId, upload: {url, method, headers, expiresAt} }`; 415/413 |
| API-60.2 | `POST /v1/media/{id}/complete` | uploader | — | `{ sha256, requestAi: bool }` | `202` — pipeline SM-07 |
| API-60.3 | `GET /v1/media/{id}` | owner | — | — | `{ id, processingStatus, moderationStatus, blockReason?, variants: [{kind, url (signed for private)}], aiSuggestions: [{id, kind, payload, confidence, status}] }` |
| API-60.4 | `POST /v1/media/{id}/approve` | P(media.approve) | — | `{ useVariant: ORIGINAL_OPTIMIZED|AI_CLEANED, acceptSuggestionIds[], rejectSuggestionIds[] }` | `200` → publishes variant to CDN; accepted CATEGORY suggestion is applied only to the offer the provider explicitly chooses (IMG-02.1). |
| API-60.5 | `POST /v1/media/{id}/reject` | P(media.approve) | — | `{ reason? }` | |
| API-60.6 | `POST /v1/provider/offers/{id}/media` / `DELETE …/media/{mediaId}` / `PUT …/media/order` | P(catalog.offer.edit) | — | `{ mediaId }` | only `READY` + approved media may be linked to a PUBLISHED offer |

IMG-03.1: Given a file failing malware scan or decode, Then `processingStatus=BLOCKED`, `blockReason` set (`malware_detected`, `decode_failed`, `dimensions_out_of_range`, `content_policy`), never copied to public prefix.

### 4.13 Trust — reviews, reports

| # | Method & path | Auth | Idem | Request | Response / rules |
|---|---|---|---|---|---|
| API-70.1 | `POST /v1/reviews` | C | ✓ | `{ branchId, stars (1–5), title?(≤100), body?(≤2000), context?, dimensions?{key:1–5}, mediaIds[] (≤3) }` | `201 MyReviewDto {status PENDING|PUBLISHED}`. If active review exists → `409 review_exists` with `reviewId` (client switches to edit) — REV-01.1. `422 self_review_forbidden` if caller has any role on business. |
| API-70.2 | `PUT /v1/reviews/{id}` | author | — | same body + If-Match | new revision appended; `edited=true` publicly |
| API-70.3 | `DELETE /v1/reviews/{id}` | author | — | — | status DELETED_BY_AUTHOR; allows new review afterward |
| API-70.4 | `GET /v1/me/reviews` | C | — | — | own reviews incl. status |
| API-70.5 | `POST /v1/provider/reviews/{id}/reply`, `PUT …/reply`, `DELETE …/reply` | P(review.reply) on review's branch | ✓ (POST) | `{ body (1–1500) }` | moderated; providers cannot modify review text (REV-02) |
| API-70.6 | `GET /v1/provider/branches/{id}/reviews` | P(review.reply) | — | `status?`, cursor | incl. pending replies |
| API-70.7 | `POST /v1/reports` | G (rate-limited) / C | ✓ | `{ targetType, targetId, reason, details?(≤1000), proposedValue?, evidenceMediaIds[] (≤3), anonSessionId? }` | `202 { reportId, status: OPEN }`; duplicate open report by same reporter → 202 same id |
| API-70.8 | `GET /v1/me/reports` | C | — | — | own reports + status |
| API-70.9 | `GET /v1/provider/reports?branchId` | P(branch.profile.edit) | — | — | reports on own branches WITHOUT reporter identity/fingerprint (RPT-01.1) |
| API-70.10 | `POST /v1/provider/reports/{id}/response` | P(branch.profile.edit) | — | `{ note, correctedValue? }` | adds provider response to case |
| API-70.12 | `POST /v1/grievances` | G (rate-limited 3/day/device) / C | ✓ | `{ category: CONTENT|PRIVACY|ACCOUNT|IMPERSONATION|OTHER, targetType?, targetId?, description (20–2000), contactEmail? , contactPhone? }` | `201 { ticketNumber, status: RECEIVED, acknowledgeBy, resolveBy }` (05 LEG-01). `GET /v1/grievances/{ticketNumber}?contact=` returns status. Admin queue in API-90.21. |
| API-70.11 | `POST /v1/moderation-decisions/{id}/appeals` | affected author/provider | ✓ | `{ reason }` | `201` |

> **Reports as built (ST-071, DEC-093, 2026-12-26).** `POST /v1/reports` takes `{ branchId, offerId?, reason, details? (≤ 500) }` and
> answers `202 { isShopAsked }`; it needs no `Idempotency-Key` and reads no session, so there is no API-70.8. API-70.9 takes
> `businessId` and answers the cases waiting for the shop on the branches the caller may edit. API-70.10 takes
> `{ answer: FIXED | RIGHT }` with `If-Match`, and answers `204`.

### 4.14 Provider analytics & notifications

| # | Method & path | Auth | Request | Response |
|---|---|---|---|---|
| API-80.1 | `GET /v1/provider/analytics` | P(analytics.view) | `businessId`, `branchId?`, `from`, `to` (≤ 90 d range, FREE history 90 d), `granularity: DAY|WEEK` | `{ metrics: [{ key: IMPRESSIONS|PROFILE_VIEWS|CALL_CLICKS|DIRECTIONS_CLICKS|WHATSAPP_CLICKS|OFFER_VIEWS, label, definition, series: [{date, value | "<10"}], total }], freshness: { stalePriceShare, staleStockShare }, demand: [{ categoryName, localityName, searchVolumeBand: LOW|MEDIUM|HIGH, zeroResultBand }] }` — labels say "clicks", never "leads/sales" (ANA-02.1) |
| API-80.2 | `GET /v1/provider/analytics/definitions` | P(analytics.view) | — | metric definitions text (en/kn) |
| API-80.3 | `GET/PUT /v1/provider/businesses/{id}/notification-preferences` | P(notifications.manage) | `[{topic, channelsEnabled[], channelPriority[]}]` | NOT-01 |
| API-80.4 | `GET /v1/provider/entitlements?businessId` | P(analytics.view) | — | `{ plan: FREE, features: [{key, limit, used}] }` |

### 4.15 Admin / moderation — `/v1/admin`

| # | Method & path | Auth | Purpose |
|---|---|---|---|
| API-90.1 | `GET /v1/admin/verification/cases?queue&status&cursor` | M/A | queue list with SLA |
| API-90.2 | `GET /v1/admin/verification/cases/{id}` | M/A | claim, evidence (signed short-lived URLs; audit `EVIDENCE_VIEWED`), conflicts, history (each appeal with the `evidenceIds` it sent, ST-093), risk signals; `case.decisionBar` says why the caller can't take or decide it: `DECIDED_BEFORE` (they made the decision under appeal), `LINKED` (they linked the claim), else null; once the claim's words are deleted (`wordsDeletedAt`, DEC-099) its notes, replies and appeal reasons are null |
| API-90.2b | `POST /v1/admin/verification/cases/{caseId}/evidence/{evidenceId}/delete` | M/A ✓Idem | `{ reasonCode: SHOWS_AADHAAR }` → the case as API-90.2 (DEC-128). Deletes the file for good, on a claim in any status and from every claim of the person that holds it; audit `EVIDENCE_DELETED`; the claim's `version` rises. `409 evidence_not_opened` unless the caller opened the file; `403 conflict_of_interest`; `410 evidence_purged` when it is gone. API-90.4's APPROVE is then `409 evidence_deleted` while a needed kind has only deleted files |
| API-90.3 | `POST /v1/admin/verification/{caseId}/assign` | M/A | `{ assigneeId }`; `403 conflict_of_interest` for an assignee who is part of the case or has a `decisionBar`, before `409 case_assigned_to_other` for one that someone else holds |
| API-90.4 | `POST /v1/admin/verification/{caseId}/decision` | M (STANDARD) / A (CONFLICT, HIGH_RISK, APPEAL) ✓Idem | `{ decision: APPROVE|REJECT|REQUEST_INFO|REVOKE, reasonCode, note, evidenceDecisions:[{evidenceId, status}] }` → APPROVE grants OWNER role, sets business VERIFIED, rejects conflicting open claims with `CONFLICT_RESOLVED` reason; all audited. |
| API-90.5 | `POST /v1/admin/claim-appeals/{id}/decision` | A ✓Idem | `{ decision: UPHELD|DENIED, note }` |
| API-90.6 | `GET /v1/admin/moderation/cases?queue&status`, `GET …/{id}` | M | |
| API-90.7 | `POST /v1/admin/moderation/cases/{id}/decision` | M ✓Idem | `{ decision, reasonCode, note, appliedChanges? }` (APPLY_CORRECTION e.g. phone for RPT-02.1 → Provider updates contact with source REPORT_CORRECTION) |
| API-90.8 | `GET /v1/admin/reports?status&reason`, `POST /v1/admin/reports/{id}/triage` `{ status, duplicateOf?, notifyProvider: bool }` | M | *(As built, ST-071:)* `GET /v1/admin/reports?view=STAFF|SHOP|CLOSED&cursor`, `GET …/counts`, `GET …/{id}` (with `offerNow`, the public card of the item a report is about; BUG-055), `POST …/{id}/decision` `{ outcome, note? }` and `POST …/{id}/ask-shop`, the last two with `If-Match` and audited; `403 conflict_of_interest` for staff with a part in the business |
| API-90.9 | `POST /v1/admin/trust-appeals/{id}/decision` | A | |
| API-90.10 | Taxonomy: `GET/POST/PATCH /v1/admin/categories`, `PUT /v1/admin/categories/{id}/translations`, `POST/DELETE /v1/admin/categories/{id}/aliases`, `GET/POST/PATCH /v1/admin/attribute-definitions`, `GET/POST/PATCH /v1/admin/search-synonyms`, `GET /v1/admin/taxonomy-proposals`, `POST /v1/admin/taxonomy-proposals/{id}/decision` | A | emits TaxonomyChanged |
| API-90.11 | Templates: `GET/POST/PATCH /v1/admin/catalog-templates`, `POST /v1/admin/license-sources` | A | |
| API-90.12 | Freshness: `GET/PUT /v1/admin/freshness-policies` | A | |
| API-90.13 | Flags & entitlements: `GET /v1/admin/feature-flags`, `PATCH /v1/admin/feature-flags/{key}`, `GET/PUT /v1/admin/plans/{code}/features`, `POST /v1/admin/businesses/{id}/entitlements` | A + step-up | audited |
| API-90.14 | Business enforcement: `POST /v1/admin/businesses/{id}/suspend`, `/reinstate`, `POST /v1/admin/branches/{id}/suspend`, `/reinstate` | A + step-up `STAFF_ENFORCEMENT` (API-90.25), Idem | `{ reasonCode, note }`, note 10 to 1,000 characters; reinstate takes `If-Match`. `200 { id, status, version }`; `403 conflict_of_interest`, `422 invalid_state_transition` (ST-081, DEC-076) |
| API-90.15 | Users: `POST /v1/admin/users/search` `{ phone }`, `GET /v1/admin/users/{id}`, `POST /v1/admin/users/{id}/lock`, `/unlock`, `POST /v1/admin/role-assignments` (staff roles; not built) | A; changes + step-up `STAFF_ENFORCEMENT` (API-90.25), Idem | A POST, so no number is in an address; the phone always masked; 60 look-ups an hour for each admin (`429`), each audited. Lock and unlock take `{ reasonCode, note }`; `403 conflict_of_interest`, `422 invalid_state_transition` (ST-081) |
| API-90.26 | `GET /v1/admin/businesses?q=`, `GET /v1/admin/businesses/{id}` | M/A | Up to 20 by name (3 to 100 characters, never a phone number) or id; the page with people masked, every branch, the suspension's reason and the status history. `403 conflict_of_interest` for a party to it (ST-081). API-90.4 answers `409 claimant_not_active` to `APPROVE` while the claimant's account is locked or closed |
| API-90.16 | Audit: `GET /v1/admin/audit-events?targetType&targetId&actorId&from&to&category` | A | read access itself audited |
| API-90.17 | Ops: `GET /v1/admin/ops/dead-letters`, `POST /v1/admin/ops/dead-letters/{id}/replay`, `POST /v1/admin/ops/search-index/rebuild` `{ scope: ALL|BRANCH, id? }`, `GET /v1/admin/ops/queues` | A | |
| API-90.18 | Notifications: `GET/POST/PATCH /v1/admin/message-templates` | A | approval status tracked |
| API-90.19 | Third-party: `POST /v1/admin/third-party-places/{id}/link` `{ businessId }`, `/suppress` | A | dedup governance |
| API-90.21 | Grievances: `GET /v1/admin/grievances?status&slaBreach`, `POST /v1/admin/grievances/{id}/assign`, `POST /v1/admin/grievances/{id}/decision` `{ outcome, reasonCode, note, linkedModerationCaseId? }` | M/A ✓Idem | SLA timers, complainant notified, audited (OPS-01.7). `linkedModerationCaseId` names a report case that exists (ST-071, DEC-048) |
| API-90.20 | Seeding: `POST /v1/admin/businesses` (ADMIN_SEEDED unclaimed listings), `POST /v1/admin/localities` | A | |
| API-90.22 | `POST /v1/admin/auth/totp/enrolment` `{ enrolmentCode }` | M/A + step-up `ADMIN_ACTION`, no factor yet | `201 { secret, otpauthUri }`, shown once and never stored by a cache (`no-store`). The one-time enrolment code is issued out of band by the ops command (ST-091, DEC-040); `403 enrolment_code_invalid`, `409 staff_factor_active` |
| API-90.23 | `POST /v1/admin/auth/totp/enrolment/confirm` `{ code }` | M/A, no factor yet | `204`: the factor becomes ACTIVE and this session is verified; audited `STAFF_FACTOR_ENROLLED`. `404` when no set-up is waiting (15 min) |
| API-90.24 | `POST /v1/admin/auth/totp/verify` `{ code }` | M/A, no factor yet | `204`: this session is verified (`AUTH_LOGIN` with kind TOTP). `409 staff_factor_not_enrolled`, `401 totp_invalid`; five wrong codes lock for 15 min (`429 totp_locked`, `STAFF_FACTOR_LOCKED`); the third lock in 24 h stays until a reset. Every other `/v1/admin` endpoint answers `403 staff_factor_required` unless the session was verified in the last 12 h and used in the last 30 min (01 §1.3–1.4) |
| API-90.25 | `POST /v1/admin/auth/totp/step-up` `{ code }` | A | `200 { stepUpToken, expiresAt }` (`no-store`): one grant, `STAFF_ENFORCEMENT`, 5 min, for one suspension or lock, sent as `X-Step-Up-Token`. A new code from the authenticator app, never by message (DEC-076); it shares API-90.24's count of wrong codes and its locks. Audited `AUTH_STEPUP` with kind TOTP |

### 4.16 V2 endpoints (flag-gated)

| # | Method & path | Auth | Idem | Request | Response / rules |
|---|---|---|---|---|---|
| API-V2-01 | `GET /v2/provider/billing/price-catalog?businessId` | P(billing.view) | — | — | `[{ featureCode, name, unit, unitPriceCredits, freeAllowancePerMonth, priceVersion, effectiveFrom, inrEquivalent }]` (V2-MON-01) |
| API-V2-02 | `GET /v2/provider/billing/usage?businessId&from&to&featureCode` | P(billing.view) | — | — | `{ items: [{ operationId, featureCode, quantity, credits, priceVersion, status, at }], totals }` |
| API-V2-03 | `GET /v2/provider/wallet/balance?businessId` | P(billing.view) | — | — | `{ purchasedAvailable, promotionalAvailable, reserved, refundLocked, totalAvailable, promotionalExpiring: [{ lotId, credits, expiresAt }], mode, creditLimit?, postpaidUsedThisPeriod? }` |
| API-V2-04 | `GET /v2/provider/wallet/ledger?businessId&cursor` | P(billing.view) | — | — | `[{ id, entryType, amountCredits, bucket, lotId, reference, createdAt }]` |
| API-V2-05 | `POST /v2/provider/wallet/top-ups` | P(billing.manage) | ✓ | `{ businessId, amountInr (denominations: Build default (provisional) 500/1000/2500/5000, V2-OI-03) }` | `201 { paymentTransactionId, gatewayOrder: {…client checkout params}, status: CREATED }` — credits granted only after webhook/reconciliation (J1.3) |
| API-V2-06 | `POST /v2/payments/webhooks/{gateway}` | gateway signature | dedup by `gateway_event_id` | raw | `200` always after signature check; idempotent (edge: duplicate/delayed webhooks) |
| API-V2-07 | `POST /v2/provider/premium-operations/quote` | P(billing.spend) | — | `{ businessId, featureCode, quantity, operationId (client UUID) }` | `200 { quoteId, estimatedCredits, priceVersion, freeAllowanceApplied, fundingSource, sufficient: bool, expiresAt (5 min) }` (V2-MON-02) |
| API-V2-08 | `POST /v2/provider/premium-operations` | P(billing.spend) | ✓ (+ operationId unique) | `{ quoteId, operationId, confirm: true }` | `202 { reservationId, status: RESERVED }`; `422 insufficient_credits`, `credit_limit_exceeded`, `quote_expired`, `premium_restricted` |
| API-V2-09 | `GET /v2/provider/premium-operations/{operationId}` | P(billing.view) | — | — | status per SM-V2-01 |
| API-V2-10 | `POST /v2/provider/billing/postpaid-requests` | OWNER | ✓ | `{ businessId, expectedMonthlySpendInr, gstin?, billingName, billingAddress }` | `201`; admin decides via API-V2-20 |
| API-V2-11 | `GET /v2/provider/invoices?businessId`, `GET /v2/provider/invoices/{id}` | P(billing.view) | — | — | invoice + lines; `pdfUrl` (signed) |
| API-V2-12 | `POST /v2/provider/invoices/{id}/payments` | P(billing.manage) | ✓ | — | gateway order for invoice payment |
| API-V2-13 | `POST /v2/provider/refunds` | OWNER (+billing.manage) | ✓ | `{ businessId, paymentTransactionId, reason, requestedCredits, details? }` | `201 RefundDto { id, status: REQUESTED → RESERVED, eligibleCredits }` (V2-REF-01/02) |
| API-V2-14 | `GET /v2/provider/refunds/{id}`, `GET /v2/provider/refunds?businessId` | P(billing.view) | — | — | status + decision reason + history |
| API-V2-15 | `POST /v2/provider/refunds/{id}/cancel` | requester | — | — | releases lock |
| API-V2-16 | `POST /v2/businesses/{id}/ownership-transfers` | C (claimant) | ✓ | `{ transferKind: FULL_TRANSFER|ADD_CO_OWNER, reason }` | `201 { id, status: PENDING_OWNER_APPROVAL, expiresAt }`; owners notified (no claimant phone exposed). `409 transfer_already_open`. |
| API-V2-17 | `POST /v2/ownership-transfers/{id}/approve` | current OWNER + step-up (`X-Step-Up-Token` purpose OWNERSHIP_TRANSFER) | ✓ | `{ requestNonce }` | `200 { status: APPROVED → TRANSFER_COMPLETED }` — atomic role update; `403 step_up_required`; replayed/forged nonce → `409 conflict` (edge case: replay) |
| API-V2-18 | `POST /v2/ownership-transfers/{id}/reject` | current OWNER (+ step-up) | ✓ | `{ requestNonce, reason? }` | status REJECTED; access unchanged (V2-OWN-02) |
| API-V2-19 | `POST /v2/ownership-transfers/{id}/support-exception` | claimant | ✓ | `{ grounds, explanation, evidenceMediaIds[] }` | `201 { caseId, status: OPEN }` |
| API-V2-20 | `GET /v2/admin/...`: `support-exceptions`, `ownership-transfers?status=ON_SECURITY_HOLD`, `postpaid-requests`, `refunds`, `reconciliation`; decisions: `POST /v2/admin/support-exceptions/{id}/decision` (S+A, 2 distinct reviewers), `POST /v2/admin/ownership-transfers/{id}/security-review` `{ outcome: RELEASE|CANCEL }`, `POST /v2/admin/postpaid-requests/{id}/decision` `{ approve, creditLimitCredits }`, `POST /v2/admin/refunds/{id}/decision` `{ decision, approvedCredits, reasonCode, note }`, `POST /v2/admin/billing/features`, `POST /v2/admin/billing/price-schedules`, `POST /v2/admin/promotional-grants` | S/A/BILLING_ADMIN + step-up | all ✓Idem, audited category FINANCIAL/OWNERSHIP |
| API-V2-21 | `POST /v2/accounts/closure-requests` | C + step-up | ✓ | `{ confirm: true }` | `202 { id, status, blockers: [{ type: UNPAID_INVOICE|PENDING_REFUND|SOLE_OWNER, businessId, action }] }` (J5) |
| API-V2-22 | `GET /v2/accounts/closure-requests/{id}`, `POST …/cancel` | requester | — | — | |
| API-V2-23 | `GET /v2/provider/plans?businessId` | P(billing.view) | — | — | `[{ code, name, priceInr, gstInr, limits[{key, value}], allowances[{featureCode, unitsPerPeriod}] }]` (V2-SUB-01/02); flag `billing.subscriptions` |
| API-V2-24 | `GET /v2/provider/subscription?businessId` | P(billing.view) | — | — | `{ planCode, status, currentPeriodStart, currentPeriodEnd, autoRenew, graceUntil?, discount?{ percentOff or flatInrOff, periodsLeft } }` |
| API-V2-25 | `POST /v2/provider/subscription` | P(billing.manage) + step-up | ✓ | `{ businessId, planCode, autoRenew }` | `201 { subscriptionId, status: PENDING_PAYMENT, gatewayOrder }`; activates on the payment webhook only (V2-SUB-03). Errors: `409 subscription.already_active` |
| API-V2-26 | `POST /v2/provider/subscription/cancel`, `…/resume`, `…/trial/convert` | P(billing.manage) + step-up | ✓ | `{ businessId }` | cancel → `CANCEL_SCHEDULED` (period end); resume → `ACTIVE`; convert trial → `PENDING_PAYMENT` (V2-SUB-06) |
| API-V2-27 | `POST /v2/provider/coupons/preview` | P(billing.manage) | — | `{ businessId, code }` | `200 { benefitKind, summary, summaryKn, expiresAt?, termsEn, termsKn }`; no side effects; rate-limited (V2-CPN-08) |
| API-V2-28 | `POST /v2/provider/coupons/redeem` | P(billing.manage) | ✓ | `{ businessId, code }` | `201 { redemptionId, benefitKind, benefitRef }`. Errors: `422 coupon.invalid` (generic), `coupon.expired`, `coupon.not_eligible`, `coupon.not_applicable`; `409 coupon.already_redeemed`, `coupon.campaign_limit_reached_for_business`; `429 rate_limited`. Flag `billing.coupons` |
| API-V2-29 | `GET/POST /v2/admin/coupon-campaigns`, `PATCH …/{id}` (DRAFT only), `POST …/{id}/submit`, `…/approve` (second admin), `…/pause`, `…/end`, `GET …/{id}/report` | BILLING_ADMIN + step-up | ✓ | campaign fields (04 §19.2) | audited; `403 coupon.second_approver_required`, `409 coupon.campaign.immutable` |
| API-V2-30 | `POST /v2/admin/coupon-campaigns/{id}/batches` `{ quantity }`; `POST /v2/admin/coupon-batches/{id}/export` (once, CSV); `POST /v2/admin/coupon-batches/{id}/revoke`; `POST /v2/admin/coupon-codes/revoke` `{ batchId, codeSuffix }` | BILLING_ADMIN + step-up | ✓ | — | repeat export → `409 coupon.batch.already_exported`; audit `COUPON_BATCH_GENERATED/EXPORTED/REVOKED` |

V2 acceptance highlights:

| ID | Given / When / Then |
|---|---|
| V2-WAL-01.1 | Given balance 10 credits, When two concurrent operations each needing 8 are submitted, Then exactly one RESERVED and the other `422 insufficient_credits`; wallet never negative. |
| V2-MON-03.1 | Given the same `operationId` submitted twice (any keys), Then one `usage_events` SETTLED row exists. |
| V2-WAL-03.1 | Given promotional lot A (expires in 3 d), promotional lot B (expires in 10 d) and purchased lot C, When consuming, Then order is A → B → C and ledger entries reference lot ids. |
| V2-WAL-02.1 | Promotional expiry job never touches PURCHASED lots (DB CHECK ensures they have no expiry). Reserved credits on an expiring promo lot: **Build default (provisional)** expiry deferred until reservation settles/release (V2-OI-06). |
| V2-REF-02.1 | Given refund RESERVED on lot C, When a premium op attempts to use lot C credits, Then those credits are unavailable. |
| V2-BIL-03.1 | Given overdue invoice, Then `restriction_status=PREMIUM_RESTRICTED_OVERDUE` blocks only premium ops; branch remains PUBLISHED and searchable. |
| V2-LIF-01.1 | Given last OWNER closes account, Then business `management_status=UNMANAGED`, `operational_status` unchanged, event BusinessManagementChanged emitted. |
| V2-LIF-03.1 | Given UNMANAGED business, Then search `price.freshness=STALE` label "Historical price", stock and live status suppressed (`stock=null`, `liveStatus=null`), alerts not triggered. |
| V2-LIF-04.1 | Given reclaim approved, Then stock/live claims stay suppressed until new manager confirms them (confirmations before reclaim ignored). |
| V2-OWN-02.1 | Given transfer EXPIRED or REJECTED, Then role_assignments identical to before (snapshot test). |
| V2-OWN-04.1 | Given risk flags (new account < 7 d, recent phone change, multiple open requests, owner reported compromise — Build default (provisional)), Then status ON_SECURITY_HOLD and approve endpoint returns `422 invalid_state_transition` until security review RELEASE. |

---

## 5. Event catalog

Envelope (all events): `{ id, type, version, occurredAt, correlationId, causationId?, actor?: {type, id}, aggregate: {type, id}, payload }`. Payloads MUST NOT contain private addresses, OTPs, evidence references, or customer phone numbers (except to Notification channel adapter at send time, resolved from Identity, not from payload).

| ID | Event (v1) | Producer | Payload fields | Consumers |
|---|---|---|---|---|
| EVT-01 | `UserRegistered` | Identity | userId, locale | Notifications (welcome in-app), Analytics |
| EVT-02 | `RoleGranted` / `RoleRevoked` | Identity | roleAssignmentId, userId, role, businessId?, branchId?, permissions[], reason | Provider (last-owner check), Notifications, Audit |
| EVT-03 | `InvitationAccepted` | Identity | invitationId, businessId, branchId?, userId, role | Notifications |
| EVT-04 | `AccountDeletionRequested` / `AccountClosed` | Identity | userId, requestId | Engagement (purge), Trust (anonymise author), Provider (withdraw open claims, archive unverified drafts, on both events: ST-050, security S-7 and S-10; V2 last owner), Media (on AccountClosed, delete claim evidence files no claim holds: ST-050, S-11) |
| EVT-05 | `BusinessCreated` | Provider | businessId, source, primaryCategoryId | Search (no-op until published) |
| EVT-06 | `ClaimSubmitted` | Provider | claimId, businessId?, externalPlaceId?, claimType, conflictGroupId? | Admin queue, Notifications (claimant receipt) |
| EVT-07 | `ClaimApproved` / `ClaimRejected` | Provider | claimId, businessId, claimantUserId, reasonCode | Identity (grant OWNER on approve), Notifications |
| EVT-08 | `ProviderVerified` | Provider | businessId, verifiedAt | Search, Entitlements (assign FREE), Notifications |
| EVT-09 | `BranchUpdated` | Provider | branchId, businessId, changedFields[], status, sourceVersion | Search, web ISR revalidate |
| EVT-10 | `BranchPublished` / `BranchUnpublished` | Provider | branchId, businessId | Search |
| EVT-11 | `LiveStatusChanged` | Provider | branchId, status, setAt, expiresAt (or cleared) | Search |
| EVT-12 | `BusinessManagementChanged` (V1 schema, V2 use) | Provider | businessId, from, to, cause | Search, Catalog (suppress freshness), Engagement (pause alerts) |
| EVT-13 | `BusinessOperationalStatusChanged` | Provider | businessId, from, to, reasonCode | Search, Notifications (favoriters, P1) |
| EVT-14 | `TaxonomyChanged` | Taxonomy | categoryIds[], changeKind (CREATED/UPDATED/ALIASES/DEACTIVATED) | Search (reindex affected), Catalog |
| EVT-15 | `OfferingChanged` | Catalog | offerId, branchId, businessId, catalogItemId, status, changedFields[], sourceVersion | Search |
| EVT-16 | `OfferPublished` / `OfferExpired` | Catalog | offerId, branchId, validUntil? | Search, Notifications (provider expiry notice) |
| EVT-17 | `AvailabilityConfirmed` (= OfferStockConfirmed) | Catalog | offerId, branchId, businessId, catalogItemId, stockStatus, confirmationId, confirmedAt, source | Engagement (alert matching), Search |
| EVT-18 | `PriceReconfirmed` | Catalog | offerId, branchId, priceType, amount?, confirmedAt | Search |
| EVT-19 | `FreshnessReminderDue` | Catalog (scheduler) | businessId, branchId, staleOfferCount, fields[] | Notifications |
| EVT-20 | `CatalogImportValidated` / `CatalogImportCompleted` | Catalog | importId, businessId, status, counts{} | Notifications (IMPORT_RESULTS), Search (batch reindex on completed) |
| EVT-21 | `MediaUploaded` / `MediaApproved` / `MediaRejected` / `AiSuggestionReady` | Media | mediaId, ownerBusinessId?, purpose, variantKind?, suggestionIds[] | Catalog (link), Trust (review photo), Notifications |
| EVT-22 | `ReviewSubmitted` / `ReviewPublished` / `ReviewRemoved` | Trust | reviewId, branchId, businessId, stars, status | Trust (summary), Search, Notifications (provider REVIEWS topic) |
| EVT-23 | `ReportOpened` / `ReportResolved` | Trust | reportId, targetType, targetId, branchId?, reason, resolutionCode?, appliedChanges? | Provider/Catalog (apply correction), Notifications (provider, reporter if signed-in) |
| EVT-24 | `ModerationDecisionMade` | Trust | caseId, subjectType, subjectId, decision, reasonCode | Notifications, affected module |
| EVT-25 | `AlertMatchFound` | Engagement | alertId, userId, offerId, branchId, dedupKey | Notifications |
| EVT-26 | `NotificationRequested` | any | userId, businessId?, topic, templateCode, params{}, deepLink, dedupKey, priority | Notifications |
| EVT-27 | `MessageDelivered` / `MessageFailed` | Notifications | messageId, deliveryId, channel, status, costUnits | Analytics |
| EVT-28 | `EntitlementChanged` / `FeatureFlagChanged` | Entitlements | businessId?, featureKey, status | API caches (NOT Search ranking) |
| EVT-29 | `SearchIndexUpdated` | Search | aggregateType, aggregateId, sourceVersion | Ops metrics |
| EVT-30 | `MetricsAggregated` | Analytics | date, rowsWritten | Ops |
| EVT-31 | `ClaimEvidencePurged` | Provider | claimantUserId, mediaAssetIds[] (files no claim holds once its evidence passed the OD-11 retention; ST-050) | Media (delete the files) |
| EVT-V2-01 | `WalletToppedUp` | Billing | billingAccountId, paymentTransactionId, credits, lotId | Notifications, Audit |
| EVT-V2-02 | `OperationReserved` / `OperationSettled` / `OperationReleased` / `OperationReversed` | Billing | reservationId, operationId, businessId, featureCode, credits, lots[] | owning feature module, Notifications (low balance) |
| EVT-V2-03 | `PromotionalCreditsExpiring` / `PromotionalCreditsExpired` | Billing | lotId, credits, expiresAt | Notifications |
| EVT-V2-04 | `InvoiceIssued` / `InvoiceOverdue` / `InvoicePaid` | Billing | invoiceId, billingAccountId, totalInr, dueAt | Notifications, Billing restrictions |
| EVT-V2-05 | `RefundRequested` / `RefundDecided` / `RefundCompleted` / `RefundFailed` | Billing | refundId, decision?, credits, amountInr | Notifications, Reconciliation |
| EVT-V2-06 | `PaymentGatewayWebhookReceived` | Billing | gateway, gatewayEventId, kind | Billing reconciliation |
| EVT-V2-07 | `OwnershipTransferRequested` / `OwnershipTransferDecided` / `OwnershipTransferExpired` / `OwnershipTransferHeld` / `OwnershipTransferCompleted` | Provider | transferId, businessId, status, kind | Identity (role swap on completed — done in same transaction by Provider calling Identity contract; event for notifications), Notifications, Audit |
| EVT-V2-08 | `SupportExceptionDecided` | Provider | caseId, transferId, decision | Notifications |
| EVT-V2-09 | `AccountClosureRequested` / `AccountClosureCompleted` | Identity/Billing | requestId, userId, affectedBusinessIds[] | Billing, Provider |

Event versioning: additive fields keep `version`; breaking change → new `version` with both published for one release. Contract tests snapshot each payload JSON schema in `ItsNearby.Contracts`.

---

## 6. State machines

Each transition not listed is invalid → `422 invalid_state_transition`. Every transition writes audit (privileged ones) and/or outbox event.

**SM-01 OTP challenge:** `PENDING → VERIFIED` (correct code before expiry) | `PENDING → EXPIRED` (time) | `PENDING → LOCKED` (attempts ≥ max) | `PENDING → SEND_FAILED` (adapter failure; client may request new) | `PENDING → CANCELLED` (superseded by new challenge for same phone/purpose).

**SM-02 Claim (PROV-02/03, J03, J10):**
```
DRAFT --submit--> SUBMITTED --assign--> IN_REVIEW --request info--> INFO_REQUESTED --respond--> IN_REVIEW
IN_REVIEW --approve--> APPROVED --revoke(admin)--> REVOKED
IN_REVIEW --reject--> REJECTED --appeal (≤30d)--> APPEALED --upheld--> IN_REVIEW(queue APPEAL) | --denied--> REJECTED(final)
DRAFT|SUBMITTED|INFO_REQUESTED --withdraw--> WITHDRAWN ;  INFO_REQUESTED --no response 14d--> EXPIRED ;  DRAFT --not submitted 90d--> EXPIRED (DEC-099) (Build defaults (provisional))
```
Rules: while not APPROVED, claimant edits are stored as draft and never change public profile (PROV-02.1); approving one claim auto-rejects other open claims in the same conflict group (reason `CONFLICT_RESOLVED`, appealable).

**SM-03 Business** (independent dimensions): publication `DRAFT → PUBLISHED ↔ HIDDEN → ARCHIVED`; verification `UNVERIFIED → PENDING → VERIFIED | REJECTED`, `VERIFIED → REVOKED`; operational `ACTIVE ↔ TEMPORARILY_CLOSED`, `ACTIVE|TEMPORARILY_CLOSED → PERMANENTLY_CLOSED` (evidence/owner or moderator report), any → `SUSPENDED` (admin) → previous; management `NEVER_MANAGED → MANAGED` (claim approved), `MANAGED → UNMANAGED` (last owner removed/closed, V2), `UNMANAGED → MANAGED` (reclaim approved).

**SM-04 Branch:** `DRAFT → PENDING_VERIFICATION` (business not yet verified, publish requested) `→ PUBLISHED` (business verified and checklist passes) `↔ HIDDEN`; `PUBLISHED → SUSPENDED` (admin) `→ PUBLISHED`; any → `ARCHIVED`.

**SM-05 Offer (CAT-07):** `DRAFT → PUBLISHED` (requires price semantics valid; for template-based offers provider-supplied price/stock) ; `PUBLISHED ↔ PAUSED`; `PUBLISHED → EXPIRED` (valid_until passed; scheduler) `→ PUBLISHED` (new valid_until + reconfirm); any → `REMOVED`; `PUBLISHED → SUSPENDED` (moderation) `→ PUBLISHED`. Freshness (derived, not a state): FRESH < fresh_for ≤ AGING < hide_claim_after ≤ STALE.

**SM-06 Import job:** `AWAITING_UPLOAD → UPLOADED → SCANNING → (REJECTED_FILE | PARSING) → VALIDATED → AWAITING_CONFIRMATION → COMMITTING → (COMPLETED | COMPLETED_WITH_ERRORS (APPLY_VALID_ROWS only) | FAILED)`; `AWAITING_CONFIRMATION → PARSING` (mapping changed); `AWAITING_* → CANCELLED | EXPIRED`; `FAILED` from COMMITTING retains per-row apply_status and can be retried by the same commit key.

**SM-07 Media:** `PENDING_UPLOAD → UPLOADED → SCANNING → (BLOCKED | PROCESSING) → READY | FAILED`; moderation `PENDING → APPROVED | REJECTED` (provider approval for own images; platform moderation for review photos and flagged content). AI suggestions: `PENDING_REVIEW → ACCEPTED | REJECTED | SUPERSEDED`; below threshold → `BELOW_THRESHOLD` (not shown).

**SM-08 Review:** `PENDING → PUBLISHED | REMOVED`; `PUBLISHED → HIDDEN` (moderation pending report) `→ PUBLISHED | REMOVED`; `PUBLISHED|PENDING|HIDDEN → DELETED_BY_AUTHOR`; edit = new revision, status may return to PENDING if filters hit. Reply mirrors `PENDING → PUBLISHED | HIDDEN | REMOVED`.

**SM-09 Report:** `OPEN → TRIAGED → (PROVIDER_NOTIFIED →) IN_REVIEW → RESOLVED_ACTION_TAKEN | RESOLVED_NO_ACTION | ESCALATED`; `OPEN → DUPLICATE | REJECTED_ABUSIVE`; `ESCALATED → IN_REVIEW`.

**SM-10 Moderation case:** `OPEN → ASSIGNED → DECIDED → CLOSED`; `ASSIGNED → ESCALATED → ASSIGNED`; decision appealable once → trust_appeal `OPEN → UPHELD | OVERTURNED`.

**SM-11 Live status:** `none → AVAILABLE|BUSY|UNAVAILABLE (expiresAt)`; set again resets; `→ expired` at expiresAt (row deleted to history with `cleared_reason=EXPIRED`); `→ cleared` by provider; forced clear on UNMANAGED.

**SM-12 Alert subscription:** `ACTIVE ↔ PAUSED`; `ACTIVE → EXPIRED` (expires_at); any → `CANCELLED`; consent withdrawal for all chosen channels → `PAUSED`.

**SM-13 Notification delivery:** `QUEUED → SENDING → SENT → DELIVERED → READ`; `SENDING → FAILED → QUEUED (retry, backoff) | DEAD (max 5)`; `QUEUED → SKIPPED_*`.

**SM-14 Invitation:** `PENDING → ACCEPTED | DECLINED | REVOKED | EXPIRED`.

**SM-V2-01 Premium operation (V2 §6):** `QUOTED → RESERVED (authorized, credits locked in lots) → EXECUTING → SETTLED | FAILED → RELEASED`; `SETTLED → REVERSED` (eligible failure detected after settle, credits restored to source lots preserving provenance); `QUOTED → (expired, discarded)`.

**SM-V2-02 Refund:** `REQUESTED → ELIGIBILITY_REVIEW → RESERVED → (INFO_REQUESTED → RESERVED) → APPROVED | REJECTED (lock released)`; `APPROVED → PROCESSING → COMPLETED | FAILED_RECONCILE`; `FAILED_RECONCILE → PROCESSING` (idempotent retry) ; credits remain locked (never lost) until COMPLETED (debit) or REJECTED/CANCELLED (unlock).

**SM-V2-03 Ownership transfer (D038 revised):**
```
REQUESTED → PENDING_OWNER_APPROVAL --owner approve (step-up)--> APPROVED --prereqs ok, atomic role update--> TRANSFER_COMPLETED
PENDING_OWNER_APPROVAL --owner reject--> REJECTED      --expiry (7d)--> EXPIRED   (access unchanged; never auto-grant)
PENDING_OWNER_APPROVAL|APPROVED --risk flag--> ON_SECURITY_HOLD --review RELEASE--> previous | --CANCEL--> CANCELLED
PENDING_OWNER_APPROVAL|REJECTED|EXPIRED --claimant opens support case--> SUPPORT_EXCEPTION_REVIEW --2 reviewers approve--> EXCEPTION_APPROVED → TRANSFER_COMPLETED
SUPPORT_EXCEPTION_REVIEW --deny--> EXCEPTION_DENIED
```
**SM-V2-04 Management:** `MANAGED ↔ UNMANAGED` only via events in SM-03; never changes operational state.

**SM-V2-05 Invoice:** `DRAFT → ISSUED → PAID | PARTIALLY_PAID → PAID`; `ISSUED|PARTIALLY_PAID → OVERDUE (due_at passed) → PAID`; `DRAFT|ISSUED → VOID` (admin, with credit note).

---

## 7. Traceability matrix (source → this document)

| Source | Sections |
|---|---|
| D001, D002, SRCH-01/05 | 4.7 ResultCard tiers, 3.13, 3.12 third-party |
| D003, LOC-03 | 4.7 LOC-03.1 |
| D004, D016, PROV-01..03, J03, J10 | 3.2 claims, 4.10, 4.15, SM-02 |
| D005, ID-03/04, J04 | 3.1 role_assignments, 4.5, 4.10 API-40.16 |
| D006, CAT-01..03 | 3.4, 4.11 |
| D007, REV-01..03, J07 | 3.6, 4.13, SM-08 |
| D008, LOC-05, NFR privacy | 3.2 private addresses, 3.15, 4.7 LOC-05.1 |
| D009, ENG-01 | API-20.5 |
| D010, SRCH-04, ENT-02 | DB-10.1, SRCH-04.1 |
| D011, ID-01 | guest endpoints 4.7/4.8 |
| D012, PROV-05/06 | 3.2 hours/live status, API-40.10..12, SM-11 |
| D013, D028, SRCH-02/03 | 3.3 aliases/synonyms, 4.7 |
| D014, D015 | 1.8 |
| D017, CAT-06/07 | offers confirmation columns, freshness_policies, API-50.6 |
| D018, RPT-01/02 | 3.6 reports, 4.13, 4.15 |
| D019, SRCH-06/07 | API-20.3, searchStateId |
| D020, ENG-02/03, J08 | 3.7, 4.9, EVT-17/25 |
| D021, NOT-01/02, J09 | 3.8, 1.5 |
| D022, ANA-01/02 | 3.9, API-80.1 |
| D023, ENT-01 | 3.10 |
| D024–D025 | taxonomy cluster, localities priority flag |
| D026, CAT-04/05, J05 | 3.4 imports, 4.11, SM-06 |
| D027, IMG-01..03, J06 | 3.5, 4.12, SM-07 |
| D029, LOC-01/02 | 3.7 saved_locations, ARC-07.6 |
| D030, NFR-01..14 | 1.5, 1.9, 1.10 |
| D031–D035, V2-MON/WAL/BIL/REF | 3.14, 4.16, SM-V2-01/02/05 |
| D036–D037, V2-LIF | businesses.management_status, SM-03, V2-LIF-* |
| D038 (revised), V2-OWN | ownership tables, API-V2-16..20, SM-V2-03 |
| V2-AUD-01, OPS-01 | 1.6, 3.11 |
