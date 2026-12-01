# itsNearby delivery backlog

This is the single place to see **what is done and what is pending**. Stories are worked **in the order listed**, one branch per story (`st-<nnn>-<slug>`), merged into `main` when the Definition of Done is met.

- **Updated by:** the developer, when a story starts, moves to review or is done; the tester, when verification is done.
- **Bugs:** tracked in [bugs.md](bugs.md). A story with an open S1/S2 bug cannot be `DONE`.
- **Launch:** gated separately by [../launch-readiness.md](../launch-readiness.md).

Last updated: 2026-11-29

## Progress summary

| Release | Target | Stories | Done | In progress | Pending |
|---|---|---|---|---|---|
| R0 MVP (web + Android) | 2027-01-01 | 46 | 7 | 1 (in review) | 38 |
| R1 | Jan 2027 | 7 | 0 | 0 | 7 |
| R2 | Feb 2027 | 5 | 0 | 0 | 5 |
| R3 | Mar 2027 | 5 | 0 | 0 | 5 |
| R4 (V2, flagged) | Q2 2027 | 8 | 0 | 0 | 8 |

**Status values:** `TODO` → `IN_PROGRESS` → `IN_REVIEW` (architect review + CI) → `IN_TEST` (tester) → `DONE`. `BLOCKED` needs a reason in Notes.

## Definition of Done (every story)

1. **Acceptance criteria:** every acceptance criterion in the referenced requirement IDs has an automated test that cites the ID.
2. **Coverage, 100 %:** line **and** branch coverage on all code in the story (backend: coverlet; web: Vitest v8; Flutter: `flutter test --coverage`).
   - CI fails below 100 %.
   - Exclusions are allowed only in `coverage-exclusions.md`, each with a reason, and the architect approves them.
   - Allowed exclusion types: generated code, thin host bootstrap and migration SQL. Migration SQL is still exercised by integration tests.
3. **Performance:** no p95 regression > 10 % against the rolling median, and no NFR breach (`perf/history`). Required for anything that touches search, profile or hot paths.
4. **Quality gates:** formatters, analyzers and the architecture tests pass. The architect review (pre-commit hook) has no BLOCKER.
5. **Localisation:** EN + KN strings and accessibility labels.
6. **Tester coverage map:** rows added or updated in `Skill/tester/references/coverage-map.md`.
7. **Verification:** the tester has verified the story (status `IN_TEST` → `DONE`), and none of its bugs are open at S1/S2.

## R0 MVP backlog (in build order)

