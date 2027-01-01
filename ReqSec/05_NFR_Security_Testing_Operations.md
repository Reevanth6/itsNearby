# 05 — Non-Functional, Security, Privacy, Testing, Operations and Release

Product working name: **itsNearby** (OD-01 open). Sources: V1 PRD §8–13, System Architecture §4, §13–20, V2 Baseline §9–11.
Conventions: source IDs (NFR-01..14, D001–D038, journeys J01–J10, V2-J1..J7, OD-xx, A-xx) kept; sub-IDs `NFR-01.1` etc. **Build default (provisional)** = configurable value to unblock development, not a confirmed decision; open item referenced.

Stack under test: ASP.NET Core (.NET 8 LTS) modular monolith API, separate background worker, PostgreSQL + PostGIS (+pg_trgm, FTS), object storage + CDN, Next.js (customer SSR + provider/admin), Flutter (Android/iOS).

## 1. Non-functional requirements (expanded)

| ID | Target | Sub-requirements / measurement method | Build defaults (provisional) | Open |
|---|---|---|---|---|
| NFR-01 Search latency | First-party search API p95 ≤ 500 ms | 01.1 Measured server-side (ASP.NET request duration histogram, route `/v1/search`), excluding third-party potential-seller calls (reported separately as `search.external.duration`). 01.2 Warm caches, realistic indexed dataset (§7 seed scale). 01.3 Rolling 7-day window in prod; k6 load test pre-release. 01.4 Third-party call timeout 800 ms; on timeout, first-party results returned with `partial=true`. | Load profile: 50 RPS search sustained, 150 RPS peak | OD-14, A-05, A-14 |
| NFR-02 API latency | Standard API p95 ≤ 300 ms | 02.1 All synchronous non-search endpoints; excludes async job completion. 02.2 Representative read (branch detail) and write (offer update) endpoints in load suite. 02.3 V2 quote/reserve within same budget (V2 §9). | — | OD-14 |
| NFR-03 Availability | 99.9% monthly | 03.1 SLI = successful (non-5xx, <2 s) synthetic + real requests on `/v1/search`, `/v1/branches/{id}`, OTP verify / total. 03.2 Exclusions: announced maintenance ≤ 2 h/month, third-party outages where degraded mode works. 03.3 Error budget 43.8 min/month; budget burn alerts at 2%/h and 5%/6h. 03.4 Synthetic probes every 1 min from ≥2 locations. | | OD-14 |
| NFR-04 Mobile cold launch | p95 ≤ 3 s | 04.1 Device matrix: Android mid-range (e.g. 4 GB RAM, Android 12), low-end (3 GB, Android 11), iPhone 11/SE2-class. 04.2 Network: 4G throttled 10 Mbps/80 ms RTT and 3G 1.6 Mbps/300 ms profiles. 04.3 Measured process start → first meaningful home frame (Flutter `firstFrame` + home skeleton), Firebase Performance or equivalent in prod. | | OD-13 |
| NFR-05 Relevance | ≥ 90% on curated set | 05.1 Graded rubric (§7.3): result counted relevant at grade ≥2 of 3. 05.2 Metric = fraction of queries where top-3 contain ≥1 relevant AND top-1 not grade 0; plus nDCG@10 reported. 05.3 Run in CI nightly; regression > 2 pts fails pipeline. | | OD-08, A-09 |
| NFR-06 Critical alerts | within 5 min | 06.1 Alert rules evaluated ≤1 min; paging route tested monthly via synthetic alert. See §5.3. | | |
| NFR-07 RPO/RTO | RPO ≤ 1 h, RTO ≤ 4 h | 07.1 Managed Postgres PITR (WAL ≤ 5 min), daily snapshots, object storage versioning. 07.2 Quarterly restore drill to isolated env, timed, with ledger integrity check (V2). | | A-01 |
| NFR-08 Security | TLS, secrets, encryption, least privilege, OTP limits, scanning | See §2–3. TLS 1.2+ only, HSTS; secrets in cloud secret manager; encryption at rest DB+storage; column encryption for private addresses, evidence refs, GSTIN. | | |
| NFR-09 Observability | logs, traces, metrics, cost | See §5. OpenTelemetry for API, worker, Next.js server. | | |
| NFR-10 Deployment safety | CI/CD, tests, reversible migrations, flags | See §6. Expand/contract migrations; rollback ≤ 15 min. | | |
| NFR-11 Accessibility & localization | WCAG-aligned, Kannada | 11.1 WCAG 2.1 AA target web; touch targets ≥ 48dp; contrast ≥ 4.5:1. 11.2 Screen reader labels (TalkBack/VoiceOver/axe). 11.3 Kannada font (Noto Sans Kannada) bundled, no clipping at 200% text scale. 11.4 All strings externalized (ARB for Flutter, i18n JSON for Next.js); missing key fails CI. | | |
| NFR-12 Cost discipline | budgets & quotas | 12.1 Budget alarms at 50/80/100% monthly per vendor. 12.2 Per-provider quotas: AI images, import rows, SMS. 12.3 Notification channel priority push→in-app→WhatsApp→SMS. 12.4 Image originals private, derivatives CDN, retention §4. | AI 100 images/provider/month free; SMS ₹ cap per day | A-13, OD-12 |
| NFR-13 Scalability | load test vs assumptions | 13.1 Assumptions: 50k DAU, 20k verified branches, 2M offers, 10 concurrent imports, 50k-row files. 13.2 Soak test 2 h at peak without memory growth >10%. | all provisional | A-05 |
| NFR-14 Privacy/compliance | DPDP, retention, consent | See §4. Legal sign-off is go/no-go item. | | OD-11, A-10 |
| NFR-V2-01 Financial correctness | 0 duplicate settlements; ledger reconciles | Nightly reconciliation = 0 mismatches; property-based tests. | | V2 §9 |
| NFR-V2-02 Isolation | Gateway/AI/notification failure never interrupts free discovery | Chaos tests §8. | | V2 §9 |

