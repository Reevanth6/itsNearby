# itsNearby — Requirements Set: README, Index and Traceability

Working name: **itsNearby**. This is a discovery platform for local products, shops and services in Bengaluru. The brand is still open (OD-01).
Sources (in `Docs/`):
1. `Bengaluru_Local_Discovery_V1_PRD.docx`: decisions D001–D030, functional requirement IDs, J01–J10, NFR-01..14, OD-01..14 and glossary.
2. `Bengaluru_Local_Discovery_V1_System_Architecture.docx`: modules, data, events, A-01..A-14.
3. `Bengaluru_Local_Discovery_V2_Decisions_031-038_Requirements.docx`: D031–D038 (D038 revised), V2-MON/WAL/BIL/REF/LIF/OWN/AUD, V2 journeys J1–J7 and V2 open items.

## 1. Purpose

These documents give engineers and AI build agents enough detail to build the **complete** product and test it:
- an ASP.NET Core (.NET 8 LTS) modular monolith API, with a background worker, on PostgreSQL/PostGIS;
- a Next.js web app with a customer SSR site, a provider dashboard and an admin console;
- a Flutter mobile app with combined customer and provider modes.

Requirements are written to be testable. Each one keeps its source ID and adds finer sub-IDs such as `SRCH-03.2` or `AC-ID-03.a`.

## 2. How to use this set

1. Read the **invariants** first: 01 §0.1, 02 §0.2 and 04 §0. They override any detail that seems to conflict with them.
2. Use the right document for each layer:
   - behaviour and business rules: **01**
   - screens, states and copy keys: **02**
   - schema, APIs, events and state machines: **03**
   - V2 behaviour: **04**
   - quality, security, testing and release: **05**
3. **03 is authoritative** for table names, field names, endpoint paths, error codes and enum values. Enums are stored in UPPER_SNAKE (for example `PENDING_OWNER_APPROVAL`). Docs 02 and 04 sometimes use PascalCase display names (`PendingOwnerApproval`) for the same states. Treat them as identical.
4. Anything labelled **"Build default (provisional)"** or `PROVISIONAL` is a placeholder value chosen so development can go ahead. It is **not** a confirmed decision. Keep these values in configuration or feature flags, not hard-coded. §7 lists all of them.
5. V2 features are built behind flags. The default is OFF; see 04 §13. V1 must ship without payments, booking, checkout, delivery or chat (D001).
6. A requirement is done when it has an implementation, automated tests, an API contract, observability, accessibility/localization and documentation (PRD §15; 05 §8 and §11).

## 3. File index

| File | Scope | Key sections |
|---|---|---|
| 00_README_Index_and_Traceability.md | This index, glossary, traceability, open-decision register | — |
| 01_Functional_Requirements_V1.md | V1 functional requirements: ID, LOC, SRCH, PROV, CAT, IMG, REV, RPT, ENG, NOT, ANA, ENT, OPS; journeys J01–J10; business rules | §1–§13 modules, §14 journeys, §15 rules, §16 open items |
| 02_UX_Screens_and_Clients.md | Design system, i18n, analytics events, navigation, screens (SCR-MC-*, SCR-MP-*, SCR-WC-*, SCR-WP-*, admin), UI state machines, accessibility | §1–§13 |
| 03_Architecture_Data_API.md | Architecture, solution layout, modules, outbox/jobs, adapters, physical schema per module, REST API (API-xx.y), errors, rate limits, idempotency, event catalog, state machines (SM-xx) | §1–§7 |
| 04_V2_Monetization_and_Lifecycle.md | D031–D040: monthly plan + credits (§18), provider coupons (§19), premium catalog, wallet/lots/ledger, payments, postpaid, refunds, account vs business closure, unmanaged listings, reclaim/transfer, audit, flags, V2 API, edge cases, Gherkin | §0–§17 |
| 05_NFR_Security_Testing_Operations.md | NFR-01..14 expanded, threat model, authZ matrix, DPDP data inventory/retention, observability, degradation, CI/CD, test strategy, seed/relevance corpus, backlog by release phase, go/no-go checklist | §1–§11 |
| **06_Architecture_Decisions_and_Costs.md** | **Approved ADRs (2026-11-27): Jan 1 2027 MVP scope and release plan, .NET 10 / Next.js / Flutter stack, DigitalOcean BLR1 hosting, Postgres search switchable to OpenSearch, cost-optimised maps, OTP cost controls, costs. OVERRIDES 01–05 on conflict.** | ADR-01..14 (ADR-14 India-wide scaling: proposed) |
| **08_Taxonomy_Catalog.md** | **Approved (2026-11-27):** open-ended taxonomy, 26 admin-managed clusters with categories, category behaviour profiles, free-text price units, no online-only providers, restricted/blocked category rules | §1–§5 |
| **07_Search_Architecture.md** | **Approved search storage and location retrieval design (2026-11-27): service pros as service-area providers, straight-line distance, probe-then-rank radius ladder, narrow search table, geohash cells, caching layers. Overrides 01–05 on search storage/retrieval.** | SQ-1..7, SD-1..7, SR-1..7 |

