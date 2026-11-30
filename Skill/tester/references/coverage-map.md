# Coverage map (living)

**Last synced:** 2026-11-30 (requirement trace added: `scripts/requirements_trace.py`, `requirements-inventory.md`; rows for ARC-08.3, ADR-03, ADR-11).
**Rule:** every built behaviour has a row. Developers add or modify rows in the same PR as the feature. Testers sync at the start of each session.

**Build status:** `NOT_BUILT` · `PARTIAL` · `BUILT` · `FLAGGED_OFF`
**Test status:** `NONE` · `MANUAL_PASS` · `AUTO_PASS` · `FAIL` · `RETEST`

## A. Built today (base project)

| ID | Behaviour | Release | Build | Test | Automation | Notes |
|---|---|---|---|---|---|---|
| ARC-08.3 | CI pipeline: format/lint → unit → integration (Testcontainers PostGIS) → architecture tests → local-stack smoke → perf smoke gate; web lint/typecheck/unit/build/e2e; mobile analyze/test/APK/emulator; 100 % coverage gates; actions pinned to SHAs, least privilege | R0 | PARTIAL | AUTO_PASS | `.github/workflows/ci.yml` (green on every PR and on main) | Built in ST-001/003/004/005/006. Not yet: OpenAPI diff, SAST/dependency scan, migration compatibility, image build, staging deploy (ST-084) |
| ADR-03 | Fixed stack builds and runs: .NET 10 API + worker, Next.js 15 web, Flutter app (Android), Postgres 16 + PostGIS, SQL migrations + Dapper (DEC-004) | R0 | BUILT | AUTO_PASS | CI jobs backend, web, mobile, migrations | ST-001/004/005 |
| ADR-11 | Local development prerequisites: Docker Desktop stack, .NET 10 SDK, Node/pnpm, Flutter, Playwright browsers | R0 | BUILT | AUTO_PASS | `infra/scripts/local-stack-smoke.sh`, README §10 | ST-002; Playwright installed locally 2026-11-30 |
| ARC-09.3 | `/health/live` returns live; `/health/ready` returns ready with migration count, 503 when DB down | R0 | BUILT | AUTO_PASS | `ApiTests/PipelineTests`, `IntegrationTests/ApiDatabaseTests`, `infra/scripts/local-stack-smoke.sh` | Smoke script checks it in the real compose stack, incl. 503 with DB stopped and recovery (ST-002) Health endpoints are never rate-limited (BUG-003 fixed); public access is blocked at the edge in ST-084 |
| API-20.6 | `GET /v1/categories?lang=en|kn` returns active root categories (and children via `parentId`) | R0 | BUILT | AUTO_PASS | `IntegrationTests/ApiDatabaseTests` | Seeded 4 roots + 5 children |
| API-20.7 | `GET /v1/localities?q=` matches EN, KN, aliases and typos (trigram); ≤ 20 results | R0 | BUILT | AUTO_PASS | `IntegrationTests/ApiDatabaseTests` | Manual: try `kora`, `kormangala`, `ಜಯನಗರ` |
| ARC-03.1 | `X-Correlation-Id` echoed; generated when absent; kept on 500 responses | R0 | BUILT | AUTO_PASS | `UnitTests/WebInfrastructureTests`, `ApiTests/PipelineTests` | Fixed in ST-001: was lost on 500s |
| 03 §4.2 | Unhandled errors return problem+json `internal_error` with correlationId, no details outside Development | R0 | BUILT | AUTO_PASS | `UnitTests/WebInfrastructureTests`, `ApiTests/PipelineTests` | |
| 03 §4.3, ID-01.2 | Guest rate limit → `429 rate_limited` + `Retry-After`; limits from config, invalid config stops startup | R0 | PARTIAL | AUTO_PASS | `ApiTests/PipelineTests` | In-memory per IP; Valkey and trusted proxies before staging |
| API-01.7 | `/v2/*` returns `404 feature_disabled` while `v2_billing` is OFF | R4 | FLAGGED_OFF | AUTO_PASS | `ApiTests/PipelineTests` | |
| 03 §1.4 | Every endpoint needs a signed-in user unless it allows guests; unknown paths are 404 problem+json; local-dev secrets refuse to start outside Development | R0 | BUILT | AUTO_PASS | `ApiTests/PipelineTests`, `IntegrationTests/AuthSessionTests` | ST-010 |
| ARC-06.3 | Fake adapters refuse to start in Production | R0 | BUILT | AUTO_PASS | `UnitTests/AdapterTests`, `ApiTests/PipelineTests` | |
| — | Dev OTP inbox `/dev/otp-inbox` only in Development | R0 | BUILT | AUTO_PASS | `ApiTests/PipelineTests` | 404 in staging/prod |
| ARC-02.1 | Module boundary + search ⟂ entitlements/billing architecture tests | R0 | BUILT | AUTO_PASS | `backend/tests/ItsNearby.ArchitectureTests` | |
| SRCH-05.1, LOC-05.1, SRCH-04.1 | Search contract shape: no price/stock/model, no coordinates/address, no plan/payment input | R0 | PARTIAL | AUTO_PASS | `ArchitectureTests/SearchContractTests` | Contract only; search itself is ST-032 |
| ARC-08.4 | Migrations apply once, in order, idempotently; required extensions present; types they create (citext, …) are readable through the data source that migrated, with no restart | R0 | BUILT | AUTO_PASS | `IntegrationTests/MigrationTests` (incl. `Types_created_by_migrations_are_readable_through_the_same_data_source`), `infra/scripts/local-stack-smoke.sh` (API-20.6/20.7 checks) | BUG-002 fixed: categories returned 500 after a fresh migrate until restart |
| Perf harness (ST-003; feeds the NFR evidence in section E) | Perf runs are recorded (`perf/history/<scenario>/<date>_<sha>.json`) and gated: fail on p95 over the NFR target, > 10 % worse than the median of the last 5 comparable runs, or error rate > 1 %; warn 5–10 % or > 0.5 % errors; TRENDS.md row per run, newest first; `-dirty` sha for uncommitted code | R0 | BUILT | AUTO_PASS | `perf/test/*.test.mjs` (`npm run test:coverage`), CI job `perf` | Manual: `bash perf/run.sh localities categories` |
| ARC-08.1 | Local stack: `docker compose --profile app up` from an empty DB starts postgres, valkey, object storage (SeaweedFS, ADR-15), mailpit, API and worker; API migrates on start without crash-restart; worker survives a DB outage; storage S3 round trip, unsigned → 403 | R0 | BUILT | AUTO_PASS | `infra/scripts/local-stack-smoke.sh` (CI job `local-stack`) | Manual: `bash infra/scripts/local-stack-smoke.sh` |
| ARC-04.1, 04.3–04.5 | Outbox: write in caller's transaction; dispatch once per consumer; failed handler retried with backoff; succeeded handlers not repeated; handler timeout = failed attempt; dead letter after 10; worker survives DB outage | R0 | BUILT | AUTO_PASS | `IntegrationTests/OutboxDispatcherTests` | Fixed in ST-001 review: failed events were silently dropped |
| ARC-07.1 | Web `/` redirects to `/en` (or `/kn` by Accept-Language); `/kn` renders Kannada with `<html lang="kn">`; unsupported locale 404 | R0 | PARTIAL | AUTO_PASS | `web/src/**/*.test.{ts,tsx}` (incl. `src/app/no-root-layout.test.ts`), `web/e2e/home.spec.ts` | Home + search shell only; BUG-001 fixed |
| ARC-07.7 | Mobile starts in Customer mode; Provider switch hidden and blocked without a provider role; switch back to customer | R0 | PARTIAL | AUTO_PASS | `mobile/test/**`, `mobile/integration_test/app_smoke_test.dart` (CI `mobile-device`, ATD API 30) | EN + KN rendering tested; categories load, empty, error + pull-to-refresh. On-device smoke passes since run 46236707691 |