### Epic 0: Foundation

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-001 | Backend compiles on .NET 10. Unit and architecture tests pass. Coverage tooling with the 100 % gate | ARC-08.3, ADR-03 | DONE | st-001-backend-build, PR #1 | 101 tests pass in CI (35 unit, 18 API, 21 architecture, 27 integration on PostGIS). Coverage **100 %**: 372/372 lines, 62/62 branches **Tester 2026-11-29: DONE. 222 backend tests pass locally and in CI on main; coverage gate 100 %.** | Fixed: vulnerable Microsoft.OpenApi 2.0.0 (patch 10.0.15); correlation id lost on 500s; rate limits moved to config. Docker blocked locally (WSL2) |
| ST-002 | Local stack: `docker compose up`; migrations 0001–0006 apply cleanly; `/health/live` and `/health/ready` | ARC-09.3, ADR-11 | DONE | st-002-local-stack, PR #4 (merged) | `infra/scripts/local-stack-smoke.sh`, 13 checks, pass locally and run in CI job `local-stack`: cold start with no API crash-restart → 6 migrations applied once; live 200; ready 200, 503 with DB down (API stays up), recovers; worker survives; object storage healthy, S3 round trip, unsigned → 403 **Tester 2026-11-29: DONE. Fresh compose stack on main 23cbd54: ready with 8 migrations, guest endpoints, storage; CI smoke green. BUG-003 and BUG-004 (S3) open, not blocking.** | Fixed: Postgres healthcheck passed before TCP was open on first start (API crashed migrating); GSS probe log noise. MinIO image no longer published: replaced by SeaweedFS 4.53 (ADR-15), checked in the smoke test (S3 round trip, unsigned → 403) |
| ST-003 | Integration test harness (Testcontainers PostGIS) and k6 perf harness with history and compare script | ARC-08.3 (integration and perf test stages), 05 §3, developer perf reference | DONE | st-003-perf-harness, PR #6 (merged) | Perf: `perf/` with k6 2.4.0 (Docker image, nothing installed) scenarios `localities` and `categories`, run records in `perf/history`, gate `perf/lib/gate.mjs` (NFR target, > 10 % vs median of last 5 comparable runs, error rate > 1 %), `TRENDS.md`; 43 `node:test` specs, coverage **100 %** lines/branches/functions; CI job `perf`. Testcontainers PostGIS harness: delivered in ST-001 (`IntegrationTests` on `postgis/postgis:16-3.4`: 27 tests in ST-001, 28 with the BUG-002 regression test) **Tester 2026-11-29: DONE. 49 harness tests at 100 %; CI perf job green on main; local baseline committed.** | First real run found BUG-002 (categories 500 after a fresh migrate) and a gate gap (100 % errors only warned; now fails). `search`, `suggestions`, `branch_profile` scripts come with ST-032/033/040; 5-lakh dataset and peak/soak profiles with ST-034 |
| ST-004 | Web builds (Next.js), lint, Vitest with coverage gate, Playwright E2E harness | ARC-08.3 | DONE | st-004-web-build, PR #2 | 37 unit/component tests, coverage **100 %** (lines 47/47, branches 20/20, functions 17/17); 6 Playwright E2E × desktop + mobile pass in CI **Tester 2026-11-29: DONE. Lint, typecheck, 37 unit tests (100 %), production build pass locally; 12 Playwright tests green in CI (local browser not installed); BUG-001 closed.** | Next 15.1.6 → 15.5.29 and React 19.0 → 19.3.1 (security); PostCSS advisories fixed by override; BUG-001 fixed |
| ST-005 | Android app builds (Flutter): analyzer, widget tests with coverage gate, integration_test harness | ARC-08.3 | DONE | st-005-mobile-build, PR #3 (merged) | 30 widget/unit tests, coverage **100 %** (lines 91/91, branches 36/36); debug + release APK builds; on-device smoke `integration_test/app_smoke_test.dart` passes on an ATD API-30 emulator in CI (run 46236707691, boot 30 s) **Tester 2026-11-29: DONE. Analyzer clean, 38 tests, coverage 100 % (42/42 branches); emulator smoke green in CI; manifest requests only INTERNET (no background location, D029); EN+KN strings complete.** | Emulator fix: runner disk was full ("Not enough space to create userdata partition"), so the job frees unused toolchains and caps the AVD disk at 4 GB. Follow-up: add ATD API 33 (matrix or nightly) when notifications land (Android 13+ permission rules). Flutter 3.50 `material_ui`/`cupertino_ui` split; Riverpod 3 Notifiers; android/ios projects generated; all UI strings EN+KN via ARB. App id `app.itsnearby.itsnearby` is a placeholder until the domain is final |
| ST-006 | CI green on GitHub Actions for all jobs, with coverage and perf gates; branch protection on `main` | ARC-08.3 | DONE | st-006-ci-hardening, PR #7 (merged) | All 7 jobs green on `main` since PR #3 (backend, migrations, local-stack, perf, web, mobile, mobile-device); 100 % coverage gates in backend, web, mobile and perf; perf gate on NFR targets. All 20 action references pinned to commit SHAs (releases ≥ 14 days old), all on Node 24; `permissions: contents: read`; superseded PR runs cancelled; artifacts kept 14 days; Dependabot (actions, 14-day cooldown, weekly grouped PR); emulator `-verbose` removed **Tester 2026-11-29: DONE. 20/20 action uses pinned to SHAs; read-only permissions; no persisted credentials; retention 14 days; Dependabot 14-day cooldown; main CI green.** | Branch protection not enabled (DEC-001; DEC-002: repo public for now, owner still declines protection). Not done, by choice: AVD snapshot cache (emulator boots in ~30 s, so the saving is small); `paths:` filters for the perf job (public repo: Actions minutes are free) |