## 4. Product summary

- **What it is:** a Bengaluru-wide discovery-and-contact platform in English and Kannada. Customers find exact products, services and nearby businesses, then sign in to **call or get directions** directly (D001, ADR-12). The platform handles no transactions.
- **Trust model:** results from provider-confirmed exact catalog entries rank and are labelled ahead of "may carry" potential sellers and third-party listings (D002, SRCH-05). Stock, price, service details and live status each carry their own freshness timestamp (D017).
- **Location:** search starts at 5 km and expands to 10, 20 and 50 km; the user can override the radius (D003). Location comes from the device, manual selection or a saved location, with no background tracking (D029). The private addresses of service-area providers are **never** exposed (D008, LOC-05).
- **Providers:** providers can claim or create a listing with ownership verification and anti-hijack controls (D004, D016). The model supports multiple branches with owner/staff RBAC (D005). Catalogs can be entered manually, from templates or by CSV/XLSX import (D026). AI image assistance is optional (D027). Providers receive notifications (D021) and privacy-preserving analytics (D022).
- **Ranking:** organic ranking is based on relevance and **never** on subscription tier (D010, D023). There is a permanent free tier.
- **V2:** optional usage-based premium features, paid with prepaid credits or approved postpaid billing (D031–D035). Account closure is separate from business closure, and an orphaned listing becomes Unmanaged (D036, D037). Ownership transfer requires **existing owner approval**; the only alternative is a support-reviewed exception (D038 revised).

## 5. Glossary

| Term | Meaning |
|---|---|
| Guest | Unauthenticated user. Can search, view and contact (ID-01). |
| Customer / Owner / Staff | Roles on a single account (ID-03). Staff permissions are scoped to a branch or feature. |
| Moderator / Admin | Internal roles with least privilege, strong authentication and audit (OPS-01). |
| Business / Branch | Legal or brand entity, and its location or service unit. Physical, service-area or hybrid (D008). |
| Service-area-only | Provider covers a geography but publishes no physical location. The private address is hidden. |
| Verified provider | Ownership/authorization approved by the platform. This does **not** verify individual offers. |
| Exact catalog match | A provider-published offering that matches the requested product or service attributes. |
| Potential seller | A business inferred to possibly stock an item, without confirmation. Never shown as confirmed (SRCH-05). |
| Third-party listing | Discovery data from an external maps/places source, labelled unverified (LOC-04, OD-04). |
| Freshness | Per-field timestamp of the last provider confirmation, plus a policy that moves it through Fresh, Stale and Expired, or Unknown (CAT-06). |
| Live status | Temporary status set by the provider that expires on its own (PROV-06). |
| Organic ranking | Unpaid relevance ranking that is independent of subscription. |
| Entitlement | A feature or quota allowed by a tier. It never affects ranking (ENT-01/02). |
| Credit / Lot / Reservation | V2 wallet unit; a funding batch (purchased, promotional or adjustment); funds held for a premium operation (V2-WAL). |
| Management state / Operational state | V2 dimensions: who manages the listing (Managed/Unmanaged) and whether the business trades (Open/Closed) (V2-LIF-01). |
| Unmanaged listing | A listing with no active owner. Shown with reduced-trust labels and can be reclaimed (D037). |
| Outbox | Transactional event table relayed by the worker (03 §1.5). |
| P0 / P1 / P2 | P0 blocks launch; P1 is a V1 target that can be staged; P2 is later. |
| RPO / RTO | Recovery point objective (≤1 h) and recovery time objective (≤4 h) (NFR-07). |