## B. Journeys (V1)

Each journey row expands into test cases for every step and every exception (from `ReqSec/01 §14`).

| Journey | Steps to cover | Exceptions to cover | Release | Build | Test |
|---|---|---|---|---|---|
| J01 Guest discovers exact product | Home without login → location (GPS / manual / saved) → suggestions → exact offers first → branch profile freshness/hours → tap Call / Directions → OTP sign-in (ADR-12) → dialer/maps opens, click logged | No precise match (no fabricated price); permission denied → manual + city-centre banner; third-party outage → first-party + notice; stale stock excluded from in-stock filter; radius expansion banner + chip | R0 | NOT_BUILT | NONE |
| J02 Customer discovers service in Kannada | KN UI → KN-script or transliterated query → location from query overrides device → alias → category → service-area + storefront results → "Serves your area" → Call | Transliteration ambiguity → did-you-mean; low-confidence location not applied silently; **no private address anywhere**; no providers → widen / potential sellers | R0 | NOT_BUILT | NONE |
| J03 Provider claims existing listing | OTP → find → Claim (UNCLAIMED) → branches → evidence (+ listing-phone OTP) → SUBMITTED (drafts private) → IN_REVIEW → APPROVED → Owner role + badge | Duplicate claims → CONFLICT_REVIEW; already VERIFIED → transfer path; hijack signals → hold; INFO_REQUESTED; rejection → appeal | R0 | NOT_BUILT | NONE |
| J04 Provider creates multi-branch business | OTP → duplicate check → draft → branch 1 (type, address/coverage, phones, hours) → branches 2..n → verification → invite staff → publish | Service-area privacy; invalid coordinates (outside boundary, 0,0); staff privilege escalation → 403; suspended business blocks writes except appeal; duplicate branch | R0 (staff R1) | NOT_BUILT | NONE |
| J05 Retailer imports catalog | Template → signed upload → scan/parse status → map categories → preview → confirm (idempotent) → background commit → result notification → freshness prompts | Oversize file/rows (5 MB / 5,000 rows); formulas as text; row errors; `DUPLICATE_IN_FILE`; resume after partial failure; retry idempotent; preview expired | R2 | NOT_BUILT | NONE |
| J06 Service professional publishes offering | Template → STARTING_AT ₹199 or QUOTE → coverage + service/emergency hours → photo with rights attestation → optional AI → accept/reject → publish | AI misclassification rejected; QUOTE shows "Price on request"; coverage outside Bengaluru trimmed/rejected; stale live status expires | R0 (AI R2) | NOT_BUILT | NONE |
| J07 Customer reviews and reports | OTP → review (stars, text, photos, dimensions) → published/pending → edit revision; report flow (guest allowed) → triage → provider notified anonymised → resolution | Review bombing hold; provider self-review blocked (`self_review_forbidden`); abusive photo; guest report rate limit (5/day); appeals | R0 basic (moderation R1) | NOT_BUILT | NONE |
| J08 Saved alert fires | Notify-me → area/radius (1–20 km) → consent → ACTIVE → stock IN_STOCK → match → push/in-app → open listing | Stock stale at processing → no send; notifications off → in-app only; dedup; unsubscribed suppressed; expired alert (30 d) → renewal prompt; max 20 active | R3 | NOT_BUILT | NONE |
| J09 Provider notification and analytics | Channel preferences + consent → event notifications → analytics per branch/range | Gateway failure → retry/fallback, in-app retained; WhatsApp template unapproved → SMS; dedup; k-anonymity suppression of low samples | R2/R3 | NOT_BUILT | NONE |
| J10 Admin resolves verification dispute | Case view (evidence, history, conflicts, audit) → evidence access logged → request info / approve / deny with reason → applicant notified → appeal to another reviewer | CONFLICT_REVIEW four-eyes; moderator cannot decide own-related case; unauthorized access → 403 + audit | R0 | NOT_BUILT | NONE |