## 2. Security threat model and controls

Method: STRIDE per trust boundary (clients ↔ CDN/WAF ↔ API; API ↔ DB; worker ↔ external vendors; admin console). Threat model document reviewed at Foundation phase exit.

| Threat | Scenario | Controls (testable) | Test |
|---|---|---|---|
| T-01 OTP abuse / SMS pumping | Attacker requests OTPs to premium numbers or enumerates users | Rate limits (Build default): 3 OTP/number/15 min, 10/number/day, 20/IP/hour, device fingerprint; CAPTCHA/attestation after 2nd request; India (+91) only in V1; uniform response for existing/non-existing numbers; OTP 6 digits, TTL 5 min, max 5 attempts, single-use, hashed at rest; never logged. Spend alarm on OTP vendor. | Automated: 4th request → 429; replayed OTP → fail; log scan for OTP digits. |
| T-02 Account takeover | SIM swap, session theft | Short access tokens (15 min) + rotating refresh (30 d, reuse detection revokes family); step-up OTP for transfer approval, closure, payout-affecting actions; new-device notification. | |
| T-03 BOLA/IDOR | Staff of branch A edits branch B / reads another business's billing | Resource-scoped policy check in application service for every request (`business_id`, `branch_id` derived from DB, not body); deny-by-default; UUIDs (not enumerable) but never relied upon. | Generated test matrix: every mutating endpoint × {other business owner, other branch staff, customer, guest} → 403/404. |
| T-04 Claim hijack | Fraudster claims a popular business; former employee | Pending claim cannot edit public data (PROV-02); evidence review; conflicting claims queue; owner notifications; D038 owner approval; SecurityHold signals (doc 04 §11.4); phone control ≠ ownership. | |
| T-05 Privilege escalation | Staff invites self as owner | Only OWNER can grant OWNER; invitation scoped; audit. | |
| T-06 Scraping | Bulk harvesting of provider phones | Rate limit per IP/session on search & detail (Build default 60 req/min guest); phone number revealed in detail response but not in list pins for bots flagged by WAF; bot detection; robots policy; cursor pagination cap 50/page; depth cap guests 10 pages (200 results), signed-in 1,000 results (SRCH-X4). Phone numbers are returned to signed-in users only (ADR-12, supersedes D011). Signed-in contact access is also rate-limited per user. | |
| T-07 Review/report manipulation | Review bombing | 1 active review per user per branch; velocity limits; device/IP clustering signals → moderation; reporter identity hidden. | |
| T-08 Malicious uploads | Polyglot images, decompression bombs, EXIF GPS | Signed upload to quarantine bucket; MIME sniff + allowlist (JPEG/PNG/WebP/HEIC; ≤10 MB, ≤40 MP); re-encode all images; strip metadata (EXIF GPS); AV scan; only derivatives public. | |
| T-09 Spreadsheet formula / CSV injection | Cells beginning `= + - @ \t \r` executed when exported/opened | Import: parse values only (no formula evaluation), reject macros (.xlsm), XLSX zip-bomb limits (uncompressed ≤ 50 MB), XXE disabled; Export: prefix risky cells with `'`. File limits Build default 5 MB CSV/10 MB XLSX, 10k rows (A-13). | Fixture with `=HYPERLINK(...)` → stored as text; export escaped. |
| T-10 SSRF | Media "import from URL", AI vendor callbacks, webhook URLs | V1: no user-supplied URL fetch (Build default). If enabled later: egress allowlist, block private/link-local/metadata IPs, DNS rebinding protection, no redirects. | Test fetch to 169.254.169.254 blocked. |
| T-11 PII leaks | Private service-area address in JSON, pins, push, logs, analytics, invoices | Explicit public DTO allowlists; separate encrypted columns; log redaction middleware (phone masked `+91******1234`); analytics k-anonymity threshold (Build default k ≥ 10, aligned to ANA-01.2 per LEG-05) for demand insights. | Privacy regression: crawl all public endpoints for seeded private address strings/coords (and coords within 200 m). |
| T-12 Notification abuse | Triggering mass SMS via alerts | Dedup keys, per-user/day caps, consent check, channel budgets. | |
| T-13 Payment fraud (V2) | Forged webhooks, replay, chargebacks | Signature verification, unique event ids, server-side status verification, amounts from server. | |
| T-14 Insider misuse | Moderator browsing evidence | Least privilege roles, evidence access audited with reason, 2-person rule for exceptions/adjustments. | |
| T-15 Supply chain | Vulnerable packages | Dependabot/Renovate, `dotnet list package --vulnerable`, `npm audit`, SCA gate on High. | |