### Epic 1: Identity and accounts

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-010 | OTP challenge, resend, verify, refresh rotation, logout. Fake OTP sender. Attempt, resend and IP limits; lockout | ID-01, ID-02, API-10.1–10.5, DB-01.1 | DONE | st-010-otp-auth, PR #8 (merged); st-010-send-failure-pause (DEC-005) | 43 unit + 68 integration (Testcontainers PostGIS, real HTTP) + 3 API tests: send limits incl. resends, phone lockout, verify rate limit, replay, concurrency, brute-force lock, expiry, enumeration, send failure/timeout and recovery, trusted-proxy IP, rotation, family revoke, logout, UserRegistered; backend coverage **100 %** (1012/1012 lines, 216/216 branches); no vulnerable packages **Tester 2026-11-29: DONE. 15 exploratory API cases on the compose container (validation, resend timing, enumeration, sign-in, replay, rotation + family revoke, logout, lockout, verify 10/min, guest endpoints, OpenAPI, UTC Z, no codes/phones in logs) plus the automated suite.** | Migrations 0007 (users, otp_challenges, sessions) and 0008 (`otp_challenges.locked_at`). JWT per ADR-08 (DEC-003). Dapper writes approved (DEC-004). Also in this story: signed-in-by-default authorization with explicit guest endpoints, 404 fallback, trusted proxies (`Network:TrustedProxies`), UTC `Z` timestamps. First-send failure: the user requests a new code; 2 failures in a row pause the phone 15 min (DEC-005). Follow-ups: resilience decorator (retry, breaker, `external_calls_total`) with the real SMS vendor after DLT; verify limiter is per replica until Valkey (ADR-08); a JSON endpoint sent a non-JSON body answers 404, not 415; web refresh cookie (ST-013); step-up (ST-012); daily OTP spend alarm (ADR-07, ops) |
| ST-011 | `/me`, profile, consents (incl. AGE_18_PLUS, policy versions), sessions list/revoke, deletion and export request | ID-02.0, ID-05, ID-05.1, ID-05.3, API-10.7–10.11, API-03.1–03.3, EVT-04 | IN_TEST | st-011-me-consents-sessions, PR #15 (merged) | 26 unit + 56 integration tests (`AccountMeTests` 16, `AccountConsentTests` 16, `AccountSessionTests` 5, `AccountDeletionRequestTests` 14, `IdempotencyFilterTests` 5): every `/v1/me` endpoint re-checks the session (logged-out token 401); profile PATCH changes only the fields sent, display names refuse control, line-break, invisible and blank-looking characters, checked per Unicode scalar and counted in code points (Kannada joiners allowed); consents append-only with version and channel, `missing` lists required consents not granted for the current version, a new Terms version asks for TERMS and AGE_18_PLUS again; sessions listed per refresh family (at most 50, `nextCursor` null), signing out another user's session family is 404; deletion/export needs a step-up grant for its own purpose (403 `step_up_required`), returns the open request when asked again, publishes EVT-04 for deletions only; Idempotency-Key replay, reuse, in-progress, per-user scope and 24 h expiry, and every result shape (204, JSON without status, plain object) stored and replayed; backend coverage **100 %** (1518/1518 lines, 378/378 branches) | Migration 0010 (`identity.consents` append-only, `identity.deletion_requests` + `ux_deletion_open`). Idempotency filter (API-03) in Infrastructure, signed-in only until the first guest Idem endpoint (API-70.7). Bearer tokens without both `sub` and `sid` are refused once (`OnTokenValidated`), so endpoints read the caller with `Callers.Of`. New step-up purpose `DATA_EXPORT`. Policy versions: config `Identity:Privacy` (`draft-2026-11` until legal publishes, launch tracker C5; ST-080). Not in this story: saved locations (ST-072); notification preferences (no story; alerts R3); deletion processing within 30 days and the export file: ST-015 (added from this review); sole-owner blocker with ST-050. Security review 2026-11-30 ([Docs/security/reviews/ST-011-ST-012.md](../security/reviews/ST-011-ST-012.md)): APPROVE WITH CHANGES, no critical/high. Launch blockers: **S-1** consents not enforced server-side → gate chosen (DEC-006, ST-016); **S-2** → ST-015 next (DEC-007). Display-name spoofing (S-3) fixed here. Architect review (APPROVE WITH CHANGES) addressed: session family naming, filter safe for every result shape and clear error for guests, plain user-id scope, audit TODOs (ST-082), bounded session list. Follow-ups: idempotency cleanup job and `expires_at` index (ARC-04.8, worker story); a lease for abandoned IN_PROGRESS keys before the first guest Idem endpoint (API-70.7); security-privacy: a replay is answered before the live-session check (a logged-out access token can read its own stored 202 for the rest of its life: `AccessTokenMinutes`, 15 min by default); an architecture test that refuses an Idem endpoint marked AllowAnonymous until the guest scope exists; an explicit request-body size limit for JSON endpoints (Kestrel default ~30 MB applies today, devops); display names: at most one U+FE0E/FE0F, right after a visible character (low risk). |
| ST-012 | Step-up OTP (5-minute grant) | API-10.6 | IN_TEST | st-012-step-up, PR #12 (merged) | 1 unit + 18 integration tests (`AuthStepUpTests`): code only to the account phone (403 otherwise), live session and active user required to get *and* to spend a grant, LOGIN and STEP_UP codes not interchangeable, another user's challenge fails like a wrong code and costs nothing, 5 wrong codes lock, grant single-use, bound to session and purpose, 5 min, spent only inside an open transaction; backend coverage **100 %** (1156/1156 lines, 264/264 branches) | Migration 0009 (`identity.step_up_grants` + `token_hash`). Shared `OtpCodeChecker` for sign-in and step-up. Other modules spend grants through `IStepUpGrants` (Identity.Contracts) inside their own transaction; the `403 step_up_required` endpoint filter lands with its first consumer, ST-011 deletion requests. Purposes provisional (`StepUpPurposes`). TODO(ST-082): `AUTH_STEPUP` audit event Accepted risk: a logout committing at the same instant as a spend can let that one spend through (session row not locked; 5-min grant). Follow-up before the first consumer outside Identity (Admin API-90.13–15, ownership transfer): a caller accessor in Identity.Contracts (e.g. `ICurrentCaller`) for the session id. Security sign-off (T-02) done 2026-11-30 with ST-011: [Docs/security/reviews/ST-011-ST-012.md](../security/reviews/ST-011-ST-012.md); condition: AUTH_STEPUP audit event with ST-082 |
| ST-015 | Carry out deletion and export requests right away (DEC-008): anonymise the account, export the user's own data as a JSON file downloadable in the app for 7 days; ARC-04.6 job runner in the worker | ID-05.1, ID-05.3, AC-ID-05.a, DB-01.4, ARC-04.6, DEC-008 | IN_REVIEW | st-015-deletion-processing | 2 unit tests + 21 integration tests (`JobRunnerTests` 13, `AccountDeletionProcessingTests` 8) and the consent-gate allowlist (download works before consents): deletion anonymises (phone marker, name removed, ANONYMISED), deletes sessions, grants, exports and idempotent answers, keeps consents, requests and the 24 h sign-in codes (send limits still count them after re-sign-up), cancels other open requests, signs every device out, frees the phone for a new account; a deletion and an export of one user take turns on two workers (both orders); export 409 → 200 JSON (owner only, full phone, no-store) → 404 after 7 days and deleted; job runner lease (known types only), fencing, backoff, dead letters, reclaim, DEAD after a last-attempt reclaim; backend coverage **100 %** (1826/1826 lines, 414/414 branches) | Migration 0011 (`users_phone_e164_check` allows the `anon:` marker only when ANONYMISED; `identity.data_exports`). Worker hosts `JobRunner` and Identity's jobs (`IdentityModule.RegisterJobs`). Export file in Postgres, not object storage (a few KB; revisit with media). Not in this story: sole-owner deletion ID-05.2 (ST-050); other modules' purge and export parts (their stories, EVT-04 consumers need ST-030's event-handler fan-out); job lease renewal and per-queue concurrency; TODO(R0, ST-082) audit events. Launch tracker B4 evidence once tested end to end on staging Architect review REJECT addressed: sign-in codes no longer deleted (SMS-limit reset, T-01; DEC-008 amended), user-row lock so deletion and export can't race, lease and session indexes, reclaim past max attempts → DEAD, log scope, idempotency purge owned by Infrastructure, `Cache-Control: no-store` on `/v1/me`. Follow-ups: ST-017 retention purges; ARC-04.10 metrics and a dead-letter alert before B4 (a DEAD job leaves the request REQUESTED); job/job_attempts retention; decide EVT-04 `AccountClosed` on completion (product owner); the first gated endpoint must refuse non-ACTIVE users (an anonymised user's token still passes the consent gate for its last minutes); a sign-in racing the deletion can get one 500 (retry works); a second request during the deletion job can deadlock (one side retries); when a second module registers jobs, move `RegisterJobs` into `IModule` and cover `Host.Worker` in the architecture tests. Security review 2026-12-01 ([Docs/security/reviews/ST-015.md](../security/reviews/ST-015.md)): APPROVE WITH CHANGES; launch blockers S-1 (ST-017 purge) and S-2 (dead-letter alert) |
| ST-016 | Consent gate: every signed-in endpoint needs TERMS, PRIVACY and AGE_18_PLUS granted for the current version, else 403 `consent_required`; account management exempt per endpoint | ID-02.0, DEC-006 | IN_REVIEW | st-016-consent-gate | 7 integration tests (`ConsentGateTests`): the real policy against the database (none, 18+ declined, all three; a new Terms version shuts it until re-consent), an abandoned request stops the query, guest, 403 `consent_required` problem+json, default and fallback policies both gated, and every endpoint's effective policy (only the 9 account-management endpoints skip the gate) plus the pinned public list; every `Account*` suite still passes without consents; backend coverage **100 %** (1551/1551 lines, 388/388 branches) | DEC-006; security review S-1, **closed 2026-12-01** (Docs/security/reviews/ST-011-ST-012.md). Server half of LEG-02 and LEG-04; their screens and legal texts are ST-013/ST-014/ST-080, so those IDs stay with the legal row. The gate is part of the fallback policy, so new endpoints are gated by default; exemptions are per endpoint (`AllowBeforeConsents`). One indexed consent query per gated request (no cache yet; revisit with signed-in traffic). No gated endpoint exists yet: the first one adds an HTTP 403 test. New error code `consent_required` (ST-086). **Before ST-050:** other modules' role/permission policies must also carry the gate, but `RequiredConsentsRequirement` lives in the Identity module, not Identity.Contracts (ARC-02.1): choose a policy-builder extension in Identity.Contracts or a policy provider that adds it to every policy except account management (the effective-policy test fails until one is in place). Later: one combined live-session + consents check per request, a cache invalidated on consent changes, and problem+json for non-consent 403s |
| ST-017 | Retention purges (ARC-04.8 hourly cleanup on the job runner): sign-in codes after 24 h (attempt counters 30 d), expired step-up grants, sessions 30 d after expiry or revocation, expired idempotency keys, finished jobs and attempts; expired `data_exports` as a safety net; a recurring-job scheduler (single run per window) | ARC-04.8, 05 §4 | TODO | | | From the ST-015 review: OTP challenges are never purged today (05 §4 says 24 h). Needed before launch (B4, legal sign-off). Sessions/idempotency purge cadence per 05 §4 |
| ST-013 | Web sign-in flow (EN/KN), "sign in to call" return-to-action | ADR-12, SCR-WC-* | TODO | | | |
| ST-014 | Android sign-in flow (EN/KN), return-to-action | ADR-12, SCR-MC-* | TODO | | | |