## C. V2 journeys (flag-gated, `ReqSec/04`)

| Journey | Release | Build | Test |
|---|---|---|---|
| V2 J1 Premium purchase and use (quote → reserve → settle/release) | R4 | NOT_BUILT | NONE |
| V2 J2 Postpaid approval, invoice, overdue, grace | R4 | NOT_BUILT | NONE |
| V2 J3 Refund (duplicate purchase, SLA) | R4 | NOT_BUILT | NONE |
| V2 J4 Promotional credit expiry (T-7d, T-1d reminders) | R4 | NOT_BUILT | NONE |
| V2 J5 Account closure ≠ business closure | R4 | NOT_BUILT | NONE |
| V2 J6 Unmanaged listing reclaim | R4 | NOT_BUILT | NONE |
| V2 J7 Support exception ownership transfer (2-person review) | R4 | NOT_BUILT | NONE |
| V2 J8 Monthly plan: subscribe, renew (mandate/manual), PAST_DUE grace, cancel at period end, resume, graceful downgrade to FREE (04 §18) | R4 | NOT_BUILT | NONE |
| V2 J9 Provider coupon: campaign + second approver, batch generate, export once, preview/redeem, concurrency, brute-force 429, revoke (04 §19) | R4 | NOT_BUILT | NONE |
| Plan/coupon never change ranking or show a customer-visible badge (V2-SUB-07, V2-CPN-10) | R4 | NOT_BUILT | NONE |
| Coupon plaintext never stored or logged (V2-CPN-04) | R4 | NOT_BUILT | NONE |