## 6. Traceability matrix (source ID → file/section)

"01 §3" means document 01, section 3. Every source ID was checked by an automated scan and found in at least one target file. Most appear in two or more.

### 6.1 Decisions

| ID | Topic | Primary coverage |
|---|---|---|
| D001 | Discovery only, no transactions | 01 §0.1, §15; 02 §0.2; 03 §1.1; 04 §0; 05 §11 |
| D002 | Exact catalog first; potential sellers unconfirmed | 01 §3.3, §3.6; 02 §1.1 TrustBadge; 03 §3.13, §4.7 |
| D003 | Adaptive 5/10/20/50 km radius | 01 §3.4; 02 SCR-MC-05; 03 §4.7 LOC-03.1 |
| D004 | Claim/create + anti-hijack | 01 §4.2–4.3; 02 §9.1; 03 §3.2, SM-02 |
| D005 | Owner/staff, multi-branch RBAC, transfers, audit | 01 §1.4–1.5, §4.9; 02 SCR-WP-18; 03 §3.1, §4.5; 05 §3 |
| D006 | Hybrid catalog + price types | 01 §5.1–5.2; 03 §3.3–3.4 |
| D007 | Structured reviews, no purchase verification | 01 §7; 02 SCR-MC-09/10; 03 §3.6 |
| D008 | Physical/service-area/hybrid; private address hidden | 01 §4.4; 03 §3.2, §3.15; 05 §2 |
| D009 | Unified home | 01 §3.8; 02 SCR-MC-03 |
| D010 | Relevance-first organic ranking | 01 §3.6; 03 DB-10.1; 04 §0 |
| D011 | ~~Public contacts for guests~~ **Superseded by ADR-12: Call/Directions require sign-in** | 06 ADR-12; 01 §1.1, §4.5; 02 SCR-MC-07 |
| D012 | Hours/holidays/emergency/live status | 01 §4.6–4.7; 02 SCR-MP-04, SCR-WP-07/08 |
| D013 | English/Kannada + mixed-language matching | 02 §2; 03 §3.3, §3.13 |
| D014 | Android, iOS, web at launch | 03 §1.8; 02 §4 |
| D015 | Unified mobile modes + provider web | 02 §4.1, §6, §8; 03 §1.8 |
| D016 | Progressive onboarding, drafts, approval before control | 01 §4.11; 02 SCR-MP-02, SCR-WP-02 |
| D017 | Freshness timestamps, reminders, expiry | 01 §5.4; 02 §9.2, SCR-WP-14; 03 §3.4 |
| D018 | Structured reports, moderation | 01 §8; 02 SCR-MC-11, §10; 03 §3.6 |
| D019 | List-first ~~with map toggle~~. **List only: map removed by ADR-13** | 06 ADR-13; 01 §3.7; 02 SCR-MC-05 |
| D020 | Saved businesses, recents, alerts | 01 §9; 02 SCR-MC-13/14; 03 §3.7 |
| D021 | Notification orchestration | 01 §10; 02 SCR-WP-20; 03 §3.8 |
| D022 | Privacy-preserving analytics | 01 §11; 02 SCR-WP-17; 03 §3.9 |
| D023 | Permanent free tier, no V1 billing | 01 §12; 02 SCR-WP-21; 03 §3.10 |
| D024 | Bengaluru-wide, phased verification | 02, 03 (coverage/locality) ; 01 LOC-04 |
| D025 | Broad categories, four acquisition clusters | 01 §4.8; 03 §3.3; 05 §9 |
| D026 | Manual, template, CSV/XLSX entry | 01 §5.5–5.7; 02 SCR-WP-11/12 |
| D027 | Provider/licensed images; optional AI | 01 §6; 03 §3.5 |
| D028 | Hybrid search, EN/KN normalization | 02, 03 §3.13; 01 §3.2 |
| D029 | Device/manual/saved locations, no tracking | 01 §2; 02 SCR-MC-02/16; 03 §3.7 |
| D030 | Production NFR and ops controls | 01, 03 §1.9–1.10; 05 entire |
| D031–D035 | V2 usage pricing, wallet, promo expiry, postpaid, refunds | 04 §1, §3–§8; 03 §3.14, §4.16 |
| D036 | Account closure ≠ business closure | 04 §9; 01 §4.10; 02 SCR-WP-26 |
| D037 | Unmanaged listings, reclaim | 04 §10–11.1; 01 §4.10; 02 §9.4 |
| D038 (revised) | Transfer needs existing owner approval; support exception | 04 §11.2–11.4; 01 §4.9; 02 SCR-WP-19; 03 SM (transfer) |
| D039 (2026-11-28) | Hybrid: optional monthly plan + usage credits | 04 §18; 01 ENT-02.5; 03 §3.10, §3.14, API-V2-23..26 |
| D040 (2026-11-28) | Provider coupons, unique batch codes, any verified business; no customer coupons | 04 §19; 03 §3.14, API-V2-27..30; 01 §1.4 (Billing Admin) |