### Epic 2: Taxonomy and location

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-020 | Categories (clusters, aliases, behaviour profiles) and localities APIs, cached | 01 §4.8, 08, API-20.x | TODO | | | Base endpoints exist; to be finished |
| ST-021 | Location resolution: device, manual locality, saved, last-used, IP hint; outside-city handling | LOC-01..01.9, LOC-02 | TODO | | | |
| ST-022 | Location picker on web and Android (no map), 8 home shortcuts | SCR-MC-02, ADR-13, 08 | TODO | | | |

### Epic 3: Search (the core of the product)

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-030 | `search_documents` projection with outbox-driven indexing worker and its schema changes | 07 SD-1..7, ARC-04 | TODO | | | Architect follow-up (ST-001): add per-consumer job fan-out (ARC-04.5) before registering the first handler |
| ST-031 | Query understanding: normalise, Kannada/transliteration, synonyms, filler/compound, location-in-query | 07 SQ-1..9, SRCH-02/03 | TODO | | | |
| ST-032 | `GET /v1/search`: probe-then-rank, radius ladder, ranking weights, coverage specificity, keyset pagination, guest/signed-in depth caps, caches | SRCH-01..08, 07 SR-1..7, 01 §3.6–3.7 | TODO | | | |
| ST-033 | Suggestions as you type, recent searches, "Did you mean", zero-result log with admin report | SRCH-X3/X4, idea 5 | TODO | | | |
| ST-034 | Perf dataset (5 lakh offers), perf baseline and gates; relevance corpus ≥ 90 % | NFR-01, NFR-05, 05 §9 | TODO | | | Follow-ups from ST-003 review: an owner-approved, traceable way to accept a deliberate p95 increase (e.g. `--accept-regression` with a required note; failed runs never join the baseline today); nightly `baseline` job on a stable environment with history kept between runs; Production-like config for staging numbers; dataset band beyond `searchDocuments`; EXPLAIN capture with ST-032 |
| ST-035 | Web results page: list only, lazy loading, filters, sort, notices | SCR-WC-02, SCR-MC-05 | TODO | | | |
| ST-036 | Android results: list, infinite scroll, offline last results | SCR-MC-05, OD-13 | TODO | | | |