Web hardening: CSP, `X-Content-Type-Options`, SameSite=Lax cookies with HttpOnly/Secure for web sessions, CSRF tokens for cookie-auth mutations, CORS allowlist. OWASP API Top 10 checklist mapped in pen test.

## 3. Authorization matrix (summary)

| Action | Guest | Customer | Staff (scoped) | Owner | Moderator | Admin | Finance/Support (V2) |
|---|---|---|---|---|---|---|---|
| Search, view, call/directions | Y | Y | Y | Y | Y | Y | Y |
| Report | Y (rate-limited) | Y | Y | Y | — | — | — |
| Review | — | Y | Y (not own business) | N on own | moderate | moderate | — |
| Edit branch/offers | — | — | assigned branches & perms | all | — | enforce | — |
| Invite/grant roles | — | — | if delegated, never OWNER | Y | — | Y (audited) | — |
| Billing spend | — | — | `billing.spend` | Y | — | — | — |
| Approve transfer | — | — | N | Y + step-up | — | — | exception (2-person) |
| Refund/adjust decisions | — | — | — | — | — | — | Y |

## 4. Privacy / DPDP data inventory and retention defaults

All retention values are **Build default (provisional)** pending OD-11 / A-10 / V2-OI-08 legal review.

| Data | Category | Purpose | Storage/protection | Retention default |
|---|---|---|---|---|
| Phone number (E.164) | Personal | Auth, contact | Unique, encrypted at rest, masked in logs | Account life; deleted/anonymized 30 d after closure (unless financial/legal hold) |
| OTP challenges | Security | Auth | Hashed code | 24 h then purge; attempt counters 30 d |
| Sessions/refresh tokens | Security | Auth | Hashed | Expiry + 30 d |
| Device location (lat/lon) | Personal | Per-request search | Not persisted server-side except coarse (rounded to ~1 km) in search events | Coarse search events 90 d, then aggregated |
| Saved locations | Personal | Convenience | Encrypted | Until deleted by user / account closure |
| Last-used location (LOC-01.8) | Personal | Convenience | **Device only** (secure storage / localStorage), point rounded to 3 dp | Until replaced, cleared in settings, sign-out (web) or account deletion; never sent to server storage |
| IP-derived approximate area (LOC-01.7, web) | Personal-ish | Default origin | Computed per request from an offline IP database; **not persisted**, not logged beyond the existing IP hash | None (request lifetime) |
| Search queries | Personal-ish | Relevance, analytics | Anonymous session id, no user id in analytics store | 90 d raw, aggregates indefinite |
| Favorites, alerts | Personal | Engagement | | Until deleted |
| Reviews | Personal + public | Trust | | Life of listing; on account deletion → anonymized "Former user" (policy pending) |
| Reports | Personal (words); pseudonymous (keys) | Moderation | No account is kept; words encrypted; never shown to the shop (ST-071) | The day's limit 1 day; the device's and address's keys 90 days; words 90 days after the case closes, 180 at most; the case 2 years |
| A shop's earlier phone numbers (after it changes one) | Personal at times | Seeing and undoing a takeover | Append-only; read by staff only | 90 d after the change, longer only while staff have that shop's phone changes to check (DEC-102). The change's date and who made it stay |
| Provider private address | Sensitive-business/personal | Service-area matching | Column-encrypted, never in public DTO | While branch exists + 90 d |
| Verification/ownership evidence (papers and photos, also of the person at work, ST-120), and the words of a claim (its note, replies, appeal reasons, staff's messages and notes) | Sensitive | Claims, D038 exceptions | Evidence in a separate encrypted bucket, access audited; words read by the claimant and staff only | Together (DEC-099): closing + 1 year (rejected, withdrawn, expired) / 3 years (approved, revoked); a claim never sent in is closed after 90 days and loses both, as does one withdrawn before it was sent in (DEC-100). The claim's dates, statuses and reason codes stay |
| What a claimant prepares for an existing listing (name, description, website) | Personal at times | Ready for the owner to check and publish after the approval (PROV-02.1) | Read by the claimant only; staff aren't shown it | Withdrawn, expired or revoked: the next daily run. Rejected: when the time to appeal is over. Approved and not used: 90 d PROVISIONAL. Account deleted: at once (DEC-105) |
| Payment records, invoices, ledger | Financial | Billing, tax | Append-only | 8 years |
| Audit events | Security/financial | Accountability | Append-only, restricted | Security 2 years; financial 8 years |
| Application logs | Operational | Debugging | Redacted | 30 d hot, 90 d archive |
| Media originals | Content | Processing | Private bucket | Deleted 30 d after derivative approval rejection or offer deletion |

Rights handling (ID-05): access/export, correction, deletion requests via account settings; SLA Build default 30 days; consent records (notifications, WhatsApp, alerts) stored with timestamp, version, channel. Notification consent and DLT/WhatsApp templates per OD-05.

### 4.1 Legal-compliance requirements (approved 2026-11-27; final wording and timelines need legal review)

| ID | Requirement |
|---|---|
| LEG-01 Grievance redressal (IT Rules, intermediary guidelines) | A **Grievance Officer** (name, email, postal address) is published in the app (Settings → Legal), on the website and in the Terms. An in-app and web **"Raise a grievance"** form (`POST /v1/grievances`, guest allowed, rate-limited) takes `{category: CONTENT|PRIVACY|ACCOUNT|IMPERSONATION|OTHER, targetType?, targetId?, description, contactEmail|phone}` and returns a ticket number. Acknowledge within **24 h**, resolve within **7 days** (BUG-097; provisional; legal to confirm current statutory timelines). Content takedown requests on unlawful content follow the shorter statutory window. Grievances form a moderation queue with SLA timers, audit and status shown to the complainant. |
| LEG-02 Age and children's data (DPDP) | Sign-up (SCR-MC-18) requires confirming **"I am 18 or older"** (recorded as consent `AGE_18_PLUS` with policy version). Under-18 users can still browse as guests but cannot create an account at R0. Verifiable parental consent for minors is deferred until legal confirms the mechanism. No profiling or targeted notifications aimed at children. Class listings show the age group taught, but no child data is collected. |
| LEG-03 Personal-data breach response (DPDP) | Runbook `Docs/ops/runbooks/data-breach.md`: detect → contain → assess (which data, which users) → notify the **Data Protection Board** and **affected users** without delay, in the manner and timelines the DPDP Rules require (legal to confirm) → post-incident review. EN + KN user-notification templates pre-approved by legal. The privacy canary (§5.3) and anomaly alerts are detection inputs. Quarterly tabletop exercise. |
| LEG-04 Privacy notice and Terms | Legal drafts the **Privacy Notice** and **Terms of Use** in EN + KN before launch. They are shown at sign-up with versioned consent, and in Settings → Legal with version and effective date. A material change prompts re-consent at next sign-in. The notice lists purposes, data categories, retention (§4), rights, grievance contact (LEG-01) and data location (India). |
| LEG-05 Open conflicts to settle in legal review | (a) Analytics low-sample threshold k = 10 (01 ANA-01.2) vs k = 5 (02, 05 T-11): use **k = 10** until decided. (b) All §4 retention periods. (c) Statutory grievance/takedown timelines. (d) Parental-consent mechanism. Tracked in 00 §7. |

## 5. Observability

### 5.1 Logs
Structured JSON: timestamp, level, service, env, trace_id, span_id, correlation_id, user_id hash, business_id, route, status, duration_ms, error_code. PII redaction middleware; forbidden fields (otp, token, address_private, evidence) blocked by test.

### 5.2 Metrics
API: request rate/latency/errors per route; DB pool saturation, slow queries (>200 ms), replication/WAL; search: zero-result rate, partial-result rate, index lag (outbox age for `SearchIndexUpdated`), external latency; OTP: send rate, success rate, vendor errors, cost; imports: queue age, rows/s, failure rate; media/AI: jobs, cost, rejection rate; notifications: delivered/failed per channel, dedup rate, spend; worker: oldest pending outbox, dead-letter count; V2: reservations open, settle latency, reconciliation mismatches, negative balances, payout failures, transfer holds; client: crash-free sessions, cold start.

### 5.3 Alerts (critical alerts page within 5 min, NFR-06)

| Alert | Condition (Build default) | Severity |
|---|---|---|
| API down | synthetic probe fails 2 consecutive min | P1 |
| Error rate | 5xx > 2% for 5 min | P1 |
| Search p95 | > 800 ms for 10 min | P2 |
| DB saturation | CPU > 85% or connections > 90% 5 min | P1 |
| Outbox backlog | oldest unpublished > 5 min | P2; > 30 min P1 |
| Dead letters | > 0 new in 15 min | P2 |
| OTP gateway | success < 80% 10 min or vendor 5xx | P1 |
| OTP spend spike | > 3× hourly baseline | P1 |
| Error budget burn | 2%/h | P1 |
| Privacy canary | seeded private address string detected in public response/log | P1 |
| Cost budget | 80% monthly any vendor | P3 |
| Wallet negative balance (V2) | any | P1 |
| Reconciliation mismatch (V2) | any | P1 |
| Repeated payout failures (V2) | ≥3 for one refund | P2 |
| Suspicious transfer (V2) | SecurityHold created | P2 |
| Expired/stuck background job | scheduled job missed 2 runs | P2 |

Dashboards: Golden signals, Search quality, Provider ops (imports/media), Notifications & cost, V2 Finance, Security.

## 6. Resilience / degradation matrix

| Dependency failure | Behaviour | User message | Recovery |
|---|---|---|---|
| Maps/Places provider | First-party results only; map shows list with "Map unavailable"; potential sellers omitted | "Some results may be missing" | Auto when healthy |
| OTP vendor | Guest discovery unaffected; login shows retry; failover secondary vendor if configured | "Couldn't send code, try again" | Alert T-01 |
| AI vendor | Original image accepted with standard processing; suggestions skipped | "Enhancement unavailable" | Jobs retried later (opt-in) |
| Push/SMS/WhatsApp | In-app event retained; fallback channel per policy | — | Retry budget, DLQ |
| Search parser/classifier | Keyword FTS+trgm fallback | — | |
| Search index lag | Reads from DB-indexed tables; outbox repair job | — | Replay tool |
| Object storage/CDN | Placeholder images; uploads blocked | "Uploads temporarily unavailable" | |
| Payment gateway (V2) | Top-up disabled; existing credits usable; discovery unaffected | | Reconcile poller |
| Worker down | API unaffected; jobs queue | Import "Queued" | Scale/restart; alert |
| DB primary failover | Brief 5xx; clients retry idempotent requests | Retry UI | Managed failover |

Low-connectivity clients: skeletons, timeouts 10 s with retry, cached non-sensitive UI, never show cached live status as current.

## 7. CI/CD and environments

| Env | Purpose | Data | Integrations |
|---|---|---|---|
| local | dev | seed | fakes (OTP code shown in console in dev only, fake gateway) |
| dev | integration | seed | vendor sandboxes |
| staging | pre-prod, load, UAT | anonymized/synthetic | sandboxes; prod-like infra |
| prod | live | real | live (flags) |

Separate cloud projects/accounts, secrets, DBs, buckets, notification credentials per env.

Pipeline: lint/format (dotnet format, ESLint, dart analyze) → unit → integration (Testcontainers PostGIS) → contract (OpenAPI diff, Pact for clients) → SAST (CodeQL/Semgrep) + SCA + secret scan → build images (SBOM) → migration compatibility check (apply on copy of previous schema, run previous app version tests) → deploy staging → smoke + E2E + privacy regression + relevance → manual approval → prod rolling/canary (10% → 100%) → post-deploy smoke → automatic rollback on alert. Mobile: Fastlane to internal tracks, staged rollout 5/20/50/100%.

Migration rules: additive first (expand), backfill in worker, switch reads, contract in later release; no destructive migration in same release as code change.

## 8. Test strategy with concrete test cases

| Layer | Test cases (IDs) |
|---|---|
| Unit | TC-U-01 Unicode NFKC + Kannada normalization ("ನಲ್ಲಿ ರಿಪೇರಿ" ↔ "nalli repair" ↔ "tap repair") (SRCH-02). TC-U-02 Radius expansion 5→10→20→50 stops at user max (LOC-03). TC-U-03 Ranking invariant: identical signals, different tier → identical score (SRCH-04, INV-02). TC-U-04 Price type rendering; QUOTE never shows amount (CAT-02). TC-U-05 Freshness: stock stale while price fresh (CAT-06). TC-U-06 Live status expiry (PROV-06). TC-U-07 RBAC policy table. TC-U-08 Import validators (formula prefix, duplicate SKU). TC-U-09 Consumption ordering examples A–F (doc 04 §5.3). TC-U-10 Price-version resolution (V2-MON-01.4). |
| Integration | TC-I-01 `ST_Covers` service-area match without returning point (LOC-05). TC-I-02 Partial unique index: one active review per user/branch (REV-01). TC-I-03 Outbox atomicity: rollback domain txn → no event. TC-I-04 Import staging/commit replay → no duplicates (CAT-05). TC-I-05 Claim conflict transitions (PROV-03). TC-I-06 50 parallel charges (V2-WAL-01.7). TC-I-07 Webhook duplicate/delay (V2-WAL-01.3). TC-I-08 Ledger UPDATE/DELETE rejected. |
| Contract | TC-C-01 Public DTO schema snapshot has no private fields. TC-C-02 problem+json shape. TC-C-03 Cursor pagination stability. TC-C-04 Event schema versions. |
| E2E (Playwright web, Flutter integration_test/Patrol mobile) | J01–J10 happy + exception paths; V2-J1–J7 with fake gateway. E.g. TC-E-01 Guest "1200mm fan" → exact offer before potential seller → Call click recorded. TC-E-02 Kannada service query with "ವೈಟ್‌ಫೀಲ್ಡ್" overrides device location. TC-E-03 Back from a branch profile restores list, filters and scroll (SRCH-06); no map control exists (ADR-13). TC-E-04 Guest favorites merge on login (ENG-02). |
| Security | TC-S-01 BOLA matrix (§2 T-03). TC-S-02 OTP throttling/replay. TC-S-03 Claim hijack: pending claim cannot publish. TC-S-04 Upload polyglot/zip bomb rejected. TC-S-05 Formula injection fixtures. TC-S-06 SSRF metadata IP. TC-S-07 Privacy crawler. TC-S-08 Replayed transfer approval. TC-S-09 ZAP baseline DAST in staging. Pen test pre-launch. |
| Localization | TC-L-01 All screens in kn with no missing keys; TC-L-02 text scale 200%; TC-L-03 locale-independent category IDs. |
| Performance | k6: search 150 RPS peak; branch detail; 10 concurrent 10k-row imports; OTP peak 20/s; notifications burst. |
| Resilience | Toxiproxy/fault injection for each §6 row; job replay; DB restore drill; rollback drill. |
| Accessibility | axe-core in Playwright; Flutter semantics tests; manual TalkBack/VoiceOver pass. |

Coverage gates (Build default): domain modules ≥ 80% line coverage; Billing/Wallet ≥ 90% + property-based tests.

## 9. Seed data and bilingual relevance corpus

Seed data (synthetic, no real personal data; real public business data only where licensing permits — OD-04):
- Taxonomy: four priority clusters (home services, electrical/hardware, appliance repair, everyday retail) with ≥ 150 categories, en+kn names, ≥ 3 aliases each (incl. transliterations). Provisional pending OD-03.
- Localities: ≥ 60 Bengaluru localities with polygons/centroids (e.g. Whitefield, Jayanagar, Indiranagar, Koramangala, Malleshwaram, Yelahanka, Electronic City, Rajajinagar, HSR Layout, Basavanagudi).
- Providers: 2,000 branches (storefront 60%, service-area 25%, hybrid 15%), multi-branch businesses ≥ 50; private addresses seeded with **canary strings** for privacy tests.
- Offers: 50,000 with all price types, stale and fresh confirmations, expired offers.
- Third-party potential sellers: fake adapter dataset labelled THIRD_PARTY.
- Users: customers, owners, staff, moderators, admins, finance (V2); reviews/reports with abuse patterns.
- V2: wallets with lot mixes matching doc 04 examples.
- Scale dataset for load: 20k branches/2M offers generator script.

Relevance corpus (NFR-05):
- ≥ 500 queries: 30% English, 25% Kannada script, 25% transliterated Kannada (Latin), 20% mixed; categories of exact model ("Havells 1200mm fan"), brand, category, service intent ("AC service"), explicit location ("plumber near Jayanagar"), misspellings, sparse-area (radius expansion), service-area coverage.
- Each query: origin location, expected intent, graded judgments (0 irrelevant, 1 partially, 2 relevant, 3 exact) for top-10 from pooled results; two independent judges, Kannada-fluent; disagreements adjudicated.
- Stored in repo as versioned JSON; changes reviewed.

## 10. Release phases → build backlog (epics → stories)

| Phase | Epic | Stories (requirement IDs) | Exit evidence |
|---|---|---|---|
| 0 Foundations | E0.1 Repo/CI/CD/envs | pipeline, envs, flags (NFR-10, OPS-01) | Threat model, deploy baseline |
| | E0.2 Identity & RBAC | OTP challenge/verify (ID-02), sessions, role assignments (ID-03), audit (OPS-01) | BOLA tests green |
| | E0.3 Schema/taxonomy | categories, aliases en/kn (PROV-07, SRCH-02) | |
| | E0.4 Observability | logs/metrics/alerts (NFR-06/09) | |
| 1 Core discovery | E1.1 Provider/branch model | storefront/service-area/hybrid (PROV-04, LOC-05) | private address tests |
| | E1.2 Location | device/manual/saved (LOC-01/02), radius (LOC-03), citywide (LOC-04) | |
| | E1.3 Search | universal search, normalization, intent/location (SRCH-01..05), filters (SRCH-08) | relevance ≥ 90% |
| | E1.4 Clients | home (ENG-01), results list (SRCH-06; no map, ADR-13), profile, call/directions (ENG-04, ID-01) on Flutter + Next.js SSR | guest E2E J01, J02 |
| 2 Provider ops | E2.1 Claims/verification | PROV-01..03, J03, J10 | fraud/appeal tests |
| | E2.2 Roles/staff | ID-04, D005 | |
| | E2.3 Catalog manual/templates | CAT-01..03, CAT-06/07 | |
| | E2.4 Hours/status | PROV-05/06 | |
| 3 Catalog scale | E3.1 Imports | CAT-04/05, J05 | recovery tests |
| | E3.2 Media/AI | IMG-01..03, J06 | AI approval tests |
| 4 Trust & engagement | E4.1 Reviews/reports | REV-01..03, RPT-01/02, J07 | moderation tests |
| | E4.2 Saved/alerts | ENG-02/03, J08 | opt-out tests |
| | E4.3 Notifications | NOT-01/02, J09 | |
| | E4.4 Analytics | ANA-01/02 | privacy review |
| 5 Monetization readiness | E5.1 Entitlements | ENT-01/02 | ranking invariant |
| 6 Hardening & launch | E6.1 Perf/DR/security | NFR-01..14 | §11 checklist |
| V2-A | E7.1 Catalog & metering | V2-MON-01..03 | |
| V2-A | E7.2 Wallet shadow ledger | V2-WAL-01..04 | 4 weeks 0 mismatches |
| V2-B | E7.3 Payments live | PAY-V2-01..04, V2-J1/J2 | legal sign-off |
| V2-B | E7.4 Refunds | V2-REF-01..03, V2-J4 | |
| V2-C | E7.5 Postpaid | V2-BIL-01..03, V2-J3 | |
| V2-C | E7.6 Lifecycle | V2-LIF-01..04, V2-J5 | |
| V2-C | E7.7 Ownership transfer | V2-OWN-01..04, V2-AUD-01, V2-J6/J7 | |

Definition of done (PRD §15): implementation, automated tests, API contract, observability, access-control checks, localization, error/empty states, documentation, acceptance evidence.

## 11. Launch go/no-go checklist

**Launch gate (product owner rule, 2026-11-27):** public launch happens only when every item below is done with evidence, including legal sign-off. Progress is tracked in [`Docs/launch-readiness.md`](../Docs/launch-readiness.md), and the hosting/deployment process (Skill/devops) blocks public production go-live until that tracker shows READY.

V1 (Bengaluru launch):
- [ ] All P0 requirements have passing acceptance evidence; P1 exceptions signed by product + engineering.
- [ ] No open critical/high exploitable security issues; pen test complete.
- [ ] Privacy crawler: zero private service-area addresses/coords from public endpoints, pins, push, exports, logs.
- [ ] E2E guest search → detail → Call/Directions and claim → verification → catalog publish pass on Android, iOS, web.
- [ ] English + Kannada flows, mixed-language search, accessibility pass.
- [ ] Import, image processing and notification failure recovery tests pass without catalog corruption.
- [ ] NFR-01/02 load tests pass; NFR-05 ≥ 90%; availability instrumentation live; cost alarms set.
- [ ] Backup + restore drill meets RPO ≤ 1 h / RTO ≤ 4 h.
- [ ] Rollback tested (API, web, DB migration, mobile staged rollout halt).
- [ ] Maps/third-party licensing & attribution, DLT/WhatsApp templates, privacy/legal assessment signed off (OD-04, OD-05, OD-11).
- [ ] Moderation, support, incident response, rollback owners staffed; runbooks: OTP outage, provider impersonation, leaked private location, bad import, index drift, cost spike.
- [ ] Priority-neighborhood coverage and freshness thresholds met (OD-02 — thresholds to be agreed).
- [ ] Grievance Officer published; grievance form, queue and SLAs live (LEG-01).
- [ ] 18+ confirmation at sign-up live (LEG-02); breach runbook and notification templates approved; tabletop done (LEG-03).
- [ ] Privacy Notice and Terms (EN + KN) published with versioned consent (LEG-04).
- [ ] Every seeded launch locality (≥ 60) has a mapped boundary polygon, so service pros can select it as coverage (07 SQ-8).

V2 additional:
- [ ] Legal/tax/GST/stored-value/payment-provider review complete before `wallet.live_payments`.
- [ ] Shadow ledger ≥ 4 weeks, zero reconciliation mismatches, zero negative balances.
- [ ] Concurrency, idempotency, webhook replay, refund failure tests pass.
- [ ] Ranking invariant re-verified with billing data present.
- [ ] Ownership transfer: no completion path without approval or exception decision (DB constraint + tests).
- [ ] Finance/support runbooks: reconciliation mismatch, payout failure, chargeback, suspicious transfer.