### 6.2 V1 functional requirements

| IDs | 01 | 02 | 03 | 05 |
|---|---|---|---|---|
| ID-01..05 | §1 | SCR-MC-15/17/18, §4.4 | §3.1, §4.5–4.6 | §2–§4 |
| LOC-01..05 | §2, §3.4 | SCR-MC-02/16 | §3.7, §4.7, §3.15 | §2 (LOC-05 privacy tests) |
| SRCH-01..08 | §3 | SCR-MC-04/05/06 | §3.13, §4.7 | §8–§9 relevance corpus |
| PROV-01..07 | §4 | SCR-MP-02..04, SCR-WP-02..08 | §3.2, §4.10, SM-02 | §8 |
| CAT-01..07 | §5 | SCR-MP-05/06/11, SCR-WP-09..14 | §3.4, §4.11 | §8 |
| IMG-01..03 | §6 | SCR-MP-07, SCR-WP-13 | §3.5, §4.12 | §2 (upload scan) |
| REV-01..03 | §7 | SCR-MC-09/10, SCR-WP-15 | §3.6, §4.13, SM-08 | §8 |
| RPT-01..02 | §8 | SCR-MC-11, SCR-WP-16, §10 | §3.6, §4.13, §4.15 | §8 |
| ENG-01..04 | §9 | SCR-MC-03/13/14 | §3.7, §4.9, API-21.6/21.7 | §4 |
| NOT-01..02 | §10 | SCR-MC-19, SCR-WP-20 | §3.8, §4.14 | §6 |
| ANA-01..02 | §11 | SCR-WP-17, §3 | §3.9, §4.14 | §4 |
| ENT-01..02 | §12 | SCR-WP-21 | §3.10 | §11 |
| OPS-01 | §13 | §10 | §3.11, §4.15, §1.6 | §5 |

### 6.3 Journeys

| Journey | Coverage |
|---|---|
| J01–J10 (V1) | 01 §14 (step-by-step); 02 screens per step; 03 APIs/events; 05 §8 E2E tests |
| V2 J1 Premium purchase/use | 04 §4–§5, §17; 02 SCR-WP-22..25 |
| V2 J2 Postpaid | 04 §7 |
| V2 J3 Refund | 04 §8 |
| V2 J4 Promotional expiry | 04 §5.5; 02 |
| V2 J5 Account closure | 04 §9.2; 02 SCR-WP-26 |
| V2 J6 Unmanaged reclaim | 04 §10–11.1 |
| V2 J7 Support exception transfer | 04 §11.3; 02 SCR-WP-19 |
| V2 J8 Subscribe to monthly plan | 04 §18.4 |
| V2 J9 Redeem provider coupon | 04 §19.4 |

### 6.4 V2 requirements

| IDs | 04 | 03 | 02 |
|---|---|---|---|
| V2-MON-01..03 | §3–§4 | §3.14, §4.16 | SCR-WP-22..25 |
| V2-WAL-01..04 | §5 | §3.14 | SCR-WP-22..25 |
| V2-BIL-01..03 | §7 | §3.14 | SCR-WP-22..25 |
| V2-REF-01..03 | §8 | §3.14 | §9.5 |
| V2-LIF-01..04 | §9–§11.1 | §3.14 | §9.4, SCR-WP-26 |
| V2-OWN-01..04 | §11.2–11.4 | §3.14, §6 | §9.3, SCR-WP-19 |
| V2-AUD-01 | §12 | §3.11 | — |
| V2-SUB-01..07 (D039 monthly plan) | §18 | §3.10, §3.14, §4.16 API-V2-23..26 | screens to be added (Billing → Plans) |
| V2-CPN-01..10 (D040 provider coupons) | §19 | §3.14, §4.16 API-V2-27..30 | screens to be added (Billing → coupon; Admin → Coupons) |

