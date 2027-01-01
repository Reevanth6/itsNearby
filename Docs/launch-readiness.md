# Launch readiness tracker: R0 (launch: 15 January 2027, DEC-102)

**Rule (product owner, 2026-11-27):** itsNearby launches **only when every item below is `DONE` with evidence**, including legal/privacy sign-off. No item may be skipped or waived without a written decision by the product owner in `Docs/decision-log.md`.
**Closed pilot first (DEC-071):** it may run in production before READY, on the conditions and the dates of
[delivery/r0-launch-list.md](delivery/r0-launch-list.md) §1 and §6. **English only:** where A3, A6, C4 or C5 ask for
Kannada, English is enough for this launch.
Source checklist: `ReqSec/05 §11` (V1) plus the legal items in `ReqSec/05 §4.1`. Keep both in sync.

Status values: `NOT_STARTED` · `IN_PROGRESS` · `DONE` (with evidence link) · `BLOCKED`
Overall status: **NOT READY** (2 / 32 done). Last reviewed: 2026-12-01 (B4 added, DEC-007); A5 updated 2026-12-12 (ST-034); D6 added 2026-12-14 (DEC-039); B2, B3 and C3 updated 2026-12-30 (ST-085). C1, C2, C5 to C8 and C10 updated 2027-01-01 (BUG-097 to BUG-106).

## A. Product and quality

| # | Item | Owner role | Status | Evidence |
|---|---|---|---|---|
| A1 | All P0 requirements have passing acceptance evidence; P1 exceptions signed | Product owner + Tester | NOT_STARTED | |
| A2 | E2E: guest search → profile → sign-in → Call/Directions; claim → verification → catalog publish; on Android, iOS, web | Tester | NOT_STARTED | |
| A3 | English + Kannada flows, mixed-language search, accessibility pass (WCAG 2.1 AA) | UX & Localization + Tester | NOT_STARTED | |
| A4 | Import, image and notification failure recovery without catalog corruption | Tester | NOT_STARTED | |
| A5 | NFR-01/02 load tests pass (search p95 ≤ 500 ms, API ≤ 300 ms) with perf history | Developer | IN_PROGRESS | ST-034: load tests with history in `perf/history`, and a weekly run on 5 lakh documents. Suggestions pass at 50 req/s. Search, after DEC-025's tuning round (measured 2026-12-12), holds every rate up to 50 req/s on a 4-core laptop over 5 lakh documents, guest and signed in, p95 under 200 ms (20 to 30 before this round, DEC-024). Still to pass: the weekly baseline's own run, and a run on production-like hardware with k6 on another machine, with staging (ST-084) |
| A6 | Search relevance ≥ 90 % on the bilingual corpus (NFR-05) | Search Relevance | NOT_STARTED | ST-034 (DEC-022) builds the harness and about 200 draft-judged queries; DONE needs ≥ 500 queries judged by two Kannada-fluent people, disagreements adjudicated (05 §9); the same people confirm the draft Kannada query vocabulary (migration 0030, ids …0101-…0128 in `taxonomy.search_synonyms`). 98.2 % on the 219 draft queries (2026-12-12) |
| A7 | Every seeded launch locality (≥ 60) has a mapped boundary (07 SQ-8) | Product owner + Admin | NOT_STARTED | |
| A8 | Priority-neighbourhood coverage and freshness thresholds met (OD-02) | Product owner | NOT_STARTED | |

## B. Security and privacy

| # | Item | Owner role | Status | Evidence |
|---|---|---|---|---|
| B1 | No open critical/high exploitable security issues; pen test complete | Security & Privacy | NOT_STARTED | |
| B2 | Privacy crawler: zero private addresses/coords in public endpoints, notifications, exports, logs | Security & Privacy | DONE | 2026-12-30: `PrivacyCrawlTests` in CI makes a home-visit business as its owner would, then reads every public endpoint, every stored column (what a notification would be made from; none is sent yet) and the log for the home; `DataFileBusinessTests` reads the data file. Review `Docs/security/reviews/ST-085.md`. On the deployed site the privacy canary goes on checking (ST-084) |
| B3 | BOLA/IDOR matrix and OTP abuse tests green in CI | Security & Privacy | DONE | 2026-12-30: `AccessMatrixTests` sends every signed-in request with one shop's ids as six other people, and a new endpoint fails it until it is added. Codes: `AuthChallengeTests`, `AuthAbuseTests`, `AuthVerifyTests`, `OtpLaneTests`, `OtpDailyCapTests` and `AuthLogTests`, with the limits of DEC-003, DEC-074 and DEC-096. Review `Docs/security/reviews/ST-085.md` |
| B4 | Data-principal rights: account deletion and data export requests completed within the SLA (ID-05.1, ID-05.3, AC-ID-05.a; 30 days, OD-11), with evidence (DEC-007, ST-015; ST-017 retention purges verified 2026-12-10, which closes security review ST-015 S-1; still needs the ARC-04.10 dead-letter alert, ST-015 S-2, with an alert when a purge stops, ST-017 S-4) | Security & Privacy + Developer | NOT_STARTED | |
| B5 | No stored claim evidence image keeps its EXIF: no READY `CLAIM_EVIDENCE` JPEG or PNG with a null `geotag_band` (stored before ST-052 slice 4), or such files purged | Security & Privacy + Developer | NOT_STARTED | Security review ST-052 S-10: no backfill, as nothing real is stored before launch. |
| B6 | Customer pages' scripts run without `'unsafe-inline'`, or the consoles have their own origin (ST-092; security S-47, ST-053 slice f) | Security & Privacy + Developer | IN_PROGRESS | Built by ST-092 (DEC-094): `Docs/security/reviews/ST-092.md`, `web/e2e/script-policy.spec.ts`. Left: the check through Cloudflare (ST-084) |