### Epic 4: Business profiles and contact

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-040 | Public business and branch profile API: hours, holidays, live status with expiry, freshness labels | PROV-05/06, API-21.x, 01 §5.4 | TODO | | | |
| ST-041 | Contact gating: phone and Directions only when signed in; contact-click events | ADR-12, API-21.0, API-21.6 | TODO | | | |
| ST-042 | Web profile pages, SEO locality and category pages, JSON-LD, sitemap | SCR-WC-*, idea 6 | TODO | | | Architect follow-up (ST-004): `alternates.languages` hreflang for /en and /kn in metadata |
| ST-043 | Android profile, share sheet, Directions deep link | SCR-MC-07, idea 7 | TODO | | | |

### Epic 5: Provider onboarding and verification

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-050 | Create business draft, claim, evidence upload (scan adapter), claim state machine | PROV-01..03, SM-02 | TODO | | | |
| ST-051 | Branch creation: shop location by GPS + address (no map), service areas from localities, privacy | PROV-04, ADR-13.1, LOC-05 | TODO | | | |
| ST-052 | Admin verification queue: evidence view audited, decisions, SLA | OPS-01, 01 §4.3 | TODO | | | |
| ST-053 | Provider dashboard (web): business, branches, hours, live status | SCR-WP-* | TODO | | | |
| ST-054 | Android provider mode: same essentials | SCR-MP-* | TODO | | | |