### 6.5 NFRs, architecture assumptions, entities, endpoints, events

| Source | Coverage |
|---|---|
| NFR-01..14 | 05 §1 (each NFR expanded with measurement method), §5–§7, §11; 02 §11 (NFR-11); 03 §1.10 |
| A-01..A-14 (architecture assumptions) | 03 §1–§3 (inline "Build default" notes); 01 §16; 05 |
| Entities | 03 §3.1–§3.14 (authoritative DDL per module schema) |
| Endpoints | 03 §4 (API-xx.y); V2 summary 04 §15, which must match 03 §4.16 |
| Domain events | 03 §5 event catalog; outbox 03 §1.5 |
| State machines | 03 §6 (SM-xx, authoritative); 01 §4.3, §5.7; 02 §9; 04 §4.1, §8.1, §11.2 |
| Edge cases | 01 module sections; 04 §16; 02 §1.4 standard states |

## 7. Consolidated open-decision register (Build defaults, provisional)

None of the values below is confirmed. Each one must be configurable and revisited when its owning decision is closed.

| Open item | Topic | Build default (provisional) | Where defined |
|---|---|---|---|
| OD-01 | Brand, domain, legal entity | Working name "itsNearby" | 01 §16 |
| OD-02 / A-11 | Priority neighborhoods, city boundary | Bengaluru boundary polygon plus buffer; city centre is the default origin; admin-managed localities | 01 §2, §16 |
| OD-03 | Initial taxonomy | Admin-seeded categories. Priority clusters: home services, electrical/hardware, appliance repair, everyday retail | 01 §4.8; 05 §9 |
| OD-04 / A-03 | Maps/Places vendor, caching | Third-party results ≤40% and ≤20 per query, always labelled unverified; cache TTL follows provenance; adapter plus local fake | 01 §3; 03 §1.7 |
| OD-05 / A-04 | OTP/push/SMS/WhatsApp vendors, DLT | Decided by DEC-061: WhatsApp Business API for OTP, alerts and marketing at launch (provider Interakt or Gupshup, to choose); SMS and DLT deferred. OTP is 6 digits, 5-minute TTL, 5 attempts, 3 resends per 15 min, 30 s between resends. Provider channel order: in-app/push, then WhatsApp, then SMS (SMS only when built) | 01 §1.2; 03 DB-01.1; 02 SCR-MC-18 |
| OD-06 / A-05 | Hosting, sizing, budget, rate limits | Rate limits per 03 §4.3; India cloud region | 03 §1.9, §4.3 |
| OD-07 | Freshness windows, alert TTL | Freshness windows per 01 §5.4 (DEC-072: stock 1 day, price 7 days); live status 1, 2, 4, 8, 12 or 24 h, default 4 h, max 24 h (DEC-072); alerts: 30-day TTL, max 20 active, radius 1–20 km | 01 §5.4, ENG-03; 03 §4.9 |
| OD-08 / A-09 | Ranking rubric, fallback, sponsored policy | Weights per 01 §3.6; MIN_COUNT 10, MIN_EXACT 3, MIN_REL 0.5. Sponsored slot disabled (`billing.sponsored` OFF) | 01 §3.4–3.6; 04 §3.2 |
| OD-09 / A-02 | Verification evidence, SLAs, staffing | Evidence rule per 01 §4.3; 3-business-day review SLA | 01 §4.3 |
| OD-10 / A-07 | AI vendor and quotas | 100 AI operations per business per month (free tier); AI is optional and the provider must accept suggestions | 01 §6 |
| OD-11 / A-10 | Retention, privacy | Account deletion within 30 days; a claim's evidence and words kept 1 year after a rejected decision or 3 years after an approved one (DEC-099); audit 3 years; V2 financial records 8 years | 01 §16; 05 §4; 04 V2-OI-08 |
| OD-12 / A-12 | Tier entitlement matrix | Free-tier limits per 01 §12; tier never affects ranking | 01 §12; 03 §3.10 |
| OD-13 | Stack ratification, offline, push opt-in | Stack as in 03 §1.1; offline cache of the last 20 profiles plus saved items; push permission requested in context; Western Arabic numerals | 02 §2, §5 |
| OD-14 | NFR measurement windows, launch gates | Per 05 §1 and §11 | 05 |
| A-06 | Item identity, import overwrite | Match by `sku`, otherwise name+brand+model; import applies valid rows by default | 01 §5.6–5.7 |
| A-13 | File/row limits | Import file 10 MB / 5,000 rows (DEC-072); image 10 MB | 01 §5.6, §6 |
| A-01, A-08, A-14 | Architecture assumptions | As stated inline in 03 (modular monolith, adapters, PostGIS search) | 03 |
| V2-OI-01 | Credit vs INR | 1 credit = ₹1.00, versioned per price | 04 §2 |
| V2-OI-02 | Billable catalog, allowances, caps | Seed catalog 04 §3.2; 30-day notice before a price increase; no default spend cap | 04 §2–3 |
| V2-OI-03 | Top-up amounts, gateway, chargebacks | ₹500/1,000/2,500/5,000; custom amount ₹100–50,000; `IPaymentGateway` adapter; chargebacks handled manually | 04 §2, §6 |
| V2-OI-04 | Postpaid criteria | Manual admin approval; limit ₹25,000/month; net-15 terms; 7-day grace | 04 §7 |
| V2-OI-05 | Refund windows | Duplicate purchase within 30 days; 10-business-day SLA; unused purchased credits refundable before closure completes | 04 §8 |
| V2-OI-06 | Promotional credit reminders, in-flight reservations | Reminders at T-7d and T-1d; no grace period; in-flight reservations honoured | 04 §5.5 |
| V2-OI-07 | Transfer approval timeout, re-authentication, exception evidence | 7-day approval window; step-up requires a fresh OTP within 5 min; 2-person review of exceptions | 04 §11; 03 §3.14; 01 §4.9 |
| V2-OI-08 | V2 retention | See OD-11 | 05 §4 |
| V2-OI-09 | Support SLAs | First response within 2 business days; decision within 15 business days | 04 §11.3 |
| LEG-05 | Legal review items | k-anonymity k = 10; retention periods per 05 §4; grievance ack 24 h / resolve 7 days (BUG-097); under-18s guest-only (no parental-consent flow yet) | 05 §4.1 |
| Legal/GST/stored value | Wallet classification | **Launch blocker:** `wallet.live_payments` stays OFF until sign-off | 04 §2, §15 |