## C. Legal (LEG-01..05)

| # | Item | Owner role | Status | Evidence |
|---|---|---|---|---|
<<<<<<< HEAD
| C1 | **Legal/privacy assessment signed off by a qualified Indian lawyer** (DPDP Act and Rules, IT Rules, consumer protection, category regulations). Must answer: the one-year minimum retention of DPDP Rules 6(1)(e) and 8(3), from May 2027, against our shorter periods and immediate account deletion (security review ST-017 S-1) | Product owner | NOT_STARTED | **Open launch gaps with no row of their own (lawyer pack 2, 2027-01-01):** BUG-099 (the page on how results are ordered is built; the lawyer reads it; L-40), BUG-101 (the page on what "Verified business" means is built; the lawyer reads it; L-47), BUG-103 (lawyers and notaries can't join since DEC-123; still open: whether customers see them, and accountants; L-42, L-44), BUG-105 (dark-pattern self-check and its certificate; L-22), BUG-106 (fixed, to be verified; the lawyer on masked copies, and no way yet for staff to delete one file; L-48). Until the product owner gives one a row, this row isn't DONE while any of them is open |
| C2 | Grievance Officer published; grievance form, queue and SLAs live (LEG-01) | Product owner + Developer | IN_PROGRESS | The product owner is the officer (DEC-079); the published name, email and postal address are still placeholders Open: BUG-097 (7 days since DEC-123; still open: the 36, 3 and 2 hours for removals and who covers them; L-26), BUG-098 (the postal address has its setting; the real one is still to be given) |
=======
| C1 | **Legal/privacy assessment signed off by a qualified Indian lawyer** (DPDP Act and Rules, IT Rules, consumer protection, category regulations). Must answer: the one-year minimum retention of DPDP Rules 6(1)(e) and 8(3), from May 2027, against our shorter periods and immediate account deletion (security review ST-017 S-1) | Product owner | NOT_STARTED | **Open launch gaps with no row of their own (lawyer pack 2, 2027-01-01):** BUG-099 (no page on how results are ordered; L-40), BUG-101 (what "Verified business" means; L-47), BUG-103 (lawyers and notaries can't join since DEC-123 and are hidden since DEC-122; still open: accountants; L-42, L-44), BUG-105 (dark-pattern self-check and its certificate; L-22), BUG-106 (fixed, to be verified; the lawyer on masked copies, and no way yet for staff to delete one file; L-48). Until the product owner gives one a row, this row isn't DONE while any of them is open |
| C2 | Grievance Officer published; grievance form, queue and SLAs live (LEG-01) | Product owner + Developer | IN_PROGRESS | The product owner is the officer (DEC-079); the published name, email and postal address are still placeholders Open: BUG-097 (7 days since DEC-123; still open: the 36, 3 and 2 hours for removals and who covers them; L-26), BUG-098 (no setting for the postal address) |
>>>>>>> origin/main
| C3 | 18+ confirmation at sign-up live (LEG-02) | Developer | IN_PROGRESS | Built and tested on the web, Android and the API: `SignInForm.phone.test.tsx`, `e2e/signin.spec.ts`, `phone_step_test.dart`, `ConsentGateTests`. Live with the first deployment (ST-084) |
| C4 | Breach runbook + EN/KN notification templates approved; tabletop done (LEG-03) | DevOps + Legal | NOT_STARTED | |
| C5 | Privacy Notice and Terms (EN + KN) published with versioned consent (LEG-04) | Legal + Developer | NOT_STARTED | The notice names the audit log: kept 3 years, with a pseudonymous id, an IP hash and a user agent, and not removed by account deletion (security review ST-090 S-5). The claim evidence line must name every case as the upload page does (1 year after a claim is turned down, withdrawn or closed without a reply; 3 years after approval or a withdrawn verification; removed files within 30 days; the photo location check), UX U52 and security S-50 of ST-053 slice f; and since DEC-099 the claim's messages and staff's notes with the files, the 90 days of a claim never submitted, that one withdrawn before it is submitted loses both, and that the claim's record stays (ST-116, DEC-100). **Fault reports (ST-088, DEC-118), to be answered before the first upload to Google Play:** may the web and the app report their own errors and crashes without consent, guests under 18 included; the notice names what is in them (the last ten screens and calls, and a failed call's number, which leads to a hashed user id in our logs), how long the logs are kept, and that crash traces are read on Google Play. Open: BUG-104 (the record of each tap is now in the notice and its draft; the lawyer approves the words; L-58), BUG-105 (one tick for both documents; "withdraw a consent" has no control) |
| C6 | Licences and templates: OSM attribution, WhatsApp templates for OTP, alerts and marketing (OD-04, OD-05, DEC-061). DLT SMS templates are deferred with SMS (DEC-061) | Product owner | NOT_STARTED | Open: BUG-102 (the starter listings' filter, label and Call button are undecided; L-67) |
| C7 | **BLOCKER.** Contact details published: legal name, registered office address, customer care phone and email (proposal: `delivery/proposals/seller-terms-and-legal-blockers.md`) | Owner (OD-01) + Legal | NOT_STARTED | Legal entity not decided Open: BUG-098 (the pages and the settings are built, with placeholders; the API doesn't start outside Development until the real values are given). The entity is decided: a One Person Company (DEC-119); the pilot waits for it |
| C8 | **BLOCKER.** Seller terms (LEG-06) and prohibited items (LEG-07) in the Terms; sellers accept the current version before publishing | Legal + Developer | NOT_STARTED | Proposal drafted; lawyer to write the wording Open: BUG-100 (nothing screens a name, a description or an item for barred goods; L-41, L-67), BUG-102 (the same filter for the starter listings) |
| C9 | **BLOCKER.** Privacy Notice explains OTP phone use: why the number is collected, that WhatsApp (Meta) sends the code and may process it outside India (DEC-074), retention, and that businesses never receive it (ADR-12) | Legal + Developer | NOT_STARTED | Part of C5 |
| C10 | **BLOCKER.** Grievance officer named on the site (name, email, postal address); acknowledge in 24 h (LEG-05 c); reply target 48 h; `support@` address set up and tested | Product owner (DEC-079) + Developer | IN_PROGRESS | Officer details are config placeholders (C2) Open: BUG-097 (the shorter clocks; L-26), BUG-098 (the officer's postal address has its setting; the real values are still to be given) |

## D. Operations

| # | Item | Owner role | Status | Evidence |
|---|---|---|---|---|
| D1 | Backup + restore drill meets RPO ≤ 1 h / RTO ≤ 4 h | DevOps | NOT_STARTED | ST-095 |
| D2 | Rollback tested: API, web, DB migration, mobile staged-rollout halt | DevOps | NOT_STARTED | |
| D3 | Availability instrumentation, alerts and cost alarms live | DevOps | NOT_STARTED | |
| D4 | Runbooks: OTP outage, impersonation, leaked private location, bad import, index drift, cost spike | DevOps | NOT_STARTED | |
| D5 | Moderation, support, incident response and rollback owners staffed | Product owner | NOT_STARTED | At least two platform admins: an appeal is reviewed by another than who refused the claim (OPS-01.4, BUG-040), and one resets the other's authenticator (ADR-08) |
| D6 | Least-privilege DB roles (ADR-08, ST-084): the app role cannot drop, detach or truncate audit months, nor drop or disable the guards of the append-only tables (the claims' replies and staff notes among them, security review ST-116 C-10); the owner credential only in the ops step (DEC-039, security review ST-090 S-4) | DevOps | NOT_STARTED | |
| D7 | The daily sitemap job (`search.sitemap-pairs-refresh`) is timed on Bengaluru-scale data and `Search:Sitemap:RefreshTimeoutSeconds` set from it, with headroom | Developer + DevOps | NOT_STARTED | ST-042: the job counts category × locality pairs once a day; its service-area coverage join is a scan (no coverage index since 0025), so its run time grows with the catalog. Owner agreed 2026-12-13. Measure before ST-084 |
| D8 | The web profile refresh runs for real: `REVALIDATE_SECRET` on the web and the same value as `Adapters__WebRevalidator__Http__Secret` on the worker (secret store, at least 32 bytes), an https `Adapters__WebRevalidator__Http__BaseUrl` reaching the web by an internal address, `Adapters__WebRevalidator__Provider=Http`; `/api/revalidate` answers 403 from the internet at the edge; Cloudflare doesn't cache profile HTML; one web instance (a second needs a shared cache handler first); an alert on `external_calls_total{adapter="web-revalidate"}` failures | DevOps + Developer | NOT_STARTED | ST-051 slice 4c (#140; design §22–§25, security review ST-051 S-8, S-10, S-11). Owner agreed 2026-12-18. The worker refuses to start in Production with the fake or plain http; a smoke check after the deploy edits a branch and sees its profile change within seconds |

## How "ready" is declared

1. Every row is `DONE` with an evidence link (test report, sign-off document, drill record).
2. The overall status line is updated to **READY**, with the date.
3. The product owner records the go decision in `Docs/decision-log.md`.