### Epic 6: Catalog and freshness

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-060 | Offers CRUD: price types and free-text unit, stock, batches info, confirmations, freshness states | CAT-01..06, 01 §5, 08 G-1/G-3 | TODO | | | |
| ST-061 | Offer promotions with expiry | CAT-07 | TODO | | | |
| ST-062 | **One-tap daily "All still correct ✓" confirmation** (in-app for R0) | idea 2, 01 §5.4 | TODO | | | Push version in R3 |
| ST-063 | **Provider impact card:** "N people called you this week" (k ≥ 10 rule) | idea 3, ANA-01 | TODO | | | |
| ST-064 | Category behaviour rules enforced (restricted, directory-only, credentials) | 08 §5 Q1–Q15 | TODO | | | |

### Epic 7: Trust and engagement

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-070 | Reviews: one per branch, moderation states, photos ≤ 3 | REV-01..03 | TODO | | | |
| ST-071 | Reports ("Report wrong info" in one tap), moderation queue | REP-*, OPS-01 | TODO | | | |
| ST-072 | Saved businesses and saved locations (synced when signed in) | ENG-01/02 | TODO | | | |

### Epic 8: Legal, admin and operations

| ID | Story | Requirement refs | Status | Branch / PR | Tests / coverage | Notes |
|---|---|---|---|---|---|---|
| ST-080 | Legal pages with **placeholders** (privacy, terms, grievance officer), consent capture, grievance API, 18+ gate | LEG-01..05, API-70.12, API-90.21 | TODO | | | Lawyer review later (launch C1–C6) |
| ST-081 | Admin console essentials: user/business lookup, suspend, feature flags, taxonomy edit | OPS-01, API-90.x | TODO | | | |
| ST-082 | Audit log, observability (OTel), alerts wiring | ARC-05, ARC-09 | TODO | | | |
| ST-083 | Pilot-locality seed data: OSM import of unclaimed listings with attribution | idea 1, 06 ADR-06 | TODO | | | |
| ST-084 | Staging on DigitalOcean via Terraform; deploy pipeline; rollback | ADR-04, devops | TODO | | | Needs owner's DO account. Owner decided 2026-11-29 to create it only when this story is reached (no cost during feature development; local docker-compose and CI cover dev). Set `Network__TrustedProxies__Networks__0` (load balancer CIDR) and `Network__TrustedProxies__ClientIpHeader=CF-Connecting-IP` (support built in ST-010) so per-IP limits see real clients Deny `/health/*` at Cloudflare and the load balancer except the LB probe source, with a smoke check that public `/health/*` is refused (BUG-003: health is unthrottled and readiness opens a DB connection; ARC-09.3) |
| ST-085 | R0 regression: E2E suite, security review, perf/relevance sign-off; update launch tracker | 05 §11 | TODO | | | |
| ST-086 | Remove the R0 "list and map" wording (ADR-13); align docs on the 8 value conflicts (live-status TTL, free branches, review photos, import size, AI confidence, freshness, guest reports) | ADR-13, decision log | TODO | | | Awaiting owner answer. Build uses the recommended values as config until then Also from ST-010 (DEC-003): JWT vs opaque access token (03 §1.4, ARC-02.6), DB-01.2 lifetimes, ID-02.2 LOCKED status code, API-10.2 error set gains `503 dependency_unavailable` (DEC-005), and schema additions to copy into 03 §3.1: `otp_challenges.last_sent_at`, `otp_challenges.locked_at` + `ck_otp_locked_has_locked_at`, `ix_otp_ip_created`, `ix_otp_device_created`, `ix_sessions_family` From ST-012: missing step-up is `403 step_up_required` (03 §4.2) where 01 §1.3 says 401; `step_up_grants.token_hash` added; step-up purpose list; error sets: API-10.1 gains 401 `unauthenticated` (guest STEP_UP) and 403 `forbidden` (not the account phone), API-10.6 gains 400, 429 and the `otp_*` codes. From ST-011: 03 §3.1 additions `trg_consents_append_only`, `ux_deletion_open`; API-10.9 response adds `missing` and `currentVersions` (AGE_18_PLUS follows the Terms version); API-10.10 response adds `kind`, `requestedAt`, `dueBy`, and DATA_EXPORT needs its own step-up purpose; API-10.11 session `id` is the refresh family (stable across refreshes), DELETE answers 404 for unknown or other users' ids; every `/v1/me` endpoint can answer 401 for a logged-out token; the stored replay body is the same JSON value but not byte-identical (jsonb). From the ST-011 review: Idempotency-Key hash covers the raw body bytes (API-03.2 says "normalized"); the sessions list uses the page envelope, capped at 50, `nextCursor` always null; PATCH /v1/me takes no If-Match (API-01.3), last write wins for the user's own profile. From DEC-006/DEC-007: 03 §4.2 gains `403 consent_required`; 05 §11 gains the rights-handling go/no-go item (launch tracker B4). From ST-015 (DEC-008): 03 §3.1 `users.phone_e164` CHECK allows `anon:<64 hex>` only for ANONYMISED (DB-01.4 marker) and `identity.data_exports`; new endpoint `GET /v1/me/data-exports/{id}` (200 file, 404, 409 `conflict` while preparing); 02 ID-05.1 copy: deletion is immediate, no "Deletion requested on {date}" waiting period; revoke reason values. From the ST-015 review: the users phone CHECK is now named `ck_users_phone_e164`; `deletion_requests.blocked_reason` also holds the cancel reason `ACCOUNT_DELETED`; the request goes REQUESTED → COMPLETED in one transaction (PROCESSING unused until EVT-04 consumers confirm purges); `ix_sessions_user`, `ix_jobs_lease_expiry`; `Cache-Control: no-store` on `/v1/me`. |
| ST-087 | Store release setup: final application ID (from the owned domain), upload keystore in CI secrets, release signing, Play internal track | ADR-01, launch-readiness D-items | TODO | | | App ID is permanent after the first Play upload; needs the domain decision (OD-01) |