## 8. Change log and known gaps

**Changes made during the integration pass:**
- **01 ID-01.1:** the unauthenticated click endpoint `POST /v1/engagement/events` was renamed to the authoritative `POST /v1/events/contact-click` and `POST /v1/analytics/events` (03 API-21.6/21.7).
- **01 AC-ID-03.a:** `PATCH /v1/branches/{B}/hours` was corrected to `PUT /v1/provider/branches/{B}/hours` (03 API-40.10).
- **03:** V2 open-item IDs were renamed from `V2-OPEN-xx` to `V2-OI-xx` so they match 04 (same numbering).
- **03:** the step-up grant TTL was aligned from 10 min to **5 min**, matching 01 and 04.
- **03 API-30.8:** the alert `radiusKm` range was aligned from 1–50 to **1–20 km**, matching 01 ENG-03 (OD-07).
- **README §2:** enum casing is now documented. 03 uses UPPER_SNAKE as the authority; 02 and 04 PascalCase names map to it.

**Known gaps and watch items:**
- The provisional values in §7 need product, legal or ops owners before launch. Real-money V2 is blocked on legal/GST review.
- 04 §15's V2 API list is marked "proposed, not locked". If it drifts, 03 §4.16 is the source of truth.
- The relevance evaluation set (NFR-05, ≥90%) and its graded rubric (OD-08) must be curated. 05 §9 gives only the seed corpus approach.
- Vendor choices (maps, OTP, messaging, AI, payment gateway) are hidden behind adapters with local fakes. Contracts and template approvals (DLT, WhatsApp) are still outstanding.