## D. Module features (add rows as they are built)

| Area | IDs | Key behaviours to test | Release | Build | Test |
|---|---|---|---|---|---|
| Step-up OTP | API-10.6, 01 §1.3, T-02 | Signed-in user requests a STEP_UP code for their own phone only (guest 401, other phone 403, logged-out session 401); `POST /v1/auth/step-up` checks it with the sign-in rules (one use, 5 wrong → 429, expiry, same message); LOGIN and STEP_UP codes not interchangeable; another user's challenge fails like a wrong code without spending an attempt; grant is opaque, single-use, bound to session and purpose, 5 min; it dies with its session (logout) and once its user is no longer active; spent only inside an open transaction (`IStepUpGrants`, throws otherwise) | R0 | BUILT | AUTO_PASS | `IntegrationTests/AuthStepUpTests`, `UnitTests/IdentityTests` | First consumer (403 `step_up_required`): ST-011 deletion requests |
| OTP login & sessions | ID-01, ID-02, ID-02.1..02.5, ID-X1, 01 §1.2, DB-01.1, DB-01.2, API-10.1–10.5 | Challenge (+91 mobiles only, LOGIN), 6-digit code stored only as a keyed hash, 5 min TTL; resend after 30 s, max 3, new code each time, allowed from SEND_FAILED; **sends** (challenge + resends) limited 5/phone/hour, 10/phone/day, 20/IP/hour, 10/device/hour; 3 locked challenges in 24 h block the phone 1 h; 2 failed sends in a row pause the phone 15 min with 503 + Retry-After (DEC-005); verify 10/min per IP; all 429s carry `Retry-After`; failed or timed-out send (5 s) → 503 and still counted; verify: one use (replay → `otp_already_used`, concurrent verifies sign in once), 5 wrong codes lock (→ 429), expiry, unknown challenge looks like a wrong code; suspended users → 403; first sign-in emits UserRegistered (no phone); 15-min JWT access + rotating refresh (30 d sliding, 90 d absolute); reuse of a rotated refresh revokes the family; logout this device / all devices; masked phone and hashed IP only; per-IP limits use the client IP only from trusted proxies | R0 | BUILT | AUTO_PASS | `UnitTests/IdentityTests`, `UnitTests/NetworkAndJsonTests`, `IntegrationTests/AuthChallengeTests`, `AuthVerifyTests`, `AuthSessionTests`, `AuthAbuseTests` | Web/Android sign-in screens are ST-013/ST-014; manual: `/dev/otp-inbox` in Development |
| Roles & invitations | ID-03..04, API-04.1 | Scoped permissions; cannot grant what you don't hold; invitation TTL 7 d | R0 / R1 | NOT_BUILT | NONE |
| Account deletion/export | ID-05 | Step-up required; sole-owner blocker; anonymisation keeps reviews as "Former user" | R0 | NOT_BUILT | NONE |
| Location sources & precedence | LOC-01.1..01.9 | Permission only on tap; one-shot fix; denied → manual; IP approximate area (web only, not stored); last-used reopened with no GPS read; 24 h "may have changed"; precedence query > session > last-used > default saved > IP > city centre; chip names its source | R0 | NOT_BUILT | NONE |
| No in-app map | ADR-13, ADR-13.1 | No map, pin, "Pick on map" or "Search this area" on any client; `/v1/search/map` returns 404; Back from a profile restores list state; storefront cards show distance; Directions opens the external maps app; provider onboarding: "I'm at my shop now" GPS sets the point, typed address geocodes when not at shop, > 300 m mismatch flagged for moderator review | R0 | NOT_BUILT | NONE |
| Shop location without Google | ADR-13.1, ADR-13.3, API-40.6a | GPS "I'm at my shop now" saves `OWNER_GPS` + accuracy; accuracy > 100 m → retry prompt; address fallback geocodes via Photon/OSM (`GEOCODED_ADDRESS`) and creates a "Confirm your shop location" task; geocoded branches show "~" distances; GPS > 300 m from address → review flag; > 3 changes/30 d → review; 3 "Wrong location" reports → reconfirm request; **no Google API call or map anywhere** (network inspection) | R0 | NOT_BUILT | NONE |
| Service-pro coverage | 07 SQ-8, SQ-9, LOC-05 | Pro with several localities appears when origin is inside **any** of them, not outside; locality without boundary rejected (`422 locality_boundary_missing`); equal pros: local (≤ 50 km²) ranks above city-wide; city-wide pro with much better trust/rating still ranks above poor local pro; never a distance or pin | R0 | NOT_BUILT | NONE |
| Query fillers & compounds | 01 §3.2 5a/5b | "silk saree near by" = "silk saree" at current origin; "plumber near me"/"ಹತ್ತಿರ"/"hatra" never become keywords; "tooth brush" and "toothbrush" return identical results; admin can add new FILLER/COMPOUND rows | R0 | NOT_BUILT | NONE |
| Taxonomy & category rules | 08 §1–§5 | Admin adds a cluster/category without deploy; blocked categories can't be created or proposed; doctors need reg. no., RERA for agents, FSSAI for home food, trade licence for spa; lawyers show no price/rating/reviews; pharmacy shows no Rx prices/stock; RTO agents carry "Not a government office"; individual domestic help not listable at R0 (agencies only); free-text price unit shows "₹1,500 / month"; class batches shown, no booking; no online-only providers | R0 | NOT_BUILT | NONE |
| Infinite scroll & depth caps | SRCH-X3, SRCH-X4 | 20 per page, prefetch ~5 cards early, no duplicates/skips across pages, Back restores position; end of radius → "Widen search to {next} km"; guest stops at 200 with "Sign in to see more results" (`401 sign_in_required`) and continues after sign-in; signed-in stops at 1,000 | R0 | NOT_BUILT | NONE |
| Legal compliance | 05 LEG-01..05 | Grievance form (guest + signed-in) returns ticket; ack/resolve SLA timers and breach alerts; Grievance Officer shown in Settings → Legal and web; sign-up blocked without "I am 18 or older" (user stays guest); Terms/Privacy versions shown, re-consent on change; breach runbook tabletop recorded | R0 | NOT_BUILT | NONE |
| Search | SRCH-01..08 | Tiers, EN/KN/translit, typos, location in query, filters, sort, cursor, map clusters, searchStateId | R0 | NOT_BUILT | NONE |
| Profiles | API-21.x | Open now, special hours, live status expiry (2 h), permanently-closed banner, suspended → 404, offers preview | R0 | NOT_BUILT | NONE |
| Catalog & freshness | CAT-01..07 | Price types, stock confirm, FRESH/AGING/STALE/EXPIRED transitions, reminders | R0 | NOT_BUILT | NONE |
| Media | IMG-01..03 | Size/MIME limits (10 MB), malware (`eicar`) rejection, variants, AI optional | R2 | NOT_BUILT | NONE |
| Reviews & reports | REV, RPT | One review per user per branch (`review_exists`), replies, ratings never merged | R0 / R1 | NOT_BUILT | NONE |
| Engagement | ENG-01..04 | Saved/favourites, recents, guest merge on login, contact-click events | R0 | NOT_BUILT | NONE |
| Notifications | NOT-01..02 | Channel order, preferences, consent, delivery status | R3 | NOT_BUILT | NONE |
| Admin & audit | OPS-01 | Verification queue, taxonomy console, append-only audit (UPDATE/DELETE rejected) | R0 | NOT_BUILT | NONE |

## E. NFR evidence (per release)

| NFR | Evidence source | Last result | Date |
|---|---|---|---|
| NFR-01 search p95 ≤ 500 ms | `perf/history/search/` | — | — |
| NFR-02 API p95 ≤ 300 ms | `perf/history/` (TRENDS.md) | localities p95 8.6 ms, categories p95 9.4 ms (smoke @ local, 9 categories / 7 localities; not representative until the ST-034 dataset) | 2026-11-29 |
| NFR-04 cold start ≤ 3 s | mobile perf run | — | — |
| NFR-05 relevance ≥ 90 % | relevance corpus run | — | — |
| NFR-11 WCAG 2.1 AA + Kannada | accessibility audit | — | — |