## Later releases (each expanded into stories when it starts)

| Release | Stories |
|---|---|
| R1 | ST-101 iOS release · ST-102 staff roles and invitations · ST-103 report moderation workflow · ST-104 provider review replies · ST-105 appeals groundwork · ST-106 Kannada copy review by a native speaker · ST-107 accessibility audit |
| R2 | ST-201 CSV/XLSX import · ST-202 catalog templates · ST-203 image pipeline · ST-204 optional AI suggestions · ST-205 provider analytics |
| R3 | ST-301 availability alerts · ST-302 push (FCM) · ST-303 SMS/WhatsApp orchestration · ST-304 appeals · ST-305 entitlements and daily-nudge push |
| R4 (V2, flags off) | ST-401 shadow ledger and wallet · ST-402 metering and quotes · ST-403 monthly plan (D039) · ST-404 coupons (D040) · ST-405 invoicing and postpaid · ST-406 refunds · ST-407 lifecycle and unmanaged listings · ST-408 ownership transfer |

## Change log

| Date | Change |
|---|---|
| 2026-11-29 | Tester session: ST-001–ST-006 and ST-010 DONE; BUG-001/002 closed; BUG-003/004 filed (S3) |
| 2026-11-29 | ST-010 merged (PR #8) → IN_TEST. DEC-004 approved (SQL + Dapper), DEC-003 SMS limit confirmed, DEC-005 send-failure pause |
| 2026-11-29 | ST-006 merged (PR #7) → IN_TEST. ST-010 built (OTP sign-in). DEC-003; DEC-004 proposed (owner) |
| 2026-11-29 | ST-002, ST-003 merged (PR #4, #6) → IN_TEST. ST-006 built (CI hardening). DEC-002: repo public for now |
| 2026-11-29 | ST-003 built (perf harness). BUG-002 found and fixed (PR #5) |
| 2026-11-29 | ST-002 unblocked (Docker running) and built. ST-005 corrected: on-device smoke had not passed in CI. DEC-001: no branch protection for now |
| 2026-11-28 | Backlog created. R0 = web + Android; iOS in R1. Ideas 1–7 added as stories (ST-033, ST-042, ST-043, ST-062, ST-063, ST-071, ST-083) |

## Temporary measures to remove

| Measure | Added | Remove when | Owner |
|---|---|---|---|
| `web/package.json` → `pnpm.overrides.postcss = 8.5.34` (Next 15.5.29 pins PostCSS 8.4.31, which has 4 advisories) | ST-004, 2026-11-28 | A Next 15.x release pins a patched PostCSS, or the Next 16 upgrade (needs an ADR) | developer |
| ESLint 9 (deprecated upstream) | ST-004 | Next 16 / ESLint 10 upgrade | developer |
