# ST-053 Provider dashboard (web): business, branches, hours, live status: design

Story: ST-053 (SCR-WP-01, SCR-WP-04..08; 02 §8; 01 §4.6, §4.7, PROV-05, PROV-06, D012, D036, INV-06, LOC-05.2).
APIs: API-40.1, API-40.3, API-40.4 (ST-050), API-40.6..40.9 and API-40.13/40.14 (ST-051), and new here: API-40.10
(hours), API-40.11 (special hours), API-40.12 (live status), API-40.15 (operational status). Schema: 03 §3.2
(`provider.branch_hours`, `branch_special_hours`, `branch_live_status`, `live_status_history`, all in 0032).
The backlog row's follow-ups: hours, special-hours and live-status writes touch the branch's `updated_at` (ST-040,
architect); phone-shaped text in special-hours notes (ST-040 security S-3); each such write rewrites the branch's
`search.branch_availability` row through `BranchAvailabilityWriter` (ST-040 slice 2), with its lock order checked
against the indexer's; the contacts form makes an email public only by explicit choice (ST-041 security S-5).

Status: APPROVED design (DEC-054, 2026-12-18). Reviewed: architect §10, security §11 (`Docs/security/reviews/ST-053.md`),
UX §12, product owner §13, each APPROVE WITH CHANGES; §14 holds the changes and overrides §1–§9 where they differ. Branch `st-053-provider-dashboard`.

Out of scope, with the story that owns it (or a question, §9):
- SCR-WP-02/03, the onboarding wizard and claim status on the web: no story names them (§9 q1).
- SCR-WP-09/10, the catalog list and offer editor: ST-060's design hands them to ST-053; they need ST-060's API, so
  they come as a later slice after ST-060 merges (§9 q2).
- KPI tiles on the overview (impressions, views, call and directions clicks): the analytics API (ANA-01/02) doesn't
  exist; the overview shows the verification state, the attention list and the free-tier card (§9 q3).
- SCR-WP-11..26 (imports, media, freshness, reviews, reports, analytics, team, ownership, notifications, plan,
  billing): their own stories (ST-062, ST-070, ST-071, ST-201..203 and V2).
- Android provider mode: ST-054, which reuses every endpoint added here.

## 1. What exists today

- **Web:** `web/src/app/(console)/provider/page.tsx` is a placeholder list. No provider client code exists in web or
  mobile. The console shell (`(console)/layout.tsx`) and the admin pages (session from the OTP cookie, staff factor,
  `StaffRefusalNotice`) are the patterns to follow; `lib/auth.ts` gives `getWithSession` and `sendWithSession`.
- **Backend, built:** businesses (API-40.1/40.3/40.4, drafts, claims, evidence; ST-050), branches (create, read,
  patch, geocode, service areas, contacts, publish, unpublish, archive; ST-051), the public profile with hours,
  special hours and live status read (ST-040), `BranchAvailabilityWriter` and `BranchAvailabilityConsumer`
  (open-now rows on `BranchUpdated`; ST-040 slice 2, ST-051 slice 4b).
- **Backend, missing:** API-40.10, 40.11, 40.12 (writes to the 0032 tables: only tests insert hours today, and
  ST-051's publish check treats missing hours as a warning), API-40.15, and a list of a business's branches (§3.1).

## 2. Slices

| Slice | What | Needs |
|---|---|---|
| a | Backend: hours, special hours, live status (set and clear), operational status, the branch list; each write in one transaction with the branch touch, `BranchUpdated` for a public branch, the availability row and an audit row where 03 §3.11 lists one | — |
| b | Web shell: sign-in gate, business switcher, branch switcher, role badge, breadcrumb, "View public listing"; SCR-WP-01 overview (verification state, attention list, free-tier card); SCR-WP-04 business profile and operational status | a (operational status) |
| c | Web SCR-WP-05/06: branch list, add branch (owner), branch details: location (GPS on a tap, or the address looked up), service areas, contacts, publish, unpublish, archive, the privacy preview | ST-051 API |
| d | Web SCR-WP-07/08: weekly hours, holidays and special hours, emergency hours, live status with its expiry | a |
| e | Web SCR-WP-09/10: catalog list and offer editor | ST-060 merged |

Each slice is its own PR to 100 % coverage, with its own reviews. EN and KN copy in every web slice (NFR-11.4; KN
drafts under DEC-031).

## 3. Slice a: the backend

### 3.1 `GET /v1/provider/businesses/{id}/branches` (new, needs an API id: §9 q4)
Whoever holds any role on the business, or its draft's creator; others 404 (API-04.2). Each branch the caller may
see: an owner sees all, a branch manager only their branches (`IProviderRoles`). Fields: `id, name, nameKn, status,
locationType, localityName, version, isPublishable` (the publish checklist's verdict without its list), `locationReview`
(`reason` only) and `liveStatus` (`status, expiresAt, isCurrent`). No private address, no coordinates. Archived
branches left out. Not paged: `Provider:MaxBranchesPerBusiness` bounds it.

### 3.2 API-40.10 `PUT /v1/provider/branches/{id}/hours`
- Body `{ regular: [{ scheduleKind, dayOfWeek, opensAt, closesAt }] }`, with If-Match on the branch's version (02 §8:
  every mutating form uses optimistic concurrency; 03 has none here, §9 q5). Replaces every row of the kinds sent.
- Rules (01 §4.6): `scheduleKind` OPENING, SERVICE or EMERGENCY; `dayOfWeek` 1..7 (ISO); `HH:mm`, `24:00` allowed
  as a close (ST-040's `24:00` note); at most 3 intervals per day and kind; `opensAt ≠ closesAt`; an interval whose
  close is before its open runs overnight into the next day; no two intervals of one kind overlap, the overnight
  part counted against the next day's. `OPEN_24H` is one interval `00:00–24:00`. A day with no interval is closed.
- `branch.hours.edit`: OWNER and BRANCH_MANAGER of the branch (03 §4.5). 400 `validation_failed` with `errors[]`
  naming each bad interval.

### 3.3 API-40.11 special hours
- `POST /v1/provider/branches/{id}/special-hours` `{ dateFrom, dateTo, kind, opensAt?, closesAt?, note? }` → 201
  with the row; `DELETE …/special-hours/{sid}` → 204. `dateFrom` today or later (IST), `dateTo` at most 365 days
  ahead, `dateTo ≥ dateFrom`; CLOSED has no times, the other kinds need both (the 0032 check). The note ≤ 200,
  refused when phone-shaped (ST-040 S-3; the masking rule's pattern), §9 q6.
- Ranges of one branch may not overlap (a holiday and a special opening on one date is ambiguous): 409
  `conflict` naming the other row. A past row stays as history; a delete of a past row is refused (409).

### 3.4 API-40.12 live status
- `PUT …/live-status` `{ status, durationHours, note? }` → 200 `{ status, setAt, expiresAt }`, the server's clock.
  `DELETE …/live-status` clears it (204). Each set and clear appends to `live_status_history` (cleared with a
  `cleared_reason` of `PROVIDER`). Refused for an UNMANAGED business (409 `invalid_state_transition`, D037).
- Durations: 03's `1|2|4|8|12|24` against 01's "1, 2, 4 h or until today's hours end, max 12 h" and 02's "1 h, 4 h,
  until closing, 24 h": §9 q7. The schema allows up to 24 h. Until the answer, the build takes 03's list in config
  (`Provider:LiveStatus:Durations`) and leaves "until closing" out.
- `branch.status.set`: OWNER, BRANCH_MANAGER, and CATALOG_EDITOR when delegated (01 §4.7), if 03 §4.5 grants it.

### 3.5 API-40.15 operational status
`POST /v1/provider/businesses/{id}/operational-status` `{ status, reason, reopensOn? }` with If-Match on the business.
ACTIVE, TEMPORARILY_CLOSED (optional `reopensOn`, today or later) or PERMANENTLY_CLOSED (reason required). SUSPENDED
is staff-only and refused here; a SUSPENDED business can't change it. Audited (03 §3.11). Every public branch of the
business gets `BranchUpdated` (search shows "Temporarily closed" and leaves it out of Open now, 01 §4.6) through the
outbox, in batches as ST-051's business events do (§9 q8).

### 3.6 Each write
One transaction: the business `FOR SHARE` then the branch `FOR NO KEY UPDATE` (ST-051's order), the change, a touch of
`branches.updated_at` (ST-040, architect), `BranchUpdated` naming `hours`, `specialHours` or `liveStatus` when the
branch is public, and the availability row through `BranchAvailabilityWriter` in the same transaction (§9 q9: or
leave it to the consumer on `BranchUpdated`, which already rewrites it). Idempotency-Key on the POSTs. No audit row
for hours or live status (03 §3.11 lists none; `live_status_history` is the record), §9 q10.

## 4. Slice b: the shell, the overview and the business profile

- `/provider` reads API-40.1. No business: "Create or claim your business" (links to SCR-WP-02 once it exists, §9
  q1). One business: its overview. Several: the switcher, kept in the URL (`/provider/b/{businessId}`), never in
  storage.
- The role badge shows the caller's roles on the business; pages and actions the role can't use are hidden, and the
  API stays the enforcement (an action the API refuses shows the refusal, `ProviderRefusalNotice` after
  `StaffRefusalNotice`).
- **Overview (SCR-WP-01):** the verification state, the attention list (unpublishable branches with their missing
  checks, a flagged location waiting for staff, an expired live status, missing hours), and "Your listing is free
  forever" (ENT-01). No KPI tiles (§9 q3).
- **Business profile (SCR-WP-04):** name, Kannada name, description (≤ 2000), categories, website (https); edits of
  an unverified business are marked "Not published". Operational state with `ConfirmSheet` for Permanently closed,
  and "These are separate from closing your account" (D036). Logo: ST-203 (media), not here.
- 409/412 on a stale version: "This was changed by someone else – reload to see the latest" (02 §8 says 409; the API
  answers 412 `version_conflict`).

## 5. Slice c: branches

- **List (SCR-WP-05):** §3.1 with the status, the publish checklist's verdict and "Add branch" for an owner.
- **Details (SCR-WP-06):** name, location model, the location by GPS (the browser's geolocation only on a tap,
  foreground, D029; accuracy shown; refused over 100 m) or by the address looked up (API-40.6a, its 20-a-day limit
  shown), service areas (radius, or localities with boundaries), contacts (phones, WhatsApp, email; the email public
  only when the owner ticks "Show this email publicly", ST-041 S-5), publish with the checklist, unpublish and archive
  with reasons. A waiting location shows "Waiting for our team to check this location" and the old point stays public.
- **Privacy preview (LOC-05.2):** built from the provider DTO by the same allowlist the public profile uses; a
  service-area branch shows "No address or map shown publicly" and its covered localities only. "View public
  listing" opens the public profile for a published branch (§9 q11).

## 6. Slice d: hours and live status

- Weekly grid per kind (opening; service and emergency when the branch has them), up to 3 intervals a day,
  overnight marked "next day", "Closed" and "Open 24 hours" per day, copy Monday to the weekdays.
- Holidays and special hours: a list from today, add (date range, closed or special hours, note), delete; "Apply to
  all branches" (02 SCR-WP-07) calls API-40.11 per branch the caller may edit, and says which failed (§9 q12).
- Live status: three large buttons, the durations of §3.4, "Expires at {time}" from the server, and after expiry
  "Not recently confirmed (last: Available, 3 h ago)" (INV-06). No offline queue on the web (that is SCR-MP-04's).

## 7. Concurrency, privacy and security

- Every write: If-Match or a natural key, one transaction, ST-051's lock order. Two hours saves at one version: one
  412. A live-status set and a clear at once: one wins, history records both.
- The branch list and the dashboard never read `branch_private_addresses` except API-40.7 for OWNER and
  BRANCH_MANAGER (unchanged).
- Notes (special hours, live status) are public text: length limits and the phone-shaped refusal (§9 q6).
- The session cookie, the consent gate and the staff factor stay as they are; the provider pages need no staff
  factor.

## 8. Tests

Per slice: unit rules (intervals, overlap, overnight, dates in IST, durations), integration (each endpoint, the
BOLA matrix of every new route with another business's ids → 404, the If-Match and idempotency paths, the event and
availability row, the race of two writes), web component and page tests at 100 %, EN and KN keys present, axe on
each page; guards broken and caught.

## 9. Questions for the reviews

1. **PO:** SCR-WP-02/03 (onboarding and claim status on the web): in ST-053 as a slice, or a new story? Without them
   a new provider can't start on the web.
2. **PO:** SCR-WP-09/10 as slice e of ST-053 after ST-060, or with ST-060's own web work?
3. **PO:** the overview without KPI tiles until ANA-01/02's API exists?
4. **PO/architect:** the branch list (§3.1) has no API id in 03 §4; name it (API-40.6b?) and record it for ST-086.
5. **Architect:** If-Match on API-40.10 (02 §8 says every form uses optimistic concurrency; 03 has none).
6. **Security:** phone-shaped notes refused (ST-040 S-3) or masked; which pattern.
7. **PO:** live status durations and the maximum (01: 1/2/4 h, until today's hours end, max 12 h; 02: 1 h, 4 h,
   until closing, 24 h; 03 and the schema: 1–24 h). Is "until closing" in R0?
8. **Architect:** API-40.15's fan-out to every public branch: the outbox in one transaction or batched jobs.
9. **Architect:** the availability row written in the transaction (the backlog row) or left to the consumer on
   `BranchUpdated` (as publishing does now).
10. **Security:** an audit row for hours, special hours, live status and operational status (03 §3.11).
11. **UX:** the privacy preview and "View public listing" for a draft branch, which has no public page.
12. **UX/PO:** "Apply to all branches" for holidays in R0, and its partial-failure copy.

## 10. Architect review (2026-12-18)

Reviewer: architect. Read against: ReqSec/03 §3.2, §3.11, §4.2, §4.4, §4.5, §5 (events), §6 (SM-03, SM-11),
API-40.1..40.16; ReqSec/01 §2 (ID-03 permission matrix, AC-ID-03.a), §4.6, §4.7; ReqSec/02 §8;
infra/db/migrations/0001 (touch_row, forbid_mutation), 0032; Provider: ProviderScope, BranchAccess, BranchRows,
BranchService, BranchEvents (BranchEventWriter), BranchPublicationService, BranchReaders (BranchAvailabilityReader),
WebRevalidation; Search: BranchAvailability (writer, refresh job), BranchAvailabilityConsumer, SearchIndexer,
SearchDocumentWriter, BranchDocumentSource; developer-notes ST-040 and ST-051; ST-040 design §follow-ups; architect
and developer lessons.

### Verdict: APPROVE WITH CHANGES

### Summary

The slicing, the scope cuts and the per-write shape (business `FOR SHARE` → branch `FOR NO KEY UPDATE` → change →
event in the same transaction) are right and match ST-051. No blocker in the design as such, but several points would
become blockers or rework if coded as written: (1) the availability row should **not** be written in the request
transaction through Search's `BranchAvailabilityWriter`; the `BranchUpdated`/outbox consumer path already does it
(q9); (2) 03 §5 already names the two events this story produces, `LiveStatusChanged` (EVT-11) and
`BusinessOperationalStatusChanged` (EVT-13); the design substitutes `BranchUpdated` for both, and for operational
status a per-branch fan-out inside the API transaction (q8); (3) the live-status write as specified fails for 24 h
durations against `ck_live_exp`; (4) API-40.15 has nowhere to store `reopensOn`/`reason` and no audit action in
§3.11, although the design says it does; (5) AC-ID-03.a names `PUT …/hours` itself and expects 403 + `AUTHZ_DENIED`,
which contradicts the 404 rule the design and ST-051 use; (6) the editors have no provider read of hours, special
hours and live status (a draft branch has no public profile); (7) the privacy preview is planned client-side from the
provider DTO, which 02 §8 rules out.

Concurrency traced (design level; no code yet): 0 in-process locks, 0 caches/singletons with state; transactions:
hours PUT, special-hours POST/DELETE, live-status PUT/DELETE (each: business FOR SHARE → branch FOR NO KEY UPDATE →
child rows → touch → outbox), operational status (business FOR NO KEY UPDATE → outbox, no branch locks), and the
consumers (availability: `branch_availability` FOR UPDATE in id order → `hours_patterns` → `search_documents`;
indexer: `search_index_state` → plain provider reads → `branch_availability` FOR SHARE → documents). No cycle is
possible in either q9 option because no search-side writer ever waits on a provider row lock (all provider reads in
Search's sources and `BranchAvailabilityReader` are plain MVCC SELECTs; grep shows no `FOR SHARE/UPDATE` there). The
in-transaction option still couples request latency and provider lock hold time to the search queue (F1).

### Findings (most severe first)

**F1 [MAJOR] §3.6 / q9: the availability row written in the request transaction through `BranchAvailabilityWriter`.**
The writer is Search-module code (`Search/BranchAvailability.cs`); Provider calling it needs a new Search.Contracts
surface and makes a provider request write `search.branch_availability`, `search.hours_patterns` and every
`search.search_documents` row of the branch (the `UPDATE … WHERE document.branch_id = …` includes offer documents once
Catalog lands: thousands of rows for a big shop, on every live-status tap). The API transaction would then hold the
business `FOR SHARE` and the branch while it waits behind the daily refresh batch (200 rows `FOR UPDATE`, 1.3–1.7 s
measured) or an indexer delivery holding the row `FOR SHARE`; a claim decision or publish on the business waits in
turn. No deadlock (see summary), but ARC-02.1/02.3, ARC-04 (async side effects via outbox), ADR-05 (OpenSearch later
needs the async path anyway) and the owner's "search speed first" all point the other way. → Leave it to
`BranchAvailabilityConsumer` (outbox, `search-index` queue), as publishing does; the cost is index lag (target 60 s).
Update the backlog row's follow-up and developer-notes ST-051 line "ST-053's hours and live-status writes either send
`BranchUpdated` or call the same writer". (ARC-02.1, ARC-04, CS-45, CS-47)

**F2 [MAJOR] §3.4, §3.5, §3.6 / q8: event names and shape differ from 03 §5.** 03 has EVT-11 `LiveStatusChanged`
(branchId, status, setAt, expiresAt or cleared; consumer Search) and EVT-13 `BusinessOperationalStatusChanged`
(businessId, from, to, reasonCode; consumers Search, Notifications P1). → (a) Hours and special hours: `BranchUpdated`
with new `BranchChangedFields.Hours`/`SpecialHours` (contract snapshot updated). (b) Live status: `LiveStatusChanged`,
consumed by `BranchAvailabilityConsumer` and `WebRevalidationConsumer` only; the indexer has nothing to re-derive
(the document's `live_available_until` is written by the availability writer), so `BranchUpdated` would buy a
pointless branch-document reindex per tap. (c) Operational status: **one** `BusinessOperationalStatusChanged` in the
API transaction (aggregate Business), and the consumers fan out to the business's public branches exactly as they do
for `ProviderVerified` today (`BranchDocumentSource.DocumentsChangedByAsync`, `WebRevalidationConsumer`; add it to
`BranchAvailabilityConsumer`, which today handles only `BranchUpdated` and must list the business's public branches).
Bounded by `MaxBranchesPerBusiness` = 50 ≤ `MaxDocumentsPerEvent` = 200, so one delivery is fine now; write in the
design that the future offer source must answer this event with batched jobs (like `CategoryReindexJob`), because a
business's offer documents will exceed 200. Note the business `version` moves, and the branch document's source
version is branch + business version, so the reindex is required, not optional. (03 §5, ARC-04, CS-42)

**F3 [MAJOR] §3.6: the `updated_at` touch on every live-status write.** `platform.touch_row` sets `version + 1`
(0001), so each live-status set/clear moves the branch version: an owner's open hours or branch-details form
(If-Match on the branch version) gets 412 whenever a manager taps "Busy" on the phone, and with `BranchUpdated` each
tap reindexes the branch. The touch was asked by ST-040's follow-up only so `lastUpdatedAt` moves when a row is
**deleted**. → Keep the touch for hours (PUT replaces rows) and special-hours DELETE/POST; do **not** touch the branch
for live status: `lastUpdatedAt` already takes `branch_live_status.set_at` (ST-040 design row 103), and a clear not
moving "last updated" is acceptable (record that in the design and amend the ST-040 follow-up). Every write response
returns the new branch version (ETag) so the web keeps its If-Match current. (CS-47, 02 §8)

**F4 [MAJOR] §3.4: 24 h live status will violate `ck_live_exp`.** `set_at` defaults to `now()` (transaction start);
if the service computes `expiresAt = clock.UtcNow + duration` after `BEGIN`, a 24 h set has
`expires_at > set_at + 24h` by milliseconds and fails with 23514 (and any app/DB clock skew breaks shorter ones the
other way round in tests). → Compute both in one statement on the database clock:
`INSERT … (set_at, expires_at) VALUES (now(), now() + make_interval(hours => @durationHours)) ON CONFLICT (branch_id)
DO UPDATE … RETURNING set_at, expires_at`, and return those values ("the server's clock"). Test the 24 h case.

**F5 [MAJOR] §3.4: `live_status_history` shape vs SM-11, and its lifetime.** SM-11 (03 §6) says a row goes to history
when it leaves the current table: "set again resets", expiry "row deleted to history with `cleared_reason=EXPIRED`",
cleared by provider, forced clear on UNMANAGED. The design writes history "on each set and clear", which records a
clear without a clear time (the table has no `cleared_at`; `expires_at` is NOT NULL). → Follow SM-11: on a set over an
existing row, insert the old row with `cleared_reason = 'REPLACED'`; on DELETE, insert it with `'PROVIDER'`. Decide
and record the expiry part: ST-040's profile and the overview's "Not recently confirmed (last: Available, 3 h ago)"
read the **expired row in `branch_live_status`** (INV-06), so an EXPIRED sweep (which `ix_live_expires` was made
for) would break them unless they then read history (which has no index on `branch_id`). Recommendation: no sweep in
ST-053, expired rows stay current, deviation from SM-11 recorded in the decision log. Also: name the
`cleared_reason` values (a CHECK in the new migration); the table is append-only (`forbid_mutation` on UPDATE OR
DELETE) and unbounded with no retention, and `set_by` is a user id: ask security-privacy how account deletion
(EVT-04) treats `set_by` in an append-only table (lesson: find what deletes the rows). (03 SM-11, INV-06, DPDP)

**F6 [MAJOR] §3.5: API-40.15 has no storage and no audit action.** `provider.businesses` (0032) has no `reopens_on`
and no operational reason column; 01 §4.6 and SCR-WP-04 show "optional reopening date" publicly. 03 §3.11's audit
list has **no** operational-status action, although the design says "Audited (03 §3.11)". → New additive migration
(0056: `reopens_on date`, `operational_reason_code text` with a CHECK), a new audit action (e.g.
`BUSINESS_OPERATIONAL_STATUS_CHANGED`, category GENERAL) and EVT-13's `reasonCode`, all recorded for ST-086. Make
`reason` a code from a list, with any free text in the audit row only (public text otherwise needs the DEC-032
check). State the transitions from SM-03: `ACTIVE ↔ TEMPORARILY_CLOSED`, `ACTIVE|TEMPORARILY_CLOSED →
PERMANENTLY_CLOSED`; PERMANENTLY_CLOSED → ACTIVE is **not** in SM-03 (one-way for the owner; the ConfirmSheet must
say so), SUSPENDED staff-only. SM-03 says "(evidence/owner or moderator report)" and `evidence_references` has a
`case_type 'OPERATIONAL_STATUS'`, and SCR-WP-04 calls it a "request": ask the PO whether an owner's PERMANENTLY_CLOSED
is immediate or reviewed. Say whether `reopensOn` reopens automatically (recommend not in R0: displayed only, and the
attention list prompts the owner after the date). Lock: business `FOR NO KEY UPDATE` (`BusinessLock.ForUpdate`), no
branch locks, so it can't invert the branch writes' order; If-Match on the business version (02 §8; 03 shows none →
record).

**F7 [MAJOR] §3.2–§3.4, §7: permissions and the 403/404 answer.** AC-ID-03.a (01) names this exact endpoint: "staff
assigned to branch A, `PUT /v1/provider/branches/{B}/hours` → `403` … and an audit `AUTHZ_DENIED` event". ST-051 (and
this design) answer 404 for anyone who may not edit the branch; `AUTHZ_DENIED` exists nowhere in code or §3.11. →
Put it to the PO/security as a question (same-business staff → 403 + `AUTHZ_DENIED`, cross-business → 404 per
API-04.2), or record a decision that the 404 rule supersedes the AC. Code consequences to list in §3: add
`branch.hours.edit` and `branch.status.set` to `ProviderPermissions`; `ProviderScope.Grants` maps BRANCH_MANAGER only
to `branch.profile.edit` today, so `branch.*` must be generalised; `BranchAccess.ReadAllowedAsync` and the short
`LockAsync` hard-code `BranchProfileEdit` and must take the endpoint's permission (else the first check and the locked
check disagree); CATALOG_EDITOR "if delegated" needs `role_assignments.permissions` (exists in 03 §3.1) carried on
`ProviderRole` (Identity.Contracts has only `Role, BranchId`). Nothing grants delegated permissions until API-40.16,
so either plumb it now (additive, tested with a seeded row; CATALOG_EDITOR rows always carry `branch_id`, `ck_scope`)
or leave a TODO naming the team story. (ID-03, API-04.2)

**F8 [MAJOR] §3, §6: no provider read for the hours, special-hours and live-status editors.** API-40.10/40.11/40.12
are writes only; the public profile (ST-040) answers 404 for a DRAFT or HIDDEN branch and hides live status for a
closed or unmanaged business. → Add `hours` (all kinds), `specialHours` (from today, IST) and `liveStatus` (incl.
`isCurrent`, `setAt`, `expiresAt`) to `ProviderBranchDto` (API-40.7 GET), which already carries the `version` the
forms send as If-Match; record in 03 via ST-086.

**F9 [MAJOR] §5 privacy preview (LOC-05.2, q11).** 02 §8 requires the preview "rendered from the **public projection
API**, so a privacy leak would be visible in testing". Rebuilding it in the web from the provider DTO duplicates the
allowlist in TypeScript, and a leak in the server's public projection would not show. → A provider-scoped
`GET /v1/provider/branches/{id}/public-preview` that runs the server's public profile builder (`ProfileBuilder`) on
the branch whatever its status and returns exactly the public DTO; draft branches then have a preview too (answers
q11's architecture half). Escalate to security-privacy. (LOC-05.2, ARC-02.5)

**F10 [MINOR] §3.2: "Replaces every row of the kinds sent" cannot remove a kind.** A branch dropping its EMERGENCY
schedule sends no EMERGENCY intervals, so its rows stay. → PUT replaces the whole weekly schedule (all kinds), as PUT
reads in 03; or add an explicit `kinds[]`. Spell out the Sunday→Monday wrap of an overnight interval in the overlap
rule, and that a close of `00:00` after a later open equals `24:00`. Bind `24:00` as `TimeSpan`/text, not `TimeOnly`
(developer-notes: `TimeOnly` can't hold it).

**F11 [MINOR] §3.1 branch list.** (a) The overview's attention list shows "unpublishable branches with their missing
checks" and "missing hours", but the list returns `isPublishable` without the list → return the checklist's error
codes (`publishBlockers[]`) and `hasHours`. (b) One set-based query for all branches (no `PublishFactsAsync` per
branch: N+1). (c) Say what a CATALOG_EDITOR sees (their branches; slice e needs it). (d) q4: name it
`GET /v1/provider/businesses/{id}/branches` and give it the next free id in 03 §4.10 (API-40.6b is fine, or 40.7a as
the list beside the read); record for ST-086. `liveStatus` suppressed for UNMANAGED, as everywhere.

**F12 [MINOR] §3.3 special hours.** The overlap check is check-then-insert: it is race-safe only because both POSTs
hold the branch `FOR NO KEY UPDATE` (§3.6); say so (an `EXCLUDE USING gist` with `btree_gist` is the alternative).
Define "past" as `date_to < today (IST)`: a running closure must stay deletable, or an owner can't reopen early. Cap
future rows per branch (config) so the list and the 8-day availability read stay bounded. `DELETE …/{sid}` must match
`sid` to `{id}` (404 otherwise, in the BOLA matrix). Idempotency-Key on the POSTs matches 02 §8 but 03 marks "—":
record.

**F13 [MINOR] §3.3/§3.4 notes, q6.** The rule exists: DEC-032 (ST-050) refuses phone, email or chat-link text in a
business's public text with `422 contact_details_not_allowed`, implemented in `SharedKernel/ContactText.cs`. → Reuse
it for both notes (refuse, don't mask); live-status note ≤ 140 (0032), special-hours note ≤ 200. Per the architect
lessons, test it with Kannada/Devanagari digits, spaces, dashes, a trailing line break.

**F14 [MINOR] §3.4.** Live status on a TEMPORARILY/PERMANENTLY_CLOSED or SUSPENDED business is never shown
(`ProfileBuilder.IsClosed`): refuse it with the UNMANAGED case. Repeated identical taps: a set with the same status
and duration within a short window could be a no-op, or put the route under a per-user rate limit (03 §4.3), since
each set writes history, an outbox row, an availability rewrite and a web revalidation job.

**F15 [MINOR] §2 slicing.** Slice a carries five endpoints, the list, permission plumbing, a migration and three
consumer changes: split it, e.g. a1 = permissions, hours, special hours, branch list, provider read (F8, F10–F12);
a2 = live status, operational status, migration 0056, EVT-11/EVT-13 and their consumers (F2–F6). Slice c needs the
branch list, so it depends on a (a1), not only on ST-051.

**F16 [NIT] §3.4.** UNMANAGED refusal: 03 §4.2 has `invalid_state_transition` as **422**, not 409.

### Answers to the §9 questions

- **q4 (branch list id):** `GET /v1/provider/businesses/{id}/branches`, next free id in §4.10 (API-40.6b acceptable),
  with the F11 fields; record for ST-086.
- **q5 (If-Match on API-40.10):** Yes, on the **branch** version (hours are part of the branch aggregate; the per-row
  `version` of `branch_hours` is meaningless under a replace). 428 when missing, 412 when stale, the response carries
  the new version. Not on live status (last writer wins is the intended semantics, F3) and not on special-hours POST
  (Idempotency-Key + overlap check); special-hours DELETE needs none.
- **q8 (operational-status fan-out):** neither N `BranchUpdated` in the API transaction nor Provider-side batch jobs:
  one EVT-13 `BusinessOperationalStatusChanged` in the transaction; Search, the availability consumer and web
  revalidation fan out on their own deliveries as for `ProviderVerified` (≤ 50 branches now); the future offer source
  batches (F2).
- **q9 (availability row in the transaction or by the consumer):** the consumer (F1).
- **q6 (security):** reuse DEC-032's `ContactText` and `contact_details_not_allowed` (F13).
- **q10 (security):** an audit row for operational status, yes (privileged, public effect; needs the new action, F6).
  Hours and special hours: none beyond the event is needed for ARC-05; live status: `live_status_history` is the
  record. `AUTHZ_DENIED` is the separate question in F7.
- **q11 (UX):** the preview endpoint of F9 makes a draft's preview possible; "View public listing" only for a
  published branch.
- **q12 (UX/PO):** a client loop over API-40.11 is fine at ≤ 50 branches, each call its own transaction and its own
  Idempotency-Key; no bulk endpoint needed.
- **q7 (PO):** architecturally, keep the durations in config as planned; "until closing" needs the server to compute
  the end from today's intervals (cap at the 24 h CHECK) and is cheap to add later.

### Follow-ups (non-blocking)

- At code review, trace the new consumer registrations to the **worker** host's `Program.cs` (EVT-11/EVT-13 in
  `BranchAvailabilityConsumer`, `WebRevalidationConsumer`, `BranchDocumentSource`) (architect lesson on host
  registrations).
- Race tests (CS-48): two hours PUTs at one version (one 412); special-hours overlapping POSTs (one 409); set vs clear
  of live status (history has both, current row matches the winner); operational status vs a sibling branch write
  (no deadlock, business version moved once).
- developer-notes ST-051: "`hours_missing` is always a warning until ST-052 adds the hours endpoint" names the wrong
  story; update when slice a lands, with the F1 decision.
- ST-086: record the branch-list endpoint, the ProviderBranchDto additions, If-Match on API-40.10/40.15, Idempotency
  on the POSTs, migration 0056 columns, the audit action, `cleared_reason` values and the SM-11 deviation.

## 11. Security review (2026-12-18)

In `Docs/security/reviews/ST-053.md`: APPROVE WITH CHANGES, S-1..S-7 MEDIUM, S-8..S-11 LOW.

## 12. UX review (2026-12-18)

Design: `Docs/design/ST-053-provider-dashboard.md` (DRAFT 2026-12-18). Reviewer: ux-localization.
Sources checked: ReqSec/02 §0.2 (UX-INV-04/06/08/09/11/12), §1.1–1.4, §2, §3, §4.3, §8, SCR-MP-01/02/04, §11;
ReqSec/01 §4.1, §4.4, §4.6, §4.7, INV-06, LOC-05.x, ENT-01; ReqSec/03 SM-03, API-40.12, API-21.1, 0032 tables;
web `app/(console)/layout.tsx`, `app/(console)/provider/page.tsx`, `components/admin/StaffRefusalNotice.tsx`,
`components/admin/branches/*`, `components/profile/*`, `lib/i18n.ts`, `lib/copy-profile.ts`, `lib/hours-text.ts`.
Lessons file: no lessons recorded yet; nothing to check against.

### Verdict: APPROVE WITH CHANGES

The slicing, the role handling (hide plus handle the server's refusal, UX-INV-11), the no-KPI overview and the
"Not recently confirmed" handling are right. One BLOCKER (the privacy preview's source) and the MAJORs below must
be folded into the design before slices b–d are coded. Slice a (backend) can start; nothing below changes its
contract except B1 (a preview read) and the minor note on the live-status note field.

### Findings

#### BLOCKER

**B1 SCR-WP-06 privacy preview: built in the browser from the provider DTO (§5) → render it from the server's
public projector (LOC-05.2/05.3, UX-INV-04, 02 §8).** 02 §8 says the preview is "rendered from the public projection
API, so a privacy leak would be visible in testing". A client-side copy of the allowlist can drift from the real
projector, and then a panel labelled "what customers will see" says something untrue about privacy: a trust/privacy
mislabel. Fix: a read such as `GET /v1/provider/branches/{id}/public-preview` (roles as API-40.7) that runs the
same `PublicBranchDto` builder as API-21.1 on the branch's current state, draft or published, and the web renders it
with the public profile components (`ProfileView` parts: `ProfileLocation`, `ProfileHours`, `ContactActions` in a
non-clickable preview mode). Add the endpoint to the LOC-05.3 privacy regression set (no `point`, no address, no
private address for SERVICE_AREA_ONLY). If the architect refuses a new read, drop the word "exactly" and label the
panel "Preview" with no claim of identity; the BLOCKER stands until one of the two is chosen.

#### MAJOR

**M1 Shell: no locale for the dashboard (UX-I18N-01, NFR-11.4, D013).** `(console)/layout.tsx` hard-codes
`<html lang="en">` and has a TODO naming ST-053; `/provider/*` has no `[locale]` segment and the design never says
how the language is chosen. Fix, in slice b: resolve account language → `Accept-Language` → `en`; a language
switch in the shell ("ಕನ್ನಡ" / "English", reuse `nav.otherLanguage`) that saves to the account; `<html lang="kn">`
when Kannada; the Kannada font stack and line-height ≥ 1.5 (UX-DS-10/11). The admin console stays English. All
provider copy through `t()`; no page-local English label maps like `components/admin/branches/labels.ts`.

**M2 SCR-WP-04 Permanently closed: the consequences and irreversibility are not specified.** SM-03 has no
`PERMANENTLY_CLOSED → ACTIVE`; the public profile turns Call and Directions off (`profile.permanentlyClosedBody`);
every public branch is affected. The ConfirmSheet must say all three, plus D036's "not your account". Copy below
(`wp.profile.closeSheet.*`). The reason is a required field inside the sheet, the destructive button names the
action, initial focus is on the safe button. Also say in the design what the API answers to `ACTIVE` from
PERMANENTLY_CLOSED (expected: refused, 409 `invalid_state_transition`) and show that state read-only with "Contact
support to reopen".

**M3 ConfirmSheet does not exist in web yet (02 §1.2).** No component in `web/src/components`. Specify it in slice
b: native `<dialog>` opened with `showModal()`, `aria-labelledby` the title, `aria-describedby` the body, focus
trapped, Esc and Cancel close, focus returns to the trigger, initial focus on the safe action, buttons ≥ 44×44 px
and wrapping (no truncation in Kannada), never `window.confirm()`. Use it for: Permanently closed, Archive branch,
Unpublish branch. Deleting a holiday row does not need a sheet: delete with a 10 s "Undo" in a `role="status"`
line instead (cheaper for the user, same safety).

**M4 SCR-WP-01 verification state can dead-end (PROV-02/03; q1).** Without SCR-WP-02/03 a REJECTED,
INFO_REQUESTED or DRAFT business has no next step on the web. Each state needs a next action even if it points
elsewhere: DRAFT "Not submitted yet" → "Finish and submit in the itsNearby app"; PENDING "Being checked, usually
within 3 working days" (PROV-03.5, PROVISIONAL); INFO_REQUESTED/REJECTED show the reason note the API gives
(PROV-03.1) and "Respond in the itsNearby app" until SCR-WP-03 exists; SUSPENDED "Contact support" with editing
controls read-only. Raise with PO alongside q1.

**M5 Unsaved input on 412, 401 and navigation (UX-ST-08, 02 §8).** The hours grid can hold 21+ intervals of edits.
On 412 do not reload over the user's input: show the banner "This was changed by someone else…" with "Reload the
latest" (which warns "Your unsaved changes will be lost") and keep the form until they choose. On 401: silent
refresh once, then sign-in with the form kept (sessionStorage for the form state of that page only, cleared on
save or sign-out). A `beforeunload` prompt and an in-app "You have unsaved changes" guard on the switchers.

**M6 SCR-WP-07 weekly hours grid: accessible structure not specified (WCAG 2.2 AA, UX-A11Y-01/04/06/09).** Spec
below (§Per-screen, SCR-WP-07). Key points: per-day `fieldset`/`legend`, a three-way choice per day (Closed / Open
at set times / Open 24 hours) instead of an empty-row-means-closed convention, native time inputs with visible
labels, a spoken and visible echo of each interval in the UI language ("9:00 AM – 1:00 AM next day"), an error
summary that receives focus on save, no drag interactions (2.5.7).

**M7 SCR-WP-08: an expired status must never keep its "current" look on the dashboard either (INV-06,
UX-INV-08, UX-DS-03).** A provider leaves the tab open; at `expiresAt` the selected button must lose its pressed
state and the panel switch to `trust.notRecentlyConfirmed` without a reload. Use the server's `isCurrent` from the
last read, and a client timer only to flip to expired at the server's `expiresAt` (the documented offline
exception in spirit); refetch on window focus. Same rule for the list's `liveStatus` column on SCR-WP-05 and the
attention list.

**M8 "Apply to all branches" (q12) needs a selection step and a per-branch result.** See the answer to q12 below.

#### MINOR

- **N1 Description limit conflict:** 01 §4.1 says ≤ 1000, 02 §8 and the design ≤ 2000. Ask PO; the counter copy
  takes `{max}` from config either way.
- **N2 Emergency details:** 02 SCR-MP-04 has "emergency availability toggle with hours/phone"; the design has
  hours only. Either add an emergency phone (contacts kind) or record that R0 has none. UX copy explains that
  emergency hours show as "Emergency service" separately (01 §4.6).
- **N3 Live-status note:** API-40.12 takes `note?` but `PublicBranchDto.liveStatus` has no note, so nobody would
  see it. Leave the note out of the UI in R0 (a field whose audience is unknown misleads); if it is ever shown
  publicly, label it "Shown to customers".
- **N4 Special-hours note** is public (`ProfileHours` renders it): label the field "Note for customers (optional)"
  with the hint not to type phone numbers, and map the phone-shaped refusal (q6) to a field error.
- **N5 404 and 403 on a branch or business URL:** API-04.2 answers 404 for another business's ids; the UI shows
  one message for both ("We can't find this branch, or you don't have access to it") so the page never confirms
  existence.
- **N6 Attention list "expired live status":** statuses expire by design every few hours; listing every expiry
  makes the list permanent noise. Show it only for a branch whose status expired within the last 24 h, as an
  information row that does not count toward the "{n} things need attention" total.
- **N7 Web GPS on a desktop:** the browser's location on a home PC places the shop at home. Label the button "I'm
  at my shop now – use my location" (02 SCR-MP-02 wording) with the hint "Use this only when you're at your shop";
  show the accuracy; >100 m refused with the 02 copy; denied permission → "Location is blocked in your browser. Use
  your address instead." (D029, UX-INV-12: read only on the tap.)
- **N8 Analytics:** fire `live_status_set` (02 §3, scoped ids, no note text, no GPS). No other provider events are
  named for these screens; add none ad hoc.
- **N9 Times and dates:** 12-hour with localised AM/PM (UX-I18N-07) through `lib/hours-text.ts`; `24:00` shown as
  "Midnight" / "ಮಧ್ಯರಾತ್ರಿ"; "today" in IST; weekday and month names from `Intl` for `kn-IN`; Western numerals.
- **N10 Past special-hours rows** can't be deleted (§3.3): don't offer Delete on them; show them under a collapsed
  "Past" heading, not mixed with upcoming rows.
- **N11 Live status while the business is TEMPORARILY_CLOSED or the branch is a draft:** customers see "Temporarily
  closed" or nothing. Disable the buttons with the reason ("Your business is marked temporarily closed. Customers
  see that instead of a status.") rather than accept a status no one sees.
- **N12 Role badge and status chips:** text plus icon, not colour alone (UX-DS-01); the badge reads "Your role:
  Owner" to screen readers.
- **N13 Copy keys:** the repo uses camelCase segments without a surface prefix (`results.countMore`,
  `trust.notRecentlyConfirmed`), while 02 §2.1 asks for a surface (`wp`). Use `wp.<screen>.<element>` with the
  repo's camelCase segments, in a new `lib/copy-provider.ts` spread into `i18n.ts` like `copy-profile.ts` (typed, so
  a missing Kannada key fails the type check). Reuse `trust.*`, `live.*`, `hours.*`, `err.*`, `results.slow`; do not
  duplicate them under `wp.*`.

### Answers to §9

**q11 (privacy preview and "View public listing" for a draft branch).** Show the preview for drafts: before
publishing is exactly when the provider needs it. Rendered from the server projector (B1) with the heading
"Preview – this branch isn't published, so customers can't see it yet". "View public listing" is not shown as a
link for a draft (a link to a 404 is a broken promise); in its place the line "Not published" with "Publish"
when the checklist passes. For a published branch with a location waiting for staff, the preview shows the old
public point/address (what customers really see) and the note "Waiting for our team to check this location.
Customers still see the previous location." For an unverified business whose edits are in the private draft
(PROV-02.1), the preview shows the public listing as it is, with "Your changes are not published yet" above it.

**q12 ("Apply to all branches" in R0, partial-failure copy).** Yes for R0 from the user's side: a holiday such as
Diwali hits every branch, and 02 §8 lists it. But not as a blind "all":
1. After filling the holiday, a checkbox "Also add to other branches" reveals a list of the branches the caller may
   edit, all ticked, each with its name and locality ("Add to {n} branches"). A branch manager sees only their
   branches, so the wording is never "all branches" for them.
2. Each branch gets its own Idempotency-Key, kept for retries, so "Try again" never adds a row twice.
3. Result, in a `role="status"` region, then focus moved to its heading:
   - all ok: "Added to all {n} branches."
   - partial: "Added to {done} of {total} branches." then a list of the others, each with its reason:
     "already has a holiday or special hours on these dates" (409, with "View" linking to that branch's list),
     "you can't edit this branch" (403/404), "couldn't reach itsNearby" (network/5xx); and "Try again for these"
     for the retryable ones only.
   - none: same list, heading "Not added to any branch."
4. The current branch's row is created first and reported separately, so the user always knows whether the page
   they're on has it.

**q3 (overview without KPI tiles), user's view.** Agree. No tiles is better than tiles with "0" or "—": a new
provider reading "0 profile views" concludes the product doesn't work, and a placeholder tile is clutter. Don't add
a "coming soon" tile either. When ANA-01/02 lands, the tiles follow 02 §8 with the definitions on hover/focus, the
word "clicks" (UX-INV-06), "<5" for low samples (UX-AN-04). The free-tier card and the attention list carry the
page meanwhile.

**q7 (live-status durations), user's view.** Shopkeepers think "till I close" and "for an hour or two", not "8 h"
or "24 h". Recommend: 1 h, 2 h (default), 4 h, and "Until closing ({time})" when today's hours give a close within
the maximum; maximum 12 h (01 §4.7). A 24 h status is almost always stale by the evening, which works against
INV-06. Whatever the list, each option shows its end time ("2 hours – until 6:30 PM"), because the end time is
what the provider actually decides. If "until closing" is out of R0, show 1/2/4/8/12 h with end times and keep the
config list short; the UI must not offer 24 h even though the schema allows it. Overnight shops: "until closing"
uses the next day's close time and says "until 2:00 AM (tomorrow)".

### Per-screen spec

Common to every screen (02 §1.4):

| State | Behaviour | Key |
|---|---|---|
| Loading | Skeleton of the final layout; after 8 s "Still loading… slow connection" + Try again | `results.slow`, `wp.common.retry` |
| Error | Mapped message, Try again for reads, "Details" with the reference id | `wp.common.loadFailed`, `results.details`, `results.reference` |
| Offline | Banner; all Save/Set buttons disabled with the reason; no queue on the web | `wp.common.offline` |
| Permission / not found | One message for 403 and 404; link to the dashboard; role cache refreshed | `wp.common.noAccess`, `wp.common.backToDashboard` |
| Signed out | Sign-in gate keeping returnTo; form state kept (M5) | `wp.common.signIn`, `wp.common.signedOut` |
| Stale (version) | 412 banner, form kept (M5) | `wp.common.changedElsewhere`, `wp.common.reloadLatest` |
| Rate limited | Countdown (429) | `results.tryAgainIn` |
| Unsaved changes | Guard on navigation and switchers | `wp.common.unsaved` |

Shell: business switcher (in the URL), branch switcher (scoped), role badge, breadcrumb, language switch, "View
public listing" (published branches only). Landmarks: `header`, `nav` (aria-label "Business menu"), `main`; skip
link; page `h1` is the page name, the business name sits in the switcher.

#### SCR-WP-01 Overview

States: no business → empty state with "Create or claim your business" (points to the app until SCR-WP-02, q1);
several → switcher; one → overview. Suspended → read-only banner. Sections in order: verification card (M4),
"Needs your attention" list (each row a link to the fixing page, `ul` with a count in the heading), free-tier card
(ENT-01, UX-INV-09: never hidden). No KPI tiles (q3).

#### SCR-WP-04 Business profile

Fields: name, Kannada name, description with a live counter (`aria-live="polite"` only when within 10% of the
limit), categories, website (https). Unverified: each changed field and the page carry "Not published" with the
reason line (two variants: a new draft business vs a claimed existing listing). Operational status: a radio group
(Open / Temporarily closed with optional reopen date / Permanently closed → ConfirmSheet, M2) and the line
"These are separate from closing your account" (D036). Logo out of scope (ST-203).

#### SCR-WP-05 Branches

A table on wide screens, a list of cards under 600 px; columns: name (link), status chip (Published / Draft – not
published), location type, locality (never an address for SERVICE_AREA_ONLY), ready-to-publish verdict, live
status (M7). Empty: owner → "No branches yet…" + Add branch; branch manager with none → "You don't manage any
branch of this business yet." Add branch only for the owner (hidden otherwise; the API still decides).

#### SCR-WP-06 Branch details

Sections with `h2`: Location type, Location (GPS on tap, N7; or address with the look-ups-left line), Service area
(localities with boundaries only; `locality_boundary_missing` mapped to a field error), Contacts (email public only
when ticked, default unticked), Publish checklist (each missing item a link to its field), Privacy preview (B1,
q11), Unpublish / Archive (ConfirmSheet with a required reason). Private address field with lock icon and
"Private – never shown to customers". A waiting location shows the waiting line.

#### SCR-WP-07 Hours, holidays, emergency

Weekly grid, one section per kind present (Opening; Service; Emergency) with `h2`, not tabs. Per day:
- `fieldset` with `legend` = weekday name (Intl, UI language).
- Radio group: "Closed" / "Open at set times" / "Open 24 hours". Only "Open at set times" shows intervals.
- Each interval: two native `input type="time"` with visible labels "Opens" / "Closes", inside a group labelled
  "{day}, time range {n}"; below them a text echo in the UI language from `hours-text`, with "next day" when the
  close is before the open; a "Remove" button labelled "Remove {day} {from}–{to}".
- "Add hours for {day}" button; at 3 it is disabled with the visible hint "Up to 3 time ranges a day".
- "Copy Monday's hours to Tuesday–Friday" (and "…to all days") above the grid; after use, a `role="status"` line
  "Copied to Tuesday–Friday" with Undo (WCAG 3.3.7 redundant entry).
- Errors: inline under the interval, `aria-describedby`, `aria-invalid`; on Save failure an error summary at the top
  with links to each field receives focus. Messages: same time, overlap (naming the other range), incomplete.
- Save is one button for the whole kind; success line in `role="status"`.
- 200% zoom / 320 px: each day stacks; no horizontal scroll; Kannada labels wrap.

Holidays and special hours: upcoming list (date range, kind, hours, note) with Delete + Undo (N10); add form: from
date, to date (≤ 365 days ahead, error copy), kind radio (Closed all day / Different hours / Emergencies only), times
when not closed, note for customers (N4), "Also add to other branches" (q12).

#### SCR-WP-08 Live status

Order: current state line, duration choice, the three status buttons, Clear.
- Current line: active → "{status} until {time}" (`live.*` wording + `wp.status.until`); none → "No status set.
  Customers see only your hours."; expired → `trust.notRecentlyConfirmed` treatment, amber outline + clock icon +
  text "Not recently confirmed (last: {status}, {time})" (01 §4.7, INV-06).
- Duration: radio group "For how long?" with end times (q7); default 2 h.
- Buttons: three large buttons (≥ 44 px high, full width on mobile), each icon + text, `aria-pressed="true"` on the
  current one only while it is current (M7). A tap sets the status immediately with the chosen duration (one step;
  correction is just another tap). While sending: the button shows busy, others disabled. Result in `role="status"`:
  "Status set: Busy until 6:30 PM. After this time customers see “Not recently confirmed”." The time is the
  server's `expiresAt`.
- Clear: secondary button "Clear status", no sheet; result "Status cleared".
- Disabled states: offline, temporarily closed business, draft branch (N11), unmanaged (API refuses; show
  `err` mapping).

### Copy (EN + KN drafts, DEC-031: drafts until a fluent reader confirms)

Reused, not redefined: `trust.notRecentlyConfirmed`, `trust.verifiedProvider`, `live.AVAILABLE|BUSY|UNAVAILABLE`,
`hours.title`, `hours.special`, `hours.allDay`, `hours.closedDay`, `hours.emergencyOnly`, `hours.notProvided`,
`profile.temporarilyClosed`, `profile.permanentlyClosed`, `card.servesYourArea`, `results.slow`, `results.details`,
`results.reference`, `results.tryAgainIn`, `nav.otherLanguage`, `err.NETWORK`, `err.GENERIC`.

| Key | EN | KN (draft) |
|---|---|---|
| wp.common.retry | Try again | ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ |
| wp.common.loadFailed | We couldn't load this. Try again. | ಇದನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| wp.common.offline | You're offline – changes can't be saved now. | ನೀವು ಆಫ್‌ಲೈನ್‌ನಲ್ಲಿದ್ದೀರಿ – ಈಗ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲು ಆಗುವುದಿಲ್ಲ. |
| wp.common.noAccess | We can't find this page, or you don't have access to it. | ಈ ಪುಟ ಸಿಗುತ್ತಿಲ್ಲ, ಅಥವಾ ಇದನ್ನು ನೋಡಲು ನಿಮಗೆ ಅನುಮತಿ ಇಲ್ಲ. |
| wp.common.backToDashboard | Back to your dashboard | ನಿಮ್ಮ ಡ್ಯಾಶ್‌ಬೋರ್ಡ್‌ಗೆ ಹಿಂತಿರುಗಿ |
| wp.common.signIn | Sign in to manage your business | ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ನಿರ್ವಹಿಸಲು ಸೈನ್ ಇನ್ ಮಾಡಿ |
| wp.common.signedOut | You were signed out. Sign in again – what you typed is kept. | ನೀವು ಸೈನ್ ಔಟ್ ಆಗಿದ್ದೀರಿ. ಮತ್ತೆ ಸೈನ್ ಇನ್ ಮಾಡಿ – ನೀವು ಟೈಪ್ ಮಾಡಿದ್ದು ಉಳಿದಿರುತ್ತದೆ. |
| wp.common.changedElsewhere | This was changed by someone else – reload to see the latest. | ಇದನ್ನು ಬೇರೆಯವರು ಬದಲಾಯಿಸಿದ್ದಾರೆ – ಇತ್ತೀಚಿನದನ್ನು ನೋಡಲು ಮರುಲೋಡ್ ಮಾಡಿ. |
| wp.common.reloadLatest | Reload the latest (your unsaved changes will be lost) | ಇತ್ತೀಚಿನದನ್ನು ಮರುಲೋಡ್ ಮಾಡಿ (ಉಳಿಸದ ಬದಲಾವಣೆಗಳು ಹೋಗುತ್ತವೆ) |
| wp.common.unsaved | You have unsaved changes. Leave anyway? | ಉಳಿಸದ ಬದಲಾವಣೆಗಳಿವೆ. ಆದರೂ ಹೊರಡಬೇಕೇ? |
| wp.common.save | Save | ಉಳಿಸಿ |
| wp.common.saved | Saved | ಉಳಿಸಲಾಗಿದೆ |
| wp.common.cancel | Cancel | ರದ್ದುಮಾಡಿ |
| wp.common.undo | Undo | ಹಿಂದಕ್ಕೆ |
| wp.common.notPublished | Not published | ಪ್ರಕಟಿಸಿಲ್ಲ |
| wp.shell.viewPublic | View public listing | ಸಾರ್ವಜನಿಕ ಪಟ್ಟಿ ನೋಡಿ |
| wp.shell.business | Business | ವ್ಯಾಪಾರ |
| wp.shell.branch | Branch | ಶಾಖೆ |
| wp.shell.role | Your role: {role} | ನಿಮ್ಮ ಪಾತ್ರ: {role} |
| wp.shell.role.OWNER | Owner | ಮಾಲೀಕರು |
| wp.shell.role.BRANCH_MANAGER | Branch manager | ಶಾಖಾ ವ್ಯವಸ್ಥಾಪಕರು |
| wp.shell.role.CATALOG_EDITOR | Catalog editor | ಕ್ಯಾಟಲಾಗ್ ಸಂಪಾದಕರು |
| wp.overview.noBusiness | Create or claim your business | ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಸೇರಿಸಿ ಅಥವಾ ಹಕ್ಕು ಸಾಧಿಸಿ |
| wp.overview.verification.DRAFT | Not submitted yet. Finish and submit in the itsNearby app. | ಇನ್ನೂ ಸಲ್ಲಿಸಿಲ್ಲ. itsNearby ಆ್ಯಪ್‌ನಲ್ಲಿ ಪೂರ್ಣಗೊಳಿಸಿ ಸಲ್ಲಿಸಿ. |
| wp.overview.verification.PENDING | Being checked. This usually takes up to 3 working days. | ಪರಿಶೀಲನೆ ನಡೆಯುತ್ತಿದೆ. ಸಾಮಾನ್ಯವಾಗಿ 3 ಕೆಲಸದ ದಿನಗಳವರೆಗೆ ಬೇಕಾಗುತ್ತದೆ. |
| wp.overview.verification.INFO_REQUESTED | We need more information: {note} | ನಮಗೆ ಇನ್ನಷ್ಟು ಮಾಹಿತಿ ಬೇಕು: {note} |
| wp.overview.verification.REJECTED | Not approved: {note} | ಅನುಮೋದನೆ ಆಗಿಲ್ಲ: {note} |
| wp.overview.verification.SUSPENDED | Your business is suspended. Contact support. | ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ತಡೆಹಿಡಿಯಲಾಗಿದೆ. ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ. |
| wp.overview.respondInApp | Respond in the itsNearby app | itsNearby ಆ್ಯಪ್‌ನಲ್ಲಿ ಉತ್ತರಿಸಿ |
| wp.overview.attention.title | Needs your attention ({count}) | ನಿಮ್ಮ ಗಮನ ಬೇಕು ({count}) |
| wp.overview.attention.none | Nothing needs your attention. | ಗಮನ ಬೇಕಾದದ್ದು ಏನೂ ಇಲ್ಲ. |
| wp.overview.attention.notPublishable | {branch}: not ready to publish – {count, plural, one {# item} other {# items}} missing | {branch}: ಪ್ರಕಟಿಸಲು ಇನ್ನೂ ಸಿದ್ಧವಿಲ್ಲ – {count} ವಿಷಯ ಬಾಕಿ |
| wp.overview.attention.locationWaiting | {branch}: waiting for our team to check the location | {branch}: ಸ್ಥಳವನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ |
| wp.overview.attention.noHours | {branch}: add opening hours | {branch}: ತೆರೆಯುವ ಸಮಯ ಸೇರಿಸಿ |
| wp.overview.attention.statusExpired | {branch}: your status expired {time} – set it again | {branch}: ನಿಮ್ಮ ಸ್ಥಿತಿಯ ಅವಧಿ {time} ಮುಗಿದಿದೆ – ಮತ್ತೆ ಹೊಂದಿಸಿ |
| wp.overview.free.title | Your listing is free forever | ನಿಮ್ಮ ಪಟ್ಟಿ ಎಂದೆಂದಿಗೂ ಉಚಿತ |
| wp.overview.free.body | Your listing, branches, hours, status and catalog don't need any payment. | ನಿಮ್ಮ ಪಟ್ಟಿ, ಶಾಖೆಗಳು, ಸಮಯ, ಸ್ಥಿತಿ ಮತ್ತು ಕ್ಯಾಟಲಾಗ್‌ಗೆ ಯಾವುದೇ ಪಾವತಿ ಬೇಕಿಲ್ಲ. |
| wp.profile.title | Business profile | ವ್ಯಾಪಾರದ ವಿವರ |
| wp.profile.name | Business name | ವ್ಯಾಪಾರದ ಹೆಸರು |
| wp.profile.nameKn | Name in Kannada | ಕನ್ನಡದಲ್ಲಿ ಹೆಸರು |
| wp.profile.description | Description | ವಿವರಣೆ |
| wp.profile.counter | {count} of {max} characters | {max} ರಲ್ಲಿ {count} ಅಕ್ಷರಗಳು |
| wp.profile.website | Website (starts with https://) | ವೆಬ್‌ಸೈಟ್ (https:// ಇಂದ ಆರಂಭವಾಗಬೇಕು) |
| wp.profile.draftNew | Not published – customers will see this after your business is verified. | ಪ್ರಕಟಿಸಿಲ್ಲ – ನಿಮ್ಮ ವ್ಯಾಪಾರ ಪರಿಶೀಲನೆಯಾದ ನಂತರ ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುತ್ತದೆ. |
| wp.profile.draftClaim | Not published – customers see the current listing until your claim is approved. | ಪ್ರಕಟಿಸಿಲ್ಲ – ನಿಮ್ಮ ಹಕ್ಕು ಅನುಮೋದನೆಯಾಗುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಈಗಿನ ಪಟ್ಟಿಯೇ ಕಾಣಿಸುತ್ತದೆ. |
| wp.profile.state.title | Is your business open? | ನಿಮ್ಮ ವ್ಯಾಪಾರ ತೆರೆದಿದೆಯೇ? |
| wp.profile.state.ACTIVE | Open for business | ವ್ಯಾಪಾರ ನಡೆಯುತ್ತಿದೆ |
| wp.profile.state.reopensOn | Reopens on (optional) | ಮತ್ತೆ ತೆರೆಯುವ ದಿನಾಂಕ (ಐಚ್ಛಿಕ) |
| wp.profile.state.notAccount | These are separate from closing your account. | ಇವು ನಿಮ್ಮ ಖಾತೆಯನ್ನು ಮುಚ್ಚುವುದಕ್ಕಿಂತ ಬೇರೆ. |
| wp.profile.state.permanentReadOnly | Marked permanently closed. Contact support to reopen. | ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ ಎಂದು ಗುರುತಿಸಲಾಗಿದೆ. ಮತ್ತೆ ತೆರೆಯಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ. |
| wp.profile.closeSheet.title | Mark {business} as permanently closed? | {business} ಅನ್ನು ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ ಎಂದು ಗುರುತಿಸಬೇಕೇ? |
| wp.profile.closeSheet.body | Customers will see “Permanently closed” on {count, plural, one {your branch} other {all # branches}}, and calls and directions will be turned off. You can't undo this yourself – contact support to reopen. | ಗ್ರಾಹಕರಿಗೆ ನಿಮ್ಮ ಎಲ್ಲ {count} ಶಾಖೆಗಳಲ್ಲಿ “ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ” ಎಂದು ಕಾಣಿಸುತ್ತದೆ, ಕರೆ ಮತ್ತು ದಾರಿ ಬಂದ್ ಆಗುತ್ತವೆ. ಇದನ್ನು ನೀವೇ ರದ್ದುಮಾಡಲು ಆಗುವುದಿಲ್ಲ – ಮತ್ತೆ ತೆರೆಯಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ. |
| wp.profile.closeSheet.account | This doesn't close your itsNearby account. | ಇದರಿಂದ ನಿಮ್ಮ itsNearby ಖಾತೆ ಮುಚ್ಚುವುದಿಲ್ಲ. |
| wp.profile.closeSheet.reason | Reason (required) | ಕಾರಣ (ಕಡ್ಡಾಯ) |
| wp.profile.closeSheet.keep | Keep it open | ತೆರೆದೇ ಇರಲಿ |
| wp.profile.closeSheet.confirm | Mark as permanently closed | ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ ಎಂದು ಗುರುತಿಸಿ |
| wp.branches.title | Branches | ಶಾಖೆಗಳು |
| wp.branches.add | Add branch | ಶಾಖೆ ಸೇರಿಸಿ |
| wp.branches.empty | No branches yet. Add your first branch so customers can find you. | ಇನ್ನೂ ಶಾಖೆಗಳಿಲ್ಲ. ಗ್ರಾಹಕರು ನಿಮ್ಮನ್ನು ಹುಡುಕಲು ಮೊದಲ ಶಾಖೆಯನ್ನು ಸೇರಿಸಿ. |
| wp.branches.emptyManager | You don't manage any branch of this business yet. | ಈ ವ್ಯಾಪಾರದ ಯಾವುದೇ ಶಾಖೆಯನ್ನು ನೀವು ಇನ್ನೂ ನಿರ್ವಹಿಸುತ್ತಿಲ್ಲ. |
| wp.branches.status.PUBLISHED | Published | ಪ್ರಕಟಿಸಲಾಗಿದೆ |
| wp.branches.status.DRAFT | Draft – not published | ಕರಡು – ಪ್ರಕಟಿಸಿಲ್ಲ |
| wp.branches.ready | Ready to publish | ಪ್ರಕಟಿಸಲು ಸಿದ್ಧ |
| wp.branches.notReady | Not ready to publish | ಪ್ರಕಟಿಸಲು ಇನ್ನೂ ಸಿದ್ಧವಿಲ್ಲ |
| wp.branch.type.STOREFRONT | Shop – customers visit | ಅಂಗಡಿ – ಗ್ರಾಹಕರು ಬರುತ್ತಾರೆ |
| wp.branch.type.SERVICE_AREA_ONLY | Service at the customer's place | ಗ್ರಾಹಕರ ಸ್ಥಳಕ್ಕೆ ಸೇವೆ |
| wp.branch.type.HYBRID | Both | ಎರಡೂ |
| wp.branch.gps | I'm at my shop now – use my location | ನಾನು ಈಗ ನನ್ನ ಅಂಗಡಿಯಲ್ಲಿದ್ದೇನೆ – ನನ್ನ ಸ್ಥಳ ಬಳಸಿ |
| wp.branch.gpsHint | Use this only when you're at your shop. | ನೀವು ಅಂಗಡಿಯಲ್ಲಿದ್ದಾಗ ಮಾತ್ರ ಇದನ್ನು ಬಳಸಿ. |
| wp.branch.gpsAccuracy | Accurate to about {m} m | ಸುಮಾರು {m} ಮೀ. ನಿಖರತೆ |
| wp.branch.gpsTooFar | Move closer to your shop entrance and try again. | ಅಂಗಡಿಯ ಬಾಗಿಲಿನ ಹತ್ತಿರ ಹೋಗಿ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| wp.branch.gpsBlocked | Location is blocked in your browser. Use your address instead. | ನಿಮ್ಮ ಬ್ರೌಸರ್‌ನಲ್ಲಿ ಸ್ಥಳ ಬಳಕೆ ತಡೆಯಲಾಗಿದೆ. ಬದಲಿಗೆ ನಿಮ್ಮ ವಿಳಾಸ ಬಳಸಿ. |
| wp.branch.useAddress | Use my address instead | ಬದಲಿಗೆ ನನ್ನ ವಿಳಾಸ ಬಳಸಿ |
| wp.branch.lookupsLeft | {count} address look-ups left today | ಇಂದು ಇನ್ನೂ {count} ವಿಳಾಸ ಹುಡುಕಾಟಗಳು ಬಾಕಿ ಇವೆ |
| wp.branch.locationWaiting | Waiting for our team to check this location. Customers still see the previous location. | ಈ ಸ್ಥಳವನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ. ಅಲ್ಲಿಯವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಹಿಂದಿನ ಸ್ಥಳವೇ ಕಾಣಿಸುತ್ತದೆ. |
| wp.branch.privateAddress | Private – never shown to customers | ಖಾಸಗಿ – ಗ್ರಾಹಕರಿಗೆ ಎಂದಿಗೂ ತೋರಿಸುವುದಿಲ್ಲ |
| wp.branch.boundaryMissing | We can't use {locality} yet. Choose a nearby area. | {locality} ಅನ್ನು ಸದ್ಯ ಬಳಸಲು ಆಗುವುದಿಲ್ಲ. ಹತ್ತಿರದ ಪ್ರದೇಶವನ್ನು ಆರಿಸಿ. |
| wp.branch.emailPublic | Show this email to customers | ಈ ಇಮೇಲ್ ಅನ್ನು ಗ್ರಾಹಕರಿಗೆ ತೋರಿಸಿ |
| wp.branch.publish | Publish branch | ಶಾಖೆಯನ್ನು ಪ್ರಕಟಿಸಿ |
| wp.branch.checklist | Before you publish | ಪ್ರಕಟಿಸುವ ಮೊದಲು |
| wp.branch.unpublish | Hide from customers | ಗ್ರಾಹಕರಿಂದ ಮರೆಮಾಡಿ |
| wp.branch.archive | Archive branch | ಶಾಖೆಯನ್ನು ಆರ್ಕೈವ್ ಮಾಡಿ |
| wp.preview.title | What customers will see | ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದು |
| wp.preview.draft | Preview – this branch isn't published, so customers can't see it yet. | ಮುನ್ನೋಟ – ಈ ಶಾಖೆ ಇನ್ನೂ ಪ್ರಕಟವಾಗಿಲ್ಲ, ಆದ್ದರಿಂದ ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುವುದಿಲ್ಲ. |
| wp.preview.noAddress | No address or map shown publicly | ಸಾರ್ವಜನಿಕವಾಗಿ ವಿಳಾಸ ಅಥವಾ ನಕ್ಷೆ ತೋರಿಸುವುದಿಲ್ಲ |
| wp.preview.pendingEdits | Your changes are not published yet. | ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಇನ್ನೂ ಪ್ರಕಟವಾಗಿಲ್ಲ. |
| wp.hours.opening | Opening hours | ತೆರೆಯುವ ಸಮಯ |
| wp.hours.service | Service hours | ಸೇವಾ ಸಮಯ |
| wp.hours.emergency | Emergency service hours | ತುರ್ತು ಸೇವಾ ಸಮಯ |
| wp.hours.emergencyHint | Shown to customers as “Emergency service”, separately from your opening hours. | ಗ್ರಾಹಕರಿಗೆ ನಿಮ್ಮ ತೆರೆಯುವ ಸಮಯದಿಂದ ಬೇರೆಯಾಗಿ “ತುರ್ತು ಸೇವೆ” ಎಂದು ಕಾಣಿಸುತ್ತದೆ. |
| wp.hours.dayClosed | Closed | ಮುಚ್ಚಿರುತ್ತದೆ |
| wp.hours.daySetTimes | Open at set times | ನಿಗದಿತ ಸಮಯದಲ್ಲಿ ತೆರೆದಿರುತ್ತದೆ |
| wp.hours.opens | Opens | ತೆರೆಯುವುದು |
| wp.hours.closes | Closes | ಮುಚ್ಚುವುದು |
| wp.hours.nextDay | next day | ಮರುದಿನ |
| wp.hours.midnight | Midnight | ಮಧ್ಯರಾತ್ರಿ |
| wp.hours.range | {day}, time range {n} | {day}, ಸಮಯ ಅವಧಿ {n} |
| wp.hours.add | Add hours for {day} | {day} ಕ್ಕೆ ಸಮಯ ಸೇರಿಸಿ |
| wp.hours.remove | Remove {day} {from}–{to} | {day} {from}–{to} ತೆಗೆದುಹಾಕಿ |
| wp.hours.max | Up to 3 time ranges a day | ದಿನಕ್ಕೆ ಗರಿಷ್ಠ 3 ಸಮಯ ಅವಧಿಗಳು |
| wp.hours.copyWeekdays | Copy Monday's hours to Tuesday–Friday | ಸೋಮವಾರದ ಸಮಯವನ್ನು ಮಂಗಳವಾರ–ಶುಕ್ರವಾರಕ್ಕೆ ನಕಲಿಸಿ |
| wp.hours.copyAll | Copy Monday's hours to every day | ಸೋಮವಾರದ ಸಮಯವನ್ನು ಎಲ್ಲ ದಿನಗಳಿಗೂ ನಕಲಿಸಿ |
| wp.hours.copied | Copied to {days} | {days} ಕ್ಕೆ ನಕಲಿಸಲಾಗಿದೆ |
| wp.hours.errSame | Opening and closing times can't be the same. | ತೆರೆಯುವ ಮತ್ತು ಮುಚ್ಚುವ ಸಮಯ ಒಂದೇ ಆಗಿರಬಾರದು. |
| wp.hours.errOverlap | This overlaps {from}–{to}. | ಇದು {from}–{to} ಸಮಯದ ಜೊತೆ ಸೇರಿಕೊಳ್ಳುತ್ತದೆ. |
| wp.hours.errIncomplete | Enter both an opening and a closing time. | ತೆರೆಯುವ ಮತ್ತು ಮುಚ್ಚುವ ಎರಡೂ ಸಮಯ ನಮೂದಿಸಿ. |
| wp.hours.errSummary | {count, plural, one {Fix 1 problem} other {Fix # problems}} before saving | ಉಳಿಸುವ ಮೊದಲು {count} ತಪ್ಪುಗಳನ್ನು ಸರಿಪಡಿಸಿ |
| wp.hours.saved | Hours saved | ಸಮಯ ಉಳಿಸಲಾಗಿದೆ |
| wp.special.add | Add a holiday or special hours | ರಜೆ ಅಥವಾ ವಿಶೇಷ ಸಮಯ ಸೇರಿಸಿ |
| wp.special.from | First day | ಮೊದಲ ದಿನ |
| wp.special.to | Last day | ಕೊನೆಯ ದಿನ |
| wp.special.kind.CLOSED | Closed all day | ದಿನವಿಡೀ ಮುಚ್ಚಿರುತ್ತದೆ |
| wp.special.kind.SPECIAL_HOURS | Different hours | ಬೇರೆ ಸಮಯ |
| wp.special.kind.EMERGENCY_ONLY | Emergencies only | ತುರ್ತು ಸೇವೆ ಮಾತ್ರ |
| wp.special.note | Note for customers (optional) | ಗ್ರಾಹಕರಿಗೆ ಸೂಚನೆ (ಐಚ್ಛಿಕ) |
| wp.special.noteHint | Customers see this note. Don't add phone numbers – they're shown under Contacts. | ಈ ಸೂಚನೆ ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುತ್ತದೆ. ಫೋನ್ ಸಂಖ್ಯೆ ಹಾಕಬೇಡಿ – ಅವು 'ಸಂಪರ್ಕ' ವಿಭಾಗದಲ್ಲಿ ಕಾಣಿಸುತ್ತವೆ. |
| wp.special.errPhone | Remove the phone number from the note. | ಸೂಚನೆಯಿಂದ ಫೋನ್ ಸಂಖ್ಯೆಯನ್ನು ತೆಗೆದುಹಾಕಿ. |
| wp.special.errTooFar | Choose a date within the next year. | ಮುಂದಿನ ಒಂದು ವರ್ಷದೊಳಗಿನ ದಿನಾಂಕ ಆರಿಸಿ. |
| wp.special.errPast | Choose today or a later date. | ಇಂದಿನ ಅಥವಾ ನಂತರದ ದಿನಾಂಕ ಆರಿಸಿ. |
| wp.special.errOverlap | This overlaps your entry for {dates}. Change the dates or delete that entry first. | ಇದು {dates} ರ ನಮೂದಿನ ದಿನಾಂಕಗಳ ಜೊತೆ ಸೇರಿಕೊಳ್ಳುತ್ತದೆ. ದಿನಾಂಕ ಬದಲಿಸಿ ಅಥವಾ ಆ ನಮೂದನ್ನು ಮೊದಲು ಅಳಿಸಿ. |
| wp.special.deleted | Deleted {dates} | {dates} ಅಳಿಸಲಾಗಿದೆ |
| wp.special.past | Past | ಹಿಂದಿನವು |
| wp.special.otherBranches | Also add to other branches | ಇತರ ಶಾಖೆಗಳಿಗೂ ಸೇರಿಸಿ |
| wp.special.addToCount | Add to {count, plural, one {1 branch} other {# branches}} | {count} ಶಾಖೆಗಳಿಗೆ ಸೇರಿಸಿ |
| wp.special.allDone | Added to all {count} branches. | ಎಲ್ಲ {count} ಶಾಖೆಗಳಿಗೂ ಸೇರಿಸಲಾಗಿದೆ. |
| wp.special.partDone | Added to {done} of {total} branches. | {total} ಶಾಖೆಗಳಲ್ಲಿ {done} ಕ್ಕೆ ಸೇರಿಸಲಾಗಿದೆ. |
| wp.special.noneDone | Not added to any branch. | ಯಾವುದೇ ಶಾಖೆಗೆ ಸೇರಿಸಲಾಗಿಲ್ಲ. |
| wp.special.failConflict | {branch}: already has a holiday or special hours on these dates | {branch}: ಈ ದಿನಾಂಕಗಳಿಗೆ ಈಗಾಗಲೇ ರಜೆ ಅಥವಾ ವಿಶೇಷ ಸಮಯ ಇದೆ |
| wp.special.failAccess | {branch}: you can't edit this branch | {branch}: ಈ ಶಾಖೆಯನ್ನು ಬದಲಿಸಲು ನಿಮಗೆ ಅನುಮತಿ ಇಲ್ಲ |
| wp.special.failNetwork | {branch}: couldn't reach itsNearby | {branch}: itsNearby ಅನ್ನು ಸಂಪರ್ಕಿಸಲಾಗಲಿಲ್ಲ |
| wp.special.retryFailed | Try again for these | ಇವುಗಳಿಗೆ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ |
| wp.status.title | Your status right now | ಈಗಿನ ನಿಮ್ಮ ಸ್ಥಿತಿ |
| wp.status.AVAILABLE | Available | ಲಭ್ಯ |
| wp.status.BUSY | Busy | ಕಾರ್ಯನಿರತ |
| wp.status.UNAVAILABLE | Unavailable | ಲಭ್ಯವಿಲ್ಲ |
| wp.status.until | {status} until {time} | {time} ವರೆಗೆ {status} |
| wp.status.none | No status set. Customers see only your hours. | ಸ್ಥಿತಿ ಹೊಂದಿಸಿಲ್ಲ. ಗ್ರಾಹಕರಿಗೆ ನಿಮ್ಮ ಸಮಯ ಮಾತ್ರ ಕಾಣಿಸುತ್ತದೆ. |
| wp.status.expired | Not recently confirmed (last: {status}, {time}) | ಇತ್ತೀಚೆಗೆ ದೃಢೀಕರಿಸಿಲ್ಲ (ಕೊನೆಯದು: {status}, {time}) |
| wp.status.howLong | For how long? | ಎಷ್ಟು ಹೊತ್ತು? |
| wp.status.hours | {count, plural, one {1 hour} other {# hours}} – until {time} | {count} ಗಂಟೆ – {time} ವರೆಗೆ |
| wp.status.untilClosing | Until closing ({time}) | ಮುಚ್ಚುವವರೆಗೆ ({time}) |
| wp.status.tomorrow | {time} (tomorrow) | {time} (ನಾಳೆ) |
| wp.status.set | Status set: {status} until {time}. After this time customers see “Not recently confirmed”. | ಸ್ಥಿತಿ: {time} ವರೆಗೆ {status}. ಈ ಸಮಯದ ನಂತರ ಗ್ರಾಹಕರಿಗೆ “ಇತ್ತೀಚೆಗೆ ದೃಢೀಕರಿಸಿಲ್ಲ” ಎಂದು ಕಾಣಿಸುತ್ತದೆ. |
| wp.status.clear | Clear status | ಸ್ಥಿತಿ ತೆರವುಗೊಳಿಸಿ |
| wp.status.cleared | Status cleared | ಸ್ಥಿತಿ ತೆರವುಗೊಳಿಸಲಾಗಿದೆ |
| wp.status.closedBusiness | Your business is marked temporarily closed. Customers see that instead of a status. | ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ತಾತ್ಕಾಲಿಕವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ ಎಂದು ಗುರುತಿಸಲಾಗಿದೆ. ಗ್ರಾಹಕರಿಗೆ ಸ್ಥಿತಿಯ ಬದಲು ಅದೇ ಕಾಣಿಸುತ್ತದೆ. |
| wp.status.draftBranch | Publish this branch first. Customers can't see a status on an unpublished branch. | ಮೊದಲು ಈ ಶಾಖೆಯನ್ನು ಪ್ರಕಟಿಸಿ. ಪ್ರಕಟವಾಗದ ಶಾಖೆಯ ಸ್ಥಿತಿ ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುವುದಿಲ್ಲ. |
| a11y.wp.statusButton | Set status to {status} for {duration} | {duration} ಗೆ ಸ್ಥಿತಿಯನ್ನು {status} ಎಂದು ಹೊಂದಿಸಿ |
| a11y.wp.attentionLink | Fix: {item} | ಸರಿಪಡಿಸಿ: {item} |

Kannada notes for the fluent reader: ICU plurals are flattened in KN (Kannada nouns here don't inflect by count
after a numeral in this register; confirm). "ಹಕ್ಕು ಸಾಧಿಸಿ" for claim follows `profile.claim`. "ಕರಡು" for draft,
"ಆರ್ಕೈವ್" and "ಡ್ಯಾಶ್‌ಬೋರ್ಡ್" kept as loanwords. Check that `{status}` (e.g. "ಕಾರ್ಯನಿರತ") reads naturally in
`wp.status.until` and `wp.status.expired`.

### Accessibility summary (WCAG 2.2 AA, 02 §11)

- Weekly grid: see SCR-WP-07; fieldset/legend per day, radio per day mode, native time inputs, text echo, error
  summary with focus, no dragging, reflow at 320 px and 200% text.
- Live status buttons: real `<button>`s, `aria-pressed` only while current, icon + text, ≥ 44 px, busy state while
  sending, result in a polite live region, the status's colour never the only cue; the expired treatment uses the
  `trust.notRecentlyConfirmed` amber outline + clock icon + text (UX-DS-01).
- ConfirmSheet: see M3; destructive button named by action; reason field labelled and required with an inline error.
- All forms: labels, `aria-invalid`, `aria-describedby` to the error (UX-A11Y-09); focus visible and not hidden by
  the sticky shell header (2.4.11); targets ≥ 24 px (2.5.8) and ≥ 44 px for primary actions (UX-DS-13).
- axe on every page in both languages, and one manual Kannada screen-reader pass of SCR-WP-07/08 (UX-A11Y-07).

## 13. Product owner (2026-12-18)

Design: `Docs/design/ST-053-provider-dashboard.md` (DRAFT, 2026-12-18). Reviewer: product owner, 2026-12-18.
Nothing here is recorded in `Docs/decision-log.md` yet. The owner decides first; each PROVISIONAL or PROPOSED item
below becomes one DEC entry (or one entry with numbered items, as DEC-052 did) after the owner answers.

Sources read: the design; backlog rows ST-050..054, ST-060, ST-062, ST-063, ST-070, ST-081, ST-086 and the "Later
releases" table; 06 ADR-01; 01 §4.1–§4.7, §11.1, OD-07; 00 OD-07; 02 §4.3, §8, SCR-MP-01..04; 03 API-40.x, DB-02.4,
SM-11, the 0032 DDL; `Docs/design/ST-050-business-claims.md` (out of scope); `Docs/design/ST-060-offers.md` (out of
scope, §19); decision log DEC-053 back to DEC-030 (DEC-031, DEC-045, DEC-051, DEC-052, DEC-053 apply here).

Release: R0 (2027-01-01) for every slice. ADR-01 R0 names "create or claim a business", "hours, holidays, live status
with expiry", "manual entry" of the catalog, "owner and branch manager" roles, and "Next.js web" as a client.

### Summary

| Q | Topic | Class | Recommended answer |
|---|---|---|---|
| 1 | SCR-WP-02/03 onboarding wizard and claim status | **Specified** (scope); slice order is a PO recommendation | In ST-053, as a new slice **f**, P0. A provider can't start without it. Build it right after b. |
| 2 | SCR-WP-09/10 catalog list and offer editor | **Specified** | Slice **e** of ST-053, after ST-060 slices 1–4 merge. It covers only what those slices deliver. CSV export is a **Gap**, left out of R0 (PROPOSED). |
| 3 | Overview without KPI tiles | **Specified** (ADR-01 puts provider analytics in R2) | Yes. No tiles, no zero or "coming soon" tiles. ST-063's impact card adds a call count later. |
| 4 | API id for the branch list | **Gap** | **API-40.6b** `GET /v1/provider/businesses/{id}/branches`, recorded for ST-086. PROPOSED. |
| 7 | Live-status durations and maximum | **Provisional** (OD-07, a known conflict in ST-086); "until closing" is **Specified** in 01 and 02 | 1 h, 2 h (default), 4 h, plus "Until closing", with a maximum of 12 h. All configurable. "Until closing" is in R0. The API needs a way to ask for it (PROPOSED, for the architect). |
| 12 | Holidays: "Apply to all branches" | **Specified** (02 SCR-WP-07); partial-failure behaviour is a **Gap** | In R0. One call per branch, each permission-checked. A result list names the branches that failed, and Retry re-sends only those. PROPOSED for the failure behaviour. |

---

### Q1. SCR-WP-02 onboarding wizard and SCR-WP-03 claim status: in ST-053, or a new story?

**Class: Specified** for scope. The slice and its order are my recommendation.

Evidence:
- The design (§ out of scope) says "no story names them". The documents say otherwise:
  - The ST-053 backlog row cites **`SCR-WP-*`**.
  - The ST-050 design hands "the provider dashboard (ST-053)" its screens. ST-050 built the API only: API-40.1–40.4,
    API-40.18–40.23 and API-60.1 evidence upload.
  - ST-054, the Android twin, cites `SCR-MP-*`, which includes SCR-MP-02/03.
  - 00 §6 maps PROV-01..07 to SCR-WP-02..08.
  - Every SCR-WP screen other than 02/03 already has an owner: ST-053, ST-060, ST-062, ST-070, ST-071, ST-201..203,
    ST-205, R1/R4 stories. Only 02/03 would be orphaned.
- ADR-01 R0 lists "create or claim a business" with Next.js web as a client. J03 (claim) is an R0 journey.
- 02 SCR-WP-02/03: "Same fields and rules as SCR-MP-02/03, laid out in a multi-column form. Evidence viewer: the
  provider can see their own uploads only."

Recommended answer:
- Add slice **f** to ST-053: the SCR-WP-02 wizard (`/provider/onboarding`) and SCR-WP-03 claim status
  (`/provider/claims/{id}`). No new story.
- **Priority P0.** It is the only way a provider gets in on the web, and the Android app may not be publicly
  installable on day one (marketing strategy §3).
- **Order: a → b → f → c → d → e.**
  - The wizard's steps 1–4 and 7–8 need only ST-050's API: search/duplicate check, basics, evidence, review and
    submit.
  - Steps 5–6 (location, contacts, hours) reuse the components c and d build. Until those land, the wizard saves the
    draft and the step links to the branch pages. A draft's creator already has `branch.profile.edit` (ST-051).
  - If the owner prefers, f can follow c and d so the wizard ships whole. Either order keeps f inside R0.
- Copy the rules from SCR-MP-02/03, with these adaptations:
  - "Search by name, phone **or map**" becomes name or phone only. ADR-13 removed the map.
  - There is no offline draft on the web. The server draft autosaves each step.
  - The wizard must work at 360 px (UX-WEB-11), the marketing strategy's field case.
- **Appeal** on a rejected claim is shown. API-40.23 and the appeal decision (DEC-045) are built and live in R0, even
  though ADR-01 lists "appeals" under R3. Treat that R3 entry as the appeals *workflow* (ST-304); the owner should
  confirm. This is **Provisional**: confirm with the owner.
- The reviewer's identity is never shown (API-40.21). A conflicting claim shows only "Another claim is under review
  for this business. Our team will contact you."

### Q2. SCR-WP-09/10 (catalog list and offer editor): slice e of ST-053 after ST-060?

**Class: Specified.**

Evidence:
- The ST-060 design's out-of-scope list, approved with the design by DEC-052, says: "Screens: the provider catalog
  list and offer editor (SCR-WP-09/10, SCR-MP-06; ST-053, ST-054)".
- ST-060 §19 lists what ST-053 gets: the error codes, the category profile, If-Match and the five freshness states.
- DEC-052 item 8: ST-060 slices 1–4 are R0; slices 5–6 (copy to branches, exact-model search) come after R0.

Recommended answer:
- Yes: slice **e** of ST-053, started once ST-060 slices 1–4 have merged. ST-060 itself stays API-only.
- Slice e builds only what slices 1–4 deliver:
  - manual add and edit;
  - the price types the category profile allows;
  - stock;
  - batches as information;
  - the confirmation stamps on price and stock edits (CAT-06);
  - the five freshness states shown to the provider;
  - the attribute editor from the category's attribute definitions;
  - filters for category, stock, freshness and published.
- Each of the following is left out, behind a flag, or not built (R0 cut rule):
  - "From template" and "Import file" in the empty state: ST-202 / ST-201, R2. The empty state shows Manual only.
  - Photos: ST-203.
  - Promotion and the "has promotion" filter: ST-061.
  - "Duplicate to branches": ST-060 slice 5, after R0.
  - Bulk "Reconfirm" and the freshness centre: ST-062.
- **Gap: "Export CSV (own branch data)"** (02 SCR-WP-09) has no API. **PROPOSED — needs human PO approval:** leave
  it out of R0 and add it to the R2 import story (ST-201), which builds the CSV format.

### Q3. The overview without KPI tiles until ANA-01/02's API exists?

**Class: Specified.** ADR-01 overrides 02.

Evidence:
- 02 SCR-WP-01 lists KPI tiles (ANA-02).
- ADR-01 puts "provider analytics" in **R2** (ST-205). The R0 cut rule says later features' UI stays hidden.
- 01 §11.1 (ANA-01.2) requires k-anonymity (k = 10) and a daily aggregation job, which nothing builds in R0.

Recommended answer:
- Yes: no KPI tiles in R0.
- No zero-valued tiles and no greyed "coming soon" tiles either. A "0 call clicks" tile would be a false statement
  (INV-06 spirit).
- The R0 overview has:
  - the verification state;
  - the attention list:
    - unpublishable branches with their missing checks;
    - a location waiting for staff;
    - an expired live status ("Not recently confirmed");
    - missing hours;
    - a claim waiting for information (NeedsInfo);
  - "Your listing is free forever" (ENT-01).
- When ST-063 (provider impact card, "N people called you this week", k ≥ 10, R0 backlog) is built, its card joins
  this overview. Note that on ST-063's row.

### Q4. An API id for the business's branch list (§3.1)

**Class: Gap.** 03 §4 has no endpoint listing a business's branches. API-40.1 gives only `branchCount`.

Recommended answer. **PROPOSED — needs human PO approval:**
- **API-40.6b** `GET /v1/provider/businesses/{id}/branches`. It follows the sub-ID rule: API-40.6a already extends
  the branch group.
- Contract as the design's §3.1:
  - Access: any role on the business, or the draft's creator. Everyone else gets 404.
  - A branch manager sees only their branches.
  - Archived branches are left out. Staff see those in ST-081's Business 360 (DEC-053 item 3).
  - No private address and no coordinates (LOC-05).
  - Not paged: bounded by PROV-04.2's 50.
- Record it for ST-086, the 03 additions. The architect confirms the field list. The tester adds it to the BOLA
  matrix.

### Q7. Live-status durations and maximum; is "until closing" in R0?

**Class: Provisional** (OD-07). It is one of ST-086's "8 value conflicts (live-status TTL …)", still awaiting the
owner. "Until closing" is **Specified**: 01 and 02 both list it, and only 03 omits it.

The sources disagree:

| Source | Choices | Default | Max |
|---|---|---|---|
| 01 §4.7 (PROV-06) | 1 h, 2 h, 4 h, until end of today's hours | 2 h (PROVISIONAL, OD-07) | 12 h |
| 00 OD-07 | — | 2 h | — |
| 02 SCR-MP-04 (and SCR-WP-08 "as in MP-04") | 1 h, 4 h, until closing, 24 h | — | 24 h (provisional) |
| 03 API-40.12 | `durationHours` 1\|2\|4\|8\|12\|24 | — | — |
| 03 DB-02.4 | 1/2/4/8/12/24 | 4 h (provisional) | 24 h |
| 0032 schema | — | — | CHECK ≤ 24 h |

How to resolve it:
- For behaviour, 01 ranks above 02, and 03 is authoritative for names, not values.
- 01's shorter maximum also serves INV-06 best: stale status is never shown as current.
- 00 OD-07 agrees with 01's default.

Recommended answer. **PROVISIONAL, pending the owner's OD-07 / ST-086 answer:**
- Choices: **1 h, 2 h (preselected), 4 h, "Until closing"**. The maximum is **12 h**, enforced by the server.
- Config: `Provider:LiveStatus:Durations` = [1, 2, 4], `DefaultHours` = 2, `MaxHours` = 12. Keep the schema's 24 h
  CHECK as the outer bound. A later owner answer then changes config, not code.
- **"Until closing" is in R0.** `expiresAt` is the end of the current open interval for the day in Asia/Kolkata, by
  01 §4.6's open-now order (special hours over weekly hours; an overnight interval ends the next day). It is capped
  at 12 h.
  - The option is offered only while the branch is open now with known hours. Otherwise it is disabled, with "Add
    your hours to use this" or "Your shop is closed now".
  - The answer shows the real `expiresAt`, including a capped one.
- API shape: API-40.12 has no way to ask for "until closing". **PROPOSED — needs human PO approval, then the
  architect's shape:**
  - Add `until: "CLOSING"` as the alternative to `durationHours`. Send exactly one of the two, or get 400.
  - The server computes the expiry. Closed now or no hours gives 422 with a new code, e.g. `branch_not_open_now`.
  - `durationHours` outside the configured list gives 400 `validation_failed`.
  - Record both for ST-086.
- ST-054 (Android, SCR-MP-04) uses the same list from the same config, so the two clients don't differ. Recommended:
  the web reads the choices from the API, through a small config read or the branch DTO, rather than hard-coding
  them.
- The design's interim (03's list, no "until closing") contradicts both 01 and 02. Don't build it.

### Q12. Holidays: "Apply to all branches" in R0, and its partial failure

**Class: Specified** for the feature: 02 SCR-WP-07, "bulk holiday import ('Apply to all branches', permission-checked
per branch)". Nothing defers it, and ADR-01 R0 has holidays and multi-branch owners (PROV-04.2). "Import" here means
apply-to-all, not file import (CSV import is ST-201, R2). **Gap** for the partial-failure behaviour and copy.

Recommended answer:
- **In R0** on the web (SCR-WP-07). Android (ST-054) may leave it out; SCR-MP-04 doesn't list it.
- **PROPOSED — needs human PO approval:**
  - The holiday form offers "Also apply to other branches" as a checklist:
    - an owner sees all non-archived branches;
    - a branch manager sees only the branches they may edit;
    - every listed branch is preselected, and branches the caller can't edit are never listed.
  - The client calls API-40.11 once per branch, each with its own Idempotency-Key. It is **not atomic**, and no bulk
    endpoint is added in R0.
  - The result lists every branch with "Added" or the reason it failed: an overlapping range (409 `conflict`),
    permission removed (404), or a network error. **Retry failed** re-sends only those, with the same keys.
  - Copy for ux-localization (EN + KN): "Added to 4 of 5 branches. Not added to Indiranagar: it already has a
    holiday on these dates."
  - Revisit with a server bulk endpoint if a business with more than 20 branches complains.

---

### Acceptance criteria per slice

Applies to every web slice:
- EN and KN keys exist for every string. KN text is a draft under DEC-031, marked for ST-106's review.
- Kannada names (`nameKn`) show where set, with the English name as fallback.
- Dates and times are in IST, in the page's locale.
- axe has no serious or critical findings.
- Pages work at 360 px.
- The API is the enforcement. The UI hides what the role can't do.

#### Slice a: backend (API-40.10, 40.11, 40.12, 40.15, API-40.6b)

- **AC-a1 (hours)** Given an owner and a branch at version v, when they PUT hours with If-Match v and Monday
  09:00–13:00 plus 16:00–21:00, then the answer is 200 with version v+1. The public profile and the branch's
  availability row show those hours, and `BranchUpdated` naming `hours` is written to the outbox in the same
  transaction when the branch is public.
- **AC-a2 (overnight)** Given Friday 20:00–02:00, when Saturday also has 01:00–05:00, then the answer is 400
  `validation_failed`, with `errors[]` naming Saturday's interval as an overlap with Friday's overnight part.
- **AC-a3 (limits)** Given 4 intervals on one day and kind, or opensAt = closesAt, or "25:00", then each answers 400
  `validation_failed` naming the interval. "24:00" is accepted as a close.
- **AC-a4 (stale)** Given two saves at the same version, then exactly one gets 200 and the other 412
  `version_conflict`. A save without If-Match gets 428.
- **AC-a5 (special hours)** Given today in IST, when a CLOSED holiday is added for today, then `openNow = false` in
  search and on the profile even though weekly hours say open (AC-PROV-05, PROV-05.1).
- **AC-a6 (special-hours errors)** Each of these is refused:
  - `dateFrom` yesterday: 400.
  - `dateTo` 366 days ahead: 400.
  - CLOSED with times, or SPECIAL_HOURS without both: 400.
  - A range overlapping an existing one: 409 `conflict`.
  - Deleting a past row: 409.
  - A note of 201 characters: 400.
  - A note holding a phone number in any form (spaces, +91, Kannada digits ೯೮೪…): 422 `contact_details_not_allowed`.
- **AC-a7 (live status set)** Given a managed business, when a branch manager sets AVAILABLE for 2 h, then the answer
  is 200 `{ status, setAt, expiresAt = setAt + 2 h }` from the server clock. A client-sent time is ignored. History
  gets a row.
- **AC-a8 (live status expiry)** Given AVAILABLE expired 10 minutes ago, then the public `liveStatus.isCurrent =
  false` and the "Available now" filter excludes the branch (AC-PROV-06, INV-06).
- **AC-a9 (live status errors)** Each of these is refused:
  - A duration not in the configured list (e.g. 24 under Q7's answer): 400 `validation_failed`.
  - "Until closing" while closed or with no hours: 422.
  - Any set on an UNMANAGED business: 409 `invalid_state_transition` (D037).
  - Concurrently, a set and a clear: one wins, and history holds both.
- **AC-a10 (operational status)** Given an owner, when TEMPORARILY_CLOSED with `reopensOn` next week, then the answer
  is 200 and audited. Every public branch gets `BranchUpdated`, and search shows "Temporarily closed" and leaves the
  branches out of Open now (01 §4.6). SUSPENDED requested by a provider gets 400. Any change on a SUSPENDED business
  gets 409. PERMANENTLY_CLOSED without a reason gets 400.
- **AC-a11 (BOLA)** Given a user with a role on business A only, when they call any new route with business B's or
  branch B's ids, then 404, and nothing is written. A branch manager writing hours of another branch of the same
  business gets 404.
- **AC-a12 (branch list)**
  - Given an owner with 3 branches, one archived, then API-40.6b lists 2. Each has status, `isPublishable`,
    `liveStatus` and `locationReview.reason`, and none has a private address or coordinates.
  - A branch manager sees only their branch.

#### Slice b: shell, overview (SCR-WP-01), business profile (SCR-WP-04)

- **AC-b1** Given a signed-in user with no business, when they open `/provider`, then they see "Create or claim your
  business" linking to the onboarding wizard (slice f).
- **AC-b2** Given a user with two businesses, when they switch, then the URL becomes `/provider/b/{id}`, a reload
  keeps it, and nothing is put in storage.
- **AC-b3** Given an owner, the overview shows the verification state, the attention list (Q3) and "Your listing is
  free forever". No KPI tiles are rendered.
- **AC-b4** Given a branch whose live status expired, the attention list shows it as "Not recently confirmed (last:
  Available, 3 h ago)", never as Available.
- **AC-b5** Given an unverified business, when the profile is edited, then the change saves and is marked "Not
  published". The public profile is unchanged (AC-PROV-02).
- **AC-b6 (error)** Given someone else saved first, when the owner saves, then the 412 shows "This was changed by
  someone else – reload to see the latest", and the reload keeps nothing silently.
- **AC-b7 (error)** A description of 2001 characters, an `http://` website, or a phone number in the description each
  shows the field's error from the API (400 / 422 `contact_details_not_allowed`). The form is not cleared.
- **AC-b8** Given an owner choosing Permanently closed, then a `ConfirmSheet` requires a reason and says "These are
  separate from closing your account" (D036).
- **AC-b9 (role)** Given a branch manager, the business profile is read-only, and the operational status and "Add
  branch" are not shown.
- **AC-b10 (kn)** Given the `kn` locale, then every label, the role badge, the state chips (`common.state.*`) and the
  refusal notices render from KN keys. The business's Kannada name heads the page when set.

#### Slice c: branches (SCR-WP-05/06)

- **AC-c1** Given an owner, the branch list shows each branch's status and publish verdict, and "Add branch". A
  branch manager sees only their branches and no "Add branch".
- **AC-c2** Given the owner taps "I'm at my shop now", then the browser asks for location only then (D029). Accuracy
  ≤ 100 m saves the point. Worse than 100 m shows "Move closer to your shop entrance and try again" and saves
  nothing.
- **AC-c3** Given "Use my address instead", then the point comes from the geocoder, the branch shows "Confirm your
  shop location" and "~" distances. The 21st lookup in a day shows the limit message (429).
- **AC-c4** Given a point outside Bengaluru, then "Outside Bengaluru service area" (422
  `coverage_outside_service_region`).
- **AC-c5** Given a locality with no boundary, then it can't be chosen (422 `locality_boundary_missing`).
- **AC-c6 (privacy)** Given a SERVICE_AREA_ONLY branch with a private address, then the privacy preview shows "No
  address or map shown publicly" and the covered localities only. The preview's data has no address field; a test
  scans it.
- **AC-c7 (S-5)** Given a new email contact, then it is private unless "Show this email publicly" is ticked.
- **AC-c8 (publish error)** Given a business not verified, or no phone, when the owner publishes, then 422 lists each
  failing check in the user's language, and the branch stays DRAFT.
- **AC-c9** Unpublish and archive offer only DEC-051's reason codes. Archive needs a `ConfirmSheet`.
- **AC-c10** Given a location waiting for staff, then the page shows "Waiting for our team to check this location"
  and the old point stays public.
- **AC-c11 (kn)** Given `kn`, then the location buttons, accuracy text, privacy preview text, the reason-code choices
  and the publish checklist items render in Kannada. A branch's `nameKn` can be entered and shows in the list.

#### Slice d: hours and live status (SCR-WP-07/08)

- **AC-d1** Given the weekly grid, when Monday is 09:00–21:00 and "Copy to weekdays" is used, then Tuesday–Friday get
  the same intervals on save.
- **AC-d2** Given Friday 20:00–02:00, then the grid marks the close "next day".
- **AC-d3** Given a 4th interval on a day, then "Add interval" is disabled.
- **AC-d4 (error)** Given overlapping intervals, then saving shows the API's `errors[]` against each interval, and the
  grid keeps the input.
- **AC-d5** Given "Open 24 hours" on Sunday, then it saves as 00:00–24:00 and reads back as "Open 24 hours".
- **AC-d6** Given a holiday for 26 January, CLOSED, then it is listed from today onward. Delete removes a future one;
  past ones have no delete.
- **AC-d7 (Q12)** Given an owner of 5 branches applying a holiday to all, with one already holding a holiday on those
  dates, then the result says "Added to 4 of 5 branches" and names the failed branch and its reason. **Retry failed**
  re-sends only that one.
- **AC-d8 (Q12)** A branch manager sees only their branches in the checklist.
- **AC-d9 (live status)** Given the status page, then three large buttons (Available / Busy / Unavailable), the
  durations 1 h, 2 h (preselected), 4 h and "Until closing" (Q7), and after setting, "Expires at {time}" from the
  server's `expiresAt`.
- **AC-d10** Given the branch is closed now or has no hours, then "Until closing" is disabled with its reason.
- **AC-d11** Given the status expired, then the page shows "Not recently confirmed (last: Available, 3 h ago)" and no
  button shows as active (INV-06).
- **AC-d12 (error)** Given an UNMANAGED business, then the status controls are not offered. A refused set shows the
  API's refusal.
- **AC-d13 (error)** Given the network fails, then "Couldn't save – try again" appears and nothing is queued (no
  offline queue on the web).
- **AC-d14 (kn)** Given `kn`, then day names, "next day", "Closed", "Open 24 hours", the status buttons, durations,
  "Expires at {time}" (time in the kn locale's format) and the partial-failure summary render from KN keys.

#### Slice e: catalog (SCR-WP-09/10), and slice f: onboarding (SCR-WP-02/03), for completeness

- **AC-e1** Given a category whose profile allows FIXED and QUOTE only, then the editor offers only those. QUOTE
  hides the amount.
- **AC-e2 (error)** Saving a price type the category refuses shows `price_type_not_allowed`. Every ST-060 §19 code
  has EN and KN copy.
- **AC-e3** Given an empty catalog, then the empty state offers Manual only. Template and Import are hidden (R0 cut
  rule).
- **AC-f1** Given a new user creating a business with a phone already listed, then "This may already be listed"
  appears with Claim (AC-PROV-01, 409 `duplicate_business_suspected`). "None of these – create new" proceeds with
  `acknowledgeDuplicates`.
- **AC-f2** Given a submitted claim without evidence, then 422 `evidence_required` shows "Add at least one document".
- **AC-f3** Given a claim in NeedsInfo, then the status page shows the request, and "Upload more evidence" responds
  (API-40.22).
- **AC-f4** Given a rejected claim within 30 days, then the reason code's text and Appeal show. Past the window or
  appealed once, Appeal is gone (422 `appeal_not_allowed`).
- **AC-f5** (changed by DEC-059) Given a claim closed because another claim on the business was approved (REJECTED
  `CONFLICT_RESOLVED`), then only "This business has been verified for someone else, so this claim was closed. If you
  run it, contact support." is shown, with the support link and no claimant details. While claims are open, nothing
  says another exists.
- **AC-f6 (kn)** Given `kn`, then the wizard's steps, field errors, the claim timeline states and the reason codes
  render from KN keys. A business name typed in Kannada is accepted and shown.

### Hand-offs

- **Architect:**
  - Q4's endpoint fields.
  - Q7's `until: "CLOSING"` shape and its error code.
  - How the clients read the duration list.
  - Design questions 5, 8 and 9, which are not mine.
- **Security-privacy:** design questions 6 and 10. The privacy preview's allowlist test (AC-c6).
- **UX-localization:**
  - The Q12 partial-failure copy.
  - The disabled "Until closing" reasons.
  - Design question 11.
  - The KN drafts.
- **Tester:** these ACs go to the coverage map. Add API-40.6b to the BOLA matrix.
- **Backlog, after the owner answers:**
  - ST-053's row gains slices e and f and cites SCR-WP-01..10.
  - ST-063's row notes the overview card.
  - ST-086 gains API-40.6b, the "until closing" field and the OD-07 resolution.
  - ST-201 gains CSV export, if Q2's gap answer is approved.

## 14. Changes after the reviews and the owner's answers (2026-12-18; binding, overrides §1–§9)

The owner accepted every recommendation (DEC-054). Status: APPROVED design. The reviews' "0056" is **0057**:
ST-060 slice 1 (#143) took 0056.

**Slices:** a1 (permissions, the branch list API-40.6b, the provider read of hours, special hours and live status in
`ProviderBranchDto`, the public preview read), a2 (API-40.10, 40.11, 40.12, 40.15, migration 0057), b (shell,
overview, business profile, the console's language), f (onboarding and claim status, DEC-054 item 1), c (branches),
d (hours and live status), e (catalog, after ST-060's slices 1–4). Order: a1 → a2 → b → f → c → d → e.

**Permissions (security S-1, S-7; architect F7):**
- New permissions `branch.hours.edit` and `branch.status.set` in `ProviderScope.Grants`, each named; OWNER all
  branches, BRANCH_MANAGER their own branches only; never a `branch.` prefix match (it would grant
  `branch.staff.manage`). CATALOG_EDITOR gets nothing in R0 (delegation, API-40.16, isn't built).
- `BranchAccess` takes the endpoint's permission instead of `BranchProfileEdit`.
- Operational status: OWNER only (or a draft's creator while the business has no owner); refused for a SUSPENDED or
  UNMANAGED business.
- No permission, or another business's id, is 404 (DEC-054 item 7). A special-hours `{sid}` must belong to the
  path's branch, else 404 (S-2). The 404 matrix covers every new route; the LOC-05.3 scanner runs over API-40.6b
  and the preview read.

**The branch list API-40.6b (architect F11, S-1):** one set-based query; the caller's visible branches (owner all,
branch manager their own); `id, name, nameKn, status, locationType, localityName, version, publishBlockers[]`
(codes), `hasHours`, `locationReview.reason`, `liveStatus {status, expiresAt, isCurrent}`; no address, no point.

**Provider read and preview (architect F8, F9; security S-4; UX B1):** `ProviderBranchDto` (API-40.7 GET) adds the
regular hours, the special hours from today, and the live status. A new
`GET /v1/provider/branches/{id}/public-preview` runs the public profile's `ProfileBuilder` on the branch, draft or
published, so the preview is exactly what customers would see; the web renders it with the public profile's
components, headed "Preview – this branch isn't published" for a draft. No "View public listing" for a draft.

**Hours, API-40.10 (architect F10, S-6):** If-Match on the branch version; a full replace of every schedule kind
(an empty list removes the kind); Sunday's overnight interval is checked against Monday; `24:00` only as a close; at
most 63 intervals a branch. Audited (DEC-054 item 4).

**Special hours, API-40.11 (architect F12, F13; S-5, S-6):** the overlap check runs under the branch lock; at most
60 rows ending today or later; a row that has started can be deleted (it ends early: its `date_to` becomes
yesterday, or it is deleted if it starts today), a row wholly in the past can't (409); the note is refused with
`422 contact_details_not_allowed` for contact details or a line break. Audited.

**Live status, API-40.12 (architect F3, F4, F5, F14; S-6; DEC-054 item 2):**
- Durations from config: 1, 2 (default), 4 h, or `until: "CLOSING"` (the open period's end, capped at 12 h; 422
  `invalid_state_transition` when the branch isn't open now). `set_at` and `expires_at` are computed in SQL
  (`now()`, `now() + make_interval(...)`), never in the app.
- It doesn't touch the branch row (no version bump, no reindex); the profile's `lastUpdatedAt` reads `set_at`.
- Replacing or clearing copies the old row into `live_status_history` with `cleared_reason` REPLACED or PROVIDER
  (a CHECK in 0057). No EXPIRED sweep: INV-06's "Not recently confirmed" reads the expired current row (a recorded
  deviation from SM-11). The history's retention and its `set_by` on account deletion go to security with ST-086.
- Refused for an UNMANAGED or not-ACTIVE business, and past 30 changes a branch an hour (429).
- Writes EVT-11 `LiveStatusChanged`, not `BranchUpdated`.

**Operational status, API-40.15 (architect F2, F6; S-6, S-7; DEC-054 item 3):** migration 0057 adds the reason code
and `reopens_on`; each change writes `business_status_history` and an audit row; the business `FOR NO KEY UPDATE`
and no branch locks; PERMANENTLY_CLOSED is one-way for the owner; at most 10 changes a business a day. Writes one
EVT-13 `BusinessOperationalStatusChanged`; the consumers fan out to the business's branches (at most 50), as for
`ProviderVerified`. `reopens_on` is shown, it doesn't reopen the business by itself.

**Open-now rows (architect F1):** never written in the request. `BranchAvailabilityConsumer` learns EVT-11 and
EVT-13 and keeps doing `BranchUpdated`. Hours and special-hours writes send `BranchUpdated` (`hours`,
`specialHours`) for a public branch and touch the branch.

**Contacts (security S-3):** API-40.9 gains `isPublic`, default false for an email; 0057 sets existing emails private.
The web's tick "Show this email publicly" sets it (ST-041 S-5). This is slice a2's.

**Web (UX M1–M8, S-10, S-11):** the console takes the account's language, then the browser's, then English, with a
switch and the Kannada font (`(console)/layout.tsx` stops hard-coding `lang="en"`); copy in `lib/copy-provider.ts`
(`wp.<screen>.<element>`); a `ConfirmSheet` (native `<dialog>`) for permanently closing, archiving and unpublishing;
each business state has a next step on the overview; typed input survives a 412, a 401 and leaving the page; the
live status loses its current look on expiry without a reload and refreshes on focus; "Also add to other branches"
with a checklist and a result per branch (DEC-054); the storefront GPS has its own helper (full precision with
accuracy, only on a tap, never stored, put in the URL or logged); sign-out discards answers in flight; one message
for 403 and 404.

**Not here:** the branch-phone OTP (DEC-054 item 8), KPI tiles (ST-205, R2; ST-063's card later), the catalog's CSV
export (ST-201), the live-status note on screen.

## 15. Slice a1 as built (2026-12-18)

Built as §14, with these differences:
- **Live status shows only for a MANAGED business** in the provider read and the list, as in public
  (`ProfileBuilder.LiveStatus`); a draft business (NEVER_MANAGED) never has one.
- **The list has no LIMIT:** PROV-04.2's branch limit bounds it. `publishBlockers` are given for every status.
- **The special-hours read has no cap** until slice a2's 60-row limit.
- **The preview takes `?lang=`**, as the public profile does, and runs its permission check and read in one
  REPEATABLE READ snapshot.
- **Guards no test can break:** the preview SQL's SERVICE_AREA_ONLY case (`ck_point_by_type` forbids the row; the
  builder's own check, broken and caught, backs it), and the snapshot isolation (no hook to interleave a second
  transaction).

## 16. Slice a2 as built (2026-12-19)

Built as §14 (migration 0057, `0057_provider_dashboard_writes.sql`), with these differences:
- **State refusals answer 422 `invalid_state_transition`** (architect F16), and a 61st future special-hours row
  422 `special_hours_limit_reached`.
- **Live status takes no note** (DEC-054 item 5 keeps it off the R0 screen); the column stays NULL. Clearing with
  nothing set answers 204 and writes nothing. A set needs a MANAGED, ACTIVE business; a clear works in any state
  (commit hook review), so a status left from before a closure or a loss of management can still be taken down.
- **The live-status hourly limit is a counter row per branch** (`provider.live_status_write_counts`, a fixed UTC
  hour); `Retry-After` is the bound (3600 s; 86400 s for the business's daily limit).
- **The special-hours audit diff is `{status, kind}`** (the audit allowlist has no dates); the hours diff is
  `{from, to, kind[]}`.
- **EVT-11 is written for drafts too**; the web refresh filters to published branches. EVT-13 also reaches the
  search document source and the web refresh. EVT-11 payload: `{branchId, status, setAt, expiresAt, isCleared}`.
- **TEMPORARILY_CLOSED to TEMPORARILY_CLOSED is allowed** (a new reason or date); ACTIVE to ACTIVE is refused.
  Operational reason codes: REOPENED; RENOVATION, HOLIDAY, SEASONAL, PERSONAL, OTHER; CLOSED_BY_OWNER, MOVED, OTHER.
- **An hours PUT always moves the version** and sends `BranchUpdated[hours]` for a published branch, even with no
  change.
- **Contacts:** a phone or WhatsApp number sent with `isPublic: false` is 400.

## 17. Slice b plan (2026-12-19; for review before code)

### 17.1 A gap found while planning

ST-050 built API-40.1 and API-40.4 for **a draft's creator only**:
- `BusinessDraftService.ListMineAsync` lists the caller's own open drafts (`created_by = caller AND
  publication_status = 'DRAFT'`). Its doc comment still says "until ST-052 grants roles", and ST-052 is DONE.
- `GetAsync` and `UpdateAsync` read the business through `SelectDraft`, the creator's draft.

So an owner whose claim was approved sees **no business** on `/provider`. A branch manager can't open the profile.
Nobody can edit a verified business. 03 §4 says otherwise:
- API-40.1 lists "businesses where caller has any role".
- API-40.4 is "P(business.profile.edit) or draft creator". "Changes on verified published business publish
  immediately (subject to moderation filters); on unverified business remain draft (PROV-02)".

§1 called these "built", and no review caught it. Slice b can't meet AC-b2, b3, b5 or b9 without them, so slice b
starts with a backend part, **b0**, in its own PR. **Class: Specified** (03 §4 API-40.1, API-40.4); no owner
decision is needed unless a reviewer disagrees with 17.2's choices.

### 17.2 Slice b0: backend

**API-40.1 `GET /v1/provider/businesses`:**
- The caller's ACTIVE roles' businesses, plus the open drafts they created and nobody owns.
- One row a business. `roles[]` holds the caller's role names: `DRAFT_CREATOR` for an open draft's creator, as today.
- New field `operationalStatus`, so the switcher can mark a closed business.
- Archived businesses are left out.
- Bounded by the existing `MaximumDrafts` (50), renamed `MaximumListed`. Ordered by name, then id, so the switcher is
  stable.
- **New `IProviderRoles.BusinessesWithRolesAsync(connection, userId, ct)`** in Identity.Contracts. It returns
  `(businessId, role)` pairs for ACTIVE roles, so Provider never reads Identity's tables (ARC-02.1).

**API-40.4 `GET /v1/provider/businesses/{id}`:**
- For anyone with any ACTIVE role on the business, or an open draft's creator. Others get 404 (DEC-054 item 7).
- A branch manager and a catalog editor get the same DTO; the web shows it read-only (AC-b9).
- New fields:
  - `operationalStatus`, `operationalReasonCode` and `reopensOn` (0057);
  - `branchCount`, for the close sheet's "{count} branches";
  - `permissions[]`: the caller's business-level permissions (`business.profile.edit`, `branch.create`, …), from
    `ProviderScope.Grants`.
- The web hides what the caller can't do (02 §8); the API stays the enforcement.
- `ETag` = version, as today.

**API-40.4 `PATCH`:**
- `business.profile.edit` (an OWNER, or an open draft's creator while nobody owns it), with If-Match. Same field
  rules as today (`BusinessFieldRules`: description ≤ 2000, https website, `contact_details_not_allowed`).
- **Refused for a SUSPENDED or PERMANENTLY_CLOSED business** (422 `invalid_state_transition`), as API-40.15 does.
- **Unverified business:** behaves as today. Nothing is public, so nothing is sent.
- **Verified and published:** the change is public at once (03 §4). In the same transaction, one `BranchUpdated`
  goes out for each PUBLISHED branch (at most `MaxBranchesPerBusiness`, 50), with
  `changedFields: ["business"]`, `status` and the branch's version.
  - The existing consumers already rebuild a branch's search document (title from the business's name, categories)
    and refresh its web page on `BranchUpdated`.
  - No new event, and no change to 03 §5.
  - Branch versions don't move: the business version moved.
- **Audit:** `BUSINESS_PROFILE_CHANGED` with the changed field names only, never values (ARC-09.1, as the hours
  audit). Written for a verified business only; a draft's edits stay unaudited, as today.
- **Locks:**
  - The business `FOR UPDATE` (as today), then the published branches' ids read under the business lock.
  - No branch row locks: the outbox rows only name the branches.
  - A concurrent branch publish takes the business `FOR SHARE` (`BranchPublicationService`), so it waits. A branch
    published after the edit has its own `BranchPublished`.
- **Categories on a verified business:** the change publishes too, and the same `BranchUpdated` carries it. The
  primary category must stay among `categoryIds`, as today.

**Out of b0:** PROV-02.1's "private draft revision" for a claimant of an existing listing. A claimant has no role
until approval, so there is nothing for them to edit in R0. The web's `wp.profile.draftClaim` line is not used in
slice b. It goes to the PO as a follow-up, not a new story.

### 17.3 Slice b: web

**Language (UX M1, §14):**
- The provider pages are client-rendered, so the language is chosen in the browser by `useConsoleLocale()`:
  1. the account's `preferredLocale` once the session is known;
  2. otherwise the browser's languages (`navigator.languages`, `kn` before `en`);
  3. otherwise English.
- `ProviderShell` sets `document.documentElement.lang`, and the copy follows. `(console)/layout.tsx` keeps
  `lang="en"` for the server's frame, so the admin pages stay English and unchanged. Its TODO moves to the admin
  pages, which this story doesn't localise (UX M1: "The admin console stays English").
- The switch "ಕನ್ನಡ" / "English" (`nav.otherLanguage`) sends `PATCH /v1/me {preferredLocale}`. On a failure it still
  switches this tab and says the choice wasn't saved.
- The Kannada font stack and line height come from the customer site's `:lang(kn)` rules, which already exist.

**Copy:**
- `web/src/lib/copy-provider.ts`: the `wp.*` keys from §12, EN and KN (DEC-031 drafts).
- `tp(locale, key, vars)` with the same `{name}` and `{count, plural, …}` handling as `t()`.
- A unit test checks that every key has both languages and that no other provider file holds an English literal
  (the CS rule "copy through `t()`").

**API client (`web/src/lib/provider-api.ts`):**
- `readMyBusinesses`, `readBusiness`, `readBusinessBranches` (API-40.6b), `updateBusiness` (If-Match) and
  `setOperationalStatus`.
- Each returns an outcome union (`found`, `signed-out`, `not-found`, `conflict`, `invalid{field, code}`, `rate-limited{retryAfterSeconds}`,
  `unavailable`), as `admin-api.ts` does. 403 and 404 are both `not-found` (one message, §12).

**Routes (client-rendered, under `(console)/provider`):**
- `/provider`:
  - no business: the empty state, with "Create or claim your business" pointing to the app until slice f;
  - one business: `router.replace` to `/provider/b/{id}`;
  - several: the list to choose from.
- `/provider/b/[businessId]`: the overview (SCR-WP-01).
- `/provider/b/[businessId]/profile`: the business profile (SCR-WP-04).
- The business id is only in the URL, never in storage (AC-b2).

**Components (`web/src/components/provider/`):**
- `ProviderShell`: header with the business switcher, the role badge, the language switch and a skip link; `nav`
  "Business menu"; `main`.
- `ProviderRefusalNotice`: signed out with returnTo, not found, offline.
- `ConfirmSheet`: native `<dialog>` with `showModal()`, `aria-labelledby` and `aria-describedby`, Esc and Cancel to
  close, focus back to the trigger, the safe action focused first, buttons ≥ 44 px that wrap. Never `window.confirm`.
- `Overview`: the verification card for each state, the attention list built from API-40.6b, and the free-tier card.
  - Attention items: not publishable (blocker count), location waiting, no hours, status expired. Each links to its
    branch page, which slice c builds; until then the link goes to the branch preview read.
  - An expired status reads "Not recently confirmed (last: {status}, {time})" (AC-b4).
- `BusinessProfileForm`:
  - The fields: name, Kannada name, description with a counter, categories as read-only names with "Change in the
    app" until the taxonomy picker exists, website.
  - "Not published" on a draft.
  - A 412 keeps the typed values and shows `wp.common.changedElsewhere` with a reload.
  - A 401 keeps them and asks the user to sign in again.
  - A field error from the API is shown under its field.
- `OperationalStatusForm`: the radio group, the optional reopening date and the reason code. Permanently closed goes
  through the `ConfirmSheet`, which needs a reason. When the business is permanently closed, the form is read-only
  with "Contact support to reopen".

**Not in b:** the branch switcher (slice c, with the branch pages), "View public listing" (slice c), and the
verification note (`{note}` in INFO_REQUESTED and REJECTED), which comes with slice f's claim status. Slice b shows
the state lines without the note, under keys of their own.

### 17.4 Tests

- **b0:**
  - Integration tests for API-40.1 with roles (owner, branch manager, revoked role, draft creator, another user's
    business), each with its `roles[]`.
  - GET for each role, and 404 for anyone else.
  - PATCH: an owner on a verified business sends one `BranchUpdated` for each published branch and none for a draft
    branch, writes the audit row, and refuses a branch manager, a suspended or permanently closed business, and a
    stale version.
  - The 404 matrix and the LOC-05.3 scanner over the new fields.
- **b (Vitest):**
  - each component's states (loading, error, offline, not found, signed out);
  - the language resolution and switch;
  - `ConfirmSheet`'s focus and Esc;
  - the profile form's 412, 401 and field errors;
  - the attention list's rules;
  - the KN render.
- 100 % line and branch coverage on both.

### 17.5 Questions for the reviews

1. Architect: fanning `BranchUpdated[business]` out from the PATCH (≤ 50 outbox rows in the request), against a new
   event that the consumers fan out, as EVT-13 does.
2. Architect: `IProviderRoles.BusinessesWithRolesAsync` as the boundary for API-40.1's role list.
3. Security: `permissions[]` in the business read. Does showing a caller their own permissions leak anything? Is
   refusing a PATCH on a SUSPENDED or PERMANENTLY_CLOSED business enough?
4. UX: the language chosen in the browser (account, then browser, then English), with `<html lang>` set by script.
   A Kannada user sees the English skeleton for a moment on the first load.

## 18. Architect review of §17 (2026-12-19)

**Verdict: APPROVE WITH CHANGES.**

**Summary.** The gap is real.
- `OwnDraft` (`BusinessDraftService.cs:26`) requires `created_by = caller`, `publication_status = 'DRAFT'` and an
  unverified business.
- So after ST-052's approval, the owner loses API-40.1 and API-40.4 the moment they gain the OWNER role.

b0 follows 03 §4 and needs no new ADR or event.

What I traced:
- **Transaction.** One transaction in the PATCH. The business is locked `FOR UPDATE`, and no branch row locks are
  taken. Up to 50 outbox rows and 1 audit row are written, all before commit. There are no external calls.
- **Lock order.**
  - Publish takes the business `FOR UPDATE` (`BranchPublicationService.cs:31`), not `FOR SHARE` as §17.2 says.
  - Unpublish and archive take it `FOR SHARE` (`:117`).
  - Both conflict with the PATCH's `FOR UPDATE`, so they run one after the other.
  - The PATCH locks only the business row, so it can't form a cycle with a branch write: business first, then
    branch (CS-45).
  - Under READ COMMITTED, the published branches are read in a statement after the lock is granted. They therefore
    include a publish that committed while the PATCH waited. A publish that waits for the PATCH reads the new name
    itself and sends `BranchPublished`.
- **Search.** `BranchDocumentSource` re-reads `v_public_branches` and uses `branch_version + business_version` as the
  source version (`BranchDocumentSource.cs:81`). A business-only change therefore raises the document's version, and
  the writer doesn't skip it.
- **Consumers.** None filters on `changedFields`, so `BranchUpdated[business]` reaches the search source, the web
  refresh (published branches only, deduplicated by branch) and the open-now consumer, which harmlessly rewrites
  the same row.
- **Web.** No resources beyond React effects, a `<dialog>`, and `online`/`offline` listeners (F7).

**§17.5 q1: fan out in the request, or a business event fanned out by the consumers?** Fan out in the request,
as §17.2 says:
- 03 §5 already names `BranchUpdated` (EVT-09) as what Search and the web refresh consume.
- The per-branch deduplication in the web refresh and the search writer stays the only path.
- 50 outbox rows in a short transaction cost little.

A business-level event would need a new name in 03 §5. It would also need a fan-out in each of three consumers,
which is the pattern EVT-13 needed only because an operational change has its own payload. Write the rows in one
`INSERT … SELECT` if `OutboxWriter` allows it, else in a loop (F4).

**§17.5 q2: `IProviderRoles.BusinessesWithRolesAsync`.** Yes. It matches `RolesOnAsync` and `HasOwnerAsync`,
Provider keeps reading only Identity.Contracts (ARC-02.1), and no `v_public_*` view of role assignments exists to
join instead. It must be bounded (F5).

### Findings (most severe first)

- **[MAJOR] F1 One access rule (`BusinessDraftService.cs:26`, `ProviderScope`).**
  - The "open draft's creator" rule is written twice: in `OwnDraft`'s SQL, and in `ProviderScope` (which API-40.6b,
    API-40.15 and the branch writes use).
  - §17.2 adds role holders to the list, GET and PATCH. If b0 widens `OwnDraft` with its own SQL, the two rules will
    drift.
  - Required:
    - API-40.1, the GET and the PATCH all decide access through `ProviderScope`. The GET needs "any role, or an open
      draft's creator while nobody owns it"; the PATCH needs `business.profile.edit`.
    - The PATCH checks again in its transaction, on the business row it locked (CS-47).
    - `OwnDraft` survives only where a query must find drafts: API-40.1's list of drafts.
  - (CS-17, repeat of lesson: A rule narrowed in one place is narrowed wherever its condition is written; and of
    lesson: A check made before the transaction can be stale inside it)
- **[MAJOR] F2 `changedFields: ["business"]` is not a known name (`ProviderEvents.cs:115`).**
  - `BranchChangedFields` lists the public fields `BranchUpdated` may name (LOC-05).
  - Add `Business = "business"`, with its doc ("the business's public fields changed: name, Kannada name,
    description, website, categories").
  - A test in the search source and the web refresh shows that an event naming only `business` rebuilds the
    document and refreshes the page. (03 §5 EVT-09)
- **[MINOR] F3 The lock text, and a race test (`ST-053-provider-dashboard.md` §17.2).**
  - Correct "a concurrent branch publish takes the business `FOR SHARE`": publish takes `FOR UPDATE`, and unpublish
    and archive take `FOR SHARE`.
  - Add a race test: hold a publish's transaction open, start the PATCH, release the publish. The branch's search
    document then ends with the new name, and exactly one of `BranchUpdated[business]` or `BranchPublished` carries
    it in the order the commits happened. (CS-48)
- **[MINOR] F4 The outbox rows.**
  - Write the 50 rows in one statement if `OutboxWriter` allows it, and say so in the code. If not, write them in a
    loop and say why.
  - Either way, count the rows in the test with the most published branches the test base can make: at least two
    published branches and one draft branch. (CS-42)
- **[MINOR] F5 Bound the role list (`IProviderRoles.BusinessesWithRolesAsync`).**
  - It takes a limit, so the Identity query is never unbounded.
  - Provider orders the union of roles and drafts by `display_name, id`, then applies `MaximumListed`.
  - Test: a user with two roles on one business gets one row with both roles. (CS-42)
- **[MINOR] F6 A stricter check meets old rows (`BusinessFieldRules.Check` on `Merge`).**
  - A verified business can carry text the rules now refuse: a listing imported or approved before
    `contact_details_not_allowed` (ST-041), or an `http://` website. A PATCH of only the website would then fail on
    the description.
  - Keep the whole check, so no edit republishes refused text, but test it. A verified business whose stored
    description has a phone number gets 422 naming `description` on a website-only PATCH.
  - The web shows that error under the description, even though the user didn't touch it (AC-b7).
  - (repeat of lesson: A stricter validator meets the rows the old one let in)
- **[MINOR] F7 Web cleanup (CS-41).**
  - Every read effect in the new pages drops a late answer (the `isCurrent` pattern of the admin pages).
  - The `online`/`offline` listeners and the `<dialog>`'s `cancel`/`close` listeners are removed on unmount.
  - Sign-out drops answers in flight (§14).
  - A test unmounts a page with a read pending and checks nothing is set afterwards.
- **[NIT] F8 The audit diff.** `BUSINESS_PROFILE_CHANGED` carries `{fields[]}` (field names only). Add the key to
  the audit diff allowlist in `Admin.Contracts/AuditLog.cs`, with a test that a value never reaches it.

**Follow-ups (non-blocking):**
- `BranchAvailabilityConsumer` could skip an event whose only changed field is `business`. Leave it: the rewrite is
  idempotent and cheap.
- PROV-02.1's draft revision for a claimant of an existing listing goes to the PO, as §17.2 says.

## 19. Security review of §17 (2026-12-19)

**Full review:** `Docs/security/reviews/ST-053.md`, "Slice b plan review".

Reviewer: security-privacy. Scope: design §17 (slice b0, the backend; slice b, the web) with the architect's §18.

**Verdict: APPROVE WITH CHANGES.** S-12 and S-13 must be built into b0. S-14–S-16 are LOW. S-13 also needs an
owner's choice.

#### What changes, and who can reach it

- **API-40.1:**
  - Today it lists only a draft's creator's own drafts.
  - After b0 it lists every business where the caller holds an ACTIVE role, plus their open drafts that nobody owns.
- **API-40.4 GET:**
  - Today only a draft's creator can read it.
  - After b0, any ACTIVE role holder can: an owner, a branch manager or a catalog editor.
- **API-40.4 PATCH:**
  - Needs `business.profile.edit`: an OWNER, or an open draft's creator.
  - On a verified, published business the change is **public at once** (03 §4).
  - Refused for SUSPENDED and PERMANENTLY_CLOSED.
- **Web:** the console's language, the profile form, the confirm sheet. No new storage.

#### Threats, controls and tests

| Threat | Control | Test |
|---|---|---|
| BOLA on the three routes (API-04.2) | `ProviderScope` decides (§18 F1). Another business's id is 404, and so is a revoked role. The PATCH checks again on the locked row | The 404 matrix gains API-40.1 (never lists it), GET and PATCH. Revoke the role between GET and PATCH: 404 and nothing written (S-16) |
| Privilege: a branch manager or catalog editor editing the business (E) | PATCH needs `business.profile.edit`. `Grants` gives it to no branch role (business-level check, `BranchId` null) | A branch manager's and a catalog editor's PATCH is 404. Their GET has `permissions: []` (S-14) |
| Personal data shown to branch staff (I) | `legalName` only to holders of `business.profile.edit` (S-12) | A branch manager's GET has no `legalName` key |
| A verified listing renamed into someone else's (S, listing hijack in reverse) | The contact filter. The audit keeps the old and new name. The owner chooses whether a rename waits for review (S-13) | PATCH of the name on a verified business: audit row with both names, `BranchUpdated[business]` for each published branch |
| Contact details or a messaging link put public by an edit (I, DEC-032) | `BusinessFieldRules.Check` on the merged fields (name, Kannada name, description, website https and no messaging link), as for drafts. Old rows are checked too (§18 F6) | 422 `contact_details_not_allowed` for a phone in full-width digits in the description of a verified business. 400 for an `http://` website |
| Values in the audit or events (I, ARC-09.1) | `BUSINESS_PROFILE_CHANGED`: changed field names, plus the display name before and after (public text, S-13). Never the description, website or legal name. `BranchUpdated` carries names only | Assert the audit diff's keys. grep the outbox payloads for the seeded description |
| Typed text kept over a 401 (I) | In React state only, never in web storage. Dropped at sign-out with answers in flight (S-11) | Sign out with a form open: nothing in `localStorage`/`sessionStorage`, and the form clears |

#### Findings

**S-12 [MEDIUM] b0: the legal name to branch staff (DPDP data minimisation).**
- A sole proprietor's legal name is their own name, and it isn't public: API-21.1 never shows it.
- §17.2 gives every role holder the same DTO.
- Fix: the GET sends `legalName` only when the caller holds `business.profile.edit`. For anyone else the key is left
  out, not sent as null, so a client can't tell "none" from "hidden".
- Test: a branch manager's GET has no `legalName` key.
- Owner: developer, b0.

**S-13 [MEDIUM] b0: renaming a verified business (the verified badge on a new name).**
- 03 §4 makes a verified business's edits public at once, "subject to moderation filters".
- A rename keeps the **Verified provider** badge. An owner verified as one shop could take a better-known name, and
  ownership verification wouldn't cover it.
- R0 has no re-verification yet (PROV-03.4's freeze isn't built; `verification_status` has no frozen value), so
  b0 has nothing that holds the rename.
- Fix in b0, whatever the owner chooses:
  - `BUSINESS_PROFILE_CHANGED` keeps `displayName {from, to}` and `displayNameKn {from, to}` when they change. These
    are public text, not personal data, so staff can see a rename.
  - Every other field is listed by name only.
- **Owner's choice (Gap; no decision found in `Docs/decision-log.md` for renames):**
  - (a) A rename goes public at once (03 §4 as written), and the audit row is the control. This is my
    recommendation for R0.
  - (b) A rename of a verified business waits for staff review.
- Owner: owner (choice); developer (audit).

**S-14 [LOW] b0: `permissions[]` (q3).**
- Showing callers their own permissions leaks nothing: they hold them, and the API still decides.
- But `Grants` answers `true` for an OWNER and *any* string (`ProviderScope.cs:196`).
- Fix: compute `permissions[]` over a fixed list of business-level permission names (`business.profile.edit`,
  `branch.create`, `business.operational.set` if one exists, else `business.profile.edit` covers it), each checked
  through `ProviderScope.CheckAsync`. Never echo a role's whole grant.
- Test: owner, draft creator, branch manager (`[]`) and catalog editor (`[]`).
- Owner: developer, b0.

**S-15 [LOW] b0: the states a PATCH is refused in (q3).**
- SUSPENDED and PERMANENTLY_CLOSED are enough for R0. REVOKED and REJECTED businesses have no OWNER role (SM-03), and
  an UNMANAGED one has nobody with the permission. Each of these is 404 through `ProviderScope`, which the test
  should show.
- When PROV-03.4's re-verification freeze is built, the PATCH must also be refused while frozen. The developer
  notes record this against that story, to be added when it is written.
- Owner: developer, b0.

**S-16 [LOW] b0: the matrix and revocation.**
- Add API-40.1, GET and PATCH to the BOLA 404 matrix. An answer of every route is `Cache-Control: no-store`, as for
  the rest of `/v1/provider` (S-11).
- Revocation tests:
  - A role revoked while the PATCH waits for the business lock gives 404, and nothing is written (the
    `ArchivedWhileWaitingAsync` pattern).
  - A revoked role's business is gone from API-40.1 at once.
- Owner: developer, b0.

#### Answers

- **§17.5 q3:**
  - `permissions[]` leaks nothing, given S-14.
  - Refusing SUSPENDED and PERMANENTLY_CLOSED is enough, given S-15.
  - The legal name is the real exposure (S-12).
- **§17.5 q4 (language), security view:**
  - `PATCH /v1/me {preferredLocale}` already exists (API-10.8) and validates `en`/`kn`.
  - Reading `navigator.languages` sends nothing anywhere.
  - No finding.

#### Still open for the owner

- S-13: whether renaming a verified business goes public at once (recommended for R0, with the audit row) or waits for
  staff review. A search of `Docs/decision-log.md` for renames and re-verification found no decision.
- **Settled 2026-12-19 by DEC-055:** the owner chose (b). A rename waits for staff review (design §21).

## 20. UX review of §17 (2026-12-19)

Reviewer: ux-localization. Scope: §17.3 (the web) and §17.5 q4.

**Verdict: APPROVE WITH CHANGES.** U1 is MAJOR; the rest are MINOR. The copy below is EN with KN drafts (DEC-031:
drafts until a fluent reader confirms).

**§17.5 q4 (the language chosen in the browser):** yes, on two conditions:
- The provider pages show no text until the language is known (U1).
- The browser's languages are used only before sign-in.

Kannada through `:lang(kn)` needs a rule that doesn't exist yet (U2).

### Findings

- **[MAJOR] U1 No flash of English for a Kannada user (UX-I18N-01, NFR-11.4).**
  - Every provider page first waits for `restoreSession()` anyway, so it doesn't need to render English text first.
  - Until the session is known, `ProviderShell` renders the skeleton of the final layout, with no words. The accessible
    name is the existing `aria-busy="true"` region only.
  - Then it uses the account's language. A signed-out visitor gets the browser's (`kn` first if listed), on the
    sign-in gate.
  - Test: with `preferredLocale: "kn"` and an English browser, the first text rendered is Kannada.
- **[MINOR] U2 The Kannada line height (UX-DS-11).**
  - §17.3 says the customer site's `:lang(kn)` rules exist. They don't: `globals.css` has only the font stack.
  - Add `html:lang(kn) { line-height: 1.6; }` to `globals.css`. It improves the customer site's Kannada pages too, and
    the change is safe: conjuncts gain room and nothing loses it.
  - Bundling Noto Sans Kannada (it is named, not loaded) stays a follow-up for the whole web, outside this story.
- **[MINOR] U3 Verification lines without the note (§17.3 "Not in b").** New keys are used until slice f brings the
  note. Each one names where to act.

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.overview.verification.INFO_REQUESTED.short | We need more information. See the details and reply in the itsNearby app. | ನಮಗೆ ಇನ್ನಷ್ಟು ಮಾಹಿತಿ ಬೇಕು. ವಿವರ ನೋಡಿ, itsNearby ಆ್ಯಪ್‌ನಲ್ಲಿ ಉತ್ತರಿಸಿ. |
  | wp.overview.verification.REJECTED.short | Not approved. See why in the itsNearby app. | ಅನುಮೋದನೆ ಆಗಿಲ್ಲ. ಕಾರಣವನ್ನು itsNearby ಆ್ಯಪ್‌ನಲ್ಲಿ ನೋಡಿ. |
  | wp.overview.verification.VERIFIED | Verified – customers see your listing. | ಪರಿಶೀಲಿಸಲಾಗಿದೆ – ಗ್ರಾಹಕರಿಗೆ ನಿಮ್ಮ ಪಟ್ಟಿ ಕಾಣಿಸುತ್ತದೆ. |

- **[MINOR] U4 The attention list's links (§12 SCR-WP-01: "each row a link to the fixing page").**
  - The preview read fixes nothing, so slice b's rows are plain text with the branch name.
  - Slice c turns them into links to the branch pages.
  - The count heading and the `ul` stay.
- **[MINOR] U5 Copy that §12 lacks.**
  - The radio labels reuse `profile.temporarilyClosed` and `profile.permanentlyClosed`.
  - Every reason in the sheet and in the temporary-closure form is a radio group with a visible legend, never a
    `<select>` (easier at 200 % and with TalkBack in Chrome).

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.profile.state.reasonLegend | Why? | ಯಾಕೆ? |
  | wp.profile.reason.RENOVATION | Renovation or repairs | ನವೀಕರಣ ಅಥವಾ ದುರಸ್ತಿ |
  | wp.profile.reason.HOLIDAY | Holiday | ರಜೆ |
  | wp.profile.reason.SEASONAL | Closed for the season | ಈ ಋತುವಿನಲ್ಲಿ ಮುಚ್ಚಿದೆ |
  | wp.profile.reason.PERSONAL | Personal reasons | ವೈಯಕ್ತಿಕ ಕಾರಣಗಳು |
  | wp.profile.reason.CLOSED_BY_OWNER | I have closed the business | ನಾನು ವ್ಯಾಪಾರವನ್ನು ಮುಚ್ಚಿದ್ದೇನೆ |
  | wp.profile.reason.MOVED | Moved to a new place | ಹೊಸ ಸ್ಥಳಕ್ಕೆ ಸ್ಥಳಾಂತರಗೊಂಡಿದೆ |
  | wp.profile.reason.OTHER | Other | ಬೇರೆ |
  | wp.profile.state.save | Save business status | ವ್ಯಾಪಾರದ ಸ್ಥಿತಿ ಉಳಿಸಿ |
  | wp.profile.categoriesReadOnly | To change your categories, contact support. | ನಿಮ್ಮ ವರ್ಗಗಳನ್ನು ಬದಲಾಯಿಸಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ. |
  | wp.profile.readOnly | Only the owner can change these details. | ಈ ವಿವರಗಳನ್ನು ಮಾಲೀಕರು ಮಾತ್ರ ಬದಲಾಯಿಸಬಹುದು. |
  | wp.shell.languageNotSaved | Language changed on this device only – we couldn't save it to your account. | ಈ ಸಾಧನದಲ್ಲಿ ಮಾತ್ರ ಭಾಷೆ ಬದಲಾಗಿದೆ – ನಿಮ್ಮ ಖಾತೆಗೆ ಉಳಿಸಲು ಆಗಲಿಲ್ಲ. |
  | wp.shell.chooseBusiness | Choose a business | ವ್ಯಾಪಾರವನ್ನು ಆರಿಸಿ |
  | wp.shell.skipToContent | Skip to content | ಮುಖ್ಯ ವಿಷಯಕ್ಕೆ ಹೋಗಿ |
  | wp.shell.menu | Business menu | ವ್ಯಾಪಾರದ ಮೆನು |
  | wp.shell.overview | Overview | ಸಾರಾಂಶ |

  - "Change in the app" (§17.3) is replaced by `wp.profile.categoriesReadOnly`. The Android provider mode may not be
    installable at launch (PO §13).
- **[MINOR] U6 Field errors after a 422 on a field the user didn't touch (architect F6).**
  - The error summary at the top receives focus and links to the description, so a screen-reader user hears why the
    website change wasn't saved.
  - No field-error copy exists on the web yet, so these keys are new:

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.error.contactDetails | Remove phone numbers, emails and chat links – add them as contacts instead. | ಫೋನ್ ಸಂಖ್ಯೆ, ಇಮೇಲ್ ಮತ್ತು ಚಾಟ್ ಲಿಂಕ್‌ಗಳನ್ನು ತೆಗೆಯಿರಿ – ಅವನ್ನು ಸಂಪರ್ಕಗಳಾಗಿ ಸೇರಿಸಿ. |
  | wp.error.tooLong | Use at most {max} characters. | ಗರಿಷ್ಠ {max} ಅಕ್ಷರಗಳನ್ನು ಬಳಸಿ. |
  | wp.error.websiteHttps | Enter a web address that starts with https:// | https:// ಇಂದ ಆರಂಭವಾಗುವ ವೆಬ್ ವಿಳಾಸ ನಮೂದಿಸಿ |
  | wp.error.invalid | Check this field. | ಈ ಮಾಹಿತಿಯನ್ನು ಪರಿಶೀಲಿಸಿ. |
  | wp.error.summary | Your changes weren't saved. Fix {count, plural, one {# field} other {# fields}}: | ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿಲ್ಲ. {count} ಮಾಹಿತಿಯನ್ನು ಸರಿಪಡಿಸಿ: |

Every other point in §17.3 matches §12: the shell landmarks, `ConfirmSheet` (M3), the 412 and 401 states, the
free-tier card that is never hidden, and no KPI tiles.

## 21. Renames wait for staff review (DEC-055, 2026-12-19; plan, for review before code)

The owner chose S-13 (b): a change of `displayName` or `displayNameKn` on a VERIFIED business waits for staff review.
This overrides §17.2's "verified and published: the change is public at once" **for the two names only**. The
description, website and categories still publish at once. The design follows ST-051 slice 5's flagged-branch checks
(pending columns on the row, a staff list, a decision; DEC-053), so nothing new in kind is built.

### 21.1 Data (migration `0058_business_rename_review.sql`)

New columns on `provider.businesses`:
- `pending_display_name` and `pending_display_name_kn`: the names waiting for review. Same length checks as the
  public names; a Kannada name may wait alone.
- `name_review_since`: when the rename was asked for. It orders the staff list and is the decision's fencing token.
- `name_review_requested_by`: the user who asked (uuid, no FK, as `created_by`).

Rules:
- Checks:
  - `ck_business_name_review_together`: `name_review_since` and `name_review_requested_by` are both set exactly when
    a pending name is.
  - `ck_business_name_review_verified`: a pending name only on a VERIFIED business.
- Index `ix_business_name_review (name_review_since, id) WHERE name_review_since IS NOT NULL` for the staff list.
- Only verified businesses' names wait. A draft's rename is written straight to `display_name`, as today.

### 21.2 API-40.4 PATCH on a VERIFIED business

- **The names given differ from the public ones:** they go to the pending columns, `name_review_since = now()`, and
  `name_review_requested_by = caller`. A new rename replaces a waiting one and restarts its time.
- **The names given equal the public ones while a rename waits:** the owner withdraws it, and the pending columns are
  cleared.
- **Other fields** publish at once, with `BranchUpdated[business]` for each published branch (§17.2).
  - A PATCH that changes only the names sends no event: nothing public changed.
- **Field checks:**
  - `BusinessFieldRules` checks the merged fields, with the pending name in place of the public one, so a refused name
    never waits.
  - A name equal to another business's name is not refused. The duplicate check is API-40.2's, at creation.
- **Audit:**
  - `BUSINESS_RENAME_REQUESTED` with `displayName {from, to}` and/or `displayNameKn {from, to}`; `from` is the public
    name.
  - `BUSINESS_RENAME_WITHDRAWN`.
  - The other fields' `BUSINESS_PROFILE_CHANGED` (names only, S-13).
- **GET** adds `pendingName {displayName, displayNameKn, requestedAt}`, or null. Under S-12 it goes only to holders of
  `business.profile.edit`, because staff may refuse it and branch staff don't need it.

### 21.3 Staff: the rename list and decision (API-90.x, `ModeratorOrPlatformAdmin`, with the staff factor)

- `GET /v1/admin/business-renames`:
  - waiting renames, oldest first, cursor-paged on `(name_review_since, id)`;
  - each row: `businessId`, the public names, the pending names, `requestedAt`, and the business's
    `verificationStatus` and `branchCount`;
  - never the requester's phone.
- `GET /v1/admin/business-renames/{businessId}`: the same row with the business's categories and locality names
  (public facts only), so staff can judge the name.
- `POST /v1/admin/business-renames/{businessId}/decision` `{decision: APPROVE | REJECT, reasonCode, requestedAt}`.
  `requestedAt` is the `name_review_since` staff saw. A different or cleared one gives 409 `conflict` ("The owner
  changed or withdrew this rename"), and nothing is written.
  - **APPROVE:**
    - the pending names become the public names, and the pending columns are cleared;
    - `BranchUpdated[business]` for each published branch;
    - audit `BUSINESS_RENAME_APPROVED`;
    - event `BusinessRenameDecided {businessId, decision, reasonCode}`. It has no consumer until ST-070's owner
      notice, and the outbox marks it published, as `BranchLocationReviewDecided` (DEC-053).
  - **REJECT:**
    - the pending columns are cleared and the public name stays;
    - audit `BUSINESS_RENAME_REJECTED` with the reason code;
    - the same event.
  - **The event's decision is `APPROVE`, `REJECT` or `DROP`** (§24: `DROP` with reason `NOT_VERIFIED` for a business
    no longer verified; `BusinessRenameOutcomes` in the Provider contracts). ST-070's consumer handles all three and
    treats any other value as a fault.
  - Reason codes:
    - APPROVE: `MATCHES_BUSINESS`, `MINOR_CHANGE`;
    - REJECT: `MISLEADING`, `IMPERSONATION`, `CONTACT_OR_PROMOTION`, `OTHER`.
  - The staff member can't decide a rename of a business they hold a role on, claim, or asked for
    (`name_review_requested_by`). That is 403 `conflict_of_interest`, the rule and error of ST-051 slice 5's branch
    checks (`BranchReviewDecider.IsPartySql`, 01 "Platform staff vs business roles", J10, security ST-051 S-14).
- **Locks:** the business `FOR UPDATE`; then the published branches' ids, as in §17.2. Same order as the owner's
  PATCH (business only), so there is no deadlock.
- **Owner's view:** until ST-070's notice, the profile shows the outcome only by its absence. A rejected name is gone
  and the public name stays. `BUSINESS_RENAME_REJECTED`'s reason reaches the owner with ST-070. A gap, recorded in the
  developer notes, against ST-070.

### 21.4 Web

- **Slice b's profile form:**
  - A waiting rename shows under the name fields: "Waiting for our team to check the new name: {name}. Customers see
    {current} until then." (`wp.profile.renamePending`).
  - "Withdraw" sends the public names back.
  - The fields stay editable.
- **Slice b adds `/admin/business-renames`:** a list and a decision form, built from the `/admin/branches` components
  (`FlaggedItemPage`, `ReviewSection`, `StaffRefusalNotice`), in English like the rest of the admin console.

| Key | EN | KN (draft) |
|---|---|---|
| wp.profile.renamePending | Waiting for our team to check the new name: {name}. Customers see {current} until then. | ಹೊಸ ಹೆಸರು {name} ಅನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ. ಅಲ್ಲಿಯವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ {current} ಕಾಣಿಸುತ್ತದೆ. |
| wp.profile.renameWithdraw | Keep the current name | ಈಗಿನ ಹೆಸರನ್ನೇ ಇಡಿ |
| wp.profile.renameNote | A verified business's new name is checked by our team before customers see it. | ಪರಿಶೀಲಿಸಿದ ವ್ಯಾಪಾರದ ಹೊಸ ಹೆಸರನ್ನು ಗ್ರಾಹಕರು ನೋಡುವ ಮೊದಲು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸುತ್ತದೆ. |

### 21.5 Slices

- **b0 (backend):** §17.2 with §18–§20, and §21.1–§21.3, migration 0058.
- **b (web):** §17.3, §20 and §21.4.

### 21.6 Tests

- **The PATCH:**
  - a rename on a verified business waits;
  - the public profile and the search document keep the old name;
  - a second rename replaces the first, and sending the public name withdraws it;
  - names-only sends no event;
  - a draft's rename is immediate.
- **The decision:**
  - approve publishes the new name, with one `BranchUpdated` per published branch;
  - reject keeps the old name;
  - a stale `requestedAt` gives 409;
  - a staff member with a role on the business gets 404;
  - with no staff factor the answer is the factor refusal;
  - each outcome writes its audit row.
- **Race:** the owner's PATCH and the staff decision at once, forced with two sessions (CS-48). Either the decision
  wins and the PATCH then starts a new rename, or the PATCH wins and the decision gets 409.
- The schema checks: a pending name without a time; a pending name on an unverified business.
- 100 % line and branch coverage.

### 21.7 Questions for the reviews

1. Architect: pending columns on `businesses` (the slice 5 pattern) rather than a `business_name_changes` table.
   History is the audit rows, as DEC-053 chose for branches.
2. Security: the reason codes; the self-review rule, which needs the requester id (§21.3); and what the staff list
   may show.

## 22. Reviews of §21 (2026-12-19)

### 22.1 Architect

**Verdict: APPROVE WITH CHANGES.**

**Locks and transactions traced:**
- Two writers, the owner's PATCH and the staff decision. Each takes only the business row `FOR UPDATE`, then reads
  the published branches' ids, in one transaction, with no external calls. They run one after the other and can't
  deadlock.
- `name_review_since` is the decision's fencing token. A PATCH that commits first changes or clears it, and the
  decision then gets 409. A decision that commits first clears it, and the PATCH then starts a new rename against the
  new public name.
- `BranchDocumentSource` reads only the public `display_name` (`v_public_branches`), so a waiting name never reaches
  search. A names-only PATCH moves `business_version` (the touch trigger), so it changes the document's source version
  without sending an event. The next event rebuilds the document with the same text: harmless.

**q1:** pending columns on `businesses`, as slice 5 does for branches. History lives in the audit rows (DEC-053). A
table would add a join to the owner's GET and give nothing R0 reads.

**Findings:**
- **[MAJOR] A1 No CHECK that ties a pending name to VERIFIED (§21.1 `ck_business_name_review_verified`).**
  - Nothing writes `verification_status = 'REVOKED'` today. When re-verification (PROV-03.4) or a staff revoke is
    built, that write would fail on any business with a waiting rename, unless it remembers to clear it. That is the
    trap `ck_business_reopens_on` set for a staff SUSPEND (slice a2's hook review).
  - Instead:
    - Drop the check.
    - The staff list shows only VERIFIED businesses' waiting renames.
    - A decision on a business that is no longer VERIFIED gives 409, and its pending columns are cleared in the same
      write.
    - The 0058 header says that a write that unverifies a business should clear them.
  - (CS-47; repeat of lesson: A rule a later story must follow is a test, not a comment. So add a schema test that
    revoking a business with a waiting rename succeeds.)
- **[MINOR] A2 One fan-out (CS-17).** The PATCH and the APPROVE send `BranchUpdated[business]` through one helper,
  `BusinessChangeEvents.WritePublishedBranchesAsync`, so §18 F4's single statement and the count test cover both.
- **[MINOR] A3 The owner's open form after a decision.** A decision moves the business version, so an owner's form
  open at the time gets 412 on save. The web keeps the typed text (§17.3), so nothing is lost. Test it once in
  slice b.
- **[NIT] A4** Call the cursor `(requestedAt, businessId)` in the API, as slice 5 names its own.

### 22.2 Security

**Verdict: APPROVE WITH CHANGES.**

**Answers to q2:**
- **Reason codes:** fine. `IMPERSONATION` should lead to more than a refusal: a re-verification once PROV-03.4 exists.
  Until then staff can suspend the business (ST-052), and the developer notes record that against PROV-03.4's story.
- **Requester id:** keep it. ST-051 slice 5's conflict rule needs it, and it is a staff-only column, never in a
  provider or public answer. It is cleared with the pending names, so no history of who asked is kept outside the
  audit row, which already holds the actor.
- **The staff list:** public facts only. The requester is shown as "the owner", never as a name or phone. No legal
  name (S-12 applies to staff too: they don't need it to judge a public name).

**Findings:**
- **S-17 [LOW] A rename hides behind a description change.**
  - A PATCH with a new name and a new description publishes the description at once, and the name waits.
  - The description can still say "formerly X, now Y", but the contact filter and the audit row
    (`BUSINESS_PROFILE_CHANGED` names `description`) already cover what R0 can.
  - No change. Report abuse goes through ST-071.
- **S-18 [LOW] No limit on renames is needed.** A business has at most one waiting rename, and a new one replaces it,
  so an owner can't flood the staff list. A replaced rename restarts its time, so an owner who keeps renaming only
  delays their own review. Say so in the code.
- **S-19 [LOW] The pending name in the owner's GET.** It goes only to holders of `business.profile.edit` (§21.2), so a
  branch manager never sees a name staff may refuse.
  - Test: a branch manager's GET has no `pendingName` key.

### 22.3 Changes to §21 (binding)

- §21.1: drop `ck_business_name_review_verified` (A1).
- The staff list and decision act only on VERIFIED businesses: 409 otherwise, and the pending names are cleared.
- One fan-out helper (A2).
- The cursor is named `(requestedAt, businessId)` (A4).
- The tests add:
  - revoking a business with a waiting rename succeeds;
  - a branch manager's GET has no `pendingName` key;
  - the 412 after a decision (slice b).

### 22.4 Correction while building b0 (2026-12-19)

S-13 asked the audit row to keep `displayName {from, to}`. The audit diff can't hold it. `AuditDiff`
(`Admin/AuditLog.cs`) takes only ids, statuses, codes and counts, and refuses a name or free text (OPS-01.1,
ARC-09.1). Since DEC-055, every rename waits for staff review, so staff see it before customers do. The audit no longer
needs the names:
- `BUSINESS_PROFILE_CHANGED`, `BUSINESS_RENAME_REQUESTED`, `BUSINESS_RENAME_WITHDRAWN`, `BUSINESS_RENAME_APPROVED`
  and `BUSINESS_RENAME_REJECTED` carry `fields` as codes: `DISPLAY_NAME`, `DISPLAY_NAME_KN`, `LEGAL_NAME`,
  `DESCRIPTION`, `WEBSITE` and `CATEGORIES`. `fields` is a new allowlisted diff key, and its values must be codes.
- The decisions add their reason code.
- The names are held only in the business row: the public and the pending ones.

## 23. Slice b0a as built (2026-12-19)

Built as §17.2 with §18–§22 (migration 0058, `0058_business_rename_review.sql`). b0b (the staff rename list and
decision, §21.3) comes next, in its own PR. Differences:
- **The business row is locked `FOR NO KEY UPDATE`, not `FOR UPDATE`**, as `ProviderScope.BusinessAsync` locks it.
  It still conflicts with a publish's `FOR UPDATE` and an unpublish's or archive's `FOR SHARE`, so §18's order holds.
  It doesn't block the `KEY SHARE` that a foreign-key check takes when a row pointing to the business is inserted
  (developer lessons: a lock on a parent row is `FOR NO KEY UPDATE` unless it must stop child rows).
- **The answer is read in the PATCH's transaction**, from the row it changed, so the ETag and the body match.
- **The refusal for SUSPENDED and PERMANENTLY_CLOSED is 422 `invalid_state_transition`**, as §17.2 says.
- **The fan-out is a loop of one outbox row per published branch** (§18 F4): `OutboxWriter` writes one event a call,
  and a business has at most 50 branches. `BranchEventWriter.WritePublishedBranchesAsync` is the one helper that b0b's
  APPROVE will call too (§22.1 A2).
- **`permissions[]` holds `business.profile.edit` or nothing.** No other business-level permission name exists: it
  covers branch creation and the operational status (S-14).
- **The audit rows carry field codes** (§22.4). A PATCH that renames and changes another field writes both rows, with
  one correlation id.
- **`IProviderRoles.BusinessesWithRolesAsync` takes a limit** of 500 role rows (§18 F5), ten for each listed business.
- **A legal-name change is never public:** it is audited, and it sends no `BranchUpdated`.
- **Guards broken and caught (16):** the edit permission, the version check, the SUSPENDED and PERMANENTLY_CLOSED
  refusal, the `canEdit` gate on `legalName` and on `pendingName`, the planner's verified branch (unit and API),
  `IsPublicChange` both ways, the published-only fan-out, the `FOR NO KEY UPDATE` lock, `MaximumListed`, a value in the
  audit diff, the search source dropping the business's text, the web refresh skipping `BranchUpdated`, and one
  correlation id for both audit rows of a PATCH.
- **Found by the coverage run:** a GET of a business closed with a reopening date answered 500, because the row read
  `reopens_on` (a `date`) into `DateTime`. It is `DateOnly` now, and
  `BusinessProfileReadTests.A_closed_business_reads_with_its_reason_and_reopening_date_and_its_branch_count` reads it.
- **`BusinessDraftService` reads a created draft back by id only.** The draft creator's rule was its last copy outside
  `ProviderScope` (§18 F1), and the re-read after an insert can't miss.
- **After the architect hook review of c5ce6afc (APPROVE WITH CHANGES):**
  - Only a private draft (DRAFT and never verified) is changed at once. Any other business, a REVOKED one with an
    active role included, keeps its public names while a rename waits, and is audited (security S-21).
  - API-40.1 leaves out a creator's draft that someone owns, through `IProviderRoles.OwnedAmongAsync` (one query),
    so the list and `ProviderScope` follow one creator rule (§18 F1, security S-20).
  - API-40.4 can't clear a field: a JSON null keeps the value, as since ST-050. 0058's header now says so.
  - Two more guards broken and caught: the owned-draft filter, and the private-draft rule (18 in all).

## 24. Slice b0b as built (2026-12-19)

Built as §21.3 with §22.1–§22.4 and DEC-056 (migration 0061, `0061_business_previous_name.sql`): the staff list of
waiting renames, one item of it, the decision, and the console pages `/admin/business-renames` and
`/admin/business-renames/{businessId}`. Differences from §21.3:
- **The previous names are kept (DEC-056, security S-24).** APPROVE copies the public names to
  `previous_display_name` and `previous_display_name_kn`, with `previous_name_replaced_at`, before it replaces them.
  Only the last pair is kept. The staff item shows them as `previous`; no provider or public answer does.
- **The business row is locked `FOR NO KEY UPDATE`, not `FOR UPDATE`**, as the owner's PATCH locks it (§23). The
  published branches' ids are read after it by `BranchEventWriter.WritePublishedBranchesAsync`, the PATCH's fan-out
  (§22.1 A2).
- **The decision takes no If-Match.** `requestedAt` in the body is its fencing token (§21.3), and the owner's other
  edits (a description, the hours) don't make it stale. It takes an Idempotency-Key, as slice 5's decisions do.
- **The order of refusals** after the body's checks (400): 404 unless a rename waits on a business not archived,
  403 `conflict_of_interest` (a business role, a claim waiting for a decision, or being the requester), 409
  `rename_dropped` for a business no longer VERIFIED, then 409 `conflict` for a stale `requestedAt`. A party never learns more than
  that, and a stale token doesn't hide the conflict.
- **A business no longer VERIFIED has its rename dropped** (§22.3): the four pending columns are cleared, a
  `BUSINESS_RENAME_DROPPED` audit row (MODERATION, the field codes, reason `NOT_VERIFIED`, the staff member as actor)
  and a `BusinessRenameDecided` event with decision `DROP` are written, and all of it is committed with the 409. The
  architect's hook review of b0b asked for that trace (ARC-05), so ST-070 can tell the owner. Dropping the rename in
  the write that unverifies the business would keep a GET from ever writing, but nothing writes REVOKED yet; that
  write (PROV-03.4 or a staff revoke) should drop it with the same row and event (S-25, ST-081's row).
- **The list and the item share one DTO and one query** (slice 5's rule: the item is the list's query for one id). The
  list therefore carries the categories and localities too: the localities in the same query, the category names from
  the taxonomy vocabulary in memory, so a page is still one query. Localities are those of published shops; a
  service-area-only branch's are left out (LOC-05).
- **The note follows slice 5's rules**: optional on APPROVE, at least 10 characters on every REJECT, at most 500, and
  stored through the masking writer.
- **The console reuses slice 5's pieces** (`ReviewSection`, `AuditNote`, `StaffRefusalNotice`, the form's
  confirm step); `ReviewSection` takes the page's refusal copy. The item page has its own frame and hook
  (`useRenameItem`), because the branch ones are keyed by a branch and its version.
- **The drop has its own code, `rename_dropped`** (b0b review), and the console reads it as "not-found": nothing
  waits now, as after another staff member's decision. Any other 409 reads as "changed", and a reload shows what
  waits now.
- **Guards broken and caught (22):** the 404 when nothing waits and for an archived business; the three conflict
  rules (requester, role, waiting claim); the drop of a business no longer VERIFIED and its commit; the stale
  `requestedAt`, alone and in the race; APPROVE keeping the previous names and fanning out; the audit's action, the
  admin role and the renamed fields; `requestedAt` required; the list's VERIFIED-only, archived and order rules; no
  service-area locality; published shops' localities only; the previous names in the item; and 0061's check. The
  first 404 break rewrote the condition to an equivalent one, and two others didn't build; all three were redone.
  The published-shops break passed until a test case was added (a draft shop in another locality).

## 25. Slice b as built (2026-12-19)

Built as §17.3 with §18–§20 and the b0 reviews: `/provider`, `/provider/b/{businessId}` (SCR-WP-01) and
`/provider/b/{businessId}/profile` (SCR-WP-04), client-rendered under `(console)/provider`. Differences from §17.3:
- **The language lives in `ProviderLocaleProvider`** (`(console)/provider/layout.tsx`), not in the shell, so `/provider`
  and the business pages share it. It shows the wordless skeleton until the session is known (U1), sets `<html lang>`
  and puts it back to `en` when it unmounts, so the admin pages stay English. A switch belongs to the person who
  made it: another sign-in starts from that person's language, and a save answered after it is dropped.
- **Field errors come from the API (AC-b7).** `BusinessFieldRules` now names the field and a code in `errors[]` for
  each refusal (`too_short`, `too_long`, `invalid`, `https_required`, `contact_details_not_allowed`), and the web's
  `ApiError` carries them. A 400 that names no field reads `err.GENERIC`, so it is never shown as nothing.
- **A 422 `invalid_state_transition` reads as "changed by someone else"**, with the reload, as a 412 does: the
  business was suspended or closed since it was read, and the reload shows that state.
- **The attention rows are plain text (U4)**, in a fixed order per branch: not publishable (with the count), location
  waiting, no hours, status expired. An expired status names its last status and how long ago it ended (AC-b4); a
  status code the page doesn't know is shown as sent.
- **Verification lines** cover the business's statuses (UNVERIFIED, PENDING, REJECTED's `.short`, VERIFIED,
  REVOKED). `INFO_REQUESTED` (U3) is a claim's state, not a business's, so its line waits for slice f's claim status.
  An unknown status is shown as sent.
- **Categories are named by `GET /v1/categories/{id}`**, one call for each (at most 10, API-40.3), in the page's
  language. A category the taxonomy can't name now is left out.
- **A waiting rename fills the name fields (DEC-055)**, so the owner edits on from the name they asked for. "Keep the
  current name" sends the public names back, and keeps what else was typed.
- **A save's answer is dropped once its form has gone** (another page of the same shell). Coming back to the profile
  page then starts from the shell's copy; if that save had changed the version, the next save gets a 412 and the
  reload. That is rarer and safer than letting a form that has gone replace the business of another page.
- **A sign-out shows the gate, which drops typed text** (S-11): nothing read or typed for the last person stays in the
  page. A 401 from a save leaves the text on the page and asks to sign in again, saying to copy it first: the
  sign-in page doesn't bring it back (§12 M5, UX §26 U9).
- **After the UX review (§26):**
  - "Contact support" (U8) links to the grievance page, `/{locale}/grievance` (owner, 2026-12-20). It is shown for a
    REVOKED, SUSPENDED or PERMANENTLY_CLOSED business, under read-only status lines, in the closing sheet and under
    the categories.
  - API-40.1's rows carry `nameKn` (U23), so the home list and the switcher name a business in Kannada on a Kannada
    page, with `lang="kn"`. API-40.4's GET carries `publishedBranchCount` (U13), the branches customers can see,
    which the closing sheet counts; with none it says nothing is shown to customers yet.
  - U27 is not taken: an unverified business's form keeps its one "Not published" line at the top, as every field
    on it is unpublished alike. U28 and U29 are not taken in b: the legend and the sheet's description are left for
    the screen-reader pass with slice c's forms.
  - Slice b stays unshown to providers until slice f lands (U7): the verification note and the claim status are f's.
- **Security review (§ in `Docs/security/reviews/ST-053.md`):** S-28 (a second person in the same tab saw a frame of
  the last person's business) is fixed by remounting the pages per person. S-29: the rules' messages never repeat
  the value sent, asserted in `BusinessClaimRulesTests` and `BusinessProfileApiTests`.
- **Not in b, as planned:** the unsaved-changes guard on leaving a page, the branch switcher and "View public
  listing" (slice c), and the verification note (slice f).
- **Guards broken and caught (26, web and API):** the shell's late business and late list, and its sign-out clearing;
  the late language save, a new sign-in's own language, and a guest switch not saved; the sheet needing a reason
  and a permanent closure going through it (AC-b8); both forms dropping an answer after they have gone; edits kept
  after a withdrawal; the summary's focus (U6); offline disabling saving; a suspended business read-only; a 400
  without fields said; the overview's, categories' and home's late answers; no categories asking nothing; Esc and
  focus back in the sheet; only an expired status listed (AC-b4); the Kannada name only on a Kannada page (AC-b10,
  which passed until an English-page case was added); 403 read as not-found; a branch's review shape; and the API's
  field errors. One break left a syntax error and was redone. After the reviews (4 more): S-28's remount per
  person; `nameKn` and `publishedBranchCount` each dropped from the API's SQL; and a refused website repeated in
  the message (S-29, caught by the unit and the API test).

## 26. UX review of slice b as built (2026-12-19)

Reviewer: ux-localization. Scope: the uncommitted web of `st-053-slice-b`: `web/src/lib/copy-provider.ts`, every
file in `web/src/components/provider/`, the routes under `web/src/app/(console)/provider/` and the rules appended to
`web/src/app/globals.css`, against `ReqSec/02` SCR-WP-01 and SCR-WP-04, §12, §17.3, §20 (U1–U6, binding) and §25.
The 12 provider test files (127 cases) pass. The developer was changing files during the review; the line numbers
are those of the working tree at 2026-12-20 00:05. Lessons file: no lessons recorded yet.

**Verdict: APPROVE WITH CHANGES.** No BLOCKER: nothing tells a customer something untrue. Fix U7–U12 (MAJOR) before
the PR merges. U8 needs the owner to name a support channel. Fix the MINORs in this PR or record each as a
departure in §25. KN copy below is a draft under DEC-031 until a fluent reader confirms it.

### What passes

- **U1:** `ProviderLocaleProvider` renders a wordless `aria-busy` skeleton until the session is known, and a
  Kannada account's first words are Kannada (`ProviderLocale.test.tsx`, "U1: …"). `<html lang>` follows the page and
  goes back to `en` on unmount, so the admin pages stay English.
- **U2:** `html:lang(kn) { line-height: 1.6; }` is in `globals.css:598`.
- **U3:** the verification lines are under their own keys, without the note. **U4:** the attention rows are plain
  text in a `ul` under a counted `h2`.
- **U5:** both reason groups are radio `fieldset`s with visible legends; no `<select>` anywhere for a reason.
- **U6:** the error summary takes focus, is `role="alert"`, and links each named field to its input (`#profile-…`).
  Fields carry `aria-invalid` and `aria-describedby`.
- **Counter:** it is `aria-live="polite"` only from 90 % of the limit (`ANNOUNCE_FROM_SHARE`).
- **ConfirmSheet:** a native `<dialog>` opened with `showModal()`, with `aria-labelledby` and `aria-describedby`.
  Focus goes to the safe action first. Esc and "Keep it open" close it, and focus goes back to the trigger. The
  destructive button names the action and needs a reason. No `window.confirm`.
- **Overview:** the free-tier card shows in every state, including when the branch read fails. No KPI tiles.
- **Copy:** every key has EN and KN with the same placeholders (`copy-provider.test.ts`), and no provider component
  holds an English literal. The role badge reads "Your role: …".

### Findings

#### MAJOR

- **[MAJOR] U7 Copy sends providers to an app flow that doesn't exist (UX-INV honesty, §12 M4, AC-b1).**
  - `copy-provider.ts:36-37` / `:137` (`wp.overview.noBusinessBody`), `:39-40` / `:140` (`…verification.UNVERIFIED`)
    and `:42` / `:142` (`…REJECTED.short`) say to add, claim, submit or read the reason "in the itsNearby app".
  - The app's provider mode is a placeholder (`mobile/lib/features/provider/provider_home_screen.dart`, four
    unlinked tiles), and ST-054 is TODO. Nobody can do any of these things in the app.
  - Required change:
    1. Stop naming the app (copy below).
    2. Record in §25 and the backlog row that slice b is not shown to providers until slice f replaces these lines
       with links to `/provider/onboarding` and `/provider/claims/{id}` (AC-b1 links to the wizard).
    3. Until then, put U8's support line under each one, so each state has a next step (M4).

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.overview.noBusinessBody | You don't run a business on itsNearby yet. | itsNearby ನಲ್ಲಿ ನೀವು ಇನ್ನೂ ಯಾವುದೇ ವ್ಯಾಪಾರ ನಡೆಸುತ್ತಿಲ್ಲ. |
  | wp.overview.verification.UNVERIFIED | Not submitted for verification yet. | ಇನ್ನೂ ಪರಿಶೀಲನೆಗೆ ಸಲ್ಲಿಸಿಲ್ಲ. |
  | wp.overview.verification.REJECTED.short | Not approved. | ಅನುಮೋದನೆ ಆಗಿಲ್ಲ. |

- **[MAJOR] U8 "Contact support" with no way to contact support.**
  - `copy-provider.ts:44` / `:144` (REVOKED), `:66` / `:163` (`categoriesReadOnly`), `:78` / `:174`
    (`state.permanentReadOnly`) and `:79` / `:176` (`state.suspended`) are each a dead end. No support address,
    number or page exists anywhere on the web (`lib/i18n.ts` and `lib/copy-*.ts` have none).
  - Required change:
    1. The owner names the channel (an email, a phone or a WhatsApp number, from config).
    2. One component renders it as a real link (`mailto:`, `tel:` or `https://wa.me/…`) under every line that says
       "contact support", on the overview, the profile and the sheet's body.
    3. If the owner can't name one before merge, record it as a launch gate in `Docs/launch-readiness.md`.

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.common.supportContact | Contact support: {contact} | ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ: {contact} |

- **[MAJOR] U9 "What you typed is kept" is untrue after a 401.**
  - `copy-provider.ts:15` / `:117` (`wp.common.signedOut`) is shown with `SignInLink` (`SaveRefusal.tsx:41-47`).
  - That link opens `/{locale}/signin`, another root layout, so the form unmounts and the typed text is gone. §25
    rightly keeps nothing for S-11, and no `sessionStorage` copy exists. The text is kept only while the person stays
    on the page.
  - Required change: say what really happens (copy below). The other way out is to open sign-in in a new tab and
    restore the session in this one on focus. If that is chosen instead, keep the current line and add a test that
    the text survives.

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.common.signedOut | You were signed out. Copy anything you typed first – it isn't kept when you sign in again. | ನೀವು ಸೈನ್ ಔಟ್ ಆಗಿದ್ದೀರಿ. ನೀವು ಟೈಪ್ ಮಾಡಿದ್ದನ್ನು ಮೊದಲು ನಕಲಿಸಿಕೊಳ್ಳಿ – ಮತ್ತೆ ಸೈನ್ ಇನ್ ಮಾಡಿದಾಗ ಅದು ಉಳಿಯುವುದಿಲ್ಲ. |

- **[MAJOR] U10 Focus is lost after a permanent closure, and the result isn't announced (WCAG 2.4.3, 4.1.3).**
  - On success, `replace()` makes the business PERMANENTLY_CLOSED, and `OperationalStatusForm.tsx:63` unmounts
    `StatusChoice`. That removes the Save button the sheet gives focus back to (`ConfirmSheet.tsx:39`), the sheet
    itself, and the "Saved" status (`:151`).
  - Focus falls to `<body>`. A screen-reader user hears nothing after the most serious action on the page, and the
    read-only line appears silently.
  - Required change:
    1. Give the section's `h2` (`operational-status`) `tabIndex={-1}`, and move focus to it after a successful
       change of state.
    2. Keep one `role="status"` region at section level, outside `StatusChoice`, that says "Saved" and then shows
       `state.permanentReadOnly`.
    3. Test: after confirming, `document.activeElement` is the heading and the status reads "Saved".

- **[MAJOR] U11 The business switcher navigates on change (WCAG 3.2.2 On Input, level A).**
  - `ProviderShell.tsx:133` calls `router.push` on the `<select>`'s `onChange`. In Chrome and Edge on Windows, an
    arrow key on a closed select fires `change`, so a keyboard user is taken to the next business on the first key
    press, and can't reach a third one without loading the second.
  - Required change: one of these.
    - A list of links (as `ProviderHome`'s `Choose` already is), in a disclosure button labelled "Choose a
      business".
    - The select plus a "Go" button (`wp.shell.switchGo`: "Open" / "ತೆರೆಯಿರಿ").
  - Keep `aria-current` on the current business.

- **[MAJOR] U12 Most targets have no minimum size (UX-DS-13, NFR-11.1, §12 accessibility summary).**
  - Only `.confirm-sheet-actions button` gets `min-height: 44px` (`globals.css:630`).
  - These have no size rule: the profile's Save, "Save business status", the language switch, Retry, "Reload the
    latest", "Keep the current name", the business menu links, the date input and every radio row in the status and
    reason groups (a bare native radio is about 13 px, and its label is one text line).
  - The rest of the site uses 48 px (`globals.css:90-545`).
  - Required change: add rules scoped to the provider pages (for example a `provider` class on the shell's and
    home's `main` and on the header). Then:
    - `button`, `nav a` and `input:not([type="radio"])` get `min-height: 48px`;
    - each radio `label` gets `display: flex; align-items: center; gap: 0.5rem; min-height: 48px`;
    - the radio itself gets `inline-size: 1.25rem; block-size: 1.25rem`.
  - Check at 320 px and 200 % text in Kannada.

#### MINOR

- **[MINOR] U13 The close sheet's KN body says "all 1 branches", and nobody handles 0 branches.**
  - `copy-provider.ts:187` flattens the plural to "ನಿಮ್ಮ ಎಲ್ಲ {count} ಶಾಖೆಗಳಲ್ಲಿ". The EN plural (`:90-91`) says
    "your branch" for one. `tp()` applies plurals to KN as well, so KN can carry the same choice.
  - With `branchCount` 0, EN reads "on all 0 branches".
  - The count should be the branches customers can see (published). A draft branch shows nobody anything. If
    `branchCount` counts drafts, use a published count.
  - Required change: the KN plural below, and a second key when the count is 0
    (`OperationalStatusForm.tsx:157` picks it).

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.profile.closeSheet.body | (unchanged) | ಗ್ರಾಹಕರಿಗೆ {count, plural, one {ನಿಮ್ಮ ಶಾಖೆಯಲ್ಲಿ} other {ನಿಮ್ಮ ಎಲ್ಲ # ಶಾಖೆಗಳಲ್ಲಿ}} “ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ” ಎಂದು ಕಾಣಿಸುತ್ತದೆ, ಕರೆ ಮತ್ತು ದಾರಿ ಬಂದ್ ಆಗುತ್ತವೆ. ಇದನ್ನು ನೀವೇ ರದ್ದುಮಾಡಲು ಆಗುವುದಿಲ್ಲ – ಮತ್ತೆ ತೆರೆಯಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ. |
  | wp.profile.closeSheet.bodyNoBranches | Your business will be marked “Permanently closed”. You can't undo this yourself – contact support to reopen. | ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು “ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ” ಎಂದು ಗುರುತಿಸಲಾಗುತ್ತದೆ. ಇದನ್ನು ನೀವೇ ರದ್ದುಮಾಡಲು ಆಗುವುದಿಲ್ಲ – ಮತ್ತೆ ತೆರೆಯಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ. |

- **[MINOR] U14 "Verified – customers see your listing" promises visibility that verification doesn't give.**
  - `copy-provider.ts:43` / `:143`. A verified business with no published branch, or one marked closed, isn't listed
    as open to anyone. Verified means ownership verified (glossary).
  - This corrects §20 U3's own wording. Required change:

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.overview.verification.VERIFIED | Verified – we've confirmed you run this business. | ಪರಿಶೀಲಿಸಲಾಗಿದೆ – ಈ ವ್ಯಾಪಾರ ನಿಮ್ಮದೆಂದು ನಾವು ದೃಢಪಡಿಸಿದ್ದೇವೆ. |

- **[MINOR] U15 Every expired live status is listed and counted (§12 N6, accepted in DEC-054).**
  - `attention.ts:50` adds a row for any `!isCurrent` status, however old, and `Overview.tsx:81` counts it in
    "Needs your attention ({count})". Statuses expire by design, so a branch that set one last month is listed
    forever.
  - §25 doesn't record this as a departure.
  - Required change:
    - List only a status that expired within the last 24 h.
    - Put those rows after the counted ones, as information that isn't in `{count}`. AC-b4's wording stays.
  - Test: an expiry 25 h ago lists nothing, and one 3 h ago lists the row without raising the count.

- **[MINOR] U16 Status messages are inserted together with their live region, so screen readers may miss them
  (WCAG 4.1.3).**
  - These elements appear with their text already in them:
    - `role="status"` at `BusinessProfileForm.tsx:106` (offline) and `:127` ("Saved");
    - `OperationalStatusForm.tsx:141` and `:151`;
    - `ProviderShell.tsx:111` (`languageNotSaved`).
  - NVDA and TalkBack often skip a region that arrives already filled. The counter's `aria-live` attribute is also
    added at the moment it is first needed (`BusinessProfileForm.tsx:206`).
  - Required change:
    - Render each status container always, empty until needed, and change only its text.
    - For the counter, keep the visible counter silent. Feed a separate, always-present, visually hidden polite
      region that holds the counter text only from 90 %.

- **[MINOR] U17 Loading is a word, with no skeleton and no slow state (§12 common states).**
  - `ProviderShell.tsx:59`, `ProviderHome.tsx:50` and `Overview.tsx:71` show "Loading…" indefinitely.
  - Required change:
    - Show the final layout's skeleton, the same `provider-skeleton` with `aria-busy`.
    - After 8 s, show `results.slow` with `wp.common.retry`, which calls the read again.

- **[MINOR] U18 No language switch, skip link or header on `/provider` and on the sign-in gates.**
  - `ProviderHome.tsx:42-66` renders a bare `main` for every state. `ProviderShell.tsx:50` and `ProviderHome.tsx:42`
    gate a guest with one link.
  - A guest whose browser is English can't switch to Kannada before signing in, and a person with several businesses
    chooses one with no way to switch the language.
  - Required change: a minimal header (the language switch, `nav.otherLanguage`) on the home page and on both gates.
    For a guest, the switch changes this tab only (as built).

- **[MINOR] U19 Every provider page has the same English `<title>` (WCAG 2.4.2).**
  - `(console)/layout.tsx` sets "itsNearby for businesses" for all pages and both languages.
  - Required change: each page sets `document.title` once its language and business are known.

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.shell.pageTitle | {page} – {business} – itsNearby | {page} – {business} – itsNearby |

- **[MINOR] U20 The status form doesn't say what is wrong or what is needed.**
  - A refused reopening date now reads `err.GENERIC` "Something went wrong. Try again." (`OperationalStatusForm.tsx:144-147`).
    The date is the problem, and trying again won't help.
  - "Save business status" stays disabled until a reason is chosen, but the legend "Why?" (`copy-provider.ts:80`)
    doesn't say a reason is needed. The `min` added on the date input helps, but some browsers don't enforce it on
    typed dates.
  - Required change:
    - Show the API's `reopensOn` error under the date input, with `aria-invalid` and `aria-describedby`.
    - Mark the legend as required.

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.profile.state.reasonLegend | Why? (required) | ಯಾಕೆ? (ಕಡ್ಡಾಯ) |
  | wp.error.reopensOnPast | Choose today or a later date. | ಇಂದಿನ ಅಥವಾ ನಂತರದ ದಿನಾಂಕ ಆರಿಸಿ. |

- **[MINOR] U21 The sheet can overflow at 320 px (WCAG 1.4.10).**
  - `.confirm-sheet { max-width: 32rem; }` (`globals.css:619`) replaces the browser's own `max-width`, which keeps a
    dialog inside the viewport. Long Kannada lines then let the sheet grow to 512 px.
  - Required change: `max-width: min(32rem, calc(100vw - 2rem)); overflow-wrap: anywhere;`.

- **[MINOR] U22 The rate-limit line counts in raw seconds and makes up a wait.**
  - `SaveRefusal.tsx:48-53` with `copy-provider.ts:23` / `:125`. API-40.15 allows 10 changes a day, so its
    Retry-After can be hours ("Try again in 43200 seconds"). Without a Retry-After header, it says 60 seconds,
    which nothing said. "1 seconds" is also possible.
  - Required change: format the wait the way `results.tryAgainIn`'s `{time}` is, and add a line for when there is
    no header.

  | Key | EN | KN (draft) |
  |---|---|---|
  | wp.common.tryAgainIn | Too many changes. Try again in {time}. | ತುಂಬಾ ಬದಲಾವಣೆಗಳು. {time} ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
  | wp.common.tryLater | Too many changes. Try again later. | ತುಂಬಾ ಬದಲಾವಣೆಗಳು. ಸ್ವಲ್ಪ ಸಮಯದ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |

- **[MINOR] U23 Other businesses are named in English on a Kannada page (AC-b10).**
  - `ProviderShell.tsx:137` (the switcher's other options) and `ProviderHome.tsx:88` (the list) use `name`, because
    API-40.1's `MyBusiness` has no `nameKn`.
  - Required change: add `nameKn` to API-40.1's rows, use `businessName` for both, and mark a Kannada option with
    `lang="kn"`.

#### NIT

- **[NIT] U24** `ProviderLocale.tsx:80` sets `<html lang>` in `useEffect`, after the first Kannada paint. One frame
  then has the `en` line height, and the language is wrong for any tool reading that frame. Use `useLayoutEffect`.
- **[NIT] U25** `ProviderLocale.tsx:51`: a signed-in account whose language this page doesn't know falls to `en`,
  not to the browser's language (§12 M1's order). Use `browserLocale(navigator.languages)` there.
- **[NIT] U26** `wp.error.tooShort` (`copy-provider.ts:101` / `:197`) hard-codes 2. Make it "Use at least {min}
  characters." / "ಕನಿಷ್ಠ {min} ಅಕ್ಷರಗಳನ್ನು ಬಳಸಿ." For the fluent reader: `wp.error.summary`'s "{count}
  ಮಾಹಿತಿಯನ್ನು" says "information" for "fields". Consider "{count} ವಿವರಗಳನ್ನು".
- **[NIT] U27** §12 SCR-WP-04 asks for "Not published" on each changed field of an unverified business. The built
  form has one line at the top (`BusinessProfileForm.tsx:105`). Add the per-field line, or record the departure in
  §25.
- **[NIT] U28** The status `fieldset`'s legend repeats its section `h2` ("Is your business open?"), so a screen
  reader says it twice. Make the legend "Choose one" / "ಒಂದನ್ನು ಆರಿಸಿ", or name the fieldset by the heading with
  `aria-labelledby` and drop the legend's text.
- **[NIT] U29** The sheet's `aria-describedby` covers only the body. Add the `closeSheet.account` line's id, so "This
  doesn't close your itsNearby account" (D036, M2) is read with it.

### Verdict

**APPROVE WITH CHANGES.**
- Before merge:
  - U7, U9, U10, U11 and U12, each with a test.
  - U8 once the owner names a support channel. If none is named, it goes into `Docs/launch-readiness.md` as a launch
    gate, and slice b stays unshown to providers until both U8 and slice f land.
- U13–U23 in this PR, or each recorded in §25 with its slice.
- The NITs at the developer's choice.
- The KN strings stay drafts (DEC-031) until a fluent reader confirms them (ST-106).

## 27. Slice f: onboarding and claim status on the web (plan, 2026-12-20, for review before code)

SCR-WP-02 (`/provider/onboarding`) and SCR-WP-03 (`/provider/claims/{claimId}`), with SCR-MP-02/03's fields and rules
and Q1's adaptations (§9: name or phone search, no map, no offline draft, 360 px). Acceptance: AC-f1–AC-f6. The
API is ST-050's, unchanged unless a question below says so.

### 27.1 What the API gives (ST-050, as built)

- **Find:** there is no provider search. API-40.2 `POST /v1/provider/businesses/duplicate-check` takes `name` (2–120)
  and an optional `phone`, and gives at most 5 `candidates { businessId, name, localityName?, matchScore, claimable }`:
  published, unsuspended businesses and the caller's own drafts, never a phone or address. 30 checks an hour, 100 a day.
- **Create:** API-40.3 with `acknowledgeDuplicates`; 409 `duplicate_business_suspected` carries `candidates[]`.
- **Claim:** API-40.18 `POST /v1/provider/claims` `{ claimType, businessId, relationship, note? }`; the server decides
  `claimType` (own draft `NEW_BUSINESS_VERIFICATION`, unmanaged `RECLAIM_UNMANAGED`, else `CLAIM_EXISTING`) and
  refuses another value. 409 `ownership_transfer_required` (VERIFIED), `claim_already_open`, `conflict` (3 open).
- **Read:** API-40.21 list (`{ items, nextCursor }`, newest first) and item (`ClaimDto`: status, target, required
  evidence, evidence items with status, `decisionReasonCode`, `decisionNote` when REJECTED (since BUG-045 also when
  APPROVED and after an upheld appeal), `infoRequested` when INFO_REQUESTED, `appealable`, `history[]`). No reviewer, no file, no other claimant.
- **Evidence:** API-60.1 create upload (`CLAIM_EVIDENCE`, PDF/JPEG/PNG ≤ 10 MB, 20 a day) → presigned `PUT` (10 min)
  → API-60.2 complete with the file's SHA-256 → poll API-60.3 until `READY` or `BLOCKED` → API-40.19 attach
  `{ evidenceType, mediaAssetId, reference? }` (GSTIN only with GST_CERTIFICATE; at most 5; DRAFT or INFO_REQUESTED).
- **Submit, respond, appeal, withdraw:** API-40.20 submit (one document and one STOREFRONT_PHOTO, else 422
  `evidence_required`), API-40.22 respond `{ note 1–1000, evidenceIds? }` from INFO_REQUESTED, API-40.23 appeal
  `{ reason 20–2000 }` while `appealable` (422 `appeal_not_allowed`), API-40.20 withdraw.

### 27.2 Screens

- **`/provider/onboarding`, three steps on one page, the step in the URL (`?step=`), Back keeps what was typed:**
  1. **Find your business:** name (required) and phone (optional, Indian). The check's candidates list as "Claim this"
     (claimable) or "Already verified – ask its owner to add you" (not claimable, no action; PROV-01.2's transfer is
     R1). "None of these – create new" goes on. No candidate goes straight on.
  2. **Basics (create only):** name, Kannada name, primary category and up to 5 more (PROV-07) from API-20.6, an
     optional description; sent with `acknowledgeDuplicates` once the person chose "None of these". A 409 from the
     create (a name match found since) shows the candidates again with "Claim this".
  3. **Your relationship:** owner or authorised representative, an optional note; creates the claim and moves to its
     page. "Claim this" goes from step 1 to step 3.
- **`/provider/claims/{claimId}`:**
  - a timeline from `history[]` in the claim's states (§9.1), each with its time in the page's language;
  - **DRAFT:** "Add your documents": the required evidence as a checklist (one document of the listed kinds, one
    storefront photo), each file's upload, scan and attach shown in turn, a GSTIN field for a GST certificate,
    remove-before-submit (Q6), then "Submit for review" (disabled until the checklist is met; a 422
    `evidence_required` still says which item is missing);
  - **INFO_REQUESTED:** the reason code's text and the team's note, upload more (as DRAFT), a reply (1–1000), Send;
  - **REJECTED:** the reason code's text, the team's note, and Appeal with its reason (20–2000) while `appealable`;
    otherwise the line that says why not (window passed, appealed once);
  - **SUBMITTED, IN_REVIEW, APPEALED:** "We'll review this within 3 working days" (DEC-045's due date) and Withdraw;
    after an upheld appeal, the team's note first (BUG-045);
  - **APPROVED:** "Verified" and a link to the business's overview, then the team's note if there is one (BUG-045: the
    overview's link to the claim reads "Message from our team" then); **WITHDRAWN, EXPIRED, REVOKED:** the state and a
    link to start again;
  - Withdraw goes through slice b's `ConfirmSheet`.
- **`/provider` home:** "Your claims" lists open claims (API-40.21, first page) above the businesses; the none state's
  "Create or claim your business" goes to `/provider/onboarding` (replacing the app pointer, UX §26 U7). The overview's
  verification line links to the claim. The shell's guest gate, language and late-answer rules (§25) apply.
- **Steps 5–6 of SCR-MP-02 (location, contacts, hours) are not in f.** They need slice c's and d's branch forms. A
  created draft has no branch until then, and submit doesn't need one. The claim page says "Add your shop's location
  and hours next" only once slice c ships (copy promises only what is built). Q2 asks the owner.

### 27.3 What f shares and keeps (architect "design first")

- **An upload in flight** belongs to the claim page. Each file runs create → PUT → hash → complete → poll → attach
  once, with one Idempotency-Key per file kept for its retries. The poll backs off (1 s, 2 s, 4 s, then every 5 s, 2
  minutes at most, then "Still checking – refresh later"), stops on unmount, on sign-out and on another claim, and a
  late answer is dropped by slice b's `isCurrent` rule. The file is read once for the hash (`crypto.subtle.digest`,
  ≤ 10 MB) and not kept after the PUT.
- **A second tab** attaching the same file gets 409 `conflict` (same file) and reads the claim again; two tabs
  submitting get one 200 and one 422 `invalid_state_transition`, which reads the claim again (as §25's 412).
- **A failure part-way** leaves a media asset unattached; the API purges it (24 h unfinished, 30 days unattached).
  Retrying the same file reuses its asset while the page lives; a reload starts it again (the API counts it against
  20 a day). Nothing is kept in storage (S-11).
- **Idempotency keys** for create, claim, submit, appeal and withdraw: one per attempt of a form, kept for retries of
  that attempt and dropped when the form changes.

### 27.4 Questions for the reviews

- **Q1 (architect, devops): the browser PUT to the presigned URL needs CORS on the bucket** (local ADR-15 store and
  DigitalOcean Spaces: `PUT` from the web origins, `Content-Type` header) and, if a CSP is added, `connect-src` for the
  storage origin. Neither exists. Proposed: a CORS rule in the local compose store and in the Terraform for Spaces,
  with a smoke test that PUTs through it, in this slice.
- **Q2 (owner): ship f without the location, contacts and hours steps**, which come into the wizard with slices c and
  d? The order a → b → f → c → d → e (Q1, §9) allows it; a provider can claim and get verified, and adds a shop after.
- **Q3 (product owner, security): AC-f5's "Another claim is under review for this business."** The API never tells a
  claimant about another claim (by design, S-10); the loser sees REJECTED `CONFLICT_RESOLVED`. Proposed: show AC-f5's
  sentence as the text of `CONFLICT_RESOLVED` and while nothing says more; add no API signal.
- **Q4 (security): the team's note** (`decisionNote`, `infoRequested`) is shown as plain text, never as HTML or a
  link. Is showing it to the claimant intended for every reason code (DEC-045)?
- **Q5 (UX, PO): "Proposed new category"** (SCR-MP-02) has no API. Proposed: leave it out of f, record it on ST-053's
  row, and say "Can't find yours? Choose the closest" under the picker.
- **Q6 (architect): no API removes an attached evidence item before submit.** Proposed: none in f; a wrong file is
  replaced by attaching the right one (5 at most), and the checklist counts what is attached. Or add `DELETE
  /v1/provider/claims/{id}/evidence/{evidenceId}` while DRAFT.
- **Q7 (security): "Evidence viewer: the provider can see their own uploads only."** The provider API returns no file.
  Proposed: f lists each item's type, the file's name (kept in the page only) and status, with no viewer, until an
  owner-only read exists.
- **Q8: analytics** `claim_started`, `business_draft_created`, `claim_submitted`: the web has no analytics client yet.
  Proposed: not in f; on ANA's story.

### 27.5 Tests

- Web, per screen, at the same bar as slice b: each step and each refusal code (AC-f1, f2, f4), each claim state's
  actions (AC-f3, f4), KN copy for every state, reason and error code (AC-f6) with a Kannada name typed, the upload
  chain with each failure (415, 413, 429, BLOCKED, expired link, attach 422 and 409), the poll's back-off and stop,
  late answers after sign-out and leaving, two tabs, focus after each step and each action, 360 px.
- Stack: one Playwright run of J03 (find → claim → upload → submit) against the local stack once Q1's CORS lands.

## 28. Reviews of §27 (2026-12-20)

Owner, 2026-12-20: **f ships without SCR-MP-02's location, contacts and hours steps** (§27.4 Q2); they join the
wizard with slices c and d.

### 28.1 Architect: APPROVE WITH CHANGES

- **[BLOCKER] A1 The web can't send a valid `claimType`.** `ClaimService.cs:54-57` refuses any value but the one
  the server derives, and a duplicate candidate (`DuplicateFinder.cs:14`) doesn't say which. Make `claimType`
  optional in API-40.18 (derived when absent, a disagreeing value still refused) and amend ReqSec/03.
- **[BLOCKER] A2 Locally, presigned URLs name `object-storage:8333`** (`infra/docker-compose.yml:85`,
  `S3ObjectStorage.cs:80-91`), which a browser can't reach, and SigV4 signs the host. Add
  `Adapters:ObjectStorage:PublicServiceUrl` and a presign-only client for `CreateSignedUploadAsync`; set it in compose;
  the smoke test PUTs through a URL API-60.1 returned, with an `Origin` header.
- **[MAJOR] A3 An idempotency replay of API-60.1 returns the stored body, with a URL dead after 10 minutes**
  (`Idempotency.cs:18,38`). The key covers network retries only; once `expiresAt` passes or the PUT gets 403, start
  again with a new key. A retry resends the same serialized body.
- **[MAJOR] A4 Two tabs don't get 409**: each uploads its own asset and both attach (`ClaimEvidenceService.cs:170-173`),
  filling the cap of 5. Correct §27.3 and test it.
- **[MAJOR] A5 API-60.1 needs `rightsAttestation: true` and the claim's `businessId`** (`MediaUploads.cs:12`;
  without it the storefront photo's geotag band is `NOT_MEASURED`).
- **[MAJOR] A6 The PUT must not go through `lib/auth`'s `call`** (`auth.ts:150-155` adds the bearer token and
  credentials). A test asserts no `Authorization` header.
- **[MAJOR] A7 `providerRefusalOf` can't express f's refusals** (`provider-api.ts:160-185`: every 409 is
  "unavailable", 413/415 too, 422 codes dropped). Claims and media get their own outcome type that keeps `code` and a
  409's `candidates`.
- **[MAJOR] A8 The poll's end states:** READY, BLOCKED (with `blockReason`), FAILED and 404 (a purged asset); UPLOADED
  stays during a scanner outage, which the 2-minute cap covers.
- **[MINOR]** §27.2's "remove-before-submit" contradicts Q6 (resolved by A9); a draft created without a claim is
  picked up from home ("Start verification" → step 3); the duplicate check runs on submit only, with the 429's wait;
  "Your claims" reads `limit=50` and keeps the open ones, and the overview links by `target.businessId`
  (`ClaimLinking.cs` can move a claim); respond and attach take no key, so after a lost answer the claim is read again
  and a 422 or 409 counts as done; optionally keep in-flight media ids (not files) in `sessionStorage` per claim.
- **Q1:** no CSP, no bucket CORS, no Terraform for an evidence bucket today. In f: A2, a one-shot compose init that
  sets the local bucket's CORS (PUT and OPTIONS from `http://localhost:3000`, `Content-Type`), the smoke test. Spaces
  CORS and a private evidence bucket go on ST-084 with the staging run (ADR-15:40); no untested Terraform here.
- **A9 (Q6): add `DELETE /v1/provider/claims/{id}/evidence/{evidenceId}`** while DRAFT, and while INFO_REQUESTED for
  items attached after the request: a wrong file (someone's ID) otherwise reaches the moderator and is kept 1–3 years.
  One transaction: claimant lock, claim `FOR UPDATE` and status check, delete the unpurged row, `EVIDENCE_REMOVED`
  audit; the asset is then unheld and purged after 30 days. The retention job only stamps decided claims, so no
  deadlock with it (update `ClaimEvidenceRetentionJob.cs:43-46`'s remark); race test against submit.
- Q3, Q4, Q7, Q8: agrees with the proposals.

### 28.2 Security: APPROVE WITH CHANGES (`Docs/security/reviews/ST-053.md`, "Slice f design review")

- **S-30 [MEDIUM]** API-40.3's 409 returns candidates without a lease from the duplicate-check limiter, so the 30/100
  limit on "whose business is this phone" can be bypassed. Take a lease when the create would answer candidates; 429
  as the check does.
- **S-31 [MEDIUM]** the PUT: plain `fetch`, `credentials: "omit"`, `redirect: "error"`, only the returned headers, the
  bytes that were hashed, the URL's origin checked against a configured storage origin (https outside local); the URL
  never logged, rendered or stored.
- **S-32 [MEDIUM]** `rightsAttestation` comes from a box the person ticks, beside a short privacy notice: who sees the
  files, that the photo's location is checked then removed, how long files are kept (DEC-035).
- **S-33 [MEDIUM]** no page refuses framing: add `frame-ancestors 'none'`, `X-Frame-Options: DENY` and `nosniff` in
  `next.config.ts` in f. The full CSP needs an owning story before launch (product owner).
- **S-34–S-38 [LOW]** the file sent as picked (no re-encoding; the server strips EXIF), size and type checked before the
  create, the file name in page memory only; on sign-out or a person change mid-upload, abort, stop polling, drop the
  bytes and GSTIN, no later step under the new token, pages under S-28's per-person key; only `step` in the URL,
  nothing typed in history or storage, the GSTIN field cleared after attaching; the team's note as plain text with
  line breaks, never links; A3's retry rule, and Send disabled while a reply is sending.
- **Q3:** no signal while a claim is open (an oracle). Show the reworded sentence only as `CONFLICT_RESOLVED`'s text;
  this departs from SCR-MP-02 and AC-f5 as written, so the product owner decides. **Q4:** show the note for every code
  that carries one (ST-052 separates the claimant's note from the internal one). **Q7:** no viewer; "viewer deferred"
  on ST-053's row, a later owner-only read reviewed first.

### 28.3 UX: APPROVE WITH CHANGES

- **[MAJOR] U30** copy for every reason code, including the appeal decisions `NO_NEW_EVIDENCE` and
  `DECISION_CONFIRMED`, and a fallback; the page can't tell why `appealable` is false, so the API should say
  (`appealBy`, and why it is closed). A denied appeal makes the claim appealable again (`IsAppealableSql` against the
  `decided_at` a DENY sets again): against PROV-03.2's "once per rejection" (BUG, §28.4).
- **[MAJOR] U31** "ask its owner to add you" promises team invites nobody built: say the business has a verified owner
  and link support (also for 409 `ownership_transfer_required`).
- **[MAJOR] U32** the check runs from a Search button only; its 429 says "Too many searches" with the wait; no match
  is said in a status region with focus on the result, never a silent jump; never `matchScore`, the locality or
  "Area not shown".
- **[MAJOR] U33** the upload as the person sees it: the type first (radios), type and size checked before API-60.1,
  `accept` per type, one row per file (Preparing → Uploading {n}% by `XMLHttpRequest` → Checking → Added), Cancel,
  one polite region for stage changes, BLOCKED never says "virus", a Refresh after the poll cap, an expired link retried
  once, the daily limit named, a warning that a reload restarts uploads in progress.
- **[MAJOR] U34** steps as an `<ol>` with `aria-current`, focus on each step's `h2`, a title per step, the error
  summary, a create 409 back to the candidates with focus, `?step=` without its state goes to step 1, step 3 names the
  business with "Change".
- **[MAJOR] U35** the claim page leads with "Status: …" and the one action needed; the timeline is an `<ol>` with
  `<time datetime>` in the page's language and `aria-current` on the latest; focus on the summary and "Sent" after
  each action.
- **[MAJOR] U36** deadlines: "Reply by {date}" (INFO_REQUESTED expires after 14 days) and "Appeal by {date}", from the
  API (`respondBy`, `appealBy`).
- **[MAJOR] U37** Submit stays enabled and says what is missing (document, photo) inline and in the summary, with
  "Still needed: …" above it.
- **[MINOR] U38–U46:** "usually within 3 working days", "Your listing doesn't change while we review", the appeal
  goes to someone else; the withdraw sheet says what happens; evidence rows with type, status and date, "{n} of 5
  files"; the GSTIN field upper-cased with a hint; the team's note labelled, `pre-line`, `dir="auto"`, counters with
  the minimum shown; a line for each claim refusal code; "Your claims" with INFO_REQUESTED first; skeleton, slow,
  offline and 404 states; the category picker as radios and checkboxes with a count. **[NIT] U47–U48:** the name's
  limits from the API, `lang="kn"` on the Kannada input; a line under each relationship.
- **Q2 (UX view):** fine for claiming a listed business; for a new one the approved page must say "Customers can't
  find it yet – it has no shop location" until slice c. **Q3:** don't use AC-f5's sentence: by then the other claim
  was approved, and nobody will "contact you". **Q5:** leave it out, record it; "You can change it later".
- The copy table (EN and KN drafts, DEC-031) is §28.5.

### 28.4 Changes to §27 (binding) and the slices

- **Slice f0 (API, before the web):**
  1. API-40.18: `claimType` optional, derived by the server (A1).
  2. API-40.19b `DELETE …/evidence/{evidenceId}` (A9), with audit and the race test.
  3. API-40.3's candidates take a duplicate-check lease (S-30).
  4. `ClaimDto` gains `respondBy` (INFO_REQUESTED), `appealBy` and `appealClosedReason`
     (`WINDOW_PASSED | APPEALED | BUSINESS_VERIFIED`, while REJECTED and not appealable) (U30, U36).
  5. BUG: a claim whose appeal was denied is not appealable again (PROV-03.2), failing test first.
  6. Storage: `PublicServiceUrl` for signing (A2), the compose CORS init, and the smoke PUT through an issued URL.
  7. ReqSec/03 rows for each.
- **Slice f (web):** §27 with A3–A8, the minors, S-31–S-38 and U30–U48. The full CSP with the
  security headers (S-33, DEC-059 item 4).
  §27.3's two-tab line reads "two tabs attach two copies; the person removes one" (A4, A9).
- **Q3 / AC-f5:** changed by DEC-059 to §28.5's `CONFLICT_RESOLVED` line; the create path is offered with
  `wp.claim.approvedUnpublished` until slice c (DEC-059 item 3). **Q5:** no proposed
  category in f, on ST-053's row. **Q7:** no viewer in f, on ST-053's row. **Q8:** analytics on ANA's story.

### 28.5 Copy for f (UX review; KN are DEC-031 drafts for the fluent reader)

| Key | EN | KN (draft) |
|---|---|---|
| wp.claim.status.DRAFT | Not submitted yet | ಇನ್ನೂ ಸಲ್ಲಿಸಿಲ್ಲ |
| …SUBMITTED | Submitted – waiting for review | ಸಲ್ಲಿಸಲಾಗಿದೆ – ಪರಿಶೀಲನೆಗೆ ಕಾಯುತ್ತಿದೆ |
| …IN_REVIEW | Being reviewed | ಪರಿಶೀಲನೆ ನಡೆಯುತ್ತಿದೆ |
| …INFO_REQUESTED | We need more from you | ನಿಮ್ಮಿಂದ ಇನ್ನಷ್ಟು ಮಾಹಿತಿ ಬೇಕು |
| …APPROVED | Approved – you're verified | ಅನುಮೋದಿಸಲಾಗಿದೆ – ನೀವು ಪರಿಶೀಲಿತರು |
| …REJECTED | Not approved | ಅನುಮೋದನೆ ಆಗಿಲ್ಲ |
| …APPEALED | Appeal sent – being reviewed again | ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಲಾಗಿದೆ – ಮತ್ತೆ ಪರಿಶೀಲಿಸಲಾಗುತ್ತಿದೆ |
| …WITHDRAWN | Withdrawn by you | ನೀವು ಹಿಂಪಡೆದಿದ್ದೀರಿ |
| …EXPIRED | Closed – no reply within 14 days | ಮುಚ್ಚಲಾಗಿದೆ – 14 ದಿನಗಳಲ್ಲಿ ಉತ್ತರ ಬರಲಿಲ್ಲ |
| …REVOKED | Verification withdrawn | ಪರಿಶೀಲನೆಯನ್ನು ಹಿಂಪಡೆಯಲಾಗಿದೆ |
| wp.claim.reason.INSUFFICIENT_EVIDENCE | Your documents weren't enough to show you run this business. | ನೀವು ಈ ವ್ಯಾಪಾರ ನಡೆಸುತ್ತೀರಿ ಎಂದು ತೋರಿಸಲು ನಿಮ್ಮ ದಾಖಲೆಗಳು ಸಾಕಾಗಲಿಲ್ಲ. |
| …MISMATCH | The details in your documents don't match this business. | ನಿಮ್ಮ ದಾಖಲೆಗಳಲ್ಲಿನ ವಿವರಗಳು ಈ ವ್ಯಾಪಾರಕ್ಕೆ ಹೊಂದುತ್ತಿಲ್ಲ. |
| …SUSPECTED_FRAUD | We couldn't confirm that these documents are genuine. | ಈ ದಾಖಲೆಗಳು ಅಸಲಿ ಎಂದು ನಮಗೆ ದೃಢಪಡಿಸಲು ಆಗಲಿಲ್ಲ. |
| …DUPLICATE | This business is already listed on itsNearby. Search for it and claim that listing. | ಈ ವ್ಯಾಪಾರ ಈಗಾಗಲೇ itsNearby ನಲ್ಲಿದೆ. ಅದನ್ನು ಹುಡುಕಿ, ಆ ಪಟ್ಟಿಯನ್ನು ಕ್ಲೇಮ್ ಮಾಡಿ. |
| …OTHER | See the message from our team below. | ಕೆಳಗಿನ ನಮ್ಮ ತಂಡದ ಸಂದೇಶ ನೋಡಿ. |
| …CONFLICT_RESOLVED (DEC-059) | This business has been verified for someone else, so this claim was closed. If you run it, contact support. | ಈ ವ್ಯಾಪಾರವನ್ನು ಬೇರೊಬ್ಬರಿಗೆ ಪರಿಶೀಲಿಸಲಾಗಿದೆ, ಆದ್ದರಿಂದ ಈ ಕ್ಲೇಮ್ ಮುಚ್ಚಲಾಗಿದೆ. ಇದು ನಿಮ್ಮ ವ್ಯಾಪಾರವಾದರೆ ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ. |
| …MORE_EVIDENCE_NEEDED | Add another document that shows you run this business. | ನೀವು ಈ ವ್ಯಾಪಾರ ನಡೆಸುತ್ತೀರಿ ಎಂದು ತೋರಿಸುವ ಇನ್ನೊಂದು ದಾಖಲೆ ಸೇರಿಸಿ. |
| …UNREADABLE_DOCUMENT | We couldn't read one of your files. Upload a clearer copy. | ನಿಮ್ಮ ಒಂದು ಫೈಲ್ ಓದಲು ಆಗಲಿಲ್ಲ. ಸ್ಪಷ್ಟವಾದ ಪ್ರತಿಯನ್ನು ಅಪ್‌ಲೋಡ್ ಮಾಡಿ. |
| …NAME_MISMATCH | The name on your document is different from the business name. Add a document with this name, or tell us why it differs. | ನಿಮ್ಮ ದಾಖಲೆಯಲ್ಲಿನ ಹೆಸರು ವ್ಯಾಪಾರದ ಹೆಸರಿಗಿಂತ ಬೇರೆ ಇದೆ. ಈ ಹೆಸರಿರುವ ದಾಖಲೆ ಸೇರಿಸಿ, ಅಥವಾ ಏಕೆ ಬೇರೆ ಇದೆ ಎಂದು ತಿಳಿಸಿ. |
| …NO_NEW_EVIDENCE | Your appeal had nothing new, so the decision stays. | ನಿಮ್ಮ ಮೇಲ್ಮನವಿಯಲ್ಲಿ ಹೊಸದೇನೂ ಇರಲಿಲ್ಲ, ಆದ್ದರಿಂದ ನಿರ್ಧಾರ ಬದಲಾಗಿಲ್ಲ. |
| …DECISION_CONFIRMED | We checked again, and the decision stays. | ನಾವು ಮತ್ತೆ ಪರಿಶೀಲಿಸಿದೆವು, ನಿರ್ಧಾರ ಬದಲಾಗಿಲ್ಲ. |
| …(unknown code) | See the message from our team. | ನಮ್ಮ ತಂಡದ ಸಂದೇಶ ನೋಡಿ. |
| wp.claim.evidence.GST_CERTIFICATE | GST certificate | ಜಿಎಸ್‌ಟಿ ಪ್ರಮಾಣಪತ್ರ |
| …SHOP_ESTABLISHMENT_LICENSE | Shop and establishment registration | ಅಂಗಡಿ ಮತ್ತು ವಾಣಿಜ್ಯ ಸಂಸ್ಥೆ ನೋಂದಣಿ ಪ್ರಮಾಣಪತ್ರ |
| …UTILITY_BILL | Electricity or water bill with the shop's address | ಅಂಗಡಿ ವಿಳಾಸವಿರುವ ವಿದ್ಯುತ್ ಅಥವಾ ನೀರಿನ ಬಿಲ್ |
| …TRADE_LICENSE | Trade licence | ಉದ್ದಿಮೆ ಪರವಾನಗಿ (ಟ್ರೇಡ್ ಲೈಸೆನ್ಸ್) |
| …UDYAM_REGISTRATION | Udyam registration certificate | ಉದ್ಯಮ್ ನೋಂದಣಿ ಪ್ರಮಾಣಪತ್ರ |
| …STOREFRONT_PHOTO | Photo of your shop front (with the name board, if you have one) | ನಿಮ್ಮ ಅಂಗಡಿಯ ಮುಂಭಾಗದ ಫೋಟೋ (ಹೆಸರಿನ ಫಲಕ ಇದ್ದರೆ ಅದರೊಂದಿಗೆ) |
| wp.claim.evidenceStatus.SUBMITTED / ACCEPTED / INSUFFICIENT / REJECTED | Added / Accepted / Not enough on its own / Not accepted | ಸೇರಿಸಲಾಗಿದೆ / ಸ್ವೀಕರಿಸಲಾಗಿದೆ / ಇದೊಂದೇ ಸಾಕಾಗದು / ಸ್ವೀಕರಿಸಿಲ್ಲ |
| wp.upload.preparing / uploading / checking / added | Preparing… / Uploading {percent}% / Checking the file… / Added | ಸಿದ್ಧಪಡಿಸಲಾಗುತ್ತಿದೆ… / ಅಪ್‌ಲೋಡ್ ಆಗುತ್ತಿದೆ {percent}% / ಫೈಲ್ ಪರಿಶೀಲಿಸಲಾಗುತ್ತಿದೆ… / ಸೇರಿಸಲಾಗಿದೆ |
| wp.upload.stillChecking | Still checking this file. Refresh in a minute. | ಈ ಫೈಲ್ ಇನ್ನೂ ಪರಿಶೀಲನೆಯಲ್ಲಿದೆ. ಒಂದು ನಿಮಿಷದ ನಂತರ ರಿಫ್ರೆಶ್ ಮಾಡಿ. |
| wp.upload.blocked | This file couldn't be accepted. Try a different file. | ಈ ಫೈಲ್ ಸ್ವೀಕರಿಸಲು ಆಗಲಿಲ್ಲ. ಬೇರೆ ಫೈಲ್ ಪ್ರಯತ್ನಿಸಿ. |
| wp.upload.tooBig / wrongType | This file is over 10 MB. / Use a PDF, JPG or PNG file. (photo: Use a JPG or PNG photo.) | ಈ ಫೈಲ್ 10 MB ಗಿಂತ ದೊಡ್ಡದಿದೆ. / PDF, JPG ಅಥವಾ PNG ಫೈಲ್ ಬಳಸಿ. (ಫೋಟೋ: JPG ಅಥವಾ PNG ಫೋಟೋ ಬಳಸಿ.) |
| wp.upload.dailyLimit | You've uploaded the most files allowed today (20). Try again tomorrow. | ಇಂದು ಅನುಮತಿಸಿದಷ್ಟು ಫೈಲ್‌ಗಳನ್ನು (20) ಅಪ್‌ಲೋಡ್ ಮಾಡಿದ್ದೀರಿ. ನಾಳೆ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| wp.upload.connectionLost | Connection lost. Try again. | ಸಂಪರ್ಕ ಕಡಿತಗೊಂಡಿದೆ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| wp.onb.find.tooMany | Too many searches. Try again in {time}. | ತುಂಬಾ ಹುಡುಕಾಟಗಳು. {time} ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| wp.onb.find.none | We didn't find your business. You can add it now. | ನಿಮ್ಮ ವ್ಯಾಪಾರ ಸಿಗಲಿಲ್ಲ. ಈಗಲೇ ಅದನ್ನು ಸೇರಿಸಬಹುದು. |
| wp.onb.find.notClaimable | This business already has a verified owner. If it's yours, contact support. | ಈ ವ್ಯಾಪಾರಕ್ಕೆ ಈಗಾಗಲೇ ಪರಿಶೀಲಿತ ಮಾಲೀಕರಿದ್ದಾರೆ. ಇದು ನಿಮ್ಮದಾದರೆ ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ. |
| wp.onb.categoryHint | Can't find yours? Choose the closest. You can change it later. | ನಿಮ್ಮದು ಸಿಗಲಿಲ್ಲವೇ? ಹತ್ತಿರದ್ದನ್ನು ಆರಿಸಿ. ನಂತರ ಬದಲಾಯಿಸಬಹುದು. |
| wp.onb.rel.OWNER / AUTHORIZED_REPRESENTATIVE | I own this business / I run it for the owner, with their permission | ಈ ವ್ಯಾಪಾರ ನನ್ನದು / ಮಾಲೀಕರ ಅನುಮತಿಯೊಂದಿಗೆ ನಾನು ಇದನ್ನು ನಡೆಸುತ್ತೇನೆ |
| wp.claim.alreadyOpen | You already have a claim for this business. | ಈ ವ್ಯಾಪಾರಕ್ಕೆ ನಿಮ್ಮ ಕ್ಲೇಮ್ ಈಗಾಗಲೇ ಇದೆ. |
| wp.claim.tooManyOpen | You have 3 open claims. Withdraw one, or wait for a decision. | ನಿಮ್ಮ 3 ಕ್ಲೇಮ್‌ಗಳು ತೆರೆದಿವೆ. ಒಂದನ್ನು ಹಿಂಪಡೆಯಿರಿ, ಅಥವಾ ನಿರ್ಧಾರಕ್ಕೆ ಕಾಯಿರಿ. |
| wp.claim.needDocument / needPhoto | Add at least one document. / Add a photo of your shop front. | ಕನಿಷ್ಠ ಒಂದು ದಾಖಲೆ ಸೇರಿಸಿ. / ನಿಮ್ಮ ಅಂಗಡಿಯ ಮುಂಭಾಗದ ಫೋಟೋ ಸೇರಿಸಿ. |
| wp.claim.replyBy / appealBy | Reply by {date}. / You can appeal until {date}. | {date} ರೊಳಗೆ ಉತ್ತರಿಸಿ. / {date} ರವರೆಗೆ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಬಹುದು. |
| wp.claim.appealUsed / appealExpired | You've already appealed this decision. / The 30 days to appeal have passed. | ಈ ನಿರ್ಧಾರಕ್ಕೆ ನೀವು ಈಗಾಗಲೇ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಿದ್ದೀರಿ. / ಮೇಲ್ಮನವಿಯ 30 ದಿನಗಳ ಅವಧಿ ಮುಗಿದಿದೆ. |
| wp.claim.reviewTime | We usually review within 3 working days. Your listing doesn't change meanwhile. | ಸಾಮಾನ್ಯವಾಗಿ 3 ಕೆಲಸದ ದಿನಗಳಲ್ಲಿ ಪರಿಶೀಲಿಸುತ್ತೇವೆ. ಅಲ್ಲಿಯವರೆಗೆ ನಿಮ್ಮ ಪಟ್ಟಿ ಬದಲಾಗುವುದಿಲ್ಲ. |
| wp.claim.teamMessage | Message from our team | ನಮ್ಮ ತಂಡದ ಸಂದೇಶ |
| wp.claim.approvedUnpublished (BUG-079: new words, 2026-12-30) | Customers can't find it until you publish your shop's address or the areas you serve. | ನಿಮ್ಮ ಅಂಗಡಿಯ ವಿಳಾಸ ಅಥವಾ ನೀವು ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳನ್ನು ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಇದು ಕಾಣುವುದಿಲ್ಲ. |

For the fluent reader: "ಕ್ಲೇಮ್" is kept as a loanword ("ಹಕ್ಕು ಸಲ್ಲಿಕೆ" is the formal alternative); Karnataka's shop
document is a registration certificate (Shops and Commercial Establishments Act), so the EN label says
"registration". The attestation and privacy notice (S-32) and the withdraw sheet (U39) are written during the build.

## 29. Slice f0 as built (2026-12-20)

What §28.4's f0 list became, and where it differs from the plan.

1. **`claimType` is optional on API-40.18** (A1, `ClaimService.cs`). When it's absent the server uses the type it
   derives from the business; a value that differs is still `422`.
2. **API-40.19b `DELETE /v1/provider/claims/{id}/evidence/{evidenceId}`** (A9, `ClaimEvidenceRemoval.cs`) answers
   `204`. It takes the claimant lock, then the claim row `FOR UPDATE`, the order of every claim path (§5), so it
   waits for a concurrent attach or submit and they for it. It removes an item while the claim is DRAFT, or while
   INFO_REQUESTED when the item was attached after the latest request; otherwise `422 invalid_state_transition`. An item
   a staff member has viewed (`evidence_views`) is `409 conflict`; another person's claim, or an unknown or purged
   item, is `404`. The row is deleted and `EVIDENCE_REMOVED` audited in the same transaction. The file stays in
   storage until Media's 30-day sweep, as for any file no row holds.
   - Both times are the database's (architect hook review): the request's `now()`, and the attach's
     `clock_timestamp()`, taken after the claim lock. An attach that waited out a request therefore falls after it
     (`A_file_whose_attach_waited_out_a_request_counts_as_added_since_it`). `claim_evidence.created_at` and the
     attach's `createdAt` are the database's time since f0.
3. **S-30:** API-40.3's `409 duplicate_business_suspected` takes a lease of API-40.2's per-user limit before it
   lists candidates. When the limit is used up, it is `429 rate_limited`, the check's own answer. A create that finds
   no candidates, or acknowledges them, takes no lease. Since S-40 (item 8), an unacknowledged create is refused
   before its lookup once the limit is used up.
4. **`ClaimDto` adds `respondBy`, `appealBy` and `appealClosedReason`** (U30, U36), all computed in SQL on the
   database clock, as the rules they describe are:
   - `respondBy` is the latest INFO_REQUESTED history time plus `InfoRequestDays`.
   - `appealBy` is set only while `appealable`.
   - `appealClosedReason` is set only for REJECTED and not appealable. It gives APPEALED first, then
     BUSINESS_VERIFIED, then WINDOW_PASSED. `ClaimAppeals` composes `IsAppealableSql` from the same three parts, so
     the reason can't disagree with `appealable`.
5. **BUG-019** (a claim whose appeal was denied could be appealed again) is fixed: an appeal counts as used when it
   was made after the decision or was DENIED. `VerificationDecisionTests.A_denied_appeal_is_final` failed before the
   fix.
6. **Storage:**
   - `Adapters:ObjectStorage:PublicServiceUrl` (empty means `ServiceUrl`) gives `CreateSignedUploadAsync` a second,
     sign-only client; every other call still goes to `ServiceUrl`. Compose sets `http://localhost:9000`.
   - A one-shot `object-storage-init` (`infra/seaweedfs/init-bucket.sh`) creates the evidence bucket and sets its CORS
     rule (`cors.xml`: PUT from `http://localhost:3000`, `Content-Type`). The API waits for it to finish.
   - SeaweedFS answers every origin's preflight while a bucket has no rule (probed 2026-12-20), so the rule narrows
     the local store to what Spaces will need.
   - The smoke test signs in through the dev OTP inbox, asks API-60.1 for a URL and checks the URL names
     `localhost:9000`. It then checks that the web's origin passes the preflight and the PUT, and that another
     origin's preflight gets `403`.
7. **ReqSec/03:** the rows for API-40.3, API-40.18, API-40.19b and API-40.21 are updated, and `EVIDENCE_REMOVED` is
   added to the audit list.
8. **The security code review's fixes** (`Docs/security/reviews/ST-053.md`, S-39 to S-44):
   - S-39: the removal locks the evidence row and then reads its views in a second statement, and the staff viewer
     holds the row `FOR SHARE`. A view in flight therefore makes the removal wait and then refuse (409), and a
     removal in flight makes the view wait and then answer 404.
   - S-40: an unacknowledged create is refused with 429 before its lookup once the limit is used up, so the answer
     no longer shows whether the name matched. An acknowledged create is still allowed. A check can still take the
     last permit while a create's lookup runs; that create's candidates then find no lease, and it answers 429
     (`DuplicateCheckLimitTests`, holding the lookup with a table lock).
   - S-41: `PublicServiceUrl` must be https, except on loopback.
   - S-43: local storage listens on loopback only.
   - S-44: tests cover the claim and purged filters.
   - S-42 (Spaces CORS) is on ST-084.

## 30. Slice f (web): build plan for what §27–§28 leave open (2026-12-20, for review before code)

§27 with §28.4's binding changes is the scope. These are the points the reviews did not settle.

1. **The CSP (DEC-059 item 4, S-33).** One policy for every page, built by a pure function
   (`web/src/lib/security-headers.ts`, unit-tested) that `next.config.ts` calls:
   `default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:
   blob:; font-src 'self'; connect-src 'self' <API origin> <evidence upload origin>; frame-src blob:; object-src
   'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'`, plus `X-Frame-Options: DENY`,
   `X-Content-Type-Options: nosniff` and the existing `Referrer-Policy`. In development only, `script-src` adds
   `'unsafe-eval'` (React's refresh needs it).
   - **Why `'unsafe-inline'` for scripts:** Next.js puts its bootstrap in inline scripts. Only a per-request nonce
     removes that, and a nonce makes every page dynamic: the profile pages lose ISR (ARC-07.1) and the search pages
     their caching, against the owner's speed-first rule. React escapes what it renders, and nothing on the site
     sets `dangerouslySetInnerHTML` except the profile and category pages' JSON-LD, which `jsonLdText` serializes
     with `<`, `>` and `&` escaped. What the policy buys today: no framing, no plugins, no `<base>` hijack, forms
     only to the site, and no connection (fetch, XHR, a redirect hop) to any origin but the API and the upload
     store. A nonce policy is recorded as a follow-up for when the pages that need speed are measured with it.
   - `frame-src blob:` and `img-src blob:` keep the admin evidence viewer (`EvidencePanel.tsx`, blob URLs) working;
     checked in Chromium under the built policy before the PR.
   - The origins come from `NEXT_PUBLIC_API_BASE_URL` (as today) and a new `NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN`
     (default `http://localhost:9000`, the compose store), both fixed at build. Each is parsed and reduced to its
     origin; a value that isn't an http(s) URL fails the build. Production sets the Spaces origin (ST-084).
2. **The PUT (S-31, U33, A6).** `XMLHttpRequest`, for its progress events, with `withCredentials = false`, only the
   headers API-60.1 returned, and the very `ArrayBuffer` that was hashed (read once, dropped after the PUT). The URL
   must be absolute, its origin exactly the configured upload origin, and https unless the host is loopback;
   otherwise no PUT is made. XHR can't refuse a redirect as `fetch`'s `redirect: "error"` does, so: the CSP's
   `connect-src` refuses any hop to another origin before bytes go there, and a `responseURL` other than the URL
   sent counts as a failure. The URL is never logged, rendered or stored.
3. **API errors keep what f needs (A7).** `ApiError` gains the problem's `candidates` (kept unparsed, checked by the
   claims client). The claims and media calls get their own outcome type
   (`found | signed-out | not-found | refused(code) | invalid(fields) | duplicates(candidates) | rate-limited |
   too-large | wrong-type | unavailable`), so a 409 or 422 keeps its code; slice b's type is unchanged.
4. **Step 3 from home or the overview** (architect minor, "a draft created without a claim"): the URL carries
   `?step=relationship&business=<id>`. The id is not something typed (it is in every `/provider/b/{id}` URL), so S-37
   holds: nothing typed goes in the URL, history or storage. A business id the caller can't claim answers 404 on the
   claim's create, shown as the not-found notice.
5. **Home** reads API-40.1 and API-40.21 (`limit=50`) together. It goes straight to the one business only when there
   is no open claim; otherwise it lists "Your claims" (INFO_REQUESTED first, then newest) above the businesses. A
   business the caller created that is UNVERIFIED with no open claim shows "Start verification". The overview reads
   the claims too, and links its verification line to the newest claim whose `target.businessId` is this business.
6. **Who stops what.** The claim page keys its upload area by the signed-in user and the claim id, so a sign-out,
   another person or another claim unmounts it; unmounting aborts every XHR and poll, and drops the bytes and the
   typed GSTIN (S-36). Every answer is checked against `isCurrent` before it is used (slice b's rule).
7. **Layout (CS-10):** `lib/claims-api.ts`, `lib/evidence-upload.ts`, `lib/copy-claims.ts` (merged into `tp()`'s
   dictionaries), `lib/security-headers.ts`; `components/provider/onboarding/*` and `components/provider/claim/*`;
   routes `provider/onboarding` and `provider/claims/[claimId]`.

### 30.1 Review of §30 (architect and security, 2026-12-20): APPROVE WITH CHANGES, all taken

1. **The admin PDF viewer** (MAJOR): a `blob:` frame inherits its page's CSP, so `object-src 'none'` can refuse
   Chromium's PDF viewer. The console policy (item 2 below) allows `object-src blob:` and `frame-ancestors 'self'`
   on `/admin` only, and a Playwright test opens a PDF and a PNG in `EvidencePanel` and fails on any "Refused to"
   message.
2. **Script protection where the token lives** (MAJOR): `/provider` and `/admin` keep the access token and step-up in
   page memory and need no ISR. The middleware gives those pages a per-request nonce policy (`script-src 'self'
   'nonce-…' 'strict-dynamic'`), and their layouts render dynamically. The customer pages keep item 1's static
   policy, with `'unsafe-inline'`, for ISR.
3. **Late requests, not only late answers** (MAJOR): each step of the upload chain passes an `AbortSignal` into the
   call (combined with the timeout), and a session call can name the user it is for: after the token is read, a
   different signed-in user means nothing is sent (401).
4. **Upload origin** (MINOR): must be https or loopback, or the build fails. The CSP is fixed at build, so each
   environment builds its own image (ST-084 note).
5. **The PUT** (MINOR): `responseURL` compared with `new URL(sent).href`; only 200 counts; a 403 or a passed
   `expiresAt` starts again with a new key (A3); the timeout grows with the size; loopback is `localhost`,
   `127.0.0.1` or `[::1]`.
6. **Outcomes** (MINOR): status 0 is `offline`, apart from `unavailable` (U46).
7. **`?business=`** (MINOR): honoured only for an id in the caller's API-40.1 list, which also gives step 3 its name;
   otherwise step 1. "Claim this" keeps the id in state only.
8. **Home** (MINOR): a failed businesses read shows the refusal notice; a failed claims read shows the businesses, a
   "couldn't load your claims" line with a retry, and no redirect. REJECTED claims still `appealable` are listed too.
9. **NITs:** `next.config.ts` imports `security-headers.ts` by relative path; §29's `invalid_state_transition` fixed.

## 31. Slice f (web) as built (2026-12-20)

What §27, §28.4, §30 and §30.1 became, and where the build departs from them.

1. **The CSP, as §30.1 items 1, 2 and 4 say.** `security-headers.ts` builds both policies; `next.config.ts` sends
   the static one on every path but `/provider` and `/admin`, and `middleware.ts` gives those a nonce per request
   (`btoa(crypto.randomUUID())`) on the request and the response, so Next.js puts it on its scripts.
   `(console)/layout.tsx` is `force-dynamic`. Every response has `X-Frame-Options: DENY`, `nosniff` and the
   `Referrer-Policy`; the admin case page alone (`/admin/verification/{id}`, security S-46) allows `object-src blob:`
   and `frame-ancestors 'self'`. Console paths match in any letter case (S-45). Checked on the built
   site (`e2e/security-headers.spec.ts`, desktop and mobile): one policy per response, the nonce on every script,
   the pages hydrate, a blob PDF and a PNG open in the admin evidence panel with no refusal, and an XHR to another
   origin is refused by `connect-src`. Headed Chromium's PDF viewer was also checked by hand under both policies.
2. **Requests a sign-out stops** (§30.1 item 3): `auth.ts`'s `CallGuard {signal, userId}`. The signal joins the
   call's timeout; after the token is read, another signed-in person means the call is not sent (401). Every media
   and attach call of the upload chain takes the guard.
3. **The upload chain** (`claim/upload-chain.ts`): the file's checks (type, empty or over 10 MB) before any call;
   API-60.1 for a ticket; SHA-256 of the one `ArrayBuffer` that is sent; the PUT (§30 item 2, §30.1 item 5); a 403
   or a passed expiry asks for a new ticket once, with a new key; API-60.2; the poll (1, 2 and 4 s, then every 5 s,
   2 minutes at most, then "Still checking" and Refresh); API-40.19. Each end state has its line; only a lost
   connection or a failed upload offers Try again with the same file.
4. **Home** (§30 item 5, §30.1 item 8): "Your claims" lists the open claims, INFO_REQUESTED first, then REJECTED
   ones, newest first within each. *Departure:* every REJECTED claim is listed, not only appealable ones, because
   API-40.21's summary has no `appealable`; the claim's page says whether an appeal is open. Found while testing:
   when the claims can't be read, no business offers "Start verification" (an open claim may be hidden), and home
   doesn't redirect.
5. **The claim page** (`claim/*`): the status first, one next action per state, the team's note as plain text, the
   history as an ordered list with the latest marked, and the files with Remove where API-40.19b allows it.
   *Departure:* no Withdraw while APPEALED. §27.2 listed it, but SM-02 has no APPEALED→WITHDRAWN move, so the API
   would refuse it.
6. **Onboarding** (`onboarding/*`): the three steps, keyed by `?step=`; a missing state falls back to step 1, and
   `?business=` is honoured only for an id in API-40.1's list (§30.1 item 7). Step 2's create sends one
   Idempotency-Key for the plain body and another for the acknowledged one. Found while testing: choosing a main
   category was undone by the picker's second update in the same event; it now makes one change.
7. **Found while testing, fixed:**
   - `useClaimAction`'s one-at-a-time guard read the state of the last render, so two calls before a re-render
     both went; it is a ref now.
   - Onboarding's refusals showed "This claim changed" and a dead Reload button before any claim exists;
     `ClaimsRefusalLine` without `onReload` gives the general line.
   - The upload refuses a second start while one runs; its file input is cleared by giving it a new key.
8. **J03 on the local stack** (§27.5): docker compose's app profile, with `next start` on it. Sign-in, step 1 finding
   nothing, step 2's create, the claim, two of the five files uploaded, Submit, home listing the claim, 360 px with
   no sideways scroll, and no CSP refusal in the console. It found U49 (an upload "timed out" because a reload
   unmounted the view) before the UX review did. It was not run again after the review fixes; the unit suite (100 %)
   and the e2e suite were.
9. **The UX review (§32), answered.** Each with a test named by its ID.
   - U49: a reload of the same claim keeps the view until the answer comes. U50: INFO_REQUESTED gives the reason's
     line, then "Reply by". U52: `wp.upload.privacy` says every retention case, as S-50 lists them; the
     privacy page's line goes to LEG-04.
   - U51, *departure in form*: a refused send moves focus to the first field marked `aria-invalid`
     (`use-focus-on-refusal.ts`), whose error is in its description, instead of an error summary.
   - U53: the two columns are named above them; the KN box's name is "{category} – ಇದೂ ಸಹ"; a chosen category is
     named in the page's language once a search finds it again. *Departure:* one the search doesn't find keeps the
     name it was chosen by, since API-20.6 reads by words, not by id.
   - U54: the steps are an `<ol aria-label>`, the current one bold with a marker, and the `h2` starts "Step {n} of
     3". U55: checkboxes and their labels, header links and links alone on their line are 48 px.
   - U56: one offline line above the panel. U57: `namedLine` puts the name in a `<bdi>`, `lang="kn"` when it is in
     Kannada script (claim `h1`, withdraw sheet, Your claims). *Departure:* the claim page can't use the KN name,
     since API-40.21's target has `name` only; the page title stays plain text.
   - U58: "Claim withdrawn" after Withdraw; the status line is cleared and set again, so a second "Sent" is heard;
     the two lines' copy as asked. U59: the header's "Your businesses and claims", "Find the listing" on a
     DUPLICATE rejection, "See your claims" on step 3's `claim_already_open` and `conflict`.
   - U61, *departure, not done*: API-40.21's summary has neither `appealable` nor a decision time, so home can't
     tell an old rejection. It needs the summary to carry `appealable` (backlog ST-053, slice c's API change).
   - The NITs (U60, U62–U64) are not taken; they are open in the developer notes.
10. **The security review of slice f, answered** (`Docs/security/reviews/ST-053.md`). S-45: console paths in any
    letter case get the console policy. S-46: narrowed to the admin case page, and accepted by the owner under
    DEC-059. S-47: backlog ST-092; the owner accepted the residual until then (DEC-059). S-48: every claims write takes the
    page's `CallGuard` (`useCallGuard`). S-49: only 204 and 404 count as removed. S-50: as U52. S-51: one API-60.1
    key per picked file until a ticket comes. S-52: e2e counts the policy headers; onboarding leaves storage empty
    and the URL with `step` and `business` only.

## 32. UX review of slice f as built (2026-12-20)

Reviewer: ux-localization. Scope: the uncommitted web of `st-053-slice-f`: `web/src/lib/copy-claims.ts`,
`web/src/components/provider/onboarding/*`, `web/src/components/provider/claim/*`, `YourClaims.tsx`, `ProviderHome.tsx`,
`Overview.tsx`, `described-by.ts` and the provider rules in `web/src/app/globals.css`. Checked against §27.2, §28.3
(U30–U48), §28.4, §28.5, §30–§31 and the slice b review (§26). Checked from the code and the tests, not in a browser:
`npx vitest run src/components/provider src/lib/copy-claims src/lib/copy-provider.test.ts` gives 23 files and 363
tests, all passing. Lessons file: no lessons recorded yet.

**Verdict: APPROVE WITH CHANGES.** No BLOCKER: no screen states anything false about trust, verification or another
person's claim. Fix U49–U52 (MAJOR) before the PR merges, each with a test. The KN copy below is a DEC-031 draft until
a fluent reader confirms it (ST-106).

### What passes

- **States:** every page has its guest state (`SignInLink` back to the same page), a wordless skeleton with the slow
  line and Retry (`LoadingState`), the refusal notice (403 and 404 read the same) and a late answer dropped after a
  sign-out or another person. Home hides "Your claims" when there are none and shows its own failure line with Retry.
  The claim page reads "No files added yet." and "{n} of 5 files". The 429 for a search reads "Too many searches"
  with the wait, and without a Retry-After it makes no wait up (U32, U22).
- **U31:** a candidate that can't be claimed reads "already has a verified owner", with the support link. 409
  `ownership_transfer_required` says the same. No team invites are promised, and no `matchScore` or locality is
  shown (U32).
- **U33:** the type comes first as radios, `accept` follows the type, and the file hint changes for the photo. There
  is one `role="status"` line for the stages, and the percentage is `aria-hidden`. Cancel is there while a file runs,
  BLOCKED doesn't say "virus", the daily limit is named, Refresh comes after the poll cap, and the leave warning is
  shown.
- **U34:** the steps are an `<ol>` with `aria-current="step"`. Each step's `h2` takes focus and has its page title.
  A `?step=` without its state goes to step 1. Step 3 names the business with Change. A 409 from step 2's create
  lists the candidates again with focus on them.
- **U35–U37:** the claim page leads with "Status: …" and one line for the state. The history is an `<ol>` with
  `<time datetime>` in the page's language (Kannada dates tested), and the latest is marked. Focus goes to the
  summary after an action. Submit stays enabled; when something is missing it lists it in a focused `role="alert"`
  and sends nothing. "Reply by" and "Appeal by" come from the API, and each `appealClosedReason` has its own line.
- **U38–U41:** "usually within 3 working days … doesn't change meanwhile", and the appeal hint says someone else
  reviews it. The withdraw sheet is slice b's `ConfirmSheet`, its body names what happens, and "Keep my claim" is the
  safe action. The evidence rows show type, status and date. The GSTIN is upper-cased, with its hint. The team's note
  has its own heading, `pre-line` and `dir="auto"`, and is never HTML. The counters are in `aria-describedby`, not in
  a live region, and the appeal hint gives the minimum.
- **U30, DEC-059:** every reason code, the appeal decisions and an unknown code have their lines (on REJECTED).
  `CONFLICT_RESOLVED` uses the reworded line with support. `approvedUnpublished` shows on an approved new business, while
  no branch of it is published or suspended (BUG-083), and on the overview of a verified business with no published branch.
- **Labels:** `describedBy` puts the hint first, then the error. Every radio group (relationship, evidence type) is a
  `fieldset` with a visible legend. The attestation checkbox is described by the privacy notice, and the Kannada name
  input has `lang="kn"` (U47).
- **Copy:** every key has EN and KN with the same placeholders. The plural in `wp.claim.notSubmitted` follows slice
  b's pattern (KN `{count}`). No component holds an English literal, apart from U60. The numerals are Western Arabic.
  The KN reads true to the EN; the notes for the fluent reader are in U63.

### Findings

#### MAJOR

- **[MAJOR] U49 Reading the claim again unmounts the whole claim view, so "Added", "File removed" and "This claim
  changed" are never heard, and focus is lost (U33, U35, NFR-11).**
  - `ClaimPage.tsx:62`: `useClaim` sets `read` to `null` on every reload, which renders `LoadingState` in place of
    `ClaimView`.
  - The reload is called after an upload ends as `added` or `claim-changed` (`EvidenceUpload.tsx:84`), after a
    Remove (`EvidenceSection.tsx:345-348`), and from every "Reload the latest" button.
  - Each of these unmounts `EvidenceSection` and `EvidenceUpload`, so their `role="status"` lines go before they
    are announced.
  - Focus falls to `<body>`, and the page flashes to the skeleton and back.
  - The tests pass because `EvidenceUpload.test.tsx` mounts the section with a mocked `onReload`; no test runs
    the whole page through an upload or a Remove.
  - Required change: a reload keeps the last claim on screen while it reads (for example a `refreshing` flag, or
    replace `read` only when the answer comes). Keep the "Added" / "File removed" / "changed" line in one status
    region above the evidence section that survives the read. After a Remove, focus goes to the files' `h2`.
  - Required test: on the whole page, an upload ending in `added` and a Remove each leave their line in the status
    region, with focus on a defined element.
- **[MAJOR] U50 INFO_REQUESTED doesn't say why more is needed (§27.2, U30, AC-f3).** The API sends
  `decisionReasonCode` on INFO_REQUESTED: `DecisionWrites.cs:77` stores `MORE_EVIDENCE_NEEDED`,
  `UNREADABLE_DOCUMENT` or `NAME_MISMATCH`. But `SummaryLine` (`ClaimPanels.tsx:180-183`) shows only "Reply by".
  The three request reasons have copy that is never shown, and when the team leaves no note the person isn't told
  what to add.
  - Required change: under "Reply by", show `reasonText(claim.decisionReasonCode)` when there is a code.
  - Required test: one test per request reason, in EN and KN.
- **[MAJOR] U51 A form refused on the person's side is said to nobody using a screen reader (U34 "the error
  summary", U6, WCAG 3.3.1, 4.1.3).**
  - Forms affected: Search with a short name or a wrong phone, Continue in step 2, Start verification with no
    relationship chosen, Upload with a type, file or box missing, Send with an empty reply, and Send appeal under
    20 characters.
  - In each, the error appears next to its field, focus stays on the button, and no region announces anything.
  - Only Submit for review announces (`ClaimForms.tsx:50-58`).
  - Required change: follow slice b's error summary (U6). On a refused send, show a `role="alert"` summary that
    takes focus, with "Fix {count} …" (`wp.error.summary`) and one link per field to its input. Or, when there is
    only one field, move focus to that field.
  - Required test: one test per form, asserting the focus.
- **[MAJOR] U52 The privacy notice beside the attestation doesn't say how long every file is kept (S-32, DEC-035,
  LEG-04).**
  - What's wrong with `wp.upload.privacy`:
    - It leaves out claims that close without a reply (EXPIRED, 1 year, DEC-035).
    - It doesn't say that a removed file stays until Media's 30-day sweep (§29 item 2). "File removed" reads as
      deleted now.
    - "a decision you don't get" is unclear.
    - "We check where a photo was taken against your business" can't happen for a business created in step 2: it
      has no shop location until slice c.
    - The site's privacy page (`app/[locale]/legal/privacy/page.tsx:59`) also names only "rejected" and "approved".
  - Required copy:
    - EN: "Only our verification team sees these files. If a photo has a location, we check it against your
      shop's location, then remove it from the file. We keep the files for 3 years after you're verified, and for
      1 year if the claim isn't approved, you withdraw it, or it closes without your reply. A file you remove is
      deleted within 30 days."
    - KN (draft): "ಈ ಫೈಲ್‌ಗಳನ್ನು ನಮ್ಮ ಪರಿಶೀಲನಾ ತಂಡ ಮಾತ್ರ ನೋಡುತ್ತದೆ. ಫೋಟೋದಲ್ಲಿ ಸ್ಥಳದ ಮಾಹಿತಿ ಇದ್ದರೆ, ಅದನ್ನು ನಿಮ್ಮ ಅಂಗಡಿಯ
      ಸ್ಥಳದೊಂದಿಗೆ ಹೋಲಿಸಿ, ನಂತರ ಫೈಲ್‌ನಿಂದ ತೆಗೆಯುತ್ತೇವೆ. ನೀವು ಪರಿಶೀಲಿತರಾದರೆ ಫೈಲ್‌ಗಳನ್ನು 3 ವರ್ಷ, ಕ್ಲೇಮ್ ಅನುಮೋದನೆ ಆಗದಿದ್ದರೆ,
      ನೀವು ಹಿಂಪಡೆದರೆ ಅಥವಾ ನಿಮ್ಮ ಉತ್ತರವಿಲ್ಲದೆ ಮುಚ್ಚಿದರೆ 1 ವರ್ಷ ಇಟ್ಟುಕೊಳ್ಳುತ್ತೇವೆ. ನೀವು ತೆಗೆದ ಫೈಲ್ ಅನ್ನು 30 ದಿನಗಳಲ್ಲಿ
      ಅಳಿಸಲಾಗುತ್ತದೆ."
    - Security to confirm the 30 days and "only our verification team".
    - The privacy page's line goes to LEG-04 (product owner).

#### MINOR

- **[MINOR] U53 The category picker doesn't show what its radio means (U46).**
  - Each row is a bare radio, the category's name and a checkbox "Also". "Main category" is only in the radio's
    `aria-label`, and the key `wp.onb.basics.primary` is never rendered.
  - In KN, the checkbox's visible "ಇದೂ ಸಹ" isn't part of its accessible name "{category} ಸಹ", which fails WCAG 2.5.3
    for voice control.
  - After a language switch, the categories already chosen keep the old language's names.
  - Fix: a visible "Main category" / "Also" header for the two columns, or two groups (a radio `fieldset` "Main
    category" and a checkbox `fieldset` "More categories"). Make the KN accessible name contain "ಇದೂ ಸಹ", or use
    "{category} – ಇದೂ ಸಹ". Re-read the chosen names when the language changes.
- **[MINOR] U54 The current step and the latest history entry are marked for screen readers only.** No CSS styles
  `[aria-current]`, so a sighted person sees three plain list items. The steps are also a `<nav>` landmark with no
  links in it. Fix: style `[aria-current="step"]` (bold and a marker, not colour alone), add "Step {n} of 3" /
  "ಹಂತ 3 ರಲ್ಲಿ {n}" to the `h2`, and make the list an `<ol aria-label>` without `<nav>`.
- **[MINOR] U55 Some of f's targets have no 48 px rule (U12, UX-DS-13).**
  - Checkboxes: the attestation and "Also" are matched by `input:not([type="radio"])`, so each gets a 48 px
    height but keeps its native width. Their labels aren't covered by the label rule, which matches radios only.
  - Standalone links: the rows of "Your claims", "Start verification", "Go to your business", "Start a new claim"
    and "See your claim" have no size rule.
  - Fix: extend the label rule to `input[type="checkbox"]` and size the box like the radio. Give a link that
    stands alone in a `p` or `li` `min-height: 48px` and `inline-flex`.
- **[MINOR] U56 Offline, the claim page disables controls without saying why (§12).** Submit says it is offline. But
  Send, Send appeal, Withdraw claim, Remove and Upload are simply disabled. Show `wp.common.offline` once, at the top
  of the claim's panel, while the page is offline.
- **[MINOR] U57 Names typed by people lack `dir` and `lang` in most places (U47, slice b's `isKannadaName`).**
  - Names with neither: the claim page's `h1` and title, the withdraw sheet's title, the rows of "Your claims" and
    the overview. The candidates have `dir="auto"` but no `lang`.
  - On a KN page, the claim page names the business by `target.name`, while step 3 uses `nameKn`.
  - Fix: render each name in a `<bdi>` or a `span dir="auto"`, with `lang="kn"` when it is in Kannada script. Use
    the same name rule as home's business list.
- **[MINOR] U58 Three lines don't match what happened.**
  - After Withdraw, the status region says "Sent". Use "Claim withdrawn" / "ಕ್ಲೇಮ್ ಹಿಂಪಡೆಯಲಾಗಿದೆ". A second action
    isn't announced, because the text stays "Sent": clear it before the next action.
  - "This claim changed – here is the latest." is shown above a Reload button, before the latest is shown. Use
    "This claim has changed. Reload to see the latest." / "ಈ ಕ್ಲೇಮ್ ಬದಲಾಗಿದೆ. ಇತ್ತೀಚಿನದನ್ನು ನೋಡಲು ರಿಲೋಡ್ ಮಾಡಿ."
  - The withdraw sheet says "Your listing doesn't change" for a new business, which has no listing. Use "Your
    business stays as it is" / "ನಿಮ್ಮ ವ್ಯಾಪಾರ ಹಾಗೆಯೇ ಇರುತ್ತದೆ".
- **[MINOR] U59 Some pages have no way back or on.**
  - Onboarding and the claim page have only the language switch in their header (`PlainHeader`), with no link to
    `/provider`. Add "Your businesses and claims" / "ನಿಮ್ಮ ವ್ಯಾಪಾರಗಳು ಮತ್ತು ಕ್ಲೇಮ್‌ಗಳು" there.
  - REJECTED with `DUPLICATE` says "Search for it and claim that listing", but no link goes to onboarding.
  - Step 3's `claim_already_open` and `conflict` lines don't link to the claims: `wp.claim.seeClaims` exists but is
    unused.
- **[MINOR] U61 Home lists every REJECTED claim, without end (§31 item 4's departure).** A rejection from a year ago
  stays above the businesses, with no sign that it can no longer be appealed. Ask for `appealable` (or `appealBy`) on
  API-40.21's summary and list only appealable rejections. Until then, list a REJECTED claim only within 30 days of
  its latest history time.

#### NIT

- **[NIT] U60** `statusText`, `evidenceTypeText` and `evidenceStatusText` show the API's raw code for an unknown
  value. That is an English literal on a Kannada page ("names a status it has no words for by its code" tests it).
  A generic line would be better: "Status not shown – reload the page" /
  "ಸ್ಥಿತಿ ತೋರಿಸಲು ಆಗಲಿಲ್ಲ – ಪುಟವನ್ನು ರಿಲೋಡ್ ಮಾಡಿ".
- **[NIT] U62** In step 1, the `role="status"` region holds the whole candidate list with its buttons, and it also
  takes focus. A screen reader may read the list twice. Keep the status to one line ("{count} found" / "none found")
  and focus the list's heading.
- **[NIT] U63 Copy:**
  - `wp.claim.notSubmitted`: "Fix {count} items" introduces things to add. Use "Not submitted. Still needed:" /
    "ಸಲ್ಲಿಸಲಾಗಿಲ್ಲ. ಇನ್ನೂ ಬೇಕಾದವು:".
  - `wp.claim.evidence.stillNeeded` joins two whole sentences after a colon. Use nouns instead: "a document", "a
    photo of your shop front".
  - `wp.upload.attest` reads better as "I'm allowed to share these files: they're mine, or the business's and I
    have its permission."
  - For the fluent reader: `wp.home.claimsFailed` and `wp.onb.basics.categoriesFailed` use "ತೆರೆಯಲು" ("open") for
    "load".
  - U48, a line under each relationship, is still open.
  - `wp.onb.basics.chosen` and `wp.upload.alreadyAdded` are unused.
- **[NIT] U64** Focus after Upload, Cancel and Remove: the pressed control is disabled or removed, so focus falls to
  `<body>`. Move focus to the upload's status line once a file starts and once it ends. U49 covers Remove.

### Verdict

**APPROVE WITH CHANGES.**
- Before merge: U49, U50, U51 and U52, each with a test. U52's retention wording needs security's confirmation, and
  the privacy page's line goes to LEG-04.
- In this PR, or each recorded as a departure in §31: U53–U59 and U61.
- At the developer's choice: the NITs (U60, U62–U64).
- The KN strings, including those proposed here, stay DEC-031 drafts until a fluent reader confirms them (ST-106).

## 33. Slice c (web): build plan for what §5, §12–§14 leave open (2026-12-20, for review before code)

Slice a1 built every API slice c needs (API-40.6, 40.6a, 40.6b, 40.7 read and PATCH, 40.8, 40.9, 40.13, 40.14 and
the public preview read). Slice c is the web over them, plus two additive API fields. The ACs are AC-c1..c11 (§13);
the screens SCR-WP-05/06 (§12); the binding changes §14.

### 33.1 Two API fields (additive; OpenAPI snapshot updated)

1. **`appealable` on API-40.21's summary** (`ClaimSummaryDto`), from the same `ClaimAppeals.IsAppealableSql` as the
   claim's read. Home's "Your claims" then lists a REJECTED claim only while it is appealable (UX U61, §31 item 9).
   The web reads a missing field as `false` for one release (the previous API during a rolling deploy).
2. **`lookupsLeft` on API-40.6a's answer**, `max(0, limit − requests)` from the count `GeocodeQuota` already returns
   in its upsert, so no second query. It feeds `wp.branch.lookupsLeft` after the first look-up of the day; before it
   the line isn't shown (no read of the count, no new endpoint). The 429 keeps its code and gains nothing.

### 33.2 Pages (all under the business shell, so its roles, language and sign-out handling apply)

| Route | Screen | Reads | Writes |
|---|---|---|---|
| `/provider/b/{businessId}/branches` | SCR-WP-05 list (AC-c1) | API-40.6b | none |
| `/provider/b/{businessId}/branches/new` | Add branch (owner only, AC-c1) | API-20.7 localities | API-40.6 (Idempotency-Key per attempt), API-40.6a |
| `/provider/b/{businessId}/branches/{branchId}` | SCR-WP-06 details (AC-c2..c11) | API-40.7, API-40.6b's item, the preview | API-40.7 PATCH, 40.8, 40.9, 40.13, 40.14 |

- The business menu gains "Branches"; the overview's attention rows become links to their branch (attention.ts's
  note). A branch page has a switcher of the caller's visible branches (40.6b), as slice b promised.
- **Create needs the location** (`BranchRequestRules`: a shop needs `publicLocation`, `localityId` and `pincode`; a
  service-area branch a `privateAddress`). So "Add branch" asks name, Kannada name, type and the location in one form
  (the location part is the details page's component), then goes to the new branch's page.
- Owner-only controls (Add branch, Publish, Unpublish, Archive) show by the business's `roles` from API-40.1; the
  API still decides, and a 403 says `wp.common.noAccess` (§14: one message for 403 and 404).

### 33.3 The details page

- **One version per branch.** API-40.7 PATCH, 40.8 and 40.9 each take If-Match on the branch's version and each
  answer the new one; the page keeps the latest, so saving one section never makes the next section's save a 412.
  A 412 (another tab, a manager) says `wp.common.changedElsewhere` with Reload; every section keeps what was typed
  (§14), and Reload replaces only the sections that weren't being edited.
- **Sections** (`h2` each, SCR-WP-06): Name; Location type (read only after create: the API refuses a change);
  Location; Private address (service-area and hybrid; lock icon, `wp.branch.privateAddress`); Service area;
  Contacts; Before you publish (the checklist); What customers will see (the preview); Hide or archive.
- **Location by GPS** (AC-c2, D029): a storefront helper apart from the customer one (§14): full precision with its
  accuracy, `getCurrentPosition` only inside the button's click, `enableHighAccuracy`, a 20 s timeout,
  `maximumAge: 0`. The point lives in the form's state only: never in storage, the URL or a log. Over 100 m shows
  `wp.branch.gpsTooFar` and sends nothing (the API refuses it too, `location_accuracy_too_low`); a refusal by the
  browser shows `wp.branch.gpsBlocked` with "Use my address instead".
- **Location by address** (AC-c3): line 1, landmark, locality (the customer site's `LocalitySearch`) and pincode →
  API-40.6a → "Confirm your shop location" with the point's confidence; saving sends `source: GEOCODED_ADDRESS`.
  429 says the limit (AC-c3); 503 says the look-up is down and offers GPS. Confidence 0 (the locality's centre) asks
  for GPS instead of saving.
- **The waiting location** (AC-c10): `locationReview` shows `wp.branch.locationWaiting` and the pending point's
  address text; the location form stays usable (a new change replaces the pending one, as the API does).
- **Service area** (AC-c5): radius (km, 1–25, at least 2 for service-area only) or localities (up to 30, searched
  with API-20.7). Polygons aren't offered (no map drawing on the web in R0); a branch that has one shows it as
  "Drawn area" and keeps it unless replaced. `locality_boundary_missing` is the field error
  `wp.branch.boundaryMissing` with the locality's name; `coverage_outside_service_region` is AC-c4's line.
- **Contacts** (AC-c7): 1–3 phones with one primary, WhatsApp chosen from those phones, one email with
  `wp.branch.emailPublic` unticked by default (ST-041 S-5); `contact_details_not_allowed` errors go under each field.
- **Publish** (AC-c8): the checklist is 40.6b's `publishBlockers` for this branch, each code a line in EN and KN
  linking to its section's `h2`; `hours_missing` is a warning, not a blocker. Publish sends one Idempotency-Key per
  attempt and If-Match; a 422 lists the API's `errors[]` the same way and the branch stays DRAFT.
- **Unpublish and archive** (AC-c9): a `ConfirmSheet` each, with DEC-051's codes as radios (required, no free
  text); the sheet closes only when the write is done, its refusal said inside it (lesson from slice f). Archive goes
  back to the list.
- **The preview** (AC-c6, B1, q11): the provider-scoped preview read, parsed by the public profile's own type guard
  and rendered with `ProfileLocation`, `ProfileHours` and `ContactActions` in a preview mode (no links, no calls).
  Headings as q11: a draft says `wp.preview.draft`; a waiting location adds the waiting line; a service-area branch
  shows `wp.preview.noAddress` and its localities only. AC-c6's test scans the parsed preview for any address or
  point field; the API's LOC-05.3 scanner already covers the read (§14).

### 33.4 Rules carried from slices b and f

- Every write takes the page's `CallGuard` (`useCallGuard`, S-48); one-at-a-time guards are refs; a reload keeps the
  view (U49); a refused send focuses its first `aria-invalid` field (U51); status lines clear before the next action
  (U58); names typed by people go through `namedLine` (U57); 48 px targets; every string EN and KN (KN drafts,
  DEC-031).
- No new CSP origin: the geolocation API needs none, and the preview is a same-API read. The console's headers set
  no `Permissions-Policy`, so geolocation is the browser's default for the page (asked on the tap).

### 33.5 Tests

- Backend: `appealable` on the summary (each appeal state, as the read's tests), `lookupsLeft` counting down to 0
  and staying 0 past the limit; OpenAPI snapshot.
- Web: unit and page tests at 100 % for the three pages and their sections; the GPS helper with a fake
  `navigator.geolocation` (accuracy at 100 m and 101 m, denied, timeout, never called before the tap); AC-c6's
  preview scan; each guard broken and seen to fail.
- Playwright on the built site with the stub API: the list at 360 px with no sideways scroll; Add branch through
  GPS with a granted, faked location; the details' publish refusal listing its checks; the preview of a
  service-area branch with no address.

### 33.6 Size and order

Two PRs, so each review stays readable: **c1** the two API fields, the list, Add branch and the details page's
name, location and private address; **c2** service area, contacts, the checklist and publish, unpublish and
archive, the preview, and the overview's links. Each to the Definition of Done.

### 33.7 Questions for the review

1. Architect: `lookupsLeft` from the upsert's `RETURNING` (one statement), or leave the line out of R0?
2. Architect: one version shared by the sections (as above), or each section reading the branch again before it saves?
3. Security: the preview rendered by the public components in a "preview mode", with links off: enough, or a
   separate renderer?
4. Security: the storefront GPS point at full precision in form state only, as §14 says; anything more?

### 33.9 Security review (2026-12-20)

Reviewer: security-privacy. **APPROVE WITH CHANGES.** No CRITICAL or HIGH. S-53, S-54 MEDIUM; S-55–S-60 LOW, each in
the PR that builds its part. (§33.8, the architect's review, is recorded when it comes.)

- **S-53 [MEDIUM] The idempotency store keeps a private address in plain text.** API-40.6 and 40.13 are Idem; the
  filter stores the whole 2xx body in `platform.idempotency_keys.response_body` for 24 h (`Idempotency.cs:175`).
  For a service-area branch that body is `ProviderBranchDto` with the opened `privateAddress` (DB-00.9,
  `PrivateAddresses.cs:10-13`). Fix: store a replay body without it (a redacting option on the filter, or answer
  `{id, version}` and read 40.7 again). Test: no `idempotency_keys` row holds the address's line 1 or pincode after
  a create and a publish. In c1 (create) and c2 (publish). Confirmed in code before recording.
- **S-54 [MEDIUM] `ContactActions` isn't a pure renderer** (`ContactActions.tsx:36,74,124`): it reads API-21.1
  itself (a 404 for a draft), posts ENG-04 contact clicks (the owner's taps inflate their leads) and acts on
  `?action=`. Fix: in the preview, a plain contact list from the preview DTO: no `tel:`, `wa.me` or maps links, no
  click event. Test: the preview makes no request but its own read. In c2.
- **S-55 [LOW] The preview's data path.** `PublicBranch` is a cast, not a guard: write an allowlisting guard and
  render its output. Never merge `ProviderBranchDto` into the preview; the waiting line comes from
  `locationReview.reason`, never `pending.addressText`. Read with the session, never `guestRead` or ISR. AC-c6's
  scan walks the raw JSON for `privateAddress`, `line1`, `lat`/`lon` (service area), `pincode`, `landmark`, and the
  DOM for the private address's text.
- **S-56 [LOW] Sign-out during a read or the GPS wait.** Pass `CallGuard` to 40.7 GET (it holds the private
  address), the preview read and every write (slice b's writes in `provider-api.ts:121-147` don't). The save after a
  GPS fix uses the guard taken at the tap. Test: sign out mid-fix, resolve it, no PATCH.
- **S-57 [LOW] Ids in the route.** 40.7 takes no business id, so `/b/{X}/branches/{Y's branch}` would show X's
  controls over Y's branch: show not-found when `branch.businessId !== businessId`. Gate controls by API-40.1's
  `permissions` (they apply the draft-creator rule), not `roles`. The pages join the 404 matrix.
- **S-58 [LOW] The private address.** Only SERVICE_AREA_ONLY has one (`BranchRequestRules.cs:72`; §33.3 wrongly
  says hybrid too). Never send it to API-40.6a (a home address to the geocoder vendor). Choose `localityId` with
  `LocalitySearch` and send no private `lat`/`lon`. Test: no geocode call, no `lat` in the body.
- **S-59 [LOW] The email opt-in.** Show the read `isPublic`; a changed address resets it to unticked; always send
  `isPublic` for the email, never `isPublic: false` for a phone (400).
- **S-60 [LOW] Permissions-Policy.** The default allows geolocation for the page's origin only, so §33.4 holds
  today. Add `Permissions-Policy: geolocation=(self), camera=(), microphone=(), payment=(), usb=()` to
  `commonHeaders`, with a test.
- **`lookupsLeft` and `appealable`:** no leak. The first is the caller's own count after the location permission
  check (`AddressLookup.cs:62`); the second is computed over the caller's claims with the read's SQL.
- **Q3:** the public components suffice for `ProfileLocation`, `ProfileHours` and `OpenNowLine` (they render only
  the DTO; `ProfileLocation.tsx:15-16` drops a service-area address); not `ContactActions` (S-54).
- **Q4:** full precision in form state only is right, plus: S-56's guard on the save; never `lib/location.ts` or
  `currentFix` (they round and persist), with a test that storage is empty after a fix and a save; `accuracyM` sent
  with `Math.ceil`; the point dropped after the save and on unmount; no log, error report or e2e trace holds it (a
  faked location in e2e).

### 33.8 Architect review (2026-12-20)

Reviewer: architect (recorded after §33.9, which came first). **APPROVE WITH CHANGES.** No blocker. The version,
If-Match and lock facts hold (`BranchEndpoints.cs:86-113,168-169`, `BranchRequestRules.cs:40-41`; archive is 204).

- **[MAJOR] M1 A drawn area is lost on any service-area save.** API-40.8 replaces the set
  (`ServiceAreaWrites.cs:109-113`) and no answer returns the shape (`ServiceAreas.cs:39-40`). → Show "Drawn area";
  saving radius or localities first asks in a `ConfirmSheet` that it replaces it. Test: the PUT has no polygon.
- **[MAJOR] M2 No names for saved localities** (`ServiceAreas.cs:39`, `Branches.cs:103`; API-20.7 has no by-id
  read). → A third additive field: `localityName` on `ProviderBranchDto` and `localities: [{id, name}]` beside
  `localityIds`, in the request's `lang`, as `BranchList.cs:100` does. Record for ST-086 and the OpenAPI snapshot.
- **[MAJOR] M3 The preview can't use `ContactActions`** (as S-54), and `getPublicBranch` is a cast
  (`profile-api.ts:58-65`). → Static contacts from the preview DTO. AC-c6's scan runs over the raw JSON body, not a
  parsed copy: a guard that drops fields would hide a server leak (F9).
- **[MAJOR] M4 Saves count against the 20 too.** Every save with `publicLocation` geocodes and takes the quota
  (`BranchService.cs:158-160`, `BranchLocations.cs:40`, `AddressLookup.cs:48`). → After each location save the web
  takes one off `lookupsLeft`; the copy says "address checks left today"; AC-c3's test counts saves.
- **[MINOR] m1** One write at a time per page: a page-wide in-flight ref and the version in a ref; publish and
  unpublish replace the branch from `answer.branch` (`BranchPublication.cs:12`).
- **[MINOR] m2** `publishBlockers` never hold `hours_missing` (it's `WarningsOf`, `BranchPublication.cs:115-117`):
  take the warning from `hasHours`. Read 40.6b again after each write. `business_not_verified` and
  `business_not_publishable` link to the business profile or claim; `branch_not_publishable` gets a plain line.
- **[MINOR] m3** An `OWNER_GPS` save still needs `addressText`, `localityId` and `pincode`
  (`BranchRequestRules.cs:73-74,98`); `accuracyM` is an int: send and compare `Math.ceil`; test 100, 100.4, 101 m.
- **[MINOR] m4** Gate owner controls on `permissions` (`business.profile.edit`), as `BusinessProfileForm.tsx:65`.
- **[MINOR] m5** Unpublish and archive aren't idempotent (`BranchEndpoints.cs:115-118`): on 412 read again and
  close as done if already hidden; on archive a 404 counts as done.
- **[MINOR] m6** Reads keyed on user and branch, late answers dropped (as `useProviderBusiness.ts:41-59`); a GPS
  answer after an unmount, a branch switch or a person change is dropped; a second tap while a fix is pending does
  nothing. Key the details tree on `branchId`; test a fix arriving after a branch switch.
- **[MINOR] m7** A save geocodes again (`BranchService.cs:158`) and can differ, or answer 503 or 429: show the save
  answer's location, `isLocationApproximate` and `locationReview`, not the previewed point.
- **[MINOR] m8** After a 412 reload, a section being edited is marked "changed elsewhere" before its save.
- **[NIT]** A missing `lookupsLeft` hides the line, as for `appealable`.
- **`appealable`** is sound: `ListAsync` must bind `@appealWindowDays` (`ClaimService.cs:108-117`, as `:240`).
- **Q1:** from the upsert's `RETURNING`, in R0: `TryTakeAsync` returns the count (or `{isWithinLimit, requests}`),
  carried in `AddressGeocode`; update `FixedQuota` (`AddressGeocoderTests.cs:33`). **Q2:** one shared version, with
  m1, m8 and an always-on CallGuard; reading again before each save would drop the lost-update check (API-01.3).

### 33.10 The plan after both reviews (binding for c1 and c2)

All findings are taken; none needs the owner. What changes in §33.1–§33.6:

1. **API (c1):** three additive fields: `appealable` (bind `@appealWindowDays`), `lookupsLeft` (the quota returns
   its count), and `localityName` on `ProviderBranchDto` with `localities: [{id, name}]` on service areas (M2). A
   missing field hides what it feeds (one release). **S-53:** the idempotency filter gets a redacting option, and
   API-40.6 and 40.13 store a replay body without `privateAddress`, with the test that no row holds the address.
2. **Copy:** `wp.branch.lookupsLeft` becomes "{count} address checks left today" (M4); KN a DEC-031 draft. The web
   takes one off after each location save.
3. **The private address is SERVICE_AREA_ONLY only** (S-58): locality by `LocalitySearch`, no private `lat`/`lon`,
   never sent to API-40.6a.
4. **Page rules:** not-found when the branch's `businessId` isn't the route's (S-57); owner controls by
   `permissions` (S-57, m4); one write at a time, version in a ref (m1); reads and the GPS answer keyed on person and
   branch, late answers dropped (m6, S-56); a section reloaded under an edit is flagged (m8); `CallGuard` on every
   read of 40.7, the preview and every write (S-56).
5. **GPS** (Q4, m3, m6, m7): a storefront helper apart from `lib/location.ts`; `Math.ceil` accuracy; the point in
   form state only, dropped after the save and on unmount; the guard taken at the tap; show the save's answer.
6. **Service area** (M1): "Drawn area" with a `ConfirmSheet` before replacing it.
7. **Publish** (m2, m5): blockers from 40.6b, the hours warning from `hasHours`, business-level codes linked to the
   business; unpublish and archive treat an already-done state as done.
8. **Preview** (S-54, S-55, M3): an allowlisting guard; static contacts; no other request; AC-c6's scan on the raw
   JSON and the DOM; the waiting line from `locationReview.reason` only.
9. **Headers** (S-60): `Permissions-Policy: geolocation=(self), camera=(), microphone=(), payment=(), usb=()`, in c1.
10. **c1** now holds items 1, 2, 3, 4, 5 and 9 with the list, Add branch and the details' name, location and private
    address; **c2** items 6, 7 and 8 with service area, contacts and S-53's publish half.

## 34. Slice c1 as built (2026-12-20)

What §33.10's c1 half became, and where the build departs from it.

1. **API (§33.10 item 1).** API-40.21's summary has `appealable`, with the claim read's rule and
   `@appealWindowDays`. API-40.6a answers `lookupsLeft` (`GeocodeQuota` returns a `GeocodeAllowance`). API-40.7 and
   its writes name the branch's locality (`locality: {id, name}`, `BranchLocalityNames`), and service areas name
   theirs. The idempotency filter takes a stored shape (`IdempotencyReplayShape`); create and publish store theirs
   without `privateAddress` (S-53), tested through both endpoints by a replay that answers `privateAddress: null`
   and a row that holds no address (`BranchReplayTests`). A replayed answer is partial (`privateAddress: null`),
   so a client reads API-40.7 again; the web opens the branch page, which does. A write's answer names its
   localities within 3 s of its own, not by the request's token, and goes unnamed past it, so a client that hangs
   up after the commit gets the replay, not a second write (S-62), and a stuck taxonomy reload can't hold the key
   (architect review). Every Idem endpoint whose answer can hold a private address must name a replay shape; a
   test lists them from the endpoint metadata.
2. **Pages.** `/provider/b/{id}/branches` (the list), `…/branches/new` (Add branch) and `…/branches/{branchId}` (the
   details), with "Branches" in the shell's menu. The list is a table that becomes cards under 600 px; 360 px has no
   sideways scroll (`e2e/provider-branches.spec.ts`). A stale "Live" shows `trust.notRecentlyConfirmed`. "Add
   branch" shows by `permissions` (m4).
3. **Add branch** is not found without `business.profile.edit` (S-57). The type is chosen first. A storefront or
   hybrid branch is saved through the location step, a service-area branch with its private address. One
   Idempotency-Key per body sent, so a retry after a lost answer is the same create and a new fix is a new one. Each
   kind keeps its own address, so a private one never becomes the shop's (S-61). A created branch opens its page.
4. **The details page** (§33.10 item 4). Read by API-40.7, keyed on the person and the branch, late answers dropped
   (m6, S-56); a reload keeps the page shown. Not found when the branch's `businessId` isn't the route's (S-57).
   Sections: name, type (read only), location for storefront and hybrid, private address for service area. One
   write at a time (`useBranchWrites`, a ref); the version is a ref synced from each answer (m1). A reload under an
   edit keeps the draft and says it is stale (m8), and clears the section's refusal. A switcher opens another
   branch when there are two or more; the API decides who may edit it.
5. **Location** (§33.10 items 3 and 5). "I'm at my shop now" takes a fix (`lib/shop-fix.ts`: high accuracy, 20 s,
   no cached fix, `Math.ceil` accuracy) and allows saving it at 100 m or better; blocked or failed offers "Use my
   address instead", which focuses the look-up. The look-up (API-40.6a) is confirmed for the address it was asked
   for; a changed address asks again, confidence 0 says it is too rough, and the count left is shown. The save sends
   `OWNER_GPS` with the full-precision point or `GEOCODED_ADDRESS`, then drops the fix and the look-up and takes one
   off the count. The point is in form state only (S-58; the e2e checks the body and that no storage holds it).
   *Departure:* §33.10 item 5's "guard taken at the tap" is not built. Every provider page remounts when another
   person signs in (`ProviderLocaleProvider` keys its children by user id), so a guard held from the tap always
   equals the save's; the remount is what drops the fix (tested: "a fix that arrives after another person signed
   in is dropped").
6. **The private address** (S-58): line 1, landmark, pincode and locality, saved by PATCH with no look-up and no
   point; shown with the line that customers never see it.
7. **Fields are checked on the page** (the API's 400s name none): the rules of `BranchFieldRules`, an error under
   each field (`aria-invalid`, `aria-describedby`; `LocalitySearch` gained `errorId`), focus on the first.
8. **Copy (§33.10 item 2)** in `copy-branches.ts`: "{count} address checks left today"; KN DEC-031 drafts.
9. **Headers (§33.10 item 9).** `Permissions-Policy: geolocation=(self), camera=(), microphone=(), payment=(),
   usb=()` on every response, checked on the built site (S-60).
10. **Home (U61):** "Your claims" lists a REJECTED claim only while `appealable`; a summary without the field reads
    as not appealable.
11. **Tests.** Web unit suite at 100 % (2,457 tests). Each review ID has a test named by it, and each was broken
    and seen to fail: the S-57 mismatch, the version ref, the late read, the stale draft, the lookup key, confidence
    0, the too-far fix, the refusal cleared on reload, no `lat` in a private-address save. The 360 px e2e was seen to
    fail with the cards' media query removed.
12. **Security code review** (`Docs/security/reviews/ST-053.md`, slice c1): APPROVE WITH CHANGES, S-61 to S-64
    LOW, all fixed in c1 as that file's "how each finding was handled" says. Architect hook review of the commit:
    APPROVE WITH CHANGES; the two MINOR findings (an unbounded names read after a write, an opt-in replay shape)
    and the duplicated permission NIT fixed in the next commit, the linear locality lookup NIT not taken.

## 35. Slice c2 as built (2026-12-21)

1. **Service area** (§33.10 item 6, M1). `ServiceAreaSection` (`#branch-area`) sets a branch's service area as a
   radius and a list of localities (API-40.8). The page checks each area first (`areaProblems` in
   `branch-settings-form.ts`), as the API's 400s name no field. A branch whose areas were drawn elsewhere shows
   "Drawn area"; saving over it first asks in a `ConfirmSheet` (M1), and Keep sends nothing. When the answer
   says the public summary was trimmed, a note says so.
2. **Contacts** (S-59). `ContactsSection` (`#branch-contacts`): phones (`^(\+91[6-9][0-9]{9}|\+9180[0-9]{8})$`),
   which one is WhatsApp (it must be one of the phones), and an email with its own "show to customers" box.
   The email always carries `isPublic`, and a changed address is not public until the owner ticks the box again;
   phones carry none, as API-40.9 refuses a private phone. Removing the WhatsApp phone clears the choice.
3. **Publish** (§33.10 item 7, m2). `PublishSection` (`#branch-publish`) publishes with an Idempotency-Key kept
   per branch version, so a retry after a lost answer reuses it and a new version gets a new one. A 422 lists its
   checks; each links to the section that fixes it, or to the business or profile page for the business's own
   checks; an unknown code reads "Something else needs fixing".
4. **Unpublish and archive** (m5). `ManageSection` (`#branch-manage`) asks for a reason in a sheet. A hide that
   gets a 412 or a refusal reads the branch again, and a branch already HIDDEN counts as done. An archive that gets
   a 404, or a 412 followed by a 404 on the read, counts as done and opens the branches list.
5. **Preview** (§33.10 item 8, S-54, S-55, M3). `PreviewSection` (`#branch-preview`) reads
   `GET …/public-preview` (§14) keyed by person, branch and locale, again after each saved version, and
   aborts a late answer (m6). Only the allowlist in `previewOf` is drawn, and contacts are plain text, not links
   (S-54). `privateFieldsOf` walks the raw answer: a private address field, or a point on a `SERVICE_AREA_ONLY`
   branch, refuses the whole preview and logs the field paths only (S-55).
6. **Overview** (§33.10 item 8). Each attention row links to its branch (`branchPath`).
7. **Shared pieces.** `useBusinessBranches` re-reads on the branch version and keeps its last answer while
   reloading the same business and language, so the switcher doesn't flicker. The name helpers moved from
   `profile-api.ts` to `profile-names.ts`, which a client component can import (`profile-api` reaches
   `next/headers`, and only `next build` says so).
8. **Departure.** The API's `locality_boundary_missing` refusal names the locality in English only, so the web
   shows a generic line without the name.
9. **Copy** in `copy-branch-settings.ts` (`wp.area`, `wp.contacts`, `wp.publish`, `wp.preview`); KN DEC-031 drafts.
10. **Tests.** Web unit suite at 100 % line and branch coverage (2,638 tests); e2e 160 passed. Every new test
    was broken and seen to fail (22 cases: S-55's private keys and the LOC-05 point, the allowlist, S-59's
    untick, M1, the m1 versions, m5's hide and archive, the key per version, the m2 links, m6, S-54's plain
    contacts, the overview link and others). The e2e "AC-c8, AC-c6" was seen to fail with line 1 drawn in the
    preview.
11. **Security code review** (`Docs/security/reviews/ST-053.md`, slice c2): APPROVE WITH CHANGES, S-65 and S-66
    LOW, both fixed in c2: a publish answer keeps the page's private address (a replay holds none), and the preview
    takes the branch's location type from API-40.7, refuses a body naming another, and scans a wider set of keys.
    The area sheet now stays open on a refusal and says it there.
12. **Architect hook review** of the commit: APPROVE WITH CHANGES. Both MINOR findings fixed in the next commit:
    a refused hide reads the branch again only for a 412 or "not published", and `amend` is the tested function
    `amended`, which leaves a read that holds no branch as it is. The two cast NITs are not taken (developer notes).

## 36. Slice d plan: hours, holidays and live status on the web (2026-12-21)

SCR-WP-07 and SCR-WP-08 (02 §8, "as in MP-04, plus Apply to all branches"), AC-d1 to AC-d14 (§13), the UX spec
of §12 (M6, M7, M8, N4, N9 to N11, q7, q12). Web only: API-40.10, 40.11, 40.12, the schedule read and the
live-status options are built (slices a1, a2; ST-054 backend). No backend change is planned.

### 36.1 Routes and reads

1. `/provider/b/{businessId}/branches/{branchId}/hours` (SCR-WP-07) and `…/status` (SCR-WP-08), linked from the
   branch page (a "Hours and holidays" and a "Live status" link under the heading). Both sit under the console
   layout, so they remount on a person change (S-56, as c1), and both show "not found" when the branch's
   `businessId` isn't the shell's business (S-57).
2. The hours page reads API-40.7 (version, `regularHours`, `specialHours` from today on), keyed by person and
   branch as the branch page is; the status page reads `GET …/schedule` (version, `liveStatus` with `isCurrent`,
   `liveStatusTag`, `isOpenNow`, `untilClosingEndsAt`) and `GET /v1/provider/live-status-options` once.

### 36.2 Weekly hours (AC-d1 to AC-d5, M6)

3. One section per kind: Opening always; Service and Emergency when the branch has any, else an "Add service
   hours" / "Add emergency hours" button. Per day a `fieldset` with the weekday as `legend` and a radio group:
   Closed / Open at set times / Open 24 hours (saved as 00:00–24:00, read back as 24 hours). Up to 3 ranges a day,
   each two native time inputs with an echo ("9:00 AM – 2:00 AM next day", `hours-text.ts`), Remove, and "Add
   hours for {day}" disabled at 3 with its hint. "Copy Monday's hours to Tuesday–Friday" and "…to all days", each
   followed by a status line with Undo.
4. Save is per kind. API-40.10 replaces the whole schedule, so the body is the edited kind's draft plus the other
   kinds as last read (never another kind's unsaved draft), with `If-Match` of the version read; the answer is a
   whole `ProviderBranchDto` and replaces the read (its version, as c1's m1). 412 keeps the draft with the c1
   banner and "Reload the latest".
5. Checked on the page first, mirroring `BranchHoursRules` (a rule changed in one must change in the other): an
   incomplete range, the same open and close, more than 3 a day, and overlaps within a kind on the week's circle
   (an overnight part counts against the next day, Sunday's into Monday; touching ranges don't overlap). An error
   summary takes focus; each range has `aria-invalid` and its error. A 400's `errors[]` (`regular[i]`) maps back to
   the range sent at index i (the body keeps an index → range map), so AC-d4 holds even if the page's check misses.

### 36.3 Holidays and special hours (AC-d6 to AC-d8, N4, N10, q12)

6. The list is API-40.7's `specialHours` (today on). Delete (API-40.11 DELETE) is offered only for a row that
   starts today or later; one that started before today is history (the API's 409), shown without Delete. A delete
   shows "Removed" with Undo, which adds the same row again with a new key.
7. Add: from and to dates (to ≤ `MaxDaysAhead` days ahead, read as 365 in copy), kind (Closed all day / Different
   hours / Emergencies only), times unless closed, "Note for customers (optional)" (≤ 200, the hint not to type a
   phone number; `contact_details_not_allowed` maps to the note). POST with an Idempotency-Key kept per branch and
   per form content, so a retry after a lost answer never adds twice and a changed form is a new key.
8. "Also add to other branches": a checkbox revealing API-40.6b's other branches of this business, all ticked,
   with name and locality. 40.6b lists only the branches the caller holds a role on (a manager sees theirs, AC-d8);
   a branch they may not edit answers 404 and is reported as "you can't edit this branch". The current branch is
   sent first and reported apart; the others one at a time (≤ 50, q12's client loop, architect §10). The result is
   a `role="status"` summary with focus on its heading: "Added to all {n} branches" / "Added to {done} of {total}
   branches" with each failure and its reason (409 overlap with a link to that branch's hours page, 404 no access,
   network or 5xx couldn't reach), and "Try again for these" re-sends only the retryable ones with their own keys.

### 36.4 Live status (AC-d9 to AC-d13, M7, N11, q7)

9. The current line: active, "{status} until {time}"; none, "No status set. Customers see only your hours.";
   expired, the `trust.notRecentlyConfirmed` treatment "Not recently confirmed (last: {status}, {time})". A timer
   set at the server's `expiresAt` flips the line to expired and unpresses the button without a read (M7); the page
   reads again on window focus.
10. "For how long?": the options' durations (1, 2 default, 4 h) each with its end time from the page's clock (an
    estimate; the line after a set uses the server's `expiresAt`), and "Until closing ({time})" from
    `untilClosingEndsAt`, disabled with its reason when null (AC-d10). Never 24 h (q7).
11. Three large buttons (Available, Busy, Unavailable), `aria-pressed` only on the current one while current. A tap
    sends API-40.12 PUT with `If-Match` of the read's `liveStatusTag` and an Idempotency-Key kept per (tag, status,
    duration) until an answer, so a retry after a lost answer replays (the API answers a replay before the
    precondition); the answer's `tag` replaces the read's. Clear sends DELETE with the tag. 412 reads the schedule
    again and says it changed elsewhere; 429 says when to try again (Retry-After); 422 maps "not open now" and "not
    shown"; offline: "Couldn't save – try again", nothing queued (AC-d13).
12. Disabled with the reason (N11): a business that is temporarily closed or not managed, a branch that isn't
    published, and the browser offline. AC-d12's "not offered" for an unmanaged business: the controls are
    replaced by the reason.

### 36.5 Shared, at the same moment, on failure

13. State kept on the client: the drafts, the version, the tag and the keys, each in component state only (no
    storage), dropped on unmount; another person signing in remounts the page (S-56). Writes go through
    `useBranchWrites` (one at a time, the page's guard, late answers dropped). The bulk loop stops when the page
    unmounts (the guard aborts) and reports the rest as not sent.
14. Two tabs: the version (hours) and the tag (status) make the second save a 412; special hours have no version,
    so two adds of overlapping dates get one 409 (the API's lock), reported as "already has".
15. Copy in a new `copy-branch-hours.ts` (`wp.hours.*`, `wp.status.*`), EN and KN (DEC-031 drafts), times through
    `hours-text.ts` (N9). No analytics event: the web has no event client yet (N8 stays for the analytics story).

### 36.6 Tests and size

16. Unit: the hours checks (each rule, overnight, Sunday into Monday, touching), the body for one kind, the
    `errors[]` mapping, the key per branch and content, the status's end times and expiry timer. Page tests for
    every AC, each review ID, the 412 and late answers. One e2e per page on the built site. 100 % lines and
    branches; each new test seen to fail.
17. About 2,000 lines of code and tests, one PR.

### 36.7 Questions for the review

- Is per-kind Save with the other kinds sent as last read right, or one Save for all kinds?
- Is the Undo of a delete (a new POST) acceptable, given it can fail on a limit or an overlap added meanwhile?
- Does the bulk add need anything beyond 40.6b's list and the per-branch 404 to stay inside the caller's branches?

### 36.8 Plan reviews (2026-12-21) and the plan after them (binding for slice d)

Architect: APPROVE WITH CHANGES, D-A1 to D-A4 MAJOR, D-A5 to D-A10 MINOR, D-A11 NIT. Security
(`Docs/security/reviews/ST-053.md`, slice d plan): APPROVE WITH CHANGES, S-67 and S-68 MEDIUM, S-69 to S-72 LOW. No
finding needs the owner, and none asks for backend work. What changes in §36.1 to §36.5:

1. **Reads (D-A10, S-69).** Both pages read `GET …/schedule`, not API-40.7: the same version and roles, and no
   address. The schedule names no business, so S-57 is checked against API-40.6b for the route's business: a
   branch not in that list is "not found". The list also gives the branch's status (N11) and the bulk targets. The
   hours PUT's answer (a whole `ProviderBranchDto`) is projected to the hours before it reaches state.
2. **The version after a holiday write (D-A1).** API-40.11's POST and DELETE move the branch version, which CORS
   doesn't let the web read (the `ETag`), so each such write to this branch reads the schedule again. A kind's draft
   is flagged as changed elsewhere only when its saved ranges differ from the ones the draft started from.
3. **Lost hours answer (D-A9).** A 412 on an hours save reads the schedule again; when the kind's ranges equal the
   draft, it was saved and says so.
4. **Delete and end early (D-A2, S-72).** A row from today or later: "Delete", then Undo (a new POST, new key; a
   refusal is said by the row). A row that has started: "End early" (the API sets its end to yesterday), no Undo. A
   retried delete answered 404 or 409 counts as done.
5. **Special-hours keys (D-A4, S-68).** A random key per branch per attempt, never from the content, kept with
   the exact row sent until a definite answer: dropped on any 2xx or 4xx, kept on a network failure, a 5xx, a 429
   or `idempotency_in_progress`; "Try again" reuses a branch's unanswered key; a changed form drops every key.
6. **The bulk loop (D-A5, D-A6, S-67, S-70).** One `run` and one guard for the whole loop, checked before each
   send. Targets only from 40.6b's answer for the route's business, without the current branch, deduplicated,
   at most 50; the button names the count. The current branch goes first; when it is refused for anything but
   "couldn't reach" (an invalid or public-note refusal would hit every branch alike), nothing more is sent. 409s
   by code: `conflict` is "already has", `idempotency_in_progress` retryable, `idempotency_key_reused` "couldn't
   save"; 422 `special_hours_limit_reached` named. A 429 or 401 stops the loop and the rest are "not sent". "Try
   again for these" re-sends the unreached, the not sent and the overlaps (AC-d7: a clash removed meanwhile can
   then succeed); no access is not retried.
7. **The note (S-71).** A single-line input, `maxLength` 200; the hint and refusal name phone numbers, emails and
   line breaks. Notes are shown inside `<bdi>`, never logged. Backend follow-up for ST-086: refuse format
   characters (`Cf`) too.
8. **Live status (D-A3, D-A7, D-A8, D-A11, S-67).** A Clear reads the schedule again (its tag changes, and 204
   brings none). Clear stays while a status exists even when setting is blocked. The expiry timer runs from the
   answer's arrival plus `expiresAt − setAt` after a set, from `expiresAt` after a read; it is reset on each answer
   and cleared on unmount; the page reads again on focus and on `visibilitychange`. A 429 says "try again within
   {n} minutes" from Retry-After (an upper bound), never a clock time; a 409 in progress says to try again in a
   moment. "Until closing" says "closed now" when `isOpenNow` is false and "no opening hours" when null. The
   expired line reads "Not recently confirmed (last: {status}, set {n} h ago)".
9. **Tests added by the reviews:** a holiday add then an hours save (no 412); Clear then Set (no 412); add, delete,
   add again (a new key); a lost answer then a retry (the same key); a 429 on branch 3 of 5 (nothing to 4 and 5); a
   refused note on the current branch (nothing to the others); a person change mid-loop; the three 409s; an id
   outside the list never sent; end early (no Undo); a U+202E note isolated; and the e2e scan of both routes'
   DOM, storage, URL and console for the private address.

## 37. Slice d as built (2026-12-21)

1. **Reads** (§36.8 item 1). `ScheduleGate` reads `GET …/schedule` (no address, S-69) and API-40.6b for the
   route's business; a branch missing from the list is not found (S-57). `useKeyedRead` keys each read by person
   and branch and drops a late answer (S-56, m6). Every answer is copied field by field in `branch-hours-api.ts`.
2. **Weekly hours** (AC-d1 to AC-d5, M6). `/provider/b/{id}/branches/{branchId}/hours`: one `WeekSection` per kind
   (opening always; service and emergency when present or added), each day a fieldset with closed, 24 hours or up
   to 3 ranges, an overnight close echoed as "next day" and `24:00` shown as `00:00` (N9). Copy Monday to
   Tuesday–Friday or to all days, with Undo. `weekProblems` mirrors `BranchHoursRules` on the week circle; the
   error summary takes focus, and the API's `errors[]` land on their range (`apiProblems`). Save sends this kind's
   draft and the other kinds as read, with the version read; a 412 reads again and counts as saved when the kind
   held (D-A9). A draft is flagged as changed elsewhere only when its saved ranges moved (D-A1).
3. **Holidays and special hours** (AC-d6 to AC-d8). `SpecialList` deletes a coming row with Undo (a new POST and
   key) or ends a started one early with none (D-A2); a 404 or a `conflict` 409 on delete counts as done. Each
   holiday write reads the schedule again for the version it moved (D-A1). Notes are shown in `<bdi>` (S-71).
4. **Adding to several branches** (§36.8 items 5 and 6). `SpecialAddForm` offers this branch's other branches
   from 40.6b's list, all ticked, at most 50 (S-70); the button names the count. `addToBranches` sends in one
   write with one guard, this branch first, checks the guard before each send, and stops on a 429, a sign-out or
   a refusal of this branch other than "couldn't reach" (S-67). Keys are random per branch and attempt, kept with
   the exact body until a definite answer (D-A4, S-68). The results report this branch apart, the others in
   summary, a View link for overlaps and "Try again" for the unreached, the not sent and the overlaps.
5. **Live status** (AC-d9 to AC-d13, M7, N11, q7). `/provider/b/{id}/branches/{branchId}/status`: the current,
   none or "not recently confirmed (last: {status}, set {n} h ago)" line; 1, 2 or 4 hours with their end times,
   the options' default chosen, and "Until closing ({time})" disabled with "closed now" or "no opening hours".
   Available, Busy and Unavailable are `aria-pressed` only while current. A set sends `If-Match` on the tag read
   and a key kept per (tag, change) until an answer; a Clear, a 412 and a 422 read the schedule again (D-A3).
   `useLiveClock` times the end from the answer's arrival plus `expiresAt − setAt` (D-A8), ticks each minute for
   the end times, reads again on focus and `visibilitychange` (not while a write is on its way) and follows
   `online`/`offline`. Setting is blocked with the reason for an unmanaged or closed business, an unpublished
   branch and the browser offline; Clear stays while a status exists (D-A7). A 429 says "within {time}".
6. **Branch page.** Links to "Hours and holidays" and "Live status" under the name.
7. **Copy** in `copy-branch-hours.ts` (`wp.hours`, `wp.special`, `wp.status`, `wp.branch.*Link`); the status
   names reuse `wp.status.AVAILABLE`, `BUSY` and `UNAVAILABLE`. KN DEC-031 drafts. `TextInput` takes `type`,
   `min`, `max` and `maxLength`.
8. **Tests.** Web unit suite at 100 % line and branch coverage (2,893 tests); e2e 164 passed, among them
   `provider-hours.spec.ts` (each page at 360 px, with the private address scanned for in the DOM, storage, URL
   and console). Every new test was broken and seen to fail (109 cases across the API, the form rules, the
   bulk loop, the keys, both pages and the clock); the status e2e failed with the re-read after Clear removed.
9. **Found while testing.** A set followed by a read that showed no status drew the raw "Customers now see"
   template; the line is now empty. The two page titles lacked " – itsNearby".
10. **Follow-up for ST-086** (S-71): refuse format characters (`Cf`) in notes on the API.
11. **Security code review** (`Docs/security/reviews/ST-053.md`, slice d): APPROVE WITH CHANGES, S-73 and S-74 LOW,
    both fixed in d: a form change takes back "Try again" with the keys, and the note refuses C1 controls as the API
    does, with a hint naming emails and line breaks.
12. **Architect hook review** of the commit: APPROVE WITH CHANGES. The MAJOR was a client comment, not the code:
    API-40.11 ends a started row early (204) and refuses only a row wholly past (409), which a retried "End early"
    finds, so counting that 409 as done is right; the comment now says so. MINORs fixed in the next commit: the
    status page marks a Kannada name `lang="kn"`, the bulk add says "Showing the first 50 of your N other
    branches" when cut, and D-A9's re-read passes on the hours only. The refusal codes are one set of constants in
    `branch-hours-api.ts`; the range-key NIT is not taken (developer notes).

## 38. Slice e plan: the catalog list and the offer editor on the web (2026-12-21)

Scope from §9 Q2 as DEC-054 approved it: SCR-WP-09 and SCR-WP-10 over ST-060 slices 1–4 (all merged), nothing
those slices don't deliver. Out of R0, by DEC-054 and the R0 cut rule: "From template" and "Import file" (ST-202,
ST-201), photos (ST-203), promotions and their filter (ST-061), "Duplicate to branches" (API-50.11 exists, but
ST-060 slice 5 is after R0 by DEC-052 item 8), bulk reconfirm and the freshness centre (ST-062), Export CSV
(DEC-054 item 9).

### 38.1 Routes and reads

1. `/provider/b/{businessId}/branches/{branchId}/catalog` (SCR-WP-09), `…/catalog/new` and
   `…/catalog/{offerId}` (SCR-WP-10), under the business shell. The branch page and the hours page link to it.
   A branch missing from API-40.6b's list for the route's business is "not found" (S-57), as in slice d.
2. The list reads API-50.3 `GET /v1/provider/branches/{branchId}/offers` (50 a page, "Show more" by cursor). The
   editor reads `GET /v1/provider/offers/{offerId}` (its `ETag` is the version; `version` is in the body too), and the
   category with `GET /v1/categories/{id}` (the effective profile and attribute definitions) in the page language.
   An offer whose `branchId` isn't the route's branch is "not found" (no cross-branch editing through the URL).
3. Each answer is copied field by field to what the page draws, as `branch-hours-api.ts` does.

### 38.2 The list (SCR-WP-09; AC-e3 to AC-e6)

4. A table, cards under 600 px (as the branches list): title (with brand and model), category, price as customers
   will read it (`₹2,499`, `Starting from ₹299`, `₹400 / hour`, `Price on request`), stock, the freshness of price
   and stock (or service details) in words, and status.
5. Filters: **status** (draft, published, paused, expired, suspended), **needs reconfirming** (price or stock not
   FRESH, the API's `freshness=STALE_PRICE|STALE_STOCK`) and a search box (`q`, title, brand, model or SKU). **Category
   and stock-state filters are not in API-50.3**; see §38.7 question 1. Column sort: newest first only (the API's
   order); see question 1.
6. Row actions, each at the offer's version: **Still correct** for the price and for stock or the service details
   (API-50.6 confirm, Idempotency-Key kept until an answer, `If-Match` so nobody confirms values they didn't see);
   **stock** changed in the row (confirm with `STOCK` and the new `stockStatus`); **publish**, **pause** and
   **delete** (API-50.8, `If-Match`; delete asks first). "Inline edit price" is the editor: a price is a whole (§9.3),
   and a one-field box can't show which fields go with a type.
7. Empty state: "Add your first product or service" with **Manual** only (AC-e3).
8. Publish refused (422 `invalid_state_transition`) lists its checks in words (`stock_missing`,
   `price_type_not_allowed`, `category_not_available`, `valid_until_passed`, `price_not_recently_confirmed`,
   `owner_required`); `business_unmanaged` and SUSPENDED say why. A draft creator (no OWNER) sees publish disabled
   with the reason (ST-060 S-2), as the API refuses it.

### 38.3 The editor (SCR-WP-10; AC-e1, AC-e2, AC-e7 to AC-e11)

9. **Category first** (the existing `CategoryPicker` search, one leaf), then the form shaped by its profile:
   - kind from the category (MIXED: the provider chooses product or service); a directory-only or restricted
     category says it takes no offers and offers nothing to save (`category_directory_only`, `category_restricted`);
   - price type: the profile's `allowedPriceTypes` ∩ the kind's (HOURLY services only), AC-e1; QUOTE hides every
     amount; STARTING_AT adds "up to" (above the amount); FIXED and STARTING_AT take a unit (1–20, + Kannada) and
     FIXED products an MRP (not below the amount); HOURLY takes minimum hours (1–24);
   - stock (status and an optional quantity, "only you see this") only for a product in a stock-tracked category;
   - class batches (days, start and end, age group, level, a note) only for a service whose category allows them,
     at most 10, "information only – customers can't book" (INV-01);
   - attributes from the category's definitions (text, number with its unit, yes/no, one of the enum values),
     required ones marked; identity attributes say they decide which product it is.
10. Name (2–150, + Kannada), brand (≤ 60), model (≤ 80), description (≤ 2000, + Kannada), SKU (`[A-Za-z0-9._/-]`, 1–64),
    "valid until" (today to 365 days). The page checks what ST-060's rules check (lengths, the amount ceiling
    10,000,000.00 and two decimals, the unit's characters, contact text is the API's) before sending, and maps the
    API's `errors[]` field codes to their fields (AC-e2: every §19 and §23.5 code has EN and KN copy).
11. **Create** (API-50.4, `newItem`; an Idempotency-Key per attempt, kept with the exact body until a definite
    answer, as slice d) as a draft, or "Save and publish" (`publish: true`; a 422 creates nothing and lists the
    checks). **Edit** (API-50.5) sends only the groups the provider changed (price, stock, service details, names,
    identity), each group whole, with `If-Match`; a 412 reads the offer again and keeps the draft, flagging fields
    changed elsewhere (as D-A1). A change of kind is refused by the API: the kind is read-only on edit.
12. **Confirmation stamps** (CAT-06, AC-e9): each group shows "Price confirmed 3 days ago" and its freshness
    (FRESH, AGING "may have changed", STALE, UNKNOWN "never confirmed", EXPIRED). Saving a changed price stamps only
    the price; "Still correct" next to each group confirms it without a change (API-50.6). Nothing stamps a group the
    provider didn't change or confirm.
13. Business not MANAGED: confirm is refused (`business_unmanaged`); the page says so and offers no "Still correct".
    SUSPENDED offers open read-only with the reason (the API refuses their edits).

### 38.4 Shared, at the same moment, on failure

14. Writes through `useBranchWrites` (one at a time, the page's guard, late answers dropped); keys in refs only;
    drafts in component state only, dropped on unmount and on another person (S-56). Two tabs: the version makes
    the second save a 412. The list re-reads the row it changed (by its answer) and keeps its place; after a 412 it
    reads the page again.
15. A 429 (`RateLimits:WritesPerUserPerMinute`, 120) says when to try again; `offer_limit_reached` (1,000)
    and `item_limit_reached` (5,000) say the limit; offline: "Couldn't save – try again", nothing queued.
16. Copy in a new `copy-catalog.ts` (`wp.catalog.*`, `wp.offer.*`), EN and KN (DEC-031 drafts); amounts through
    `Intl.NumberFormat('en-IN', INR)` (lakh grouping). No analytics event (no web event client yet).

### 38.5 Tests and size

17. Unit: the price rules per type and kind, the field checks, the errors[] mapping, the groups changed, the
    freshness words. Page tests for every AC and review ID; one e2e per page at 360 px against the scripted API,
    scanning the DOM, storage, URL and console for a branch's private address. 100 % lines and branches; each new
    test seen to fail. About 3,000 lines with tests; split into e1 (list, row actions, editor create) and e2 (edit,
    stamps, batches, attributes) if a PR passes 2,500 lines.

### 38.6 Acceptance criteria added for slice e

- **AC-e4** Given a branch with offers, then each row shows its price as customers will read it, its stock and its
  freshness in words, and its status; QUOTE shows no number.
- **AC-e5** Given an offer whose price is AGING, when the provider taps "Still correct" for the price, then API-50.6
  confirms PRICE at the version read and the row shows "Confirmed today".
- **AC-e6** Given a product in a stock-tracked category, when the provider changes its stock in the row, then the
  stock is confirmed with the new status and the price stamp is untouched.
- **AC-e7** Given a product in a category that doesn't track stock, then the editor has no stock fields.
- **AC-e8** Given a service in a category that allows batches, then the editor offers up to 10 batches and says
  they are information only.
- **AC-e9** Given an edit that changes only the description of a product, then neither the price nor the stock
  stamp moves.
- **AC-e10** Given a publish refused for `stock_missing`, then the reason links to the stock field.
- **AC-e11** Given a stale edit (412), then the page reads the offer again, keeps what was typed and says which
  fields changed elsewhere.

### 38.7 Questions for the review

1. SCR-WP-09's category and stock filters and column sort have no API. (a) Add `categoryId` and `stockStatus`
   filters and `sort=title|updated` to API-50.3 (additive, a backend change in this slice, bounded by the 1,000 rows
   a branch); (b) read every page (at most 20 of 50) and filter and sort in the browser; or (c) leave them out of
   R0 with a note for ST-086. The plan leans to (a) for the filters and (c) for sort.
2. Is "inline edit price" (02) met by the editor plus the row's "Still correct", given the price is a whole?
3. Should the catalog editor role (CATALOG_EDITOR) see the branch page's other sections, or only the catalog?
   Today the shell lists the branches a role is held on; the branch page's sections check their own permissions.

### 38.8 Architect review of §38 (2026-12-21): APPROVE WITH CHANGES

Every endpoint, filter, status and publish code the plan names exists, except: the category name is not in
`ProviderOfferDto`, the freshness filter takes one value, `business_unmanaged` refuses more than confirm, and the web
can't read the `ETag` (CORS exposes only `Retry-After`, the correlation header and `Idempotent-Replayed`).

- **D-E1 MAJOR, the body per group.** A PATCH's `newItem.*` finds or creates another item (409 `catalogItemId`,
  422 `item_limit_reached`). Price: all seven keys (`priceType, priceAmount, priceMaxAmount, priceUnit, priceUnitKn,
  priceMinHours, mrpAmount`), the ones a type doesn't take as `null`. Stock: `stockStatus, stockQuantity`. The name
  on edit is `titleOverride`/`titleOverrideKn` (`null` when it equals the item's), never `newItem.name`; on create
  `newItem.name`/`nameKn`. Description: `description`/`descriptionKn`. Offer attributes: the whole non-identity
  object. Identity: `newItem.{brand, model, gtin, attributes}` (identity keys), said to make it "a different product
  here". Category and kind read-only on edit. `sku`, `validUntil` alone stamp nothing.
- **D-E2 MAJOR, stamps follow keys present.** An unchanged group's keys are absent, never `null`; "changed" is a
  normalised comparison with the base read (trimmed, `""` = `null`, amounts as two-decimal strings, attributes by
  sorted keys, batches in order). For a service, description, attributes and batches stamp the service details as
  one group, and the page says so (AC-e9b). The page's price table equals `OfferRules`: MRP on every non-QUOTE
  product price, a unit for FIXED and STARTING_AT only, a Kannada unit only with an English one.
- **D-E3 MAJOR, rebase after a 412.** The re-read becomes the base; untouched groups take the server's values;
  touched groups keep what was typed and are flagged only when their server value moved; a touched group now equal
  to the draft counts as saved (a lost PATCH answer).
- **D-E4 MAJOR, versions.** The version is the body's `version`. PATCH, confirm, publish and pause answer the whole
  DTO; publishing a PUBLISHED offer and pausing a PAUSED one answer as they are; DELETE 204. A replay
  (`Idempotent-Replayed: true`) is the first answer, maybe older: read the offer before the next write. Chains take
  each answer's version ("Save and publish" on edit is PATCH then publish).
- **D-E5 MAJOR, the create key.** Kept with the exact bytes until a definite answer; after none, only "Try again"
  (same key and bytes) or "Discard" (a fresh list read), the form locked. 409 on `catalogItemId` or `sku` mapped to
  the field. Confirm keys one per (offer, body) attempt, same rule.
- **D-E6 MAJOR, an unmanaged business.** Create, PATCH, publish and confirm are refused (`business_unmanaged`); pause
  and delete stay. The draft creator gets `owner_required` on publish and on create with `publish: true`: hide "Save
  and publish" too. Unmanaged prices and stock all read STALE: hide the reconfirm filters there. SUSPENDED:
  read-only, delete refused too.
- **D-E7 MAJOR, the gate.** Not `ScheduleGate`: a CATALOG_EDITOR gets 404 from the schedule and API-40.7. The gate is
  40.6b's list for the route's business (S-57), API-40.4 for the management status, and the offer's own 404.
- **D-E8 MAJOR, category names.** Read each distinct category id of the loaded rows once (`GET /v1/categories/{id}`,
  a page-lifetime map by id and language, late answers dropped; 404 "Category no longer available"). An offer whose
  category is hidden, directory-only or restricted opens read-only with the reason (pause, delete, confirm only).
- **D-E9 MAJOR, the split by layer.** e1: the API client, every write and error mapping, the price wording, the
  list, filters, "Show more" and the row actions. e2: the editor, create and edit, price rules, stock, batches,
  attributes, groups and the rebase.
- **D-E10 MINOR** Replace a row from its answer; after a 412 or a refusal read that offer (404 removes the row); a
  row no longer matching the filter stays until the next read; a retried delete answered 404, and a publish or pause
  whose re-read shows the target status, count as done; the expiry job moves versions too; re-read on focus.
- **D-E11 MINOR** Two filters, "Price needs confirming" (`STALE_PRICE`) and "Stock needs confirming" (`STALE_STOCK`);
  `limit=50`; `q` trimmed, never blank; a filter change resets the cursor and drops a "Show more" on its way.
- **D-E12 MINOR** `invalid_state_transition` is three things (publish blocked with `errors[]`, SUSPENDED, not
  pausable); publish errors land on `status`, `categoryId`, `priceType`, `stockStatus`, `validUntil`, `price`. An
  EXPIRED row gets **Renew**: the editor at the date, then "Still correct" for the price, then publish (AC-e12).
- **D-E13 MINOR** Copy for every `FieldCodes` value (`required`, `invalid`, `too_short`, `too_long`, `too_many`,
  `out_of_range`, `link_not_allowed`, `read_only`, `only_one`, `unknown_attribute`, `identity_attribute`,
  `not_identity_attribute`, `kind_not_allowed`, `stock_not_tracked`, `stock_not_applicable_to_service`), 409
  `conflict`, 413; the paths `newItem.*`, `attributes.<key>`, `newItem.attributes.<key>`, `batches[n].*`.
- **D-E14 MINOR** "Valid until" sends the end of the chosen day in IST (`…T23:59:59+05:30`), within
  `Catalog:MaxValidityDays` (365) from a page constant; `null` clears.
- **D-E15 MINOR** `CategoryPicker` is onboarding's: extract its search, add a single choice; "a leaf" is the page's
  own rule.
- **D-E16 MINOR** Enum attribute values have no labels: web copy for the seeded batch codes, the code made readable
  otherwise; labels in `GET /v1/categories/{id}` for ST-086.
- **D-E17 MINOR** One price wording: extend `result-text.ts priceText` to ST-060 §4's table rather than a second
  formatter.
- **D-E18 NIT** Rows by an index of ids. **D-E19 NIT** Amounts parsed from the string and compared as two-decimal
  strings.

Answers: **Q1** (c) for all three in slice e (DEC-054's scope); if the PO wants the filters in R0, a small backend
slice of its own. **Q2** yes, with a "Change price" row link that opens the editor at the price (the reason is cost:
the API would take an amount-only PATCH). **Q3** the catalog only: a CATALOG_EDITOR-only person's branch rows link to
the catalog; a branch page 404 for a branch in 40.6b's list offers "Manage this branch's catalog". Follow-ups:
ST-086 enum labels, per-branch roles in 40.6b; ST-062 a service-details filter.

### 38.9 UX review of §38 (2026-12-21): APPROVE WITH CHANGES

- **E-UX1 BLOCKER** The customer card drops the unit, the range and the minimum hours (`search-answer.ts priceOf`,
  `result-text.ts priceText`), so "₹1,500 / month" reads "₹1,500". Slice e is the first screen where providers enter
  a unit: extend the card in this slice, one formatter for both (with D-E17).
- **E-UX2 MAJOR** Price words come from the `trust.price*` tokens ("Starting at ₹{amount}", "₹{amount}/hour", "Price
  on enquiry"), one shared `offerPriceText(locale, price)` returning `{shown, spoken}`; new tokens
  `trust.priceRange`, `trust.pricePerUnit`, `trust.minHours`, `trust.mrp` recorded for 02 §1.1 (ST-086).
- **E-UX3 MAJOR** "Published" isn't "customers can see it": a banner when the branch isn't public, or the business
  isn't managed.
- **E-UX4 MAJOR** Each value's freshness beside it; provider wording per state (FRESH "Confirmed {time}", AGING
  "Confirmed {time} – check it's still right", STALE "Not recently confirmed – customers see this too", UNKNOWN
  "Never confirmed", EXPIRED "Ended on {date} – customers don't see it"); stale stock never a plain "In stock"; stock
  UNKNOWN reads "Not sure"; absolute time beside the relative one.
- **E-UX5 MAJOR** Each card: title as the edit link, status, price with "Price still correct" only when not FRESH,
  stock with a `<select>` and "Save stock" (never on change), "More for {title}" as `<details>` with publish or pause
  and delete; delete in a `ConfirmSheet` ("Keep it" first, says it's permanent, offers pause); defined focus after
  each action; one status region for the list, refusals in the row.
- **E-UX6 MAJOR** Enum attribute values are codes (`COTTON_SILK`); labels need a backend change, until then a
  humanised code, never the raw one.
- **E-UX7 MAJOR** Each group a fieldset with its stamp and "Still correct"; "Saving confirms only what you changed";
  the result names what was confirmed.
- **E-UX8 MAJOR** An error summary that takes focus and links each field; codes for fields not on screen and
  top-level codes in it too; the draft creator sees text ("Only the business owner can publish…"), not a disabled
  button.
- **E-UX9 MAJOR** A single-leaf picker with the path, the business's own categories first; directory-only and
  restricted said at once; a category change keeps typed values and says what no longer applies.
- **E-UX10 MAJOR** Filters (not `q`, S-78) in the URL; the editor returns there with "Saved {title}."
- **E-UX11 MAJOR** An EXPIRED offer says how to show it again, with links to the three steps.
- **MINOR** E-UX12 explain only expected hidden fields; E-UX13 amounts as `inputmode="decimal"`, lakh grouping and
  Kannada digits accepted, two decimals shown; E-UX14 `<caption>`, `th scope="row"`, "Newest first"; E-UX15 one
  "Needs confirming" select, filters in a `<details>` on a phone, a Search button, a filtered-empty state; E-UX16
  `lang="kn"` inputs and hints; E-UX17 "Confirmed just now"; E-UX18 customer AGING wording (ST-035/ST-042); E-UX19
  warn before leaving unsaved; E-UX20 document conflicts for ST-086 (follow ST-060); E-UX21 "Add another in
  {category}". NITs E-UX22, E-UX23.
- Answers: Q1 (a) for the category and stock filters plus `freshness=STALE_DETAILS`, (c) for sort; Q2 yes, with a
  "Change price" link; Q3 the catalog, with other sections read-only summaries. The review's EN copy table and KN
  drafts are the starting point for `copy-catalog.ts`.

### 38.10 The plan after the reviews (binding)

The owner chose a backend slice first and both API gaps fixed in it (DEC-062). Slice e is three slices, each with its
own reviews, tests to 100 % and PR:

- **e0, backend** (ST-060 follow-up). API-50.3's `categoryId`, `stockStatus` and `freshness=STALE_DETAILS`, in the
  list's SQL beside the price and stock filters, with the same windows (C-7); invalid values are 422 field errors,
  never an empty list. Migration 0065: `enum_labels_en`, `enum_labels_kn` on `taxonomy.attribute_definitions`, a
  CHECK that each has one label per code, and labels for the seeded codes; `enumOptions` in the category detail.
  Catalog's text rules refuse C0/C1 controls (line breaks only in descriptions) and the bidi controls, never
  U+200C/U+200D (S-76). The OpenAPI snapshot moves with them.
- **e1, web: the list.** The offers API client with every write and its error mapping (D-E4, D-E5, D-E10, D-E12,
  D-E13; S-75 one key per attempt); the catalog gate (D-E7: 40.6b, API-40.4, the offer's 404; never 40.7 or the
  schedule, S-77); the shared `offerPriceText` (E-UX1, E-UX2, D-E17) used by the customer card too, with one
  `<bdi>` per provider field there (S-84); the list with
  its filters in the URL except `q` (E-UX10, S-78), "Show more", category names per distinct id (D-E8), freshness
  wording per state (E-UX4), the not-public banner (E-UX3) and each card's actions (E-UX5: "Price still correct",
  "Save stock", publish or pause, delete in a `ConfirmSheet`, "Change price", "Renew" for an EXPIRED offer).
- **e2, web: the editor.** Create and edit (D-E1 bodies per group, D-E2 stamps by keys present, D-E3 the rebase after
  a 412, D-E5 the create key, D-E6 unmanaged and owner-only publish, D-E14 valid until), the single-leaf picker
  (D-E15, E-UX9), groups as fieldsets with their stamps (E-UX7), the error summary (E-UX8), enum labels from
  `enumOptions` (E-UX6), the address hint (S-79), the expired path (E-UX11, AC-e12).

Every provider text is drawn in `<bdi>` (S-76); no API message is drawn (S-78); the e2e checks no request reaches
40.7 or the schedule and each answer is `no-store` (S-82).

## 39. Slice e0 as built (backend, 2026-12-21)

The backend slice DEC-062 put before the web (§38.10).

1. **API-50.3's filters.** `categoryId` (one category, exact; not a uuid is a 400 field error) and `stockStatus`
   (01 §5.3's values) combine with `status`, `q` and `freshness`. `stockStatus` lists what the answer shows: only a
   product, by its stored status, and `UNKNOWN` also takes a product of a stock-tracked category with no status set
   (a service's row, or an untracked category's empty stock, never matches). `freshness=STALE_DETAILS` lists
   services whose details are not FRESH by the category's service-details window (the default 90 days today), all
   of them for an unmanaged business. The windows and the stock rule come from Taxonomy's snapshot, read when
   `freshness` or `stockStatus` is asked for (`OfferListFilter.NeedsWindows`), and are passed to the SQL per
   category, as C-7 built for price and stock. The endpoint binds its query string as one record
   (`OfferListQueryString`).
2. **Enum labels.** Migration 0065 adds `enum_labels_en` and `enum_labels_kn` to `taxonomy.attribute_definitions`,
   each NULL or one label per code (`ck_attribute_enum_labels_en`, `_kn`), and labels the launch catalog's codes
   (fabric, origin, occasion, age group, level, mode) where the codes are still 0015's. `GET /v1/categories/{id}`
   adds `enumOptions: [{value, label}]` beside `enumValues` (null for an attribute without codes): Kannada when asked
   for and recorded, else English, else null. The Kannada labels are drafts for the ux-localization review.
3. **Text rules.** `OfferTexts.CodeOf` refuses, with `invalid`, every character SharedKernel's `VisibleText`
   refuses, checked per Rune: controls, line and paragraph separators, every format character (the bidi controls,
   U+061C, U+200B, U+00AD, U+FEFF, tag characters above U+FFFF) and blank-looking characters, the rule display
   names followed (now `MeService` calls the same helper; security code review S-83). It runs after the length,
   contact and link checks (a phone split by a line break still reads `contact_details_not_allowed`), and the link
   checks read the text without U+200C and U+200D, which stay allowed, so "shop" ZWJ ".com" is a link.
   Descriptions (`TextRule.AllowsLineBreaks`) keep line feeds and carriage returns; a tab is refused everywhere. A
   unit may hold the joiners. Every Catalog text goes through it: titles, names, brand, model, descriptions, units,
   attribute texts and batch notes, and the copy (API-50.11) checks its sources again; SKU and GTIN already had
   their own patterns. The label CHECKs take labels only beside codes.
4. **Tests.** Unit: `OfferInputTests` (each control, each range's ends, the joiners, line breaks by field, every
   field kind) and `OfferRulesTests` (the new filter checks, `NeedsWindows`, the query string). Integration:
   `OfferListFilterTests` (category, stock with UNKNOWN, details at the window's exact end, unmanaged, field
   errors), `OfferStatusRulesTests` (the details windows), `TaxonomyApiTests` (`enumOptions` and its fallbacks) and
   `LaunchCatalogTests` (every seeded code labelled; both CHECKs), `IdentityTests` (a name refuses a line break).
   `OfferListFilterTests` also pins the filters to the caller's branch and answers a stranger 404 before any filter
   is read (S-85). Each new guard was broken and caught (the commit lists them).
5. **Security code review** (Docs/security/reviews/ST-053.md, "Slice e0 code review"): APPROVE WITH CHANGES; S-83
   and S-85 fixed here; S-84 (one `<bdi>` per field on the customer card) is slice e1's, with `offerPriceText`.

## 40. Slice e1 as built (web: the catalog list, 2026-12-22)

SCR-WP-09 at `/provider/b/{businessId}/branches/{branchId}/catalog`, as §38.10 planned it, except where item 9 says.

1. **The gate (D-E7, S-57, S-77).** `CatalogPage` reads API-40.6b's list for the route's business and takes
   API-40.4's business from the shell; a branch missing from the list is "not found", and so is the offers' own 404.
   The catalog reads only 40.6b, API-50.3/50.5 and `GET /v1/categories/{id}`: never API-40.7 or the schedule (the
   e2e checks every request). The branch page and the hours page link to the catalog; the branch list sends a person
   whose roles don't open a branch's page (a catalog editor) to the catalog instead, and the branch page's 404 for a
   branch 40.6b lists offers "Manage this branch's products and services".
2. **Rights come from API-40.4's `roles`, not its `permissions`** (`catalog-access.ts`). The plan said
   `permissions`, but 40.4 lists only `business.profile.edit` there. The roles map to `ProviderScope`'s grants:
   OWNER, BRANCH_MANAGER, CATALOG_EDITOR and DRAFT_CREATOR may change the catalog of the branches 40.6b lists for
   them; only OWNER publishes (a draft creator and the branch roles read "Only the business owner can publish",
   never a disabled button, E-UX8); a role the page doesn't know (ST-102's) sees the list read only. A verified and
   managed business is needed for confirm and publish; an unmanaged one offers pause and delete and a banner (D-E6).
   The API decides every write; the rules are display. *Corrected in e2 (§41.10; BUG-020, BUG-021): every
   catalog role but the draft creator publishes, and the draft creator also confirms on its unverified business.*
3. **The client** (`lib/offers-api.ts`): API-50.3 to 50.8, each answer copied field by field and shape-checked
   (`isProviderOffer` and `offerOf`, in `lib/offers-shape.ts`). The `If-Match` version is the body's `version` (S-75; a replay has no `ETag` and CORS hides
   it anyway). `offerRefusalOf` adds `blocked` (a 422 `invalid_state_transition` with `errors[]`), a 409 with
   fields as `invalid`, and 413 `too-large` to the branch pages' mapping. The create and update calls are in the
   client for e2, untested by any page yet.
4. **The list** (`useOfferList`): 50 a page, newest first, "Show more" by the cursor (disabled while on its way); a
   row seen on two pages is shown once (D-E18: rows by an index of ids). A re-read reads as many pages as are shown,
   so the list keeps its place, and keeps the rows until the answer comes; a re-read refused as not found or
   signed out replaces them. Each read takes a ticket and only the latest one's answer is kept, so another filter
   drops a read or a "Show more" on its way (D-E11). The list reads again when the tab gets focus, never while a
   write is on its way (D-E10).
5. **Filters** (`catalog-filter.ts`, `CatalogFilters`): status, needs confirming (price, stock or service details;
   hidden for an unmanaged business), category (only the business's own `categoryIds`, S-81) and stock, in the URL
   as `status`, `needs`, `category` and `stock`; any other value in the URL is dropped, never sent. The search text
   (`q`, at most 60, the API's limit) and the cursor stay in state (S-78). One form in a `<details>`, applied by its
   Search button, never by a change of a select (WCAG 3.2.2; E-UX15); "Clear filters" on the filtered-empty state.
6. **Rows** (`OfferRow`): a table with a caption "Newest first", cards under 600 px (the branch list's CSS). The
   title, brand, model, unit and category name each sit in their own `<bdi>` (S-76, S-84); the price is
   `offerPriceText`'s, shared with the customer card (§38.10 e1, E-UX1, E-UX2), with the MRP and minimum hours as
   notes; each value's freshness in the provider's words beside it, with the full time after it (E-UX4, E-UX17).
   Category names are read once per id and language for the page's life (`useCategoryNames`, D-E8); a hidden one
   reads "Category no longer available", and a hidden, directory-only or restricted one offers no publish.
7. **Row actions** (`useOfferActions`, `catalog-writes.ts`): "Price still correct" (only when the price isn't
   FRESH), "Details still correct" for a service, stock by a `<select>` and "Save stock" (never on change), and
   under "More for {title}" publish or pause and delete, delete after a `ConfirmSheet` ("Keep it" first). One write
   at a time across the list (`useBranchWrites`). Each attempt carries the version shown and, for a confirm, a new
   key and its body; an answer that never came (offline, 5xx, 429, `idempotency_in_progress`) keeps the attempt
   with the row's notice, and only that notice's "Try again" sends it again, unchanged (S-75); a new version of the
   row drops both. A fresh answer replaces the row; a replay, a 412 or another refusal reads the offer again (404
   removes the row); a publish or pause whose re-read shows the status asked for, and a delete answered 404, count
   as done (D-E10). A blocked publish lists its checks in words (D-E12); `business_unmanaged`, a reused key, a 413
   and a field error read as refusals, never as saved. Focus after a write: the row's title when the row stays,
   its notice when there is one, else the page's title; one status region says what was done (E-UX5).
8. **Not drawn:** no API `message` or `detail`, no SKU in the list, no stock quantity (S-78).
9. **Deferred to e2 (its editor routes):** "Change price", "Renew" for an ended offer, the title as the edit link
   and "Add" (§38.10 e1 named the first two; they open the editor). An ended offer says how it shows again in words
   until then (E-UX11's links are e2's).
10. **Tests:** unit (`offers-api.test.ts`, `catalog-categories.test.ts`, `catalog-rules.test.ts`), page tests
    through the route (`CatalogPage.test.tsx`: gate, rows, banners, filters; `CatalogPage.reads.test.tsx`: Show
    more, re-reads and names; `CatalogPage.actions.test.tsx`: the confirms, stock and answers;
    `CatalogPage.status.test.tsx`: publish, pause, delete and what a row offers; `CatalogPage.a11y.test.tsx`: the
    review fixes below), the branch list, overview, branch page and hours page links, and
    `e2e/provider-catalog.spec.ts` at 360 px (an owner's confirm, stock and filter; a catalog editor's way in; the
    private address nowhere; the SKU, quantity, search text and keys in no storage, URL or log; no request to 40.7
    or the schedule; every offers answer `no-store`). 100 % lines and branches; each guard broken and caught (the
    commit lists them).
11. **After the reviews (2026-12-22).** The security code review (`Docs/security/reviews/ST-053.md`, S-86 to S-90)
    and the UX review both answered APPROVE WITH CHANGES; every MAJOR and MINOR is fixed in the same commit:
    - a person without a branch role never reads API-40.7: the overview's attention rows and the branch page send
      them to the catalog, and a listed branch says what they can do there instead of "not found" (S-86);
    - every title inside a sentence is in its own `<bdi>` (`Titled`: the More summary, the stock label, the delete
      sheet and the status), with `lang` when it isn't the page's language; the document title wraps the branch
      and the business in U+2068 and U+2069 (S-87);
    - choosing another stock drops a lost stock save's Try again (S-88); rows of another branch are dropped (S-89);
    - stale stock says customers see "Stock not recently confirmed" (the customer key itself), the Kannada uses the
      customer site's verb and stock words, and the time in brackets after a stale or ended value says "last
      confirmed";
    - "Saving…" while a write is on its way; the count the filters found is said once read; focus goes to the
      list's title after Clear filters and to the first new row after Show more; each row button is described by
      its title;
    - "Not sure" is no longer a stock to save; the delete sheet offers pause only for a published offer; the
      unmanaged banner has one text for "not verified" and one for "not managed"; "Minimum 1 hour"; the
      Kannada starting price reads "ಆರಂಭಿಕ ಬೆಲೆ ₹{amount}" on the customer card too;
    - not taken: an ended offer may still say "Ended" in its price, stock and status (UX NIT), and a catalog
      editor's branch link keeps the branch's name as its text (UX NIT); S-90 (attributes copied by their
      definitions) is e2's.

## 41. Slice e2 plan: the offer editor on the web (2026-12-22, for review before code)

§38.10's e2, over ST-060's API as e0 left it and e1's client (`lib/offers-api.ts`). This section adds only what
§38 and its reviews leave open; their findings (D-E1 to D-E19, E-UX1 to E-UX23, S-73 to S-90) bind as written.

### 41.1 Two PRs, not one

e1 came to about 4,300 lines with its tests for the list alone. The editor is larger (every field kind, two flows),
so §38.5's rule (split past 2,500 lines) splits it before code:

- **e2, create** (`…/catalog/new`): the picker, the form shaped by the category, the page's own checks, the error
  summary, the create key, "Save" and "Save and publish", "Add" on the list and its empty state.
- **e3, edit** (`…/catalog/{offerId}`): the read and its gate (S-81), groups as fieldsets with their stamps and
  "Still correct", the body by changed groups (D-E1, D-E2), the rebase after a 412 (D-E3), the chain for "Save and
  publish" (D-E4), and the list's links into it (the title, "Change price", "Renew", E-UX11, AC-e12).

The form's parts are written once in e2 and take a base offer in e3, so e3 adds the groups, not a second form.

### 41.2 Reads (e2)

1. The gate is the list's (D-E7): 40.6b's list for the route's business (the branch missing is "not found"; its
   `locationType` drives S-79's hint), API-40.4's business from the shell (roles, management status,
   `categoryIds`). No request to 40.7 or the schedule (S-77).
2. **The picker** (D-E15, E-UX9): `CategoryPicker`'s search moved to a shared hook (`useCategorySearch`, API-20.6),
   with a new single-choice picker beside the onboarding one. The business's own categories come first, named by
   `useCategoryNames`; a search lists the rest. Only a leaf (`hasChildren` false) can be chosen; a parent says to
   choose within it. API-20.6 lists published categories only; the API checks visibility and offer-taking again on
   save (S-81).
3. **The chosen category** is read with `GET /v1/categories/{id}?lang=` (a new `readCategoryDetail` in
   `lib/catalog-categories.ts`, shape-checked, copied field by field): kind, `profile` (`allowedPriceTypes`,
   `isStockTracked`, `areBatchesAllowed`, `isDirectoryOnly`, `isRestricted`) and `attributes`. Attributes are
   copied by their definitions only (S-90): a key, a known `dataType` (TEXT, NUMBER, UNIT_NUMBER, BOOLEAN, ENUM), an
   ENUM's codes and labels; an attribute of another type is dropped and the page says one field couldn't be shown.
   One read per chosen id and language, late answers dropped; a 404 is "This category is no longer available"; a
   failed read offers "Try again" and nothing to save.

### 41.3 The form (e2; AC-e1, AC-e7, AC-e8, D-E1, D-E6, D-E14)

4. **Kind** from the category; MIXED asks "A product or a service?" first. A directory-only or restricted category,
   or one whose allowed price types leave none for the kind, says it takes no offers and offers nothing to save.
5. **Price** (`offer-form-price.ts`, one table equal to `OfferRules`, D-E2): the types are the profile's
   `allowedPriceTypes` ∩ the kind's (HOURLY services only), as radios in 01 §5.2's order. QUOTE shows no amount.
   FIXED and STARTING_AT take an amount and an optional unit (Kannada only beside an English one); STARTING_AT an
   optional "up to" above the amount; HOURLY an optional minimum (1–24 hours) and no unit; a product's non-QUOTE
   price an optional MRP, not below the amount. A field the type doesn't take is not drawn and is sent as `null`
   (D-E1: all seven keys, always). Amounts are text inputs with `inputmode="decimal"`: lakh grouping and Kannada
   digits are read, more than two decimals or above 1,00,00,000 is the page's own error, and the amount is sent as
   a JSON number built from the digits (D-E19).
6. **Stock** only for a product in a stock-tracked category (AC-e7): status (in stock, low, out of stock, more on
   the way; DEC-065) and an optional quantity (0–10,00,000) whose hint says customers never see the number, the
   people who run this branch's catalog do (S-78).
7. **Batches** only for a service whose category allows them (AC-e8): up to 10 (`MAX_BATCHES`, the
   `Catalog:MaxBatchesPerOffer` default; the API's `too_many` still mapped), each with days (checkboxes, at least
   one), start and end (`<input type="time">`, the end after the start), age group and level (`BatchRules`' codes,
   web copy, D-E16) and a note (≤ 100). "Information only – customers can't book" above them (INV-01).
8. **Attributes** from the definitions: TEXT (≤ 100), NUMBER and UNIT_NUMBER (the unit beside the box, two
   decimals), BOOLEAN as a "Yes / No / Not said" select (so not said is possible), ENUM as a select of
   `enumOptions`' labels, else the code made readable (E-UX6), never the raw code. Required ones marked. Identity
   ones grouped under "What makes it this product" with brand, model and GTIN (8–14 digits), sent in
   `newItem.attributes`; the rest in `attributes`. A value left empty is not sent.
9. **Names**: name (2–150) and its Kannada (`lang="kn"`, E-UX16), description (≤ 2000, a `<textarea>`, + Kannada),
   SKU (`[A-Za-z0-9._/-]`, 1–64, "only you and your team see this"), "valid until" (a date input, today to the last
   day whose end, `…T23:59:59+05:30`, is within 365 days of now: today + 364 in IST; empty sends nothing).
10. **Hints** (S-79, S-74): under each public text field, "No phone numbers, emails or links"; under the
    descriptions of a SERVICE_AREA_ONLY branch's offer, "Don't type your home address: customers see this".
11. **The page's checks** (`offer-form-checks.ts`) before any request: what `OfferFieldRules`, `OfferRules`,
    `BatchRules` and `AttributeRules` check from the fields alone (lengths, ranges, patterns, the price table,
    required attributes, C0/C1 and bidi controls in single-line fields, S-76). Contacts and links are the API's to
    judge (its rules are wider than a page should copy); its codes are mapped (item 13).

### 41.4 Saving (e2; D-E5, D-E6, E-UX8, AC-e2, AC-e10)

12. **Save** creates a draft (API-50.4: `branchId`, `newItem` {`categoryId`, `kind`, `name`, `nameKn`, `brand`,
    `model`, `gtin`, identity `attributes`}, the price's seven keys, stock, `attributes`, `batches`,
    `description`/`Kn`, `sku`, `validUntil`, `publish`). **Save and publish** sends `publish: true`, only for an
    OWNER of a verified, managed business; others read "Only the business owner can publish" (E-UX8). A 422 with
    checks creates nothing and lists them, each linked to its field (AC-e10).
13. **The key** (D-E5, S-75): a new Idempotency-Key per attempt, kept with the exact bytes in a ref until a definite
    answer. With no answer (offline, 5xx, 429, `idempotency_in_progress`) the form locks and offers "Try again"
    (same key, same bytes) or "Discard" (back to the list, which reads again, so an offer that was made shows).
    A 409 names its field (`sku`, `catalogItemId`: "This branch already has this product", no link, S-80).
14. **The error summary** (E-UX8, S-80): one list above the form that takes focus, each entry a link to its field;
    field paths (`newItem.*`, `attributes.<key>`, `newItem.attributes.<key>`, `batches[n].*`, the price keys) map to
    their inputs, a path not on screen and a top-level code are listed without a link. Each field's refusal is also
    under it (`aria-describedby`), the typed text kept, the value never repeated. Copy for every `FieldCodes`
    constant and the 422 codes, with a fallback per field; a unit test reads `CatalogErrors.cs`'s `FieldCodes` and
    fails on a code without copy.
15. **After a save** the page goes to the list under the answer's `branchId` (S-81), with its filters as it left
    them (the editor's links carry the list's query string, which holds no `q`, S-78), and the list says "Saved
    {title}." once, in its status region. The notice passes through a context in the business shell, never the
    URL or storage. "Add another in {category}" (E-UX21) sits beside it.
16. **Leaving** with typed values (E-UX19): `beforeunload` asks; the editor's own "Cancel" asks in a `ConfirmSheet`.
    Client-side moves through the shell's menu are not guarded (Next has no navigation event); the note says so.
17. **Unmanaged or unverified** (D-E6): the list offers no "Add", and `/new` says why and draws no form.
    SUSPENDED offers don't exist yet at create.

### 41.5 Shared, at the same moment, on failure

18. One write at a time (`useBranchWrites`); the key, the bytes and the draft in refs and state only, dropped on
    unmount and on another person (S-56, S-78); no autosave. A category changed while its read is on its way drops
    that answer; a change of category keeps typed names, price and description, drops attributes the new category
    doesn't define, and says which (E-UX9). A double click sends once (the guard); a second tab's create makes a
    second draft, as the API allows, or a 409 for the same item.

### 41.6 Tests (e2)

19. Unit: the price table per type and kind (against `OfferRules`' cases), every check with its ends, the amount
    reader (lakh, Kannada digits, a third decimal), the body builder (seven price keys, identity attributes in
    `newItem`, empty values absent), the paths to inputs, the codes test. Page tests through the route for AC-e1,
    AC-e2, AC-e7, AC-e8, AC-e10 and each review ID above; the e2e at 360 px (an owner's create and publish; a draft
    creator's create; the address, SKU, quantity, keys and draft text scanned as S-82). 100 % lines and branches;
    each guard broken and caught.

### 41.7 Questions for the review

1. Two PRs (e2 create, e3 edit) as §41.1 splits them?
2. The picker lists every published leaf, the business's own first. The API doesn't limit an offer to the
   business's `categoryIds`; should the page (PROV-07)?
3. The "Saved" notice through a shell context (item 15) rather than the URL: agreed?
4. GTIN in R0's editor (the API takes it; nothing reads it yet), or left out?
5. "Valid until" up to today + 364 in IST (item 9), so the end of the chosen day never passes the API's 365 days?

### 41.8 Architect review of §41 (2026-12-22): APPROVE WITH CHANGES

**Summary.** I checked §41 against the API as it is, not only against §38. Almost everything it claims holds:
- the create body's shape (`newItem` with `kind` and `name`, the seven price keys, identity attributes under `newItem.attributes` and the rest under `attributes`);
- amounts sent as JSON numbers (`OfferInput.cs:173-177`);
- the `validUntil` offset rule (`OfferInput.cs:183-189`);
- the 409 fields (`OfferService.cs:223-227`);
- the second-tab behaviour: creates in one branch run one at a time under the branch lock (`OfferService.cs:56`), so the same item gets a 409 and a different name makes a second draft.

Two claims are untrue. Item 17 would block the one role that may create offers on an unmanaged business. The leaf rule can't be applied to the categories the plan lists first. Some smaller gaps would send a body the API refuses.

Resources traced: one create key and its body in refs, one category-read ticket, one shell-context notice, and `useBranchWrites`' guard. All are dropped on unmount (`useBranchWrites.ts:29-35`). No locks, timers or subscriptions are added. Cross-process exclusivity rests on the API's branch row lock.

**Findings**

- **D-E2-1 MAJOR, a draft's creator can create on an unmanaged business.** `OfferAccess.cs:67` lets `IsDraftCreator` through the `RequiresManaged` check, for create, PATCH and confirm alike (`OfferService.cs:56,110`, `OfferConfirmation.cs:58`). A draft creator's business is never VERIFIED and MANAGED (`ProviderScope.cs:71-73`). So item 17 ("no Add, `/new` draws no form") blocks exactly the "draft creator's create" that §41.6's e2e tests. → `canCreate = canEdit && (isManaged || roles has DRAFT_CREATOR)`, and the draft creator gets "Save" only. Follow-up: e1's `cardActionsOf` hides confirm from a draft creator in the same way (`catalog-access.ts:90`). D-E6 (§38.8) stated this wrongly; that was my error, and it goes into lessons.md.
- **D-E2-2 MAJOR, the leaf rule can't be read as planned.** `CategoryDetail` has no `hasChildren` (`TaxonomyContracts.cs:54-64`), and neither does `readCategoryFacts` (`catalog-categories.ts:31-37`). So the business's own categories, which the plan names by `useCategoryNames`, can't be judged leaf or parent. Onboarding lets a business pick roots, and an empty API-20.6 search returns roots (`TaxonomyEndpoints.cs` `ChildrenOf(null)`), so the first list is mostly parents. "A parent says to choose within it" also has no way to go down a level. → A parent row lists its children with API-20.6 `?parentId=` (empty means it is a leaf). Each own category is read that way once. E-UX9's path is shown only for the chosen category, from `ancestors`.
- **D-E2-3 MINOR, the page's table misses some API rules.**
  - Every non-QUOTE type needs an amount, HOURLY included (`OfferRules.cs:236`).
  - Amounts must be above 0 (`OfferFieldRules.cs:139`).
  - A quantity without a status is `required` (`OfferRules.cs:282`).
  - `stockQuantity` and `priceMinHours` must be whole numbers (`TryGetInt32`, `OfferInput.cs:174-177`).
  - "Save and publish" for a stock-tracked product with no status is `stock_missing` (`PublishChecks.cs:397`). The page should catch that before sending, since its four statuses leave out UNKNOWN.
  - An empty optional price field is sent as `null`, never `""`: an empty string is `required` (`OfferTexts.cs:42-43`).
- **D-E2-4 MINOR, refusals the error summary doesn't plan for.** `price_type_not_allowed` comes back as a top-level 422 with no `errors[]` (`OfferPlanner.cs:59-60`); it should link to the price type. `category_*` at save time means the category changed after the read: read it again. `offer_limit_reached` and `item_limit_reached` need their own entries. Field errors come in two rounds: the field rules run before the category rules (`OfferService.cs:48-49` vs `59-60`). The summary must not say "fix these and it saves".
- **D-E2-5 MINOR, "the exact bytes".** The request hash covers the raw body (`Idempotency.cs:23,224`), but `createOffer` takes an object (`offers-api.ts:186-191`). → Build the body once, freeze it and keep that object, never rebuilt from the form. A "Try again" answered 409 `catalogItemId` most likely means the first attempt landed (its key had expired). Say so and offer the list.
- **D-E2-6 MINOR, changing the category drops more than attributes.** The new category's kind or `allowedPriceTypes` may not take the typed price type. Stock and batches may stop applying, and a MIXED kind choice resets. Clear those and list each in "no longer applies" (E-UX9).
- **D-E2-7 MINOR, the shell context.** The layout keeps `ProviderShell` mounted across child routes (`layout.tsx`), so a client-side move keeps the notice. Hold it keyed by (person, business, branch), read it once on that branch's list, clear it on sign-out or another person (S-56), and draw the title in `<bdi>`.
- **D-E2-8 MINOR, lengths and "today".** Count lengths as the API does: NFKC, trimmed, UTF-16 code units (`OfferTexts.cs:38-44`). Take "today" in Asia/Kolkata, not the browser's own time zone.
- **D-E2-9 NIT.** `lib/api.ts:49,122` already has `CategoryDetail` and `getCategory` (a server fetch with revalidate). Say why `readCategoryDetail` is separate (client-side, shape-checked, S-90), or reuse the type. S-90's list should also copy each attribute's `label`, `unit`, `isRequired` and `isIdentity`, which item 8 draws.

**Answers to §41.7**

1. **Yes, two PRs.** In e2, keep the form's state as the normalised values D-E2 compares (two-decimal strings, `""` = `null`), so e3 adds a base and a diff without reshaping the form. Ship e3 straight after: until then a typo can only be fixed by delete and recreate.
2. **Don't limit it in the page.** PROV-07 (01 §4.8) caps the business's own categories and says nothing about offers. A rule enforced only in the page is display that mobile won't share. List the business's own first and the rest under "Other categories". If the PO wants a limit, it is an API rule (422) in a backend slice.
3. **Agreed,** with D-E2-7. The URL would put provider text in history, and storage outlives the person.
4. **Leave GTIN out of R0.** Nothing reads it, and it is silently dropped when the identity key finds an existing item (`OfferService.cs:217,232-236`; GTIN is used only for a new item, `OfferPlanner.cs:133`). It returns with ST-202.
5. **Yes, today + 364 is safe.** If now is any time on day D in IST, then now + 365 days is at or after D+365 00:00, which is later than D+364 23:59:59+05:30. Edge cases: in the last second of a day "today" is already past (`until <= now`, `OfferFieldRules.cs:153`), and the browser's clock may differ from the server's. The API's `out_of_range` is mapped for both. Compute the bounds in IST (D-E2-8).

**Follow-ups:** the e1 confirm for a draft creator (D-E2-1); a lessons.md entry for D-E6.

### 41.9 UX review of §41 (2026-12-22): APPROVE WITH CHANGES

Sources read: §38.9, §40, §41, 02 SCR-WP-10 and SCR-MP-06, `CatalogErrors.cs` (and `OfferRules`, `OfferFieldRules`, `BatchRules`, `AttributeRules`, `OfferPlanner`), `TaxonomyContracts.cs`, migration 0065, `copy-catalog.ts`, `copy-trust.ts`, `copy-provider.ts`, `TextInput`, `NameFields`, `CategoryPicker`, `ConfirmSheet`. There are no BLOCKERs. Of the E-UX findings meant for the editor, §41 keeps E-UX6, E-UX8, E-UX13, E-UX16 and E-UX21 in full. It keeps E-UX9 and E-UX19 only in part (E2-UX1, E2-UX2, E2-UX6). It leaves out E-UX7 on create (E2-UX8) and E-UX12 (E2-UX9). E-UX11 is rightly in e3.

**Findings**

- **E2-UX1 MAJOR, the picker (E-UX9).** (a) A parent "says to choose within it", but nothing opens it, so the provider is stuck. API-20.6 takes `parentId`: add "See categories in {category}" and "Back to {category}". (b) E-UX9's path is missing. `CategoryDetail.ancestors` exists but item 3 doesn't copy it. Show "Category: Home › Electronics › Fans" once a category is chosen. Search rows show their cluster so two leaves with the same name can be told apart (a path in API-20.6 goes to ST-086).
- **E2-UX2 MAJOR, changing the category drops more than attributes.** Item 18 names only attributes. A new category can also refuse the price type, the MRP (a service), stock (untracked) or batches, and a MIXED category can change the kind. List everything cleared in one status line, and keep the cleared values in state so that choosing the old category again brings them back.
- **E2-UX3 MAJOR, draft vs. live (trust).** A refused "Save and publish" creates nothing. The summary must say "Nothing was saved" and offer "Save as draft" beside the checks. "Saved {title}." must say draft or published. A draft must never read as if customers can see it.
- **E2-UX4 MAJOR, stock.** "More on the way; DEC-065": DEC-065 is not in `Docs/decision-log.md`, and the code is `ON_ORDER`, already labelled "On order" in the list and on the card. Use the `wp.catalog.stock.*` labels and drop the reference. Stock is optional for a draft but publishing refuses `stock_missing`. Mark it "Needed to publish", and have the page check it before it sends "Save and publish". A quantity without a status is the page's own `required` on the status.
- **E2-UX5 MINOR, the codes test.** `FieldCodes` also holds copy-only codes (`same_branch`, `source_*`, `item_not_available`, `already_offered`, `duplicate`). `conflict` is `ErrorCodes.Conflict`, and the 422 codes are `CatalogErrors` constants. The test must read all three. Codes the editor can't meet are mapped on purpose to the fallback, never just left out.
- **E2-UX6 MINOR, the leave guard (E-UX19).** The shell context from item 15 can also carry "unsaved", so the shell's own menu links ask through the same `ConfirmSheet`. Note that Back is not guarded. A language switch reads the category again and must keep every typed value.
- **E2-UX7 MINOR.** "Add another in {category}" carries the category through the same context, never `?category=` (S-81 forbids that). The new form reads the category detail again.
- **E2-UX8 MINOR, E-UX7 on create.** Draw the groups as fieldsets in e2 already (Price, Stock, Class batches, Name and description, What makes it this product). Add "Saving confirms this price (and stock) as correct today", and a static line "Customers will see: {price}" from `offerPriceText` (not a live region).
- **E2-UX9 MINOR, E-UX12.** Explain the fields a provider expects but won't find: QUOTE (no amount), HOURLY (always per hour, no unit), untracked stock, and an English unit missing beside a Kannada one (the page's own error on the English unit).
- **E2-UX10 MINOR, lengths.** The API counts UTF-16 units, so a Kannada letter can count 2 to 3 times. `maxLength` would cut a paste short without saying so. Use no `maxLength` on texts. Show a "{count} of {max}" counter (counted as the API counts) on the name and descriptions, announced only past 90 %.
- **E2-UX11 MINOR, batches.** Each batch is a fieldset "Batch {n}". Days are checkboxes with full names from `hours-text.ts` (Intl), 48 px. "Add a batch" moves focus to the new batch's Days; "Remove batch {n}" moves focus to the previous batch or the Add button and says so. At 10, text replaces the button. End-after-start is the page's own check. Age and level copy equals 0065's labels word for word, with a test pinning it.
- **E2-UX12 MINOR, checks.** Run the checks on Save. After a field's first error, check it again on change. The summary heading counts the problems. Required fields carry the word "Required", not only an asterisk or a colour. The `₹` prefix is `aria-hidden` and the label says "(₹)".
- **E2-UX13 MINOR, the create-key lock.** Disabled inputs lose focus, so focus goes to the notice. Its body says "Try again" won't make a second copy, and that the list will show the offer if it was saved.
- **E2-UX14 MINOR.** The list's `wp.catalog.empty` still says "You'll be able to add them here soon". Replace it, and add the "Add" button.
- **E2-UX15 MINOR.** The 409 on `catalogItemId` says what makes two items the same (name, brand, model, details), so the provider knows what to change. There is no link (S-80).
- **E2-UX16 NIT.** An enum label falling back to English on a Kannada page can't take `lang="en"`, because the API doesn't flag the fallback. Ask ST-086 to flag it.

**Answers to §41.7**

1. Two PRs: yes. But don't put e2 in front of providers without e3. Until e3, a typo in a saved price can only be fixed by deleting the offer.
2. Don't limit the picker. PROV-07 is about the business's own categories, not its offers, and a hardware shop may sell a fan under Appliances. List "Your business's categories" first, then "Other categories". Making it a rule is the PO's call.
3. Yes. The status region must already be in the DOM before the text arrives, and the text goes in once, after the list's first read. It also carries the category (E2-UX7).
4. Leave GTIN out of R0. Nothing reads it, and it is unfamiliar on 360 px. If it stays, label it "Barcode number (optional)".
5. Yes. Set `min`/`max` from the IST date, not the device's. The hint says the limit and what an empty field means, and the chosen date is shown in words.

**Copy (keys `wp.offer.*` unless noted; KN are DEC-031 drafts until a fluent reader confirms; Western digits)**

| Key | EN | KN draft |
|---|---|---|
| new.title | Add a product or service | ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಿ |
| new.pageTitle | Add a product or service – {branch} – {business} – itsNearby | ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಿ – {branch} – {business} – itsNearby |
| wp.catalog.empty (replace) | No products or services here yet. | ಇಲ್ಲಿ ಇನ್ನೂ ಯಾವುದೇ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಇಲ್ಲ. |
| wp.catalog.addFirst | Add your first product or service | ನಿಮ್ಮ ಮೊದಲ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಿ |
| wp.catalog.add | Add a product or service | ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಿ |
| new.unverified | Until your business is verified, you can't add products or services. | ನಿಮ್ಮ ವ್ಯಾಪಾರ ಪರಿಶೀಲನೆಯಾಗುವವರೆಗೆ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ಸೇರಿಸಲು ಆಗುವುದಿಲ್ಲ. |
| new.notManaged | Your business isn't managed by its owner on itsNearby right now, so products and services can't be added. | ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಈಗ itsNearby ನಲ್ಲಿ ಅದರ ಮಾಲೀಕರು ನಿರ್ವಹಿಸುತ್ತಿಲ್ಲ, ಹಾಗಾಗಿ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ಸೇರಿಸಲು ಆಗುವುದಿಲ್ಲ. |
| category.legend | Category | ವರ್ಗ |
| category.hint | Choose the most specific category that fits. Customers find it there. | ಹೊಂದುವ ಅತ್ಯಂತ ನಿರ್ದಿಷ್ಟ ವರ್ಗವನ್ನು ಆರಿಸಿ. ಗ್ರಾಹಕರು ಅದನ್ನು ಅಲ್ಲಿ ಹುಡುಕುತ್ತಾರೆ. |
| category.search | Search categories | ವರ್ಗಗಳನ್ನು ಹುಡುಕಿ |
| category.find | Search | ಹುಡುಕಿ |
| category.yours | Your business's categories | ನಿಮ್ಮ ವ್ಯಾಪಾರದ ವರ್ಗಗಳು |
| category.others | Other categories | ಇತರ ವರ್ಗಗಳು |
| category.none | No category matches. Try other words. | ಯಾವ ವರ್ಗವೂ ಹೊಂದುತ್ತಿಲ್ಲ. ಬೇರೆ ಪದಗಳಿಂದ ಹುಡುಕಿ. |
| category.failed | We couldn't load categories. Try again. | ವರ್ಗಗಳನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| category.choose | Choose {category} | {category} ಆರಿಸಿ |
| category.parent | {category} has more specific categories. Choose one of them. | {category} ಒಳಗೆ ಇನ್ನಷ್ಟು ನಿರ್ದಿಷ್ಟ ವರ್ಗಗಳಿವೆ. ಅವುಗಳಲ್ಲಿ ಒಂದನ್ನು ಆರಿಸಿ. |
| category.open | See categories in {category} | {category} ಒಳಗಿನ ವರ್ಗಗಳನ್ನು ನೋಡಿ |
| category.up | Back to {category} | {category}ಗೆ ಹಿಂತಿರುಗಿ |
| category.chosen | Category: {path} | ವರ್ಗ: {path} |
| category.change | Change category | ವರ್ಗ ಬದಲಿಸಿ |
| category.readFailed | We couldn't load this category's details. Try again. | ಈ ವರ್ಗದ ವಿವರಗಳನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| category.gone | This category is no longer available. Choose another. | ಈ ವರ್ಗ ಇನ್ನು ಲಭ್ಯವಿಲ್ಲ. ಬೇರೆಯದನ್ನು ಆರಿಸಿ. |
| category.directoryOnly (= 422 category_directory_only) | This category lists businesses only – products and services can't be added in it. Choose another category. | ಈ ವರ್ಗದಲ್ಲಿ ವ್ಯಾಪಾರಗಳನ್ನು ಮಾತ್ರ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ – ಇಲ್ಲಿ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಲು ಆಗುವುದಿಲ್ಲ. ಬೇರೆ ವರ್ಗ ಆರಿಸಿ. |
| category.restricted (= 422 category_restricted) | We don't take products or services in this category yet. Choose another category. | ಈ ವರ್ಗದಲ್ಲಿ ನಾವು ಇನ್ನೂ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುತ್ತಿಲ್ಲ. ಬೇರೆ ವರ್ಗ ಆರಿಸಿ. |
| category.noPriceProduct | This category doesn't take products with a price. Choose another category. | ಈ ವರ್ಗ ಬೆಲೆಯಿರುವ ಉತ್ಪನ್ನಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. ಬೇರೆ ವರ್ಗ ಆರಿಸಿ. |
| category.noPriceService | This category doesn't take services with a price. Choose another category. | ಈ ವರ್ಗ ಬೆಲೆಯಿರುವ ಸೇವೆಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. ಬೇರೆ ವರ್ಗ ಆರಿಸಿ. |
| category.cleared | Changed to {category}. These no longer apply and were cleared: {fields}. | {category}ಗೆ ಬದಲಿಸಲಾಗಿದೆ. ಇವು ಇನ್ನು ಅನ್ವಯಿಸುವುದಿಲ್ಲ, ಹಾಗಾಗಿ ತೆರವುಗೊಳಿಸಲಾಗಿದೆ: {fields}. |
| cleared.stock / .batches / .priceType / .mrp / .details | stock / class batches / how you charge / MRP / {count, plural, one {1 detail} other {# details}} | ಸ್ಟಾಕ್ / ತರಗತಿ ಬ್ಯಾಚ್‌ಗಳು / ಬೆಲೆಯ ರೀತಿ / ಎಂಆರ್‌ಪಿ / {count} ವಿವರಗಳು |
| category.attrSkipped | {count, plural, one {One detail of this category} other {# details of this category}} can't be filled in here yet. | ಈ ವರ್ಗದ {count} ವಿವರವನ್ನು ಇನ್ನೂ ಇಲ್ಲಿ ತುಂಬಲು ಆಗುವುದಿಲ್ಲ. |
| kind.legend | Is this a product or a service? | ಇದು ಉತ್ಪನ್ನವೇ ಅಥವಾ ಸೇವೆಯೇ? |
| kind.PRODUCT | A product – something you sell | ಉತ್ಪನ್ನ – ನೀವು ಮಾರುವ ವಸ್ತು |
| kind.SERVICE | A service – work you do for customers | ಸೇವೆ – ಗ್ರಾಹಕರಿಗಾಗಿ ನೀವು ಮಾಡುವ ಕೆಲಸ |
| kind.hint | You can't change this after saving. | ಉಳಿಸಿದ ನಂತರ ಇದನ್ನು ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. |
| kind.is | Kind: {kind} | ಬಗೆ: {kind} |
| price.legend | Price | ಬೆಲೆ |
| price.type | How do you charge? | ನೀವು ಹೇಗೆ ಬೆಲೆ ಹಾಕುತ್ತೀರಿ? |
| price.type.FIXED / hint | Fixed price / One price, e.g. ₹2,499 | ನಿಗದಿತ ಬೆಲೆ / ಒಂದೇ ಬೆಲೆ, ಉದಾ: ₹2,499 |
| price.type.STARTING_AT / hint | Starting price / The lowest price; the final price depends on the job or the choice | ಆರಂಭಿಕ ಬೆಲೆ / ಕನಿಷ್ಠ ಬೆಲೆ; ಅಂತಿಮ ಬೆಲೆ ಕೆಲಸ ಅಥವಾ ಆಯ್ಕೆಯ ಮೇಲೆ ಬದಲಾಗುತ್ತದೆ |
| price.type.HOURLY / hint | Per hour / Always per hour, with no other unit | ಗಂಟೆಗೆ / ಯಾವಾಗಲೂ ಗಂಟೆಗೆ, ಬೇರೆ ಘಟಕವಿಲ್ಲ |
| price.type.QUOTE / hint | Price on enquiry / No amount is shown. Customers contact you for the price. | ಬೆಲೆಗೆ ವಿಚಾರಿಸಿ / ಯಾವುದೇ ಮೊತ್ತ ತೋರಿಸುವುದಿಲ್ಲ. ಬೆಲೆಗಾಗಿ ಗ್ರಾಹಕರು ನಿಮ್ಮನ್ನು ಸಂಪರ್ಕಿಸುತ್ತಾರೆ. |
| price.amount / .amountFrom / .amountHourly | Price (₹) / Starting from (₹) / Price per hour (₹) | ಬೆಲೆ (₹) / ಇಲ್ಲಿಂದ ಆರಂಭ (₹) / ಗಂಟೆಗೆ ಬೆಲೆ (₹) |
| price.amountHint | Up to two decimals, e.g. 1,499 or 1499.50. Kannada digits are fine. | ಎರಡು ದಶಮಾಂಶಗಳವರೆಗೆ, ಉದಾ: 1,499 ಅಥವಾ 1499.50. ಕನ್ನಡ ಅಂಕಿಗಳೂ ಸರಿ. |
| price.max / hint | Up to (₹, optional) / More than the starting price. Customers see ₹299–₹999. | ಇಲ್ಲಿಯವರೆಗೆ (₹, ಐಚ್ಛಿಕ) / ಆರಂಭಿಕ ಬೆಲೆಗಿಂತ ಹೆಚ್ಚು. ಗ್ರಾಹಕರಿಗೆ ₹299–₹999 ಎಂದು ಕಾಣುತ್ತದೆ. |
| price.unit / hint | Per (optional) / What the price is for, e.g. kg, month, visit. Leave empty for a single price. | ಪ್ರತಿ (ಐಚ್ಛಿಕ) / ಬೆಲೆ ಯಾವುದಕ್ಕೆ, ಇಂಗ್ಲಿಷ್‌ನಲ್ಲಿ, ಉದಾ: kg, month, visit. ಒಂದೇ ಬೆಲೆಯಾದರೆ ಖಾಲಿ ಬಿಡಿ. |
| price.unitKn / hint | Per, in Kannada (optional) / Shown on Kannada pages, e.g. ಕೆಜಿ, ತಿಂಗಳು | ಪ್ರತಿ, ಕನ್ನಡದಲ್ಲಿ (ಐಚ್ಛಿಕ) / ಕನ್ನಡ ಪುಟಗಳಲ್ಲಿ ತೋರಿಸಲಾಗುತ್ತದೆ, ಉದಾ: ಕೆಜಿ, ತಿಂಗಳು |
| price.minHours / hint | Minimum hours (optional) / 1 to 24 | ಕನಿಷ್ಠ ಗಂಟೆಗಳು (ಐಚ್ಛಿಕ) / 1 ರಿಂದ 24 |
| price.mrp / hint | MRP (₹, optional) / The price printed on the pack; not below your price | ಎಂಆರ್‌ಪಿ (₹, ಐಚ್ಛಿಕ) / ಪೊಟ್ಟಣದ ಮೇಲೆ ಮುದ್ರಿಸಿದ ಬೆಲೆ; ನಿಮ್ಮ ಬೆಲೆಗಿಂತ ಕಡಿಮೆ ಇರಬಾರದು |
| price.preview | Customers will see: {price} | ಗ್ರಾಹಕರಿಗೆ ಹೀಗೆ ಕಾಣುತ್ತದೆ: {price} |
| price.confirms | Saving confirms this price as correct today. | ಉಳಿಸುವುದರಿಂದ ಈ ಬೆಲೆ ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ. |
| stock.legend / .status | Stock / Stock now (options: `wp.catalog.stock.*`, "Choose stock") | ಸ್ಟಾಕ್ / ಈಗಿನ ಸ್ಟಾಕ್ |
| stock.hint | Needed to publish. Saving confirms it as correct today. | ಪ್ರಕಟಿಸಲು ಇದು ಬೇಕು. ಉಳಿಸುವುದರಿಂದ ಇದು ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ. |
| stock.quantity / hint | How many (optional) / 0 to 10,00,000. Customers never see the number; the people who manage this branch's products do. | ಎಷ್ಟು ಇವೆ (ಐಚ್ಛಿಕ) / 0 ರಿಂದ 10,00,000. ಗ್ರಾಹಕರಿಗೆ ಈ ಸಂಖ್ಯೆ ಎಂದೂ ಕಾಣುವುದಿಲ್ಲ; ಈ ಶಾಖೆಯ ಉತ್ಪನ್ನಗಳನ್ನು ನಿರ್ವಹಿಸುವವರಿಗೆ ಕಾಣುತ್ತದೆ. |
| stock.notTracked | This category doesn't ask for stock. | ಈ ವರ್ಗದಲ್ಲಿ ಸ್ಟಾಕ್ ಕೇಳುವುದಿಲ್ಲ. |
| batches.legend / .info | Class batches (optional) / Information only – customers can't book. | ತರಗತಿ ಬ್ಯಾಚ್‌ಗಳು (ಐಚ್ಛಿಕ) / ಮಾಹಿತಿಗಾಗಿ ಮಾತ್ರ – ಗ್ರಾಹಕರು ಬುಕ್ ಮಾಡಲು ಆಗುವುದಿಲ್ಲ. |
| batch.legend / .add / .remove / .removed | Batch {n} / Add a batch / Remove batch {n} / Batch {n} removed. | ಬ್ಯಾಚ್ {n} / ಬ್ಯಾಚ್ ಸೇರಿಸಿ / ಬ್ಯಾಚ್ {n} ತೆಗೆದುಹಾಕಿ / ಬ್ಯಾಚ್ {n} ತೆಗೆದುಹಾಕಲಾಗಿದೆ. |
| batches.full | You've added {max} batches, the most allowed. | ನೀವು {max} ಬ್ಯಾಚ್‌ಗಳನ್ನು ಸೇರಿಸಿದ್ದೀರಿ, ಇದೇ ಗರಿಷ್ಠ. |
| batch.days | Days (MON–SUN by `hours-text.ts` Intl: Monday … Sunday) | ದಿನಗಳು (ಸೋಮವಾರ, ಮಂಗಳವಾರ, ಬುಧವಾರ, ಗುರುವಾರ, ಶುಕ್ರವಾರ, ಶನಿವಾರ, ಭಾನುವಾರ) |
| batch.start / .end | Starts at / Ends at | ಆರಂಭ ಸಮಯ / ಮುಕ್ತಾಯ ಸಮಯ |
| batch.ageGroup | Age group (optional) | ವಯೋಮಾನ (ಐಚ್ಛಿಕ) |
| age.UNDER_5 / AGE_5_TO_12 / AGE_13_TO_17 / ADULTS / ALL_AGES (= 0065) | Under 5 / 5 to 12 years / 13 to 17 years / Adults / All ages | 5 ವರ್ಷದೊಳಗೆ / 5 ರಿಂದ 12 ವರ್ಷ / 13 ರಿಂದ 17 ವರ್ಷ / ವಯಸ್ಕರು / ಎಲ್ಲಾ ವಯಸ್ಸಿನವರು |
| batch.level | Level (optional) | ಹಂತ (ಐಚ್ಛಿಕ) |
| level.BEGINNER / INTERMEDIATE / ADVANCED / ALL_LEVELS (= 0065) | Beginner / Intermediate / Advanced / All levels | ಆರಂಭಿಕ / ಮಧ್ಯಮ / ಮುಂದುವರಿದ / ಎಲ್ಲಾ ಹಂತಗಳು |
| batch.note / hint | Note (optional) / Up to 100 characters, e.g. Bring your own mat | ಟಿಪ್ಪಣಿ (ಐಚ್ಛಿಕ) / 100 ಅಕ್ಷರಗಳವರೆಗೆ, ಉದಾ: ನಿಮ್ಮ ಮ್ಯಾಟ್ ತನ್ನಿ |
| attrs.legend | Details | ವಿವರಗಳು |
| attrs.identity / hint | What makes it this product (service: this service) / The name, brand, model and these details decide which product it is. | ಇದು ಯಾವ ಉತ್ಪನ್ನ ಎಂದು ತಿಳಿಸುವ ವಿವರಗಳು (ಸೇವೆ: ಯಾವ ಸೇವೆ) / ಹೆಸರು, ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ಈ ವಿವರಗಳು ಇದು ಯಾವ ಉತ್ಪನ್ನ ಎಂದು ನಿರ್ಧರಿಸುತ್ತವೆ. |
| field.required / .optional | Required / (optional) | ಅಗತ್ಯ / (ಐಚ್ಛಿಕ) |
| attr.yes / .no / .notSaid | Yes / No / Not said | ಹೌದು / ಇಲ್ಲ / ಹೇಳಿಲ್ಲ |
| attr.choose | Choose | ಆರಿಸಿ |
| attr.withUnit | {label} ({unit}) | {label} ({unit}) |
| attr.numberHint / .textHint | Up to two decimals / Up to 100 characters | ಎರಡು ದಶಮಾಂಶಗಳವರೆಗೆ / 100 ಅಕ್ಷರಗಳವರೆಗೆ |
| name / hint | Name / As customers would search for it, e.g. Usha ceiling fan 1200 mm | ಹೆಸರು / ಗ್ರಾಹಕರು ಹುಡುಕುವಂತೆ, ಉದಾ: Usha ಸೀಲಿಂಗ್ ಫ್ಯಾನ್ 1200 mm |
| nameKn / hint | Name in Kannada (optional) / Shown on Kannada pages | ಕನ್ನಡದಲ್ಲಿ ಹೆಸರು (ಐಚ್ಛಿಕ) / ಕನ್ನಡ ಪುಟಗಳಲ್ಲಿ ತೋರಿಸಲಾಗುತ್ತದೆ |
| brand / model | Brand (optional) / Model (optional) | ಬ್ರ್ಯಾಂಡ್ (ಐಚ್ಛಿಕ) / ಮಾಡೆಲ್ (ಐಚ್ಛಿಕ) |
| description / descriptionKn | Description (optional) / Description in Kannada (optional) | ವಿವರಣೆ (ಐಚ್ಛಿಕ) / ಕನ್ನಡದಲ್ಲಿ ವಿವರಣೆ (ಐಚ್ಛಿಕ) |
| counter | {count} of {max} characters | {max} ರಲ್ಲಿ {count} ಅಕ್ಷರ |
| sku / hint | SKU – your own code (optional) / English letters, digits and . _ / - only. Customers never see this; the people who manage this branch's products do. | SKU – ನಿಮ್ಮದೇ ಕೋಡ್ (ಐಚ್ಛಿಕ) / ಇಂಗ್ಲಿಷ್ ಅಕ್ಷರ, ಅಂಕಿ ಮತ್ತು . _ / - ಮಾತ್ರ. ಗ್ರಾಹಕರಿಗೆ ಇದು ಎಂದೂ ಕಾಣುವುದಿಲ್ಲ; ಈ ಶಾಖೆಯ ಉತ್ಪನ್ನಗಳನ್ನು ನಿರ್ವಹಿಸುವವರಿಗೆ ಕಾಣುತ್ತದೆ. |
| gtin / hint (if kept) | Barcode number (optional) / The 8 to 14 digits under the barcode | ಬಾರ್‌ಕೋಡ್ ಸಂಖ್ಯೆ (ಐಚ್ಛಿಕ) / ಬಾರ್‌ಕೋಡ್ ಕೆಳಗಿನ 8 ರಿಂದ 14 ಅಂಕಿಗಳು |
| validUntil / hint | Valid until (optional) / Up to one year from today. After this day customers don't see it. Leave empty for no end date. | ಈ ದಿನಾಂಕದವರೆಗೆ ಮಾನ್ಯ (ಐಚ್ಛಿಕ) / ಇಂದಿನಿಂದ ಒಂದು ವರ್ಷದವರೆಗೆ. ಈ ದಿನದ ನಂತರ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. ಕೊನೆಯ ದಿನಾಂಕ ಬೇಡವಾದರೆ ಖಾಲಿ ಬಿಡಿ. |
| hint.noContacts | No phone numbers, emails or links. | ಫೋನ್ ಸಂಖ್ಯೆ, ಇಮೇಲ್ ಅಥವಾ ಲಿಂಕ್ ಬೇಡ. |
| hint.noContactsDescription | No phone numbers, emails or links, including chat or call links. | ಫೋನ್ ಸಂಖ್ಯೆ, ಇಮೇಲ್ ಅಥವಾ ಲಿಂಕ್ ಬೇಡ – ಚಾಟ್ ಅಥವಾ ಕರೆ ಲಿಂಕ್‌ಗಳೂ ಬೇಡ. |
| hint.homeAddress (S-79) | Don't type your home address: customers see this. | ನಿಮ್ಮ ಮನೆಯ ವಿಳಾಸ ಬರೆಯಬೇಡಿ: ಇದು ಗ್ರಾಹಕರಿಗೆ ಕಾಣುತ್ತದೆ. |
| save / .saveAndPublish / .cancel | Save as draft / Save and publish / Cancel | ಕರಡಾಗಿ ಉಳಿಸಿ / ಉಳಿಸಿ ಮತ್ತು ಪ್ರಕಟಿಸಿ / ರದ್ದುಮಾಡಿ |
| save.draftHint | A draft isn't shown to customers. | ಕರಡು ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. |
| save.ownerOnly | Only the business owner can publish. Save it as a draft and ask them to publish it. | ವ್ಯಾಪಾರದ ಮಾಲೀಕರು ಮಾತ್ರ ಪ್ರಕಟಿಸಬಹುದು. ಕರಡಾಗಿ ಉಳಿಸಿ, ಪ್ರಕಟಿಸಲು ಅವರಿಗೆ ಹೇಳಿ. |
| summary.title | {count, plural, one {Fix 1 thing before saving:} other {Fix # things before saving:}} | ಉಳಿಸುವ ಮೊದಲು {count} ವಿಷಯ ಸರಿಪಡಿಸಿ: |
| summary.entry | {field}: {problem} | {field}: {problem} |
| summary.notSaved | Nothing was saved. It can't be published yet: | ಏನನ್ನೂ ಉಳಿಸಲಾಗಿಲ್ಲ. ಇದನ್ನು ಇನ್ನೂ ಪ್ರಕಟಿಸಲು ಆಗುವುದಿಲ್ಲ: |
| summary.saveDraftInstead | Save as draft instead | ಬದಲಿಗೆ ಕರಡಾಗಿ ಉಳಿಸಿ |
| unknown.title | We couldn't tell whether this was saved. | ಇದು ಉಳಿಯಿತೇ ಎಂದು ತಿಳಿಯಲಾಗಲಿಲ್ಲ. |
| unknown.body | Try again sends exactly the same again and won't make a second copy. Discard leaves this page; your list will show it if it was saved. | “ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ” ಇದನ್ನೇ ಮತ್ತೆ ಕಳುಹಿಸುತ್ತದೆ, ಎರಡನೇ ಪ್ರತಿ ಮಾಡುವುದಿಲ್ಲ. “ಬಿಟ್ಟುಬಿಡಿ” ಈ ಪುಟದಿಂದ ಹೊರಹೋಗುತ್ತದೆ; ಉಳಿದಿದ್ದರೆ ನಿಮ್ಮ ಪಟ್ಟಿಯಲ್ಲಿ ಕಾಣುತ್ತದೆ. |
| unknown.retry / .discard | Try again (`wp.common.retry`) / Discard | ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ / ಬಿಟ್ಟುಬಿಡಿ |
| leave.title / .body | Leave without saving? / What you typed here will be lost. | ಉಳಿಸದೆ ಹೊರಡಬೇಕೇ? / ಇಲ್ಲಿ ನೀವು ಬರೆದದ್ದು ಕಳೆದುಹೋಗುತ್ತದೆ. |
| leave.keep / .confirm | Keep editing / Leave | ತಿದ್ದುವುದನ್ನು ಮುಂದುವರಿಸಿ / ಹೊರಡಿ |
| saved | Saved {title}. | {title}: ಉಳಿಸಲಾಗಿದೆ. |
| saved.draft | Saved {title} as a draft – customers don't see it until it's published. | {title}: ಕರಡಾಗಿ ಉಳಿಸಲಾಗಿದೆ – ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. |
| saved.draftAskOwner | Saved {title} as a draft. The business owner can publish it. | {title}: ಕರಡಾಗಿ ಉಳಿಸಲಾಗಿದೆ. ವ್ಯಾಪಾರದ ಮಾಲೀಕರು ಇದನ್ನು ಪ್ರಕಟಿಸಬಹುದು. |
| saved.published | {title} is published. (`wp.catalog.done.publish`; plus `wp.catalog.notPublic` if the branch isn't public) | {title}: ಪ್ರಕಟಿಸಲಾಗಿದೆ. |
| addAnother | Add another in {category} | {category} ವರ್ಗದಲ್ಲಿ ಇನ್ನೊಂದು ಸೇರಿಸಿ |

Field codes (`wp.offer.err.<code>`, with `.<field>` variants where shown; the summary prefixes the field's label; no value is ever repeated, S-80):

| Code (field) | EN | KN draft |
|---|---|---|
| required | Fill this in. | ಇದನ್ನು ತುಂಬಿಸಿ. |
| required.priceType | Choose how you charge. | ನೀವು ಹೇಗೆ ಬೆಲೆ ಹಾಕುತ್ತೀರಿ ಎಂದು ಆರಿಸಿ. |
| required.stockStatus | Choose the stock. | ಸ್ಟಾಕ್ ಆರಿಸಿ. |
| required.priceUnit (Kannada unit alone) | Add the unit in English too. | ಘಟಕವನ್ನು ಇಂಗ್ಲಿಷ್‌ನಲ್ಲೂ ಬರೆಯಿರಿ. |
| required.days | Choose at least one day. | ಕನಿಷ್ಠ ಒಂದು ದಿನ ಆರಿಸಿ. |
| required.attribute | Fill in {label}. | {label} ತುಂಬಿಸಿ. |
| invalid | This doesn't look right. Check it and try again. | ಇದು ಸರಿಯಿದ್ದಂತೆ ಕಾಣುತ್ತಿಲ್ಲ. ನೋಡಿ, ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| invalid.amount | Use digits with up to two decimals, e.g. 1499.50. | ಎರಡು ದಶಮಾಂಶಗಳವರೆಗಿನ ಅಂಕಿಗಳನ್ನು ಬಳಸಿ, ಉದಾ: 1499.50. |
| invalid.unit | Use letters, digits, spaces and . / - only, and not only digits. | ಅಕ್ಷರ, ಅಂಕಿ, ಸ್ಥಳ ಮತ್ತು . / - ಮಾತ್ರ ಬಳಸಿ; ಅಂಕಿಗಳು ಮಾತ್ರ ಇರಬಾರದು. |
| invalid.sku | Use English letters, digits and . _ / - only, with no spaces. | ಇಂಗ್ಲಿಷ್ ಅಕ್ಷರ, ಅಂಕಿ ಮತ್ತು . _ / - ಮಾತ್ರ ಬಳಸಿ; ಸ್ಥಳ ಬೇಡ. |
| invalid.gtin | Use the 8 to 14 digits under the barcode. | ಬಾರ್‌ಕೋಡ್ ಕೆಳಗಿನ 8 ರಿಂದ 14 ಅಂಕಿಗಳನ್ನು ಬಳಸಿ. |
| invalid.text (controls) | Remove the hidden or special characters (they often come from copy and paste). | ಅಡಗಿರುವ ಅಥವಾ ವಿಶೇಷ ಅಕ್ಷರಗಳನ್ನು ತೆಗೆಯಿರಿ (ಹೆಚ್ಚಾಗಿ ಕಾಪಿ-ಪೇಸ್ಟ್‌ನಿಂದ ಬರುತ್ತವೆ). |
| invalid.batchTime | Choose a time. | ಸಮಯ ಆರಿಸಿ. |
| invalid.batchEnd | End after the start time, on the same day. | ಆರಂಭ ಸಮಯದ ನಂತರ, ಅದೇ ದಿನ ಮುಗಿಯಬೇಕು. |
| invalid.number | Use a number with up to two decimals. | ಎರಡು ದಶಮಾಂಶಗಳವರೆಗಿನ ಸಂಖ್ಯೆ ಬಳಸಿ. |
| too_short | Use at least {min} characters. | ಕನಿಷ್ಠ {min} ಅಕ್ಷರ ಬಳಸಿ. |
| too_long | Use at most {max} characters. | ಗರಿಷ್ಠ {max} ಅಕ್ಷರ ಬಳಸಿ. |
| too_many.batches / .attributes | At most {max} batches. / Too many details – at most {max}. | ಗರಿಷ್ಠ {max} ಬ್ಯಾಚ್‌ಗಳು. / ವಿವರಗಳು ಹೆಚ್ಚಾಗಿವೆ – ಗರಿಷ್ಠ {max}. |
| out_of_range.amount | Enter more than ₹0 and at most ₹1,00,00,000. | ₹0 ಗಿಂತ ಹೆಚ್ಚು ಮತ್ತು ₹1,00,00,000 ವರೆಗೆ ಹಾಕಿ. |
| out_of_range.minHours | Enter 1 to 24 hours. | 1 ರಿಂದ 24 ಗಂಟೆ ಹಾಕಿ. |
| out_of_range.quantity | Enter 0 to 10,00,000. | 0 ರಿಂದ 10,00,000 ಹಾಕಿ. |
| out_of_range.validUntil | Choose a date from today to {date}. | ಇಂದಿನಿಂದ {date} ವರೆಗಿನ ದಿನಾಂಕ ಆರಿಸಿ. |
| link_not_allowed | Remove the link – links aren't allowed here. | ಲಿಂಕ್ ತೆಗೆಯಿರಿ – ಇಲ್ಲಿ ಲಿಂಕ್ ಬಳಸುವಂತಿಲ್ಲ. |
| contact_details_not_allowed | Remove the phone number or email – contact details aren't allowed here. | ಫೋನ್ ಸಂಖ್ಯೆ ಅಥವಾ ಇಮೇಲ್ ತೆಗೆಯಿರಿ – ಇಲ್ಲಿ ಸಂಪರ್ಕ ವಿವರ ಬಳಸುವಂತಿಲ್ಲ. |
| read_only | This can't be changed here. | ಇದನ್ನು ಇಲ್ಲಿ ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. |
| only_one / identity_attribute / not_identity_attribute | Something on this page is out of date. Reload the page and try again. | ಈ ಪುಟದಲ್ಲಿ ಏನೋ ಹಳೆಯದಾಗಿದೆ. ಪುಟವನ್ನು ಮತ್ತೆ ತೆರೆದು ಪ್ರಯತ್ನಿಸಿ. |
| unknown_attribute | This category no longer has this detail. Reload the page and try again. | ಈ ವರ್ಗದಲ್ಲಿ ಈ ವಿವರ ಇನ್ನು ಇಲ್ಲ. ಪುಟವನ್ನು ಮತ್ತೆ ತೆರೆದು ಪ್ರಯತ್ನಿಸಿ. |
| kind_not_allowed | This category doesn't take this kind any more. Reload the page and choose again. | ಈ ವರ್ಗ ಇನ್ನು ಈ ಬಗೆಯನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. ಪುಟವನ್ನು ಮತ್ತೆ ತೆರೆದು ಮತ್ತೆ ಆರಿಸಿ. |
| stock_not_tracked | This category doesn't ask for stock. Clear the stock and try again. | ಈ ವರ್ಗದಲ್ಲಿ ಸ್ಟಾಕ್ ಕೇಳುವುದಿಲ್ಲ. ಸ್ಟಾಕ್ ತೆರವುಗೊಳಿಸಿ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| stock_not_applicable_to_service | A service has no stock. | ಸೇವೆಗೆ ಸ್ಟಾಕ್ ಇರುವುದಿಲ್ಲ. |
| batches_not_allowed | This category doesn't take class batches. | ಈ ವರ್ಗ ತರಗತಿ ಬ್ಯಾಚ್‌ಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. |
| required_for_price_type | Enter the price. | ಬೆಲೆ ಹಾಕಿ. |
| range_requires_starting_at | “Up to” goes only with a starting price. | “ಇಲ್ಲಿಯವರೆಗೆ” ಆರಂಭಿಕ ಬೆಲೆಯೊಂದಿಗೆ ಮಾತ್ರ. |
| range_not_above_amount | Make “up to” more than the starting price. | “ಇಲ್ಲಿಯವರೆಗೆ” ಆರಂಭಿಕ ಬೆಲೆಗಿಂತ ಹೆಚ್ಚಿರಲಿ. |
| unit_not_allowed | No unit with this kind of price: per hour is always per hour, and Price on enquiry has none. | ಈ ರೀತಿಯ ಬೆಲೆಗೆ ಘಟಕ ಬೇಡ: ಗಂಟೆಗೆ ಬೆಲೆ ಯಾವಾಗಲೂ ಗಂಟೆಗೆ, “ಬೆಲೆಗೆ ವಿಚಾರಿಸಿ” ಗೆ ಘಟಕವಿಲ್ಲ. |
| min_hours_hourly_only | Minimum hours go only with a per-hour price. | ಕನಿಷ್ಠ ಗಂಟೆಗಳು ಗಂಟೆಗೆ ಬೆಲೆಯೊಂದಿಗೆ ಮಾತ್ರ. |
| mrp_products_only | An MRP is only for products. | ಎಂಆರ್‌ಪಿ ಉತ್ಪನ್ನಗಳಿಗೆ ಮಾತ್ರ. |
| mrp_below_amount | The MRP can't be below your price. | ಎಂಆರ್‌ಪಿ ನಿಮ್ಮ ಬೆಲೆಗಿಂತ ಕಡಿಮೆ ಇರಬಾರದು. |
| price_forbidden_for_quote | Price on enquiry shows no amount – clear it. | “ಬೆಲೆಗೆ ವಿಚಾರಿಸಿ” ಯಲ್ಲಿ ಮೊತ್ತ ಇರುವುದಿಲ್ಲ – ಅದನ್ನು ತೆರವುಗೊಳಿಸಿ. |
| not_available | This isn't available yet. | ಇದು ಇನ್ನೂ ಲಭ್ಯವಿಲ್ಲ. |
| conflict.sku | Another product or service at this branch has this SKU. | ಈ ಶಾಖೆಯ ಇನ್ನೊಂದು ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗೆ ಈ SKU ಇದೆ. |
| conflict.catalogItemId | This branch already lists this, with the same name, brand, model and details. Change one of them, or find it in your list. | ಈ ಶಾಖೆಯಲ್ಲಿ ಇದು ಈಗಾಗಲೇ ಇದೆ – ಅದೇ ಹೆಸರು, ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ವಿವರಗಳೊಂದಿಗೆ. ಇವುಗಳಲ್ಲಿ ಒಂದನ್ನು ಬದಲಿಸಿ, ಅಥವಾ ನಿಮ್ಮ ಪಟ್ಟಿಯಲ್ಲಿ ಹುಡುಕಿ. |
| duplicate (copy only) | This is listed twice. | ಇದು ಎರಡು ಬಾರಿ ಬಂದಿದೆ. |
| fallback | This couldn't be saved. Check it and try again. | ಇದನ್ನು ಉಳಿಸಲು ಆಗಲಿಲ್ಲ. ನೋಡಿ, ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| 422 price_type_not_allowed | This category doesn't take this kind of price. Choose another. | ಈ ವರ್ಗ ಈ ರೀತಿಯ ಬೆಲೆಯನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. ಬೇರೆಯದನ್ನು ಆರಿಸಿ. |
| 422 category_directory_only / category_restricted | = category.directoryOnly / category.restricted | (as above) |
| 422 category_not_available | This category doesn't take products or services now. Choose another. | ಈ ವರ್ಗ ಈಗ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. ಬೇರೆಯದನ್ನು ಆರಿಸಿ. |
| 422 offer_limit_reached | This branch has {limit} products and services, the most it can have. To add more, delete ones you no longer offer. | ಈ ಶಾಖೆಯಲ್ಲಿ {limit} ಉತ್ಪನ್ನ ಮತ್ತು ಸೇವೆಗಳಿವೆ, ಇದೇ ಗರಿಷ್ಠ. ಇನ್ನಷ್ಟು ಸೇರಿಸಲು, ಈಗ ನೀಡದವುಗಳನ್ನು ಅಳಿಸಿ. |
| 422 item_limit_reached | Your business has added {limit} products and services of its own, the most it can have. Contact support if you need more. | ನಿಮ್ಮ ವ್ಯಾಪಾರ ತನ್ನದೇ ಆದ {limit} ಉತ್ಪನ್ನ ಮತ್ತು ಸೇವೆಗಳನ್ನು ಸೇರಿಸಿದೆ, ಇದೇ ಗರಿಷ್ಠ. ಇನ್ನಷ್ಟು ಬೇಕಿದ್ದರೆ ಬೆಂಬಲವನ್ನು ಸಂಪರ್ಕಿಸಿ. |
| 413 | This is too long to save. Shorten the descriptions and try again. | ಉಳಿಸಲು ಇದು ತುಂಬಾ ದೊಡ್ಡದಾಗಿದೆ. ವಿವರಣೆಗಳನ್ನು ಚಿಕ್ಕದಾಗಿಸಿ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |

The `business_unmanaged`, offline, 429 and publish-check messages already exist: `wp.catalog.refused.unmanaged`, `wp.common.offline`, `wp.common.tryAgainIn` and `wp.catalog.check.*`.

Checks before the copy goes in:
- **Codes against `CatalogErrors.cs`.** Every code on your list is there. `conflict` is `ErrorCodes.Conflict`, not a `FieldCodes` constant. `duplicate` comes only from the copy endpoint (API-50.11), not the editor. `FieldCodes` also holds `same_branch`, `source_suspended`, `source_removed`, `item_not_available` and `already_offered`, which the editor never meets.
- **Offer limit copy.** It says "delete ones you no longer offer". Confirm that deleting an offer really frees a place under the branch's limit.
- **Item limit copy.** It deliberately doesn't say that deleting frees a place under the business's limit.

No files were edited.

### 41.10 The plan after the reviews (binding for e2 and e3; overrides §41.1–§41.6 where they differ)

The three reviews answered APPROVE WITH CHANGES; every MAJOR, MINOR and LOW is taken. Answers: two PRs (e2 create,
e3 edit, e3 straight after e2: until e3 a typo is fixed only by delete and recreate); no page limit on categories
(ST-060 Q6, PROV-07 is about the business's own); the notice through the shell context, with S-92's rules; **no GTIN
in R0** (nothing reads it, and an existing item drops it; back with ST-202); "valid until" to today + 364, in IST.

**Who may do what (D-E2-1, and two e1 bugs).** Read from the API's code, not from §38.8's D-E6, which was wrong
twice: `OfferAccess.cs:67` lets a draft creator create, edit and confirm on an unmanaged business, and
`PublishChecks.cs:40` refuses publishing to the draft creator only (ST-060 S-2), so a BRANCH_MANAGER and a
CATALOG_EDITOR publish too. So:
- `canCreate` = a catalog role and (verified and managed, or DRAFT_CREATOR); the same for confirm. A draft creator
  gets "Save as draft" only, with a sentence saying drafts are published once the business's ownership is verified.
- `canPublish` = any catalog role but DRAFT_CREATOR, on a verified and managed business.
- e1's list gets both fixes in e2's PR, each with its regression test first: BUG-020 (branch managers and catalog
  editors read "Only the business owner can publish") and BUG-021 (a draft creator is offered no "Still correct"
  and no stock save).

**The picker (D-E2-2, E2-UX1).** "Your business's categories" first, then "Other categories" (a search). A row with
children opens them (API-20.6 `?parentId=`, "See categories in {category}", "Back to {category}"); a row is a leaf
when that read is empty, so each own category is read that way once. Search rows show their cluster. The chosen
category shows its path from `ancestors` ("Category: Home › Electronics › Fans").

**The category read (S-90, S-95, D-E2-9).** `readCategoryDetail` is client-side and shape-checked, apart from
`lib/api.ts`'s server `getCategory` (revalidated, unchecked), whose type it doesn't reuse. Each attribute keeps
`key`, `dataType`, `label`, `unit`, `isRequired`, `isIdentity` and an ENUM's options, each a string or dropped;
labels, units and names are drawn as text, the unit apart from its box. Keys never become ids, selectors, fragments
or plain-object keys: inputs are id'd by index, values live in a `Map`, the body is built with
`Object.create(null)`, errors map by lookup, and the summary moves focus by script, not `#` links.

**Changing the category (D-E2-6, E2-UX2).** It clears what the new category doesn't take: the price type, the MRP,
stock, batches, the MIXED choice of kind and attributes it doesn't define, listed in one status line
("Changed to {category}. These no longer apply and were cleared: …"). Cleared values stay in state, so choosing the
old category again brings them back.

**The form (D-E2-3, D-E2-8, E2-UX4, E2-UX8 to E2-UX12).**
- Groups are fieldsets already in e2: Price, Stock, Class batches, Name and description, What makes it this
  product. "Saving confirms this price (and stock) as correct today", and a static "Customers will see: {price}"
  from `offerPriceText`.
- Every non-QUOTE type needs an amount above 0; quantity and minimum hours are whole numbers; a quantity without a
  status is the page's `required` on the status; an empty optional field is sent as `null`, never `""`.
- Stock is marked "Needed to publish" and the page checks it before "Save and publish" (`stock_missing`). Its
  options are `wp.catalog.stock.*`'s (ON_ORDER "More stock on the way", DEC-065).
- Lengths are counted as the API counts them (NFKC, trimmed, UTF-16 units); no `maxLength` on texts; a "{count} of
  {max} characters" counter on the name and the descriptions, announced only past 90 %. Inputs get `dir="auto"`.
- Explain the fields a provider expects but won't find (QUOTE, HOURLY, untracked stock, a Kannada unit alone).
- Batches as E2-UX11 says (a fieldset per batch, day names from Intl, focus after add and remove, the age and level
  words equal to 0065's labels, pinned by a test).
- Checks run on Save, then on change for a field already refused; the summary heading counts the problems;
  required fields say "Required"; `₹` is `aria-hidden` and the label says "(₹)".
- The page's text check refuses C0, C1 and the bidi controls in single-line fields; the rest is the API's
  (`VisibleText`), and an `invalid` on any text field reads "Remove the hidden or special characters", never the
  contact copy (S-96, S-74). Descriptions' hint names chat and call links.
- "Today" and the date bounds are taken in Asia/Kolkata, and the chosen date is shown in words.

**Saving (D-E2-4, D-E2-5, S-94, E2-UX3, E2-UX13, E2-UX15).**
- The body is built once on Save, deep-frozen and kept with its key; the lock covers the picker and the choice
  between the two buttons; "Discard" drops both.
- Definite answers drop the key: 2xx (a replay counts as success), every 4xx, 401, `idempotency_key_reused` (a
  refusal, never saved). No answer (offline, 5xx, 429, `idempotency_in_progress`) keeps it; "Try again" waits for a
  429's `Retry-After`. While locked, focus goes to the notice, which says Try again won't make a second copy.
- A Try again answered 409 `catalogItemId` most likely means the first attempt landed: say so and offer the list.
  A 409 names what makes two items the same (name, brand, model, details), with no link.
- `price_type_not_allowed` (top level, no `errors[]`) links to the price type; a `category_*` at save reads the
  category again; `offer_limit_reached` and `item_limit_reached` have their own entries; the summary never promises
  that fixing these saves it (field rules and category rules are two rounds).
- A refused "Save and publish" says "Nothing was saved" and offers "Save as draft instead" beside the checks.
- "Saved {title}" says draft or published; a draft never reads as if customers can see it.

**The notice and the way back (D-E2-7, S-91 to S-93, E2-UX6, E2-UX7).** The shell's context holds one entry:
the person's id, the business, the branch, the title, draft or published, and the category for "Add another". It
is set only while the editor is mounted for the same person and the answer's `branchId` and `businessId` are the
route's (else the route's list, no notice). Only that branch's list, for that person, reads it, once, and reading
clears it; another person or a sign-out clears it. It holds no key, body, SKU or quantity. `/new` reads nothing
from its query; the way back is rebuilt from the list's allowlist parser, never `location.search`. The context also
carries "unsaved", so the shell's own menu links ask through the same `ConfirmSheet` (Back isn't guarded; a
language switch reads the category again and keeps every typed value). Every provider or Taxonomy text in a
sentence or a title goes through S-87's isolation (`Titled`, `isolated`).

**The list (E2-UX14).** `wp.catalog.empty` becomes "No products or services here yet." with "Add your first
product or service"; "Add a product or service" above a list with rows, for those who may create.

**Codes (E2-UX5, S-80).** The codes test reads `FieldCodes`, `ErrorCodes.Conflict` and `CatalogErrors`' 422
constants from the C# sources; the copy-only codes (`same_branch`, `source_*`, `item_not_available`,
`already_offered`, `duplicate`) are mapped to the fallback on purpose. §41.9's tables are the copy (KN DEC-031
drafts). Before the offer-limit copy says "delete ones you no longer offer", a test shows a delete frees a place.

**The e2e (S-82, S-96).** Beyond §41.6: no request to 40.7 or the schedule from `/new`, for an owner and for a
catalog editor; `no-store` on 50.4's answer; a lost create, then Try again with the same key twice; the title in
the notice and the category search text in no URL, `history.state` or storage.

**Follow-ups:** ST-086, a flag when an enum label falls back to English (E2-UX16); ST-081, admin-edited labels take
S-83's rule (S-95).

## 42. Slice e2 as built (web: adding a product or service, 2026-12-22)

SCR-WP-10 at `/provider/b/{businessId}/branches/{branchId}/catalog/new`, as §41.10 binds it, except where item 11
says.

1. **The gate (D-E2-1, S-77, S-93).** `OfferEditorPage` reads API-40.6b's list and takes API-40.4's business from
   the shell, as the catalog does; it reads nothing from its query and never API-40.7 or the schedule (the e2e
   checks every request). `catalogRightsOf` is e1's, corrected (BUG-020, BUG-021): `canWrite` is a catalog role on
   a verified and managed business, or the draft creator; `canPublish` is any catalog role but the draft creator.
   Who can't add reads why (no role, not verified, not managed) with the way back. The draft creator gets "Save as
   draft" only, with "Drafts can be published once your business's ownership is verified."
2. **The picker (`LeafPicker`, D-E2-2, E2-UX1).** "Your business's categories" (`readOwnCategories`: each own id
   read once for its name and once for its children), then "Other categories", a search run by its button or
   Enter, never by typing. A row with children opens them, with focus on the opened heading and "Back to
   {category}"; search rows show their cluster. The chosen category shows its path ("Category: Home appliances ›
   Fans") and a separate "Change category".
3. **The category read (`lib/offer-category.ts`, S-90, S-95).** `GET /v1/categories/{id}` in the browser, without
   the session, shape-checked field by field; an attribute of another shape is skipped and counted ("{n} details of
   this category can't be filled in here yet"). Keys never become ids: inputs are `offer-attribute-{index}`, values live in a `Map`, the
   body is built with `Object.create(null)`, errors map by lookup, and the summary moves focus by script. The
   category is read again in another language, kept on screen while that read is on its way, and dropped if it
   fails; an answer for a category no longer chosen is dropped.
4. **Changing the category (`editor-state.ts`, D-E2-6, E2-UX2).** As §41.10 says: one status line names what was
   cleared, and the draft as it was is kept per category, so going back brings it back.
5. **The form (`OfferForm` and its groups).** Fieldsets for the kind (MIXED only), price, stock, class batches, the
   details (identity first), name and description, and "More" (SKU, valid until). A category that takes no offer
   (directory-only, restricted, or no price type for the kind) says why and draws no field. Counters on the name
   and the descriptions, announced only past 90 %. "Customers will see" previews the price with the customer's
   `offerPriceText`, in Kannada with the Kannada unit. A service-area branch's descriptions warn against a home
   address. Batches: a fieldset each, day names from Intl, focus to a new batch's days and to "Add a batch" after
   a removal, which the status line says; at 10 (the API's `MaxBatchesPerOffer`) "Add" gives way to a sentence.
   The age and level words equal 0065's labels in both languages (`offer-batches.test.ts` reads the migration).
6. **Saving (`useOfferEditor`, `useCreateOffer`, `editor-answers.ts`).** The page's checks run on Save; after that,
   only the fields that Save refused are checked again as they change, until the next Save. A missing category reads
   "Choose a category." The body is built once and frozen, sent with a new key, and held with it until a definite
   answer; while held the form is locked and focus is on the notice, whose Try again sends the same key and body
   (waiting out a 429's `Retry-After`). The held attempt keeps the category it was built for, so Try again still
   sends it if a language switch reads the category again and that read fails. Every refusal of §41.10 is mapped,
   with its field when it has one; the summary says each field's first problem once.
7. **The notice and the way back (`offer-notice.tsx`, `CatalogAdd.tsx`, S-91 to S-93, E2-UX6, E2-UX7).** The shell
   holds one entry for its person (cleared when another person signs in, not on its first mount, so what a page
   leaves while the shell mounts is kept). The editor leaves it only when the answer's branch and business are the
   route's; the branch's list reads it once, which clears it, and shows "Saved {title} …" with "Add another in
   {category}", which leaves the category in the same store and opens `/new`. The shell's menu links, Cancel and
   `beforeunload` ask before leaving what was typed. Back and the browser's own navigation are not guarded, an
   accepted gap (E2-UX6): only `beforeunload` covers a tab being closed or reloaded. The start category is peeked at once
   in a `useState` initialiser and taken in a mount effect, only if it is still the entry read
   (`useStartCategory`), so the editor mounts once and in that category, and the render stays pure (architect
   hooks on 570b2329, 16c9a8db and b2543708).
8. **A language switch keeps what was typed (E2-UX6).** The shared `useBusinessBranches` starts again for another
   language, and its loading state unmounted the form; the editor holds the last list until the next language's
   comes (`useHeldBranches`). Found by the page test written for E2-UX6.
9. **The list (E2-UX14).** "Add a product or service" above a list with rows and "Add your first product or service"
   under the empty text, for those who may create.
10. **Codes (E2-UX5, S-80).** `offer-codes.test.ts` reads `CatalogErrors.cs` and `Errors.cs`; every code the API
    sends has its words or falls back on purpose.
11. **Decided in the build:**
    - the offer and item limit copy names no number: the API sends none, and `Catalog:MaxOffersPerBranch` is config.
      Before it says "delete ones you no longer offer", `OfferLimitTests` shows that a removed offer frees a place;
    - the way back is the catalog's plain path, so no list filter comes back from the editor (nothing is read from
      a URL to rebuild one);
    - "Choose a category." is a new key (`wp.offer.err.required.category`), for the UX review;
    - the Kannada of every new key is a DEC-031 draft.
12. **Tests.** Unit: `offer-errors`, `offer-codes`, `offer-checks`, `offer-rules`, `offer-dates`, `offer-batches`,
    `own-categories`, `editor-state`, `editor-answers`, `useCreateOffer`, `useOfferEditor`, `offer-notice`,
    `offer-category`, `LeafPicker`. Page tests through the route: `OfferEditorPage.test.tsx` (gate, rights, the
    draft creator), `.save.test.tsx` (every answer, the key, the notice), `.form.test.tsx` (what each category asks
    for, a change of category, price, details, batches) and `.fields.test.tsx` (every other field, a failed or late
    category read, "Add another", leaving); `CatalogPage.add.test.tsx` and `ProviderShell.guard.test.tsx`. The e2e
    `provider-offer-editor.spec.ts` at 360 px: an owner adds a product whose first two creates are lost; each Try again sends
    the same key and body; the title, the category search and the key are in no URL, `history.state`, storage or
    log; every request carrying the search is to `/v1/categories` and none carries the title; no request to 40.7
    or the schedule, for the owner and for a catalog editor. 50.4's `no-store` is proven by the API's
    `OfferApiTests.cs`, not here: the scripted API sets that header itself (S-101). `offer-labels.test.ts` covers
    the summary's field names. 100 % lines and branches; each guard broken and caught (the commits list them).
13. **After the reviews (2026-12-22).** The UX review (APPROVE WITH CHANGES: 4 MAJOR, 9 MINOR, 6 NIT) and the
    security code review (APPROVE WITH CHANGES: 3 LOW, 2 NIT; `Docs/security/reviews/ST-053.md` S-97 to S-101)
    were all taken in one commit:
    - each summary entry names its field, "{field}: {problem}" (`offer-labels.ts`; a batch's as "Batch {n},
      {field}"; a Taxonomy label isolated; a field the form doesn't label stays bare); the summary is a `group`;
    - the "Saved …" line, the picker's "none" and "Saving…" sit in status regions drawn empty first, so their words
      are announced; a second identical batch removal is a new node, so it is announced too;
    - focus stays in the picker: after Choose on the chosen line, after Change and "Back to all categories" on
      "Your business's categories" (the search when the business has none: the own list is read once for the
      picker's life, not again at each Change); a search row's cluster describes its button; the picker's
      headings are `h2` and its problem looks like every other;
    - a number's unit is in its label ("Sweep (mm)", both parts isolated); each radio and each day names its
      group's hint and problem; the label is in a `<bdi>` (S-100);
    - Save and Save and publish keep focus while saving (`aria-disabled`; a press is ignored); the shell's
      business switcher asks before leaving what was typed, as the menu does;
    - a required yes-or-no detail offers no "Not said", and a required choice says "Choose {label}.";
    - copy: the limits without a number, the Kannada "Per, in English", "Once published, customers see it until
      the end of {date}.", "Choose stock", and "{count} details" with the count passed;
    - the list's Add link is 48 px, and a filtered list that finds nothing still offers it;
    - the security fixes of S-97 to S-99, and the e2e checks of S-101.

## 43. Slice e3 plan: editing an offer on the web (2026-12-22, for review before code)

SCR-WP-10's edit half at `/provider/b/{businessId}/branches/{branchId}/catalog/{offerId}`, as §41.1 splits it from
e2. §41.10 binds e3 where it speaks of it. D-E1 to D-E4, D-E6, D-E8, D-E12, D-E14, E-UX7, E-UX11, AC-e9, AC-e11,
AC-e12 and S-81 bind as written. Web only: API-50.5 GET and PATCH, API-50.6 confirm and API-50.8 publish already
have clients in `lib/offers-api.ts` (e1). No backend change, no migration.

### 43.1 Reads and the gate (S-81, D-E7, D-E8)

1. The gate is e2's: API-40.6b's list for the route's business and API-40.4's business from the shell, never
   API-40.7 or the schedule (S-77). Nothing is read from the URL's query (S-93).
2. `readOffer(offerId)` (API-50.5 GET, shape-checked by `isProviderOffer`). A 404, or an offer whose `branchId` or
   `businessId` isn't the route's, reads "This product or service wasn't found" with the way back to the branch's
   catalog, and no field is drawn (S-81: an OWNER's sibling branch's offer, which the API serves, included).
3. The category: `readOfferCategory(offer.categoryId)`, e2's shape-checked read, again on a language switch, held
   while that read is on its way (e2's `useHeldBranches` lesson). The kind and the category are read-only on edit
   (D-E1): no picker, the category's path shown as text.
4. Read-only, with the reason and no Save (the values shown, the inputs disabled):
   - a SUSPENDED offer ("Suspended by itsNearby – it can't be changed"; the API refuses its edits);
   - a category gone, directory-only or restricted (D-E8: pause and delete stay on the list, not here);
   - a person whose rights don't include writing (`catalogRightsOf(...).canWrite` is false: no catalog role, or an
     unmanaged business for a role other than the draft creator, D-E6).
   The read-only form is the same form with `isLocked`, so it draws the same labels and stamps.

### 43.2 The draft and its base (D-E1, D-E2, S-90)

5. `draftOf(offer, category)` builds the e2 `OfferDraft` from the read: amounts as two-decimal strings, `null` as
   `""`, `validUntil` as the IST day, batches in order. The name is `title`/`titleKn` (the override if set, else
   the item's name).
6. Attributes by the category's definitions only (S-90, e1's NIT "For e3"): the DTO's `attributes` merges the item's
   and the offer's (`OfferDtos.AttributesOf`). A definition with `isIdentity` reads its value into the identity
   group, any other into the details group. A key no definition names is not drawn and not sent, and the page says
   "{n} details this category no longer has were left out" (AC: a test with such a key). Values are copied by
   definition kind: a text, a number, a boolean, an enum code the definition lists; any other is `""`.
7. The base is the draft as read, kept beside the typed draft. "Changed" is per group, a normalised comparison of
   the two (D-E2: trimmed, `""` = `null`, amounts as two-decimal strings, attributes by sorted key, batches in
   order). The comparison runs on the values the body would send (the same functions as e2's `createBodyOf`), so
   the page and the API agree on what changed.

### 43.3 The groups (D-E1, E-UX7, AC-e9)

8. Each group is a fieldset; the body holds only the changed groups, each whole:

   | Group | Keys | Stamps |
   |---|---|---|
   | Price | all seven: `priceType, priceAmount, priceMaxAmount, priceUnit, priceUnitKn, priceMinHours, mrpAmount` (the ones a type doesn't take as `null`) | price |
   | Stock (a product in a stock-tracked category) | `stockStatus, stockQuantity` | stock |
   | Names | `titleOverride, titleOverrideKn` (D-E1: never `newItem.name` on edit) | none |
   | Description | `description, descriptionKn` | a service's details |
   | Details (non-identity attributes) | `attributes`, the whole object by definitions | a service's details |
   | Class batches (a service whose category allows them) | `batches`, the whole list | a service's details |
   | Identity (brand, model, identity attributes) | `newItem: { brand, model, attributes }` (identity keys only; `gtin`, never drawn, isn't sent) | a service's details, when it sends attributes |
   | More | `sku`, `validUntil` | none |

9. Identity: a change says, before Save, "Changing these makes it a different product here: the old listing's
   details stay with it" (E2-UX copy to be written), because `newItem` finds or creates another item (D-E1, 409
   `catalogItemId`, 422 `item_limit_reached`).
10. Stamps (E-UX7, AC-e9): the price, stock and (for a service) details fieldsets show their freshness in e1's
    words ("Confirmed 3 days ago", "Never confirmed", …) and, when not FRESH and the group is unchanged, "Still
    correct" (API-50.6 with `If-Match`, one key per attempt, e1's `confirmOffer`). The form says "Saving confirms
    only what you changed." For a service, a change of description, details or batches confirms the details as
    one (AC-e9b), and the page says so beside those groups.

### 43.4 Saving (D-E3, D-E4, AC-e11, AC-e12)

11. Save sends `updateOffer(offer, body)` at the version read (`If-Match`); no Idempotency-Key (API-50.5 takes
    none). Nothing changed: Save says "Nothing has changed" and sends nothing.
12. A 412 (`version_conflict`) or a lost answer reads the offer again and rebases (D-E3): the re-read becomes the
    base; untouched groups take the server's values; touched groups keep what was typed and are flagged "Changed
    elsewhere since you opened it – check before saving" only when their server value moved; a touched group now
    equal to the server counts as saved (a lost PATCH that landed). The form stays; focus goes to a summary of what
    changed elsewhere (AC-e11). A re-read that fails holds the form with "Try again" (as e2's no-answer state, the
    form locked; no key to keep).
13. "Save and publish" (shown when `canPublish` and the offer isn't PUBLISHED) is PATCH then publish (D-E4), the
    publish at the PATCH answer's version; with nothing changed, publish alone. A publish refused after the PATCH
    landed says the changes were saved but it isn't published, with its reasons linked (D-E12, AC-e10), and the
    form takes the PATCH answer as its base. A replayed answer (`Idempotent-Replayed`) reads the offer before the
    next write.
14. After a save the page goes to the list of the answer's `branchId` with e2's notice: "Saved {title}." (or "…
    and published."), the title isolated (S-91, S-92). The notice store and its rules are e2's.
15. Refusals are e2's words at their fields (`offer-errors.ts`), plus edit's own: `read_only` on `newItem.kind`,
    409 `catalogItemId` (identity matched another product: "This is already listed here – edit that one"),
    `business_unmanaged`, `invalid_state_transition` (SUSPENDED since it was read: re-read and lock).
16. Leaving: e2's guard (Cancel, the shell's menu and switcher, `beforeunload`) when the draft differs from the
    base.

### 43.5 The list's ways in (E-UX5, E-UX11, AC-e12)

17. Each row's title becomes a link to the editor (E-UX5). "Change price" on a row opens the editor with focus on
    the price group; "Renew" on an EXPIRED row opens it with focus on "Valid until" and a box naming the three steps
    (a later date, "Still correct" for the price, Save and publish). Which group to focus is passed in the shell's
    notice store (`putStart`'s pattern, by scope and offer id), never in the URL (S-93), and read with `peek` in
    the render and taken in an effect (the e2 lessons).
18. Only writers get the links that change (`canWrite`); others get the title as a link to the read-only view.

### 43.6 Shared, at the same moment, on failure

19. One write at a time on the page (a PATCH, a confirm or a publish), later presses ignored; the answer's version
    is the next write's (`If-Match`). Late answers after unmount are dropped (S-98a's mounted check). Another tab's
    save makes this tab's next save a 412, which rebases (item 12). The draft lives in component state only (S-78),
    dropped on unmount and on another person (S-56).
20. The offer read, the category read and the branches read each drop a late answer for another id or language.

### 43.7 Tests (e3)

21. Unit: `draftOf` (every type, the unknown-key count, S-90 copies), the groups changed and their bodies (every
    group, D-E1 keys, nothing changed), the rebase (each of D-E3's four cases), the save chain (PATCH, publish,
    publish refused after a landed PATCH, replay).
22. Page tests through the route: the gate and S-81 (a sibling branch's offer, another business's, 404), read-only
    cases, stamps and "Still correct", AC-e9 (a description-only body has no price or stock key), AC-e11 (412 rebase,
    the flags, focus), AC-e12 (Renew from the list), "Change price" focus, the identity warning, leaving.
23. e2e at 360 px against the scripted API: an owner opens an offer from its title, changes the description only
    (the PATCH body has no price key), gets a 412 once, sees the flag, saves again, and the list says "Saved
    {title}."; nothing typed in a URL, `history.state`, storage or the console; no request to 40.7 or the schedule.
24. 100 % lines and branches; each guard broken and caught.

### 43.8 Questions for the review

1. Is a separate "Nothing has changed" better than a disabled Save (focus kept, E2 B8's rule)?
2. Identity changes: allow them on edit (D-E1 lists them), or leave identity read-only in e3 and say how to list a
   different product ("Add" it), given the 409 and the item limit?
3. Unknown attribute keys: drop and count (item 6), or keep and send them as they were, which the API would refuse
   with `unknown_attribute` on any change of details?
4. Should "Still correct" on a changed group be hidden (item 10), or confirm the base values the provider saw?

### 43.9 Architect review of §43 (2026-12-22): APPROVE WITH CHANGES

The plan was checked against the code on `st-053-slice-e3`, not only the docs. Most of it matches the API:
- PATCH takes no Idempotency-Key (`OfferEndpoints.cs:66-73`).
- Each stamp follows the keys sent (`OfferInput.cs:66-74`).
- A stale version is a 412, and that check runs before SUSPENDED (`OfferService.cs:181-187`).
- `gtin` that is not sent is carried over to the new item (`OfferPlanner.cs:114`), as §41.10 wants.

Four things are wrong or missing, and each needs a change:
- A PATCH checks the merged offer as a whole against the category as it is now. So values the category no longer takes make every save fail, even for a group the provider did not touch.
- e2's checks and its "More" group would block unchanged fields.
- An identity change can overwrite a custom title.
- The answers to "Still correct" (confirm) and to publish, and their lost answers, are not defined inside the editor.

No BLOCKER.

**Resources and concurrency traced.** There is no backend change.
- On the client: one `AbortController` per mount (`useCallGuard`), one sending flag that PATCH, confirm and publish must share, and one `Retry-After` timer (cleared on unmount, as in `useCreateOffer`). The reads of the offer, the category and the branches each have an `isCurrent` effect flag.
- Across tabs and API replicas, `If-Match` makes a retried or still-running PATCH safe. The write takes its locks in one transaction (business, then branch, then offer). Nothing between processes rests on client state.
- Lessons applied: the item limit depends on rows that `OfferPurgeJob` deletes. It deletes items no offer uses (`OfferPurgeJob.cs:17, 125-141`).

#### Findings

**D-E3-1 MAJOR: values the category no longer takes make every PATCH fail.**
- Evidence:
  - `OfferPlanner.cs:51-53` re-checks the stored offer attributes (`Attributes.Or(current)`) and the required ones on every PATCH.
  - `OfferRules.cs:51-57, 111-118` re-checks the merged stock and batches. The price type is checked at `OfferPlanner.cs:59`.
  - So a stored key the category no longer defines gives `unknown_attribute` on `attributes` (no key named). A stock left on an untracked category gives `stock_not_tracked`. Batches the category no longer allows give `batches_not_allowed`. A price type no longer allowed gives `price_type_not_allowed`. A newly required attribute gives `required`.
  - The plan's base is "the draft as read". `draftOf` already drops those values, so base equals draft, the group counts as "unchanged", and is never sent. Every save then fails on a field the page doesn't draw.
- Fix:
  - `draftOf` returns the draft plus what it cleared. Reuse `withCategory` (`offer-draft.ts:144-185`), which already works out the cleared price type, stock, batches and details.
  - Each cleared group is marked changed and sent: `stockStatus: null, stockQuantity: null`, `batches: []`, `attributes` with only the defined keys, and the price group once a type is chosen.
  - Say it in e2's one cleared line.
  - For a service, say beside the details that saving also confirms them (AC-e9b).
  - "Nothing has changed" never shows while a group is forced.
  - A newly required identity attribute can only be fixed by an identity change (see Q2).
  - Test each case against the real refusal codes.

**D-E3-2 MAJOR: check and send only what changed.**
- Evidence:
  - `checkDraft` checks the whole draft (`offer-checks.ts:51-62`), including `validUntil` against today to today+364 (`:183-185`).
  - The API checks `validUntil` only when it is sent (`OfferFieldRules.cs:150-154`) and allows up to 365 days.
  - The "More" group sends `sku` and `validUntil` together.
  - So an EXPIRED offer's SKU or description fix fails the page check. If it got past the page, re-sending the past date would get `out_of_range` from the API. A legacy title that breaks a newer text rule would block unrelated saves the same way.
- Fix:
  - Run the page's checks only on the groups being sent.
  - Send `sku` and `validUntil` as separate keys. They stamp nothing, so the "whole group" rule doesn't apply to them.
  - For a PUBLISHED offer in a stock-tracked category, Save needs a stock status as publish does (`OfferService.cs:193-199`). Pass that to the stock check.

**D-E3-3 MAJOR: an identity change can overwrite the title.**
- Evidence:
  - When `titleOverride` is not sent and the item found has another canonical name, the offer's override is set to the old item's canonical name (`OfferService.cs:247-257`). A custom override such as "My fan" is lost.
  - With brand and model set, the identity key leaves out the name (`ItemIdentity.cs:43-45`). So a match to another branch's item with another name is likely.
  - Sending `titleOverride: null` instead makes the title become the found item's name.
- Fix:
  - Whenever the identity group is sent, also send `titleOverride` = the name shown and `titleOverrideKn` = the Kannada shown, or `null`.
  - Test it: an override survives a brand and model change that matches another branch's item.

**D-E3-4 MINOR: name semantics and error paths.**
- Evidence:
  - The DTO gives `title` = override ?? the item's name, plus `titleOverride`. The item's own name is not given when an override is set (`OfferDtos.cs:42-43`).
  - The API refuses names on `titleOverride` and `titleOverrideKn` (`OfferFieldRules.cs:52-53`). e2's rules and its error map use `newItem.name` (`offer-checks.ts:40-41`).
- Fix:
  - Per language:
    - unchanged: not sent (names stamp nothing);
    - changed: the typed value;
    - typed back to `title` while `titleOverride` was `null`: send `null`.
  - Map both `titleOverride*` paths to the name inputs and to the summary labels.

**D-E3-5 MAJOR: "Still correct" inside the editor.**
- Evidence:
  - Only confirm has an Idempotency-Key, so only confirm can be replayed (`OfferEndpoints.cs:79` against `:66` and `:91`). Item 13's "replayed answer" sentence is about the wrong calls.
  - A confirm moves the version, but the plan does not say what its answer does to the base or to the typed draft.
- Fix:
  - A confirm's answer is applied as a rebase. The stamps and the version come from the answer, typed groups are kept, and nothing is flagged.
  - A replay re-reads the offer before the next write.
  - A confirm attempt with no answer is kept, with its key, only while the base stays at the version it was sent at (e1's rule, `useOfferActions.ts:191-196`). Reuse `catalog-writes.ts`'s attempt logic rather than a second copy.
  - Move item 13's replay sentence to item 10.

**D-E3-6 MAJOR: the PATCH-then-publish chain and lost answers.**
- Evidence: D-E3 and D-E10 cover a lost PATCH, but item 12 and item 13 leave these cases open:
  - a "Save and publish" whose PATCH answer was lost but did land;
  - a lost publish answer;
  - a publish 412 after the PATCH landed;
  - a re-read with another `categoryId`. Another client can send `newItem.categoryId` in a PATCH (`OfferPlanner.cs:100`).
- Fix:
  - A lost PATCH found landed never publishes by itself. Say "Saved, not published" and offer publish at the re-read's version.
  - A lost publish re-reads the offer. PUBLISHED counts as done.
  - A publish 412 re-reads the offer and says "Saved, not published".
  - A re-read with another category reads that category again, rebuilds the base and flags every typed group.
  - Presses are ignored while a re-read is on its way.
  - Add these cases to item 21's chain tests.

**D-E3-7 MINOR: e2's code is built for create.**
- Evidence:
  - `createBodyOf` is one function with private group builders, and it adds the stock keys only when the category takes stock (`offer-body.ts:231-263, 257`).
  - `useOfferEditor` is tied to `createBodyOf` and `useCreateOffer`, and its "unsaved" test is `draft !== EMPTY_DRAFT` (`useOfferEditor.ts:105, 127`).
  - The reducer's first category runs `withCategory` on whatever draft is there (`editor-state.ts:289-291`).
- Fix:
  - Export per-group builders that both `createBodyOf` and a new `patchBodyOf` use. Item 7's comparison then really uses "the same functions".
  - Add a `loaded` action that sets the offer, category, base and draft at once.
  - `draftOf` runs once per base, never on a language switch.
  - Add a `useEditOffer` beside `useCreateOffer`, owning PATCH, confirm and publish with one sending flag (item 19).
  - "Unsaved" = some group changed.

**D-E3-8 MINOR: attribute reads (S-95).**
- Evidence: `offerOf` copies `attributes` into a plain object (`offers-shape.ts:33`). A definition key such as `constructor` would read `Object.prototype`.
- Fix:
  - `draftOf` reads only own properties (`Object.hasOwn`, or `Object.entries` into a `Map`).
  - The unknown-key count comes from `Object.keys`.
  - Add a test with a `constructor` key.

**D-E3-9 MINOR: where the focus group is passed.**
- Evidence: the shell store's `Start` holds one `categoryId` (`offer-notice.tsx:32, 96-103`).
- Fix:
  - Add a separate slot `{ scope, offerId, group }` with its own peek and take, cleared on a change of person (`:83-89`).
  - An `offerId` that isn't the editor's is dropped.
  - Don't overload "Add another"'s slot.

**D-E3-10 MINOR: Renew.**
- Evidence:
  - Publishing an EXPIRED offer needs the price confirmed after it expired (`PublishChecks.cs:287-289`; `OfferLifecycle.cs:110`) and `validUntil` in the future.
  - The DTO has no `expiredAt`, so the page can't check the first rule.
- Fix:
  - On an EXPIRED offer, "Save and publish" is offered once the date is changed to the future and "Still correct" for the price has been answered on this page.
  - Otherwise the box names the missing step.
  - The refusal path after a landed PATCH (item 13) stays as the fallback.

**D-E3-11 MINOR: the identity row of the §43.3 table.**
- Evidence: the group is sent whole, so `newItem.attributes` is always set, so a service's details are always stamped (`OfferInput.cs:73-74`).
- Fix:
  - Say "a service's details" with no condition.
  - Note that leaving out `gtin` keeps the old item's (`OfferPlanner.cs:114`).

**D-E3-12 MINOR: a category read that fails.**
- Evidence: item 4 says "a category gone". D-E8 makes only a 404 or a closed category read-only.
- Fix: no answer (`unavailable`) shows "Try again" with the form locked, not read-only.

**D-E3-13 NIT: item 15.**
- `read_only` on `newItem.kind` can't come back, because e3 never sends `kind`. Leave it to the fallback.
- `offer_limit_reached` doesn't apply to a PATCH.

#### Answers to §43.8

1. **Keep Save enabled.** A press with nothing changed says "Nothing has changed" in the status region, and focus stays (E2 B8). Forced groups (D-E3-1) count as changed.
2. **Allow identity changes** (D-E1 binds), with the warning (item 9) and D-E3-3's fix.
   - They are also the only fix for a newly required identity attribute (D-E3-1).
   - The item limit recovers, because `OfferPurgeJob` deletes items no offer uses.
   - The 409 maps to "This is already listed here – edit that one".
   - If the slice is split, put identity editing in e3b.
3. **Neither option works as written.**
   - "Keep and send" is refused with `unknown_attribute`.
   - "Drop and don't send" is refused too: the planner re-checks the stored keys (`OfferPlanner.cs:51`).
   - Drop them, count them, and force the details group to be sent (D-E3-1).
   - The DTO merges the item's and the offer's keys, so the page can't tell whose an unknown key is. Sending `attributes` is safe, because the item's attributes aren't re-checked without `newItem`.
   - Follow-up for a backend slice: the planner checks only the attributes sent, so a price-only save doesn't confirm a service's details.
4. **Hide "Still correct" on a changed group**, and show "Saving confirms this" instead. Confirming the base values while typed values are on screen goes against S-75's purpose (nobody confirms what they didn't see).

#### Size

Split it into two PRs, the second straight after the first:
- **e3a:** the read, the gate, the read-only cases, `draftOf` with D-E3-1, every group except identity (identity shown read-only, with "To list a different product, add it"), PATCH, the rebase, "Still correct", the "Save and publish" chain, and the title link (E-UX5).
- **e3b:** identity editing (D-E3-3), and "Change price" and "Renew" with their focus (D-E3-9, D-E3-10).

**Follow-ups (non-blocking):**
- Backend: the planner checks only the attributes sent (Q3).
- Backend: a PATCH that sets `newItem` without `titleOverride` should keep the existing override (D-E3-3's root cause).

### 43.10 UX review of §43 (2026-12-22): APPROVE WITH CHANGES

Sources read: §38.9, §41.9, §41.10, §42 (item 13 included), §43, 02 SCR-WP-10 and SCR-MP-06, `editor/OfferForm.tsx`, `fields.tsx`, `SavePanel.tsx`, `ErrorSummary.tsx`, `OfferGroups.tsx`, `PriceGroup.tsx`, `AttributesGroup.tsx`, `form-parts.ts`, `OfferRow.tsx`, `CatalogAdd.tsx`, `catalog-access.ts`, `catalog-text.ts`, `copy-offer.ts`, `copy-offer-errors.ts` and `copy-catalog.ts` (EN and KN).

The plan is sound on the body, the rebase and the gate. Most gaps are copy and focus that e2 wrote for create and that are wrong or missing on edit. There is one BLOCKER: e2's save words would tell a provider that a live offer is a draft. Take it into §43 before code. No file was edited.

**Findings**

- **E3-UX1 BLOCKER, the save words say "draft" on a live offer (trust).** Where: `SavePanel` (`wp.offer.save` "Save as draft", `wp.offer.save.draftHint` "A draft isn't shown to customers."), `CatalogAdd` `SAVED_KEYS` (`wp.offer.saved.draft` "…as a draft – customers don't see it…"), §43 item 14. Problem: e3 reuses these. On a PUBLISHED offer they say the change is hidden, but a PATCH goes live. Fix: on edit the first button is "Save changes" for every status. The hint under it depends on the status, and so does the notice (copy table, `edit.save*` and `edit.saved.*`). The published hint and notice say customers see the change only when the branch is public and the business is managed. Otherwise show `wp.catalog.notPublic` or the unmanaged notice instead (E-UX3). "Save and publish" stays for DRAFT, PAUSED and EXPIRED when `canPublish`.

- **E3-UX2 MAJOR, the fieldsets don't match the groups that are saved, stamped and flagged.** Where: §43 item 8 against e2's `NamesGroup` (name, Kannada name, brand, model, description and Kannada description in one "Name and description" fieldset) and `AttributesGroup`. Problem: a "changed elsewhere" flag, a stamp or the identity warning on a group the eye can't find is noise. Brand and model sit under "Name and description", but on edit they are identity. Fix: on edit, draw one fieldset per body group:
  - **Product:** Price (stamp), Stock (stamp), Name, Description, What makes it this product (brand, model, identity details), Details, More.
  - **Service:** Price (stamp), then one "Service details" fieldset (stamp, "Still correct" and the AC-e9b sentence) holding Description, Details and Class batches as inner fieldsets, then Name, What makes it this service, More.
  - Use the same order on create, so the two don't drift.

- **E3-UX3 MAJOR, stamps and "Still correct" in the editor.** Where: §43 item 10. Fix:
  - (a) Each stamped fieldset starts, under its legend, with e1's `Freshness` words and the absolute time (extract it from `OfferRow` and share it).
  - (b) The buttons say what they confirm: `wp.catalog.priceStillCorrect`, `wp.catalog.detailsStillCorrect`, and a new "Stock still correct". Each is described by its stamp line.
  - (c) Show "Still correct" when the stamp isn't FRESH, the group is unchanged, the person may confirm, and (for stock) a status is set. With stock UNKNOWN, show no button: the stock select is the way to confirm.
  - (d) A changed group shows no button. In its place it says "Saving confirms the new price as correct today." (or stock). This replaces e2's fixed `price.confirms` and the "Saving confirms…" half of `stock.hint` on edit.
  - (e) Put "Saving confirms only what you changed…" next to the buttons, and name it in their `aria-describedby`.
  - (f) After a confirm succeeds the button goes away. Focus goes to that group's stamp line (`tabIndex=-1`), which now reads "Confirmed just now" (E-UX17). The page's one status region (drawn empty first) says `wp.catalog.done.price`, `.stock` or `.details`.
  - (g) A refused confirm keeps the button and says why in the same region. While a write is out, the button is `aria-disabled` (B8).
  - (h) A confirm's answer becomes the base for its stamp and version only. Typed changes in other groups stay.
  - (i) In a read-only view, "Still correct" follows `cardActionsOf`, so the list and the editor offer the same thing. A closed category still confirms (D-E8); SUSPENDED doesn't.

- **E3-UX4 MAJOR, the 412: what changed, what to do, where focus goes.** Where: §43 item 12. Problem: "check before saving" doesn't say against what, and the only way out is a reload, which loses all changes. Fix:
  - (a) A summary built like `ErrorSummary`: `role="group"` with a heading, focused, not `role="alert"` (or it is read twice). It has one entry per group in one of three cases: "changed elsewhere, your version kept", "updated to what's saved now" (untouched groups that moved) or "your change is already saved". Each entry is a button that focuses the group's first field.
  - (b) Each flagged fieldset shows its flag as text, not colour. Every field in it names the flag in `aria-describedby` (B6: a fieldset's own description isn't always read).
  - (c) A flagged price or stock also shows the saved value ("Saved now: ₹2,599", from `offerPriceText` or `stockWords`).
  - (d) Each flagged group has "Use the saved version". It takes the server's values for that group only, focuses the group's first field and says so in the status region.
  - (e) Flags last until the next Save.
  - (f) If the rebase leaves nothing to save (every touched group equals the server's), treat it as a successful save: go to the list with the saved notice. Don't leave the person on an unchanged form.
  - (g) A 412 on "Still correct" uses the same summary.

- **E3-UX5 MAJOR, the read-only states.** Where: §43 item 4 ("the inputs disabled").
  - (a) Disabled controls drop out of the Tab order, often fail contrast and are hard to read on a phone. Draw read-only as text: each group's legend, its stamp, then a `<dl>` of label and value. Use e2's labels and `offerPriceText`. No inputs and no Save.
  - (b) The reason is a static note at the top, under the h1 (not a live region on load), with "Back to {branch}" (`wp.catalog.back`).
  - (c) Reasons: SUSPENDED reuses `wp.catalog.suspended` (not the plan's "Suspended by itsNearby…", so the list and the editor agree). Closed category, no rights and the unmanaged case are in the copy table (the last reuses `unmanagedNoticeOf`'s keys).
  - (d) Locked during an edit (`invalid_state_transition` SUSPENDED, `business_unmanaged` or a `category_*` at save): the controls go away, so focus goes to the reason note (`tabIndex=-1`). Its first line says nothing was saved.

- **E3-UX6 MAJOR, identity on edit.** Where: §43 item 9, item 15, `wp.offer.attrs.identityHint`.
  - (a) e2's hint says "The name, brand, model and these details decide which product it is." On edit the name is `titleOverride` and doesn't decide anything. Use an edit hint that leaves out the name.
  - (b) Show the hint always, not only once something changes, so nothing needs announcing while typing.
  - (c) Once an identity field differs from the base, a sentence appears beside the buttons and is named in their `aria-describedby`. It is not live. Drop "the old listing's details stay with it": "listing" is jargon, and the claim isn't checked. If the architect confirms what stays with the offer, add it.
  - (d) Item 15's "This is already listed here – edit that one" breaks E2-UX15 and S-80 (no link) and names the name. Use the edit variant `wp.offer.err.conflict.catalogItemIdEdit`. `item_limit_reached` reuses e2's copy.

- **E3-UX7 MAJOR, Renew and "Change price" from the list.** Where: §43 items 17–18, `OfferRow.tsx`.
  - (a) e1 has neither link yet, and the title isn't a link. Add "Change price" (price cell) and "Renew" (EXPIRED rows, status cell) as links, each `aria-describedby` the row's name id, as `ActionButton` does. Both are 48 px. The title becomes a link around the `<bdi>`, keeping `lang`. Others get the title as a link to the read-only view.
  - (b) Renew opens the editor with focus on a "To show it to customers again" box (`h2`, `tabIndex=-1`), not on the date input, so the steps are read first.
  - (c) The steps are an `<ol>`, each with its state in words ("(done)"). Steps 1 and 2 are buttons that focus the date or the price. Step 2 counts as done after a confirm or a price change in this visit. The box is static; the status region says each step's result.
  - (d) Step 1 says an empty date means no end date. The field shows "Ended on {date}." The past value isn't shown as a problem until the person saves the More group.
  - (e) For someone who can't publish, step 3 is the `edit.renew.step3Draft` line.
  - (f) If the offer turns out read-only, or the page reads another state, the start focus is dropped and taken (`peek` in render, take in an effect, as `useStartCategory` does).

- **E3-UX8 MAJOR, details the category no longer has (Q3).** Where: §43 item 6, `category.attrSkipped`. Problem: the attributes object is sent whole. A change of details silently removes (1) keys no definition names and (2) values for definitions the page skips for their shape. The plan's sentence doesn't say that, and e2's `attrSkipped` ("can't be filled in here yet") suggests they are kept. Fix: drop and count (Q3), but say what saving does. One static line in Details uses the count of both kinds (`edit.attrsDropped`). Architect: keep a skipped-shape definition's value as read in the body if the API takes it; the line then counts only unknown keys.

- **E3-UX9 MINOR, "Change price" focus.** Focus the amount input when the type takes one, else the checked price-type radio (a fieldset can't take focus). Scroll it to the centre, as `focusInput` does.

- **E3-UX10 MINOR, "Nothing has changed" (Q1).** Keep Save pressable, send nothing, keep focus on the button. Say `edit.nothingChanged` in the save status region (drawn empty first). A second press is a new node, so it is announced again (e2's batch lesson). "Save and publish" with nothing changed publishes alone, as item 13 says.

- **E3-UX11 MINOR, publish refused after the PATCH landed.** Never show `summary.notSaved` ("Nothing was saved") or "Save as draft instead" here. Use `edit.savedNotPublished` as the summary heading over `wp.catalog.check.*` (each linked to its field, AC-e10), focused. The base becomes the PATCH answer, so the leave guard is quiet.

- **E3-UX12 MINOR, a re-read that fails.** e2's `unknown.body` ("won't make a second copy… Discard…") is create's. Use the edit words: one pair after a 412, one after a lost answer. Focus goes to the notice, as with e2's no-answer state.

- **E3-UX13 MINOR, page frame.** h1 "Edit {title}" (read-only: the title alone), and a page title in e2's pattern, each title isolated (S-87). Not found reads `edit.notFound` with `wp.catalog.back`. A failed read says `edit.readFailed` with Try again. The kind is text, `wp.offer.kind.is` with `wp.catalog.kind.*`. The category shows its path as text (`wp.offer.category.chosen`) with `edit.fixedHint` and no "Change category". e2's `kind.hint` isn't drawn on edit.

- **E3-UX14 MINOR, leaving.** On edit, use `edit.leave.body`. The guard compares with the base, which moves after each confirm, a landed PATCH and a rebase. So a confirm on its own never asks.

- **E3-UX15 MINOR, the saved notice.** It names what the save confirmed (E-UX7), joined with `Intl.ListFormat` as `clearedLine` does. It has no "Add another in {category}" (that is create's). It goes through e2's store and `Titled` (S-91, S-92).

- **E3-UX16 MINOR, live regions on the page.** Use one page-level `role="status"` for Saving…, confirm results, "Nothing has changed", "Use the saved version" and Renew steps, drawn empty first. No region per group. Static, non-live: the identity sentence, the dropped-details line, the Renew box and "Customers will see".

- **E3-UX17 NIT.** `read_only` on `newItem.kind` can only mean the page is out of date. Map it to e2's `only_one` copy ("Something on this page is out of date. Reload…"), not "This can't be changed here."

- **E3-UX18 NIT.** Add page tests at 200 % text with Kannada for the stamp line plus "Still correct" and the 412 summary: they wrap at 360 px. Add an axe pass on the read-only view.

**Answers to §43.8**

1. A separate "Nothing has changed" is better. Save stays pressable and keeps focus, and the words go in the save status region (E3-UX10). A disabled Save says nothing, and it drops focus when it turns off.
2. Allow identity changes, as D-E1 lists them. Fixing a brand or model typo is a main reason to edit. Deleting and adding again loses the stamps and the history. Conditions: E3-UX2, E3-UX6, and the 409 and item limit mapped. If the architect can't say what stays with the offer, the warning makes no claim about it. If identity must be read-only in e3 after all, show it as text with: "To list a different product, add it as new." / "ಬೇರೆ ಉತ್ಪನ್ನವನ್ನು ಪಟ್ಟಿ ಮಾಡಲು, ಅದನ್ನು ಹೊಸದಾಗಿ ಸೇರಿಸಿ."
3. Drop and count, and say plainly that a change of details removes them (E3-UX8). Sending them back would refuse every details save with `unknown_attribute`, which the provider can't fix.
4. Hide it on a changed group. In its place say "Saving confirms the new price as correct today." Confirming base values the form no longer shows confirms something the provider isn't looking at (CAT-06: only what they confirmed or changed).

**Copy (keys `wp.offer.*` unless noted; KN are DEC-031 drafts for the fluent reader; Western digits; every `{title}`, `{branch}`, `{category}` and `{group}` isolated)**

| Key | EN | KN draft |
|---|---|---|
| edit.title | Edit {title} | {title} ತಿದ್ದಿ |
| edit.pageTitle | Edit {title} – {branch} – {business} – itsNearby | {title} ತಿದ್ದಿ – {branch} – {business} – itsNearby |
| edit.viewPageTitle | {title} – {branch} – {business} – itsNearby | {title} – {branch} – {business} – itsNearby |
| edit.notFound | This product or service wasn't found. It may have been deleted. | ಈ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸಿಗಲಿಲ್ಲ. ಅದನ್ನು ಅಳಿಸಿರಬಹುದು. |
| edit.readFailed | We couldn't load this product or service. Try again. | ಈ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಯನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| kind.is | Kind: {kind} | ಬಗೆ: {kind} |
| edit.fixedHint | The category and kind can't be changed. To list it in another category, add it there as new. | ವರ್ಗ ಮತ್ತು ಬಗೆಯನ್ನು ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. ಬೇರೆ ವರ್ಗದಲ್ಲಿ ಪಟ್ಟಿ ಮಾಡಲು, ಅಲ್ಲಿ ಇದನ್ನು ಹೊಸದಾಗಿ ಸೇರಿಸಿ. |
| edit.readOnly.category | Its category no longer takes products or services, so it can't be changed. You can still pause or delete it from the list. | ಇದರ ವರ್ಗ ಇನ್ನು ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ, ಹಾಗಾಗಿ ಇದನ್ನು ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. ಪಟ್ಟಿಯಿಂದ ಇದನ್ನು ನಿಲ್ಲಿಸಬಹುದು ಅಥವಾ ಅಳಿಸಬಹುದು. |
| edit.readOnly.noRights | You can see this, but your role doesn't let you change it. The business owner can give you permission to manage products and services. | ನೀವು ಇದನ್ನು ನೋಡಬಹುದು, ಆದರೆ ನಿಮ್ಮ ಪಾತ್ರದಲ್ಲಿ ಇದನ್ನು ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. ಉತ್ಪನ್ನ ಮತ್ತು ಸೇವೆಗಳನ್ನು ನಿರ್ವಹಿಸುವ ಅನುಮತಿಯನ್ನು ವ್ಯಾಪಾರದ ಮಾಲೀಕರು ನೀಡಬಹುದು. |
| edit.readOnly.suspended / unmanaged | = `wp.catalog.suspended` / `unmanagedNoticeOf`'s key | (as is) |
| edit.lockedNow | Nothing was saved. | ಏನನ್ನೂ ಉಳಿಸಿಲ್ಲ. |
| edit.save | Save changes | ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ |
| edit.hint.PUBLISHED | Customers see your changes shortly after you save. | ನೀವು ಉಳಿಸಿದ ಸ್ವಲ್ಪ ಹೊತ್ತಿನಲ್ಲಿ ಗ್ರಾಹಕರಿಗೆ ಬದಲಾವಣೆಗಳು ಕಾಣುತ್ತವೆ. |
| edit.hint.DRAFT | It stays a draft: customers don't see it until it's published. | ಇದು ಕರಡಾಗಿಯೇ ಇರುತ್ತದೆ: ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. |
| edit.hint.PAUSED | It stays paused: customers don't see it until it's published again. | ಇದು ನಿಲ್ಲಿಸಿದ ಸ್ಥಿತಿಯಲ್ಲೇ ಇರುತ್ತದೆ: ಮತ್ತೆ ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. |
| edit.hint.EXPIRED | It has ended: customers don't see it until it's published again. | ಇದು ಮುಗಿದಿದೆ: ಮತ್ತೆ ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. |
| edit.confirmsOnlyChanged | Saving confirms only what you changed. To confirm something you didn't change, use “Still correct” beside it. | ಉಳಿಸಿದಾಗ ನೀವು ಬದಲಿಸಿದ್ದನ್ನು ಮಾತ್ರ ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ. ಬದಲಿಸದಿರುವುದನ್ನು ದೃಢೀಕರಿಸಲು, ಅದರ ಪಕ್ಕದ “ಇನ್ನೂ ಸರಿಯಿದೆ” ಒತ್ತಿ. |
| edit.confirms.price | Saving confirms the new price as correct today. | ಉಳಿಸಿದಾಗ ಹೊಸ ಬೆಲೆ ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ. |
| edit.confirms.stock | Saving confirms the new stock as correct today. | ಉಳಿಸಿದಾಗ ಹೊಸ ಸ್ಟಾಕ್ ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ. |
| edit.stock.hint (unchanged) | Needed to publish. | ಪ್ರಕಟಿಸಲು ಇದು ಬೇಕು. |
| wp.catalog.stockStillCorrect | Stock still correct | ಸ್ಟಾಕ್ ಇನ್ನೂ ಸರಿಯಿದೆ |
| edit.serviceDetails.legend | = `wp.catalog.details` (Service details) | ಸೇವೆಯ ವಿವರಗಳು |
| edit.serviceDetails.together | The description, details and class batches are confirmed together: changing any of them confirms all of them as correct today. | ವಿವರಣೆ, ವಿವರಗಳು ಮತ್ತು ತರಗತಿ ಬ್ಯಾಚ್‌ಗಳನ್ನು ಒಟ್ಟಿಗೆ ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ: ಯಾವುದನ್ನಾದರೂ ಬದಲಿಸಿದರೆ ಎಲ್ಲವನ್ನೂ ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ. |
| names.legendEdit / description.legend | Name / Description | ಹೆಸರು / ವಿವರಣೆ |
| edit.identityHint (product / service) | The brand, model and these details decide which product (service) it is. Changing any of them lists it as a different product (service). | ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ಈ ವಿವರಗಳು ಇದು ಯಾವ ಉತ್ಪನ್ನ (ಸೇವೆ) ಎಂದು ನಿರ್ಧರಿಸುತ್ತವೆ. ಇವುಗಳಲ್ಲಿ ಯಾವುದನ್ನಾದರೂ ಬದಲಿಸಿದರೆ ಇದನ್ನು ಬೇರೆ ಉತ್ಪನ್ನವಾಗಿ (ಸೇವೆಯಾಗಿ) ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ. |
| edit.identityChanged | You changed what makes it this product. Saving lists it as a different product. | ಇದು ಯಾವ ಉತ್ಪನ್ನ ಎಂದು ತಿಳಿಸುವ ವಿವರಗಳನ್ನು ನೀವು ಬದಲಿಸಿದ್ದೀರಿ. ಉಳಿಸಿದರೆ ಇದನ್ನು ಬೇರೆ ಉತ್ಪನ್ನವಾಗಿ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ. |
| err.conflict.catalogItemIdEdit | Another product or service at this branch already has this brand, model and details. Change one of them, or edit that one from your list. | ಈ ಶಾಖೆಯ ಇನ್ನೊಂದು ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗೆ ಈಗಾಗಲೇ ಇದೇ ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ವಿವರಗಳಿವೆ. ಇವುಗಳಲ್ಲಿ ಒಂದನ್ನು ಬದಲಿಸಿ, ಅಥವಾ ನಿಮ್ಮ ಪಟ್ಟಿಯಿಂದ ಅದನ್ನೇ ತಿದ್ದಿ. |
| edit.attrsDropped | This category no longer asks for {count, plural, one {1 detail} other {# details}} saved here. They aren't shown, and saving a change to the details removes them. | ಇಲ್ಲಿ ಉಳಿಸಿರುವ {count} ವಿವರಗಳನ್ನು ಈ ವರ್ಗ ಇನ್ನು ಕೇಳುವುದಿಲ್ಲ. ಅವು ಇಲ್ಲಿ ಕಾಣುವುದಿಲ್ಲ, ಮತ್ತು ವಿವರಗಳಲ್ಲಿ ಬದಲಾವಣೆ ಉಳಿಸಿದರೆ ಅವು ಅಳಿಸಿಹೋಗುತ್ತವೆ. |
| edit.nothingChanged | Nothing has changed, so there's nothing to save. | ಏನೂ ಬದಲಾಗಿಲ್ಲ, ಹಾಗಾಗಿ ಉಳಿಸಲು ಏನೂ ಇಲ್ಲ. |
| edit.conflict.title (412) | This was changed elsewhere while you had it open. | ನೀವು ಇದನ್ನು ತೆರೆದಿದ್ದಾಗ ಬೇರೆಡೆ ಇದನ್ನು ಬದಲಿಸಲಾಗಿದೆ. |
| edit.conflict.titleLost | We couldn't tell whether your changes were saved, so we loaded the latest version. | ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಉಳಿದವೇ ಎಂದು ತಿಳಿಯಲಾಗಲಿಲ್ಲ, ಹಾಗಾಗಿ ಇತ್ತೀಚಿನ ಆವೃತ್ತಿಯನ್ನು ತರಲಾಗಿದೆ. |
| edit.conflict.kept | {group}: changed elsewhere. Your version is kept – check it, then save. | {group}: ಬೇರೆಡೆ ಬದಲಾಗಿದೆ. ನಿಮ್ಮ ಆವೃತ್ತಿ ಹಾಗೆಯೇ ಇದೆ – ನೋಡಿ, ನಂತರ ಉಳಿಸಿ. |
| edit.conflict.updated | {group}: updated to what's saved now. | {group}: ಈಗ ಉಳಿಸಿರುವಂತೆ ನವೀಕರಿಸಲಾಗಿದೆ. |
| edit.conflict.landed | {group}: your change is already saved. | {group}: ನಿಮ್ಮ ಬದಲಾವಣೆ ಈಗಾಗಲೇ ಉಳಿದಿದೆ. |
| edit.conflict.footer | Nothing else has been saved yet. Press “Save changes” when you're ready. | ಬೇರೆ ಏನನ್ನೂ ಇನ್ನೂ ಉಳಿಸಿಲ್ಲ. ಸಿದ್ಧವಾದಾಗ “ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ” ಒತ್ತಿ. |
| edit.flag | Changed elsewhere since you opened it – check it before saving. | ನೀವು ತೆರೆದ ನಂತರ ಬೇರೆಡೆ ಬದಲಾಗಿದೆ – ಉಳಿಸುವ ಮೊದಲು ನೋಡಿ. |
| edit.flag.savedNow | Saved now: {value} | ಈಗ ಉಳಿಸಿರುವುದು: {value} |
| edit.flag.useSaved | Use the saved version | ಉಳಿಸಿರುವ ಆವೃತ್ತಿಯನ್ನೇ ಬಳಸಿ |
| edit.flag.usedSaved | {group} now shows what's saved. | {group}: ಈಗ ಉಳಿಸಿರುವುದನ್ನು ತೋರಿಸುತ್ತಿದೆ. |
| edit.reread.title | We couldn't load the latest version. | ಇತ್ತೀಚಿನ ಆವೃತ್ತಿಯನ್ನು ತರಲಾಗಲಿಲ್ಲ. |
| edit.reread.body412 | Your changes are still here, and nothing has been saved. Try again to load the latest version. | ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಇಲ್ಲೇ ಇವೆ, ಏನನ್ನೂ ಉಳಿಸಿಲ್ಲ. ಇತ್ತೀಚಿನ ಆವೃತ್ತಿಯನ್ನು ತರಲು ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| edit.reread.bodyLost | Your changes are still here. They may already be saved: Try again loads the latest version to check. | ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಇಲ್ಲೇ ಇವೆ. ಅವು ಈಗಾಗಲೇ ಉಳಿದಿರಬಹುದು: ಪರಿಶೀಲಿಸಲು “ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ” ಇತ್ತೀಚಿನ ಆವೃತ್ತಿಯನ್ನು ತರುತ್ತದೆ. |
| edit.savedNotPublished | Your changes were saved, but it can't be published yet: | ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ, ಆದರೆ ಇದನ್ನು ಇನ್ನೂ ಪ್ರಕಟಿಸಲು ಆಗುವುದಿಲ್ಲ: |
| edit.suspendedNow | Our team suspended this while you were editing. Nothing was saved, and it can't be changed here. | ನೀವು ತಿದ್ದುತ್ತಿದ್ದಾಗ ನಮ್ಮ ತಂಡ ಇದನ್ನು ತಡೆಹಿಡಿದಿದೆ. ಏನನ್ನೂ ಉಳಿಸಿಲ್ಲ, ಮತ್ತು ಇದನ್ನು ಇಲ್ಲಿ ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. |
| edit.saved.PUBLISHED | Saved your changes to {title}. Customers see them shortly. | {title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ. ಸ್ವಲ್ಪ ಹೊತ್ತಿನಲ್ಲಿ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುತ್ತವೆ. |
| edit.saved.DRAFT | Saved your changes to {title}. It's still a draft – customers don't see it. | {title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ. ಇದು ಇನ್ನೂ ಕರಡು – ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. |
| edit.saved.PAUSED | Saved your changes to {title}. It's still paused – customers don't see it. | {title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ. ಇದು ಇನ್ನೂ ನಿಲ್ಲಿಸಿದ ಸ್ಥಿತಿಯಲ್ಲಿದೆ – ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. |
| edit.saved.EXPIRED | Saved your changes to {title}. It has still ended – publish it to show it again. | {title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ. ಇದು ಇನ್ನೂ ಮುಗಿದ ಸ್ಥಿತಿಯಲ್ಲಿದೆ – ಮತ್ತೆ ತೋರಿಸಲು ಪ್ರಕಟಿಸಿ. |
| edit.saved.published | Saved your changes to {title}, and it's published. | {title}: ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ ಪ್ರಕಟಿಸಲಾಗಿದೆ. |
| edit.saved.confirmed | Confirmed as correct today: {parts}. | ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗಿದೆ: {parts}. |
| edit.part.price / stock / details | price / stock / service details | ಬೆಲೆ / ಸ್ಟಾಕ್ / ಸೇವೆಯ ವಿವರಗಳು |
| edit.leave.body | Your changes here will be lost. | ಇಲ್ಲಿ ನೀವು ಮಾಡಿದ ಬದಲಾವಣೆಗಳು ಕಳೆದುಹೋಗುತ್ತವೆ. |
| wp.catalog.changePrice | Change price | ಬೆಲೆ ಬದಲಿಸಿ |
| wp.catalog.renew | Renew | ನವೀಕರಿಸಿ |
| edit.renew.title | To show it to customers again: | ಗ್ರಾಹಕರಿಗೆ ಮತ್ತೆ ತೋರಿಸಲು: |
| edit.renew.step1 | Choose a new end date, or leave it empty for no end date. | ಹೊಸ ಕೊನೆಯ ದಿನಾಂಕ ಆರಿಸಿ, ಅಥವಾ ಕೊನೆಯ ದಿನಾಂಕ ಬೇಡವಾದರೆ ಖಾಲಿ ಬಿಡಿ. |
| edit.renew.step2 | Confirm the price is still correct, or change it. | ಬೆಲೆ ಇನ್ನೂ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಿ, ಅಥವಾ ಅದನ್ನು ಬದಲಿಸಿ. |
| edit.renew.step3 | Press “Save and publish”. | “ಉಳಿಸಿ ಮತ್ತು ಪ್ರಕಟಿಸಿ” ಒತ್ತಿ. |
| edit.renew.step3Draft | Save your changes. It can be published once your business's ownership is verified. | ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ. ನಿಮ್ಮ ವ್ಯಾಪಾರದ ಮಾಲೀಕತ್ವ ಪರಿಶೀಲನೆಯಾದ ನಂತರ ಇದನ್ನು ಪ್ರಕಟಿಸಬಹುದು. |
| edit.renew.done | (done) | (ಆಗಿದೆ) |
| edit.renew.toDate / toPrice | Go to the end date / Go to the price | ಕೊನೆಯ ದಿನಾಂಕಕ್ಕೆ ಹೋಗಿ / ಬೆಲೆಗೆ ಹೋಗಿ |
| edit.validUntil.ended | Ended on {date}. | {date} ರಂದು ಮುಗಿದಿದೆ. |

Reused as they are: `wp.catalog.priceStillCorrect`, `wp.catalog.detailsStillCorrect`, `wp.catalog.fresh.*`, `wp.catalog.lastConfirmedAt`, `wp.catalog.done.price/stock/details`, `wp.catalog.check.*`, `wp.catalog.suspended`, `wp.catalog.notPublic`, `wp.catalog.back`, `wp.catalog.refused.unmanaged`, `wp.offer.saveAndPublish`, `wp.offer.saving`, `wp.offer.summary.title`, `wp.offer.leave.title/keep/confirm`, `wp.offer.category.chosen`, `wp.offer.err.*` (e2), `wp.common.retry`.

For the architect (not UX calls): whether a skipped-shape definition's value can be sent back as read (E3-UX8), and what stays with the offer when its identity changes (E3-UX6). These change two sentences above, not the layout.

**Verdict:** APPROVE WITH CHANGES. Take E3-UX1 (BLOCKER) and E3-UX2 to E3-UX8 (MAJOR) into §43 before code. The MINORs and NITs can go in during the build.

### 43.11 The plan after the reviews (binding for e3; overrides §43.1–§43.7 where they differ)

The architect (D-E3-1 to D-E3-13), security (S-102 to S-110, `Docs/security/reviews/ST-053.md`) and UX (E3-UX1 to
E3-UX18) reviews are all taken. e3 is two PRs, the second straight after the first (D-E3 size):

- **e3a:** the read, the gate and the read-only views; the draft, its base and the forced groups; every group but
  identity editing; the page's checks on what is sent; Save, the rebase, "Still correct", "Save and publish"; the
  saved notice; the title as a link from the list.
- **e3b:** identity editing (D-E3-3, E3-UX6), "Change price" and "Renew" from the list with their focus (D-E3-9,
  D-E3-10, E3-UX7, E3-UX9, S-104).

**The gate and every answer (S-102, S-103, S-105, D-E3-12).**
1. e2's gate, then `readOffer`. An answer (the first read, every re-read, and every PATCH, confirm and publish
   answer) is used only when its `id` is the route's `offerId` and its `branchId` and `businessId` are the route's;
   otherwise the draft is dropped and the page reads `edit.notFound`, with no notice and no navigation. Every write
   takes its id from the checked read. The editor is keyed by `${branchId}:${offerId}` and remounts on another
   person.
2. A category read that answers 404 or a closed category, a SUSPENDED offer, or no right to write is read-only
   (D-E8, D-E6). A category read with no answer is "Try again" with the form locked, not read-only.
3. Read-only is drawn as text (E3-UX5): under the h1 a static reason (`wp.catalog.suspended`, `edit.readOnly.category`,
   `edit.readOnly.noRights`, or the unmanaged notice's key) with "Back to {branch}"; each group's legend, its
   stamp, and a `<dl>` of label and value. No inputs, no Save. "Still correct" follows `cardActionsOf`, so the list
   and the editor offer the same; one lock means no handler sends (S-105). Publish needs `canWrite && canPublish`
   and an open category. A lock found during an edit (`business_unmanaged`, `invalid_state_transition`, a
   `category_*` at save) re-reads, locks and moves focus to the reason, whose first line says nothing was saved.

**The draft, the base and forced groups (D-E3-1, D-E3-4, D-E3-7, D-E3-8, S-108).**
4. `draftOf(offer, category)` builds e2's `OfferDraft` once per base (never on a language switch), reading
   attributes with `Object.hasOwn` into a `Map` by the category's definitions; identity by `isIdentity`. It runs
   e2's `withCategory` against the category as it is now and returns what it cleared: values the category no longer
   takes (a price type, stock, batches, unknown or skipped-shape details). Each cleared group is marked changed
   and sent (`stockStatus: null, stockQuantity: null`, `batches: []`, `attributes` with the defined keys only; the
   price once a type is chosen), and e2's one cleared line says so (`edit.attrsDropped` for details). "Nothing has
   changed" never shows while a group is forced.
5. Changed is per group, comparing the bodies the per-group builders make (shared by `createBodyOf` and a new
   `patchBodyOf`, D-E3-7). Names (D-E3-4): per language, unchanged is not sent; changed sends the typed value;
   typed back to `title` while `titleOverride` was `null` sends `null`. `titleOverride*` errors map to the name
   inputs. `sku` and `validUntil` are separate keys.
6. The page's checks run only on the groups being sent (D-E3-2); a PUBLISHED offer in a stock-tracked category
   needs a stock status, as publish does.

**The form (E3-UX1, E3-UX2, E3-UX13).**
7. One fieldset per body group, in the same order on create and edit. Product: Price, Stock, Name, Description,
   What makes it this product (brand, model, identity details), Details, More. Service: Price, then one "Service
   details" fieldset (its stamp, "Still correct" and `edit.serviceDetails.together`) holding Description, Details
   and Class batches, then Name, What makes it this service, More. In e3a the identity group is text with "To list a
   different product, add it as new."
8. h1 "Edit {title}" (read-only: the title), page title `edit.pageTitle` without the SKU (S-110), every name isolated
   (S-87, S-109). The kind and category are text (`wp.offer.kind.is`, `wp.offer.category.chosen`, `edit.fixedHint`).
9. Save is "Save changes" for every status, with `edit.hint.{status}` under it; PUBLISHED shows `wp.catalog.notPublic`
   or the unmanaged notice instead when customers can't see it (E-UX3). "Save and publish" for DRAFT, PAUSED and
   EXPIRED when the person may publish. S-79's and S-78's hints stay.

**Stamps and "Still correct" (E3-UX3, D-E3-5).**
10. Each stamped fieldset (price, stock, a service's details) starts with e1's freshness words and the absolute
    time (shared out of `OfferRow`). "Still correct" (`priceStillCorrect`, `stockStillCorrect`, `detailsStillCorrect`)
    shows when the stamp isn't FRESH, the group is unchanged, the person may confirm and, for stock, a status is set;
    a changed group says `edit.confirms.{part}` instead. `edit.confirmsOnlyChanged` sits beside the buttons and in
    their `aria-describedby`. A confirm uses e1's attempt logic (`catalog-writes.ts`: a key per attempt, kept only
    at its version); its answer rebases the stamps and version only, keeps the typed groups and flags nothing; a
    replay reads the offer before the next write; focus goes to the group's stamp line, and the page's one status
    region says `wp.catalog.done.*`.

**Saving, the rebase and the chain (D-E3, D-E3-6, E3-UX4, E3-UX10 to E3-UX12, S-106, S-107).**
11. One write at a time (PATCH, confirm, publish share one sending flag); presses while one is out or a re-read is
    on its way are ignored. Each step of a chain checks first that the page is mounted for the same person.
12. Nothing changed: Save sends nothing, keeps focus, and says `edit.nothingChanged` in the save status region (a new
    node each time); "Save and publish" with nothing changed publishes alone.
13. A 412 or a lost PATCH re-reads and rebases (D-E3). A summary built like `ErrorSummary` (a focused group, not an
    alert) lists every group that moved, by name, never by value: `edit.conflict.kept`, `.updated` or `.landed`,
    each a button to its first field. A flagged fieldset shows `edit.flag` as text, named by each of its fields, with
    "Saved now: {value}" for price and stock and "Use the saved version". Flags last until the next Save. A rebase
    that leaves nothing to save is a save: the list and its notice. A re-read with another category reads it, rebuilds
    the base and flags every typed group. A re-read that fails holds the form with `edit.reread.*` and Try again.
14. "Save and publish": PATCH, then publish at its answer's version. A lost PATCH found landed doesn't publish by
    itself: `edit.savedNotPublished` and publish offered at the re-read's version. A lost publish re-reads (PUBLISHED
    is done); a publish 412 re-reads and says saved, not published. A refused publish after a landed PATCH shows
    `edit.savedNotPublished` over the `wp.catalog.check.*` reasons, each linked (AC-e10); the PATCH answer is the base.
15. After a save, the list of the answer's branch says `edit.saved.{status}` or `edit.saved.published`, with
    `edit.saved.confirmed` naming what was confirmed (Intl.ListFormat), through e2's store, isolated; no "Add another".
16. The leave guard compares the draft with the base, which moves after a confirm, a landed PATCH and a rebase;
    its body is `edit.leave.body`.

**The list (E-UX5, E3-UX7a).**
17. Each row's title becomes a link to the editor, around its `<bdi>`, keeping `lang`; a person who can't write gets
    the read-only view through the same link.

**Copy.** E3-UX's table (§43.10) is the copy, EN and KN (DEC-031 drafts). `read_only` falls to e2's fallback;
`offer_limit_reached` doesn't apply to a PATCH (D-E3-13).

**Tests.** §43.7 plus: every answer's id, branch and business (S-102); two offers in one tab (S-103); each read-only
case sends nothing but the GETs (S-105); each forced group against its real refusal code (D-E3-1); an EXPIRED
offer's SKU fix (D-E3-2); a confirm's rebase and replay; the chain's lost and 412 cases (D-E3-6); a sign-out
between PATCH and publish (S-107); a `constructor` attribute key (S-108); Kannada at 200 % for the stamp line and the
412 summary, and an axe pass on the read-only view (E3-UX18); the e2e with S-82's scan list and `document.title`.

**Follow-ups for a backend slice:** the planner checks only the attributes sent (D-E3 Q3), and a PATCH with `newItem`
and no `titleOverride` keeps the existing override (D-E3-3's cause).

## 44. Slice e3a as built (web: editing a product or service, 2026-12-22)

SCR-WP-10's edit half at `/provider/b/{businessId}/branches/{branchId}/catalog/{offerId}`, as §43.11 binds it for
e3a, except where item 12 says. Identity editing, "Change price" and "Renew" are e3b.

1. **The gate and every answer (S-102, S-103).** `OfferEditPage` is e2's gate (`useHeldBranches`, the branch from
   40.6b's list, never 40.7 or the schedule), then `EditLoader`, keyed `${branchId}:${offerId}:${userId}`, so
   another offer in the same tab or another person starts a new editor. `useOfferEdit` uses an answer (the first
   read, every re-read and every PATCH, confirm and publish answer) only when its `id`, `branchId` and
   `businessId` are the route's; anything else drops the draft and reads "This product or service wasn't found",
   with no notice. A first read or a category read that comes after the route or the language moved on is dropped.
2. **Read-only (`ReadOnlyOffer`, `readOnlyOf`, D-E6, D-E8, S-105, E3-UX5).** SUSPENDED, a closed or gone category
   (a gone one gets a placeholder whose rules close it), or no right to write. The h1 is the title alone, a static
   reason sits under it (`wp.catalog.suspended`, `edit.readOnly.category`, `edit.readOnly.noRights` or the
   unmanaged notice's key) with "Back to {branch}", and each group is its legend, its stamp and a `<dl>` of label
   and value ("Not given" for an empty one). No inputs, no Save. "Still correct" follows `cardActionsOf`, so a
   closed category still confirms its price. A lock found during an edit (`business_unmanaged`,
   `invalid_state_transition`, a `category_*` code) re-reads, locks and moves focus to the reason, whose first line
   is "Nothing was saved." (SUSPENDED found now has its own sentence).
3. **The base and the draft (`offer-edit.ts`, D-E3-1, D-E3-7, S-108).** `baseOf(offer, category)` reads the
   attributes with `Object.hasOwn` by the category's definitions (a key it doesn't define, or a value of another
   shape, is counted in `dropped`, never drawn), runs e2's `withCategory` and keeps what it cleared. It runs once
   per base: a language switch reads the category again and keeps every value typed. A cleared group is changed
   and sent (`stockStatus: null, stockQuantity: null` for stock the category no longer tracks); the cleared line
   names it and "Nothing has changed" never shows while a group is forced.
4. **What is sent (D-E3-2, D-E3-4).** Changed is per group, by the body each group's builder makes (shared with
   `createBodyOf`); `patchBodyOf` sends only those groups, and the names per language as `titleOverride` and
   `titleOverrideKn`. The page's checks run only on the groups sent, plus the stock status a PUBLISHED offer needs,
   so an ended offer's SKU saves without its past end date being checked. `titleOverride*` errors are drawn at the
   name inputs.
5. **The form (`EditForm`, E3-UX1, E3-UX2, E3-UX13).** Create and edit share the group order: Price; Stock, or for a
   service one "Service details" fieldset (its stamp, "Still correct", `edit.serviceDetails.together`) holding
   Description, Details and Class batches; Name; Description (a product); "What makes it this product" or
   "…this service" as text with "To list a different product (service), add it as new."; Details; More. The h1 is
   "Edit {title}"; the page title names the branch and the business only (S-110); the kind and the category are
   text, each name in its own `<bdi>`.
6. **Save (`EditSave`, `useEditWrites`).** "Save changes" for every status, with `edit.hint.{status}` under it
   (`wp.catalog.notPublic` for a PUBLISHED offer of a branch customers can't see); "Save and publish" for DRAFT,
   PAUSED and EXPIRED when the person may publish. PATCH, confirm, publish and the re-read share one sending flag;
   a press while one is out is ignored, and the buttons are `aria-disabled`. Nothing changed says
   `edit.nothingChanged` in the page's one status region; with "Save and publish" it publishes alone.
7. **The rebase (D-E3, E3-UX4, E3-UX12, S-106).** A 412 or a lost PATCH re-reads. `rebaseOf` keeps every group the
   person changed, takes every other from the new version, and flags each group that moved: `kept`, `updated` or
   `landed`. A focused summary (`ConflictSummary`, a group, not an alert) lists them by group name, each a button to
   the group's first input; a kept group shows `edit.flag`, "Saved now: {value}" for price and stock, and "Use the
   saved version", which says `edit.flag.usedSaved`. The flags last until the next Save. A rebase that leaves
   nothing to send is a save. A re-read in another category reads that category first. A re-read with no answer
   holds the page (`HeldNotice`, focused, `edit.reread.*`) with Try again; nothing is sent while it is held.
8. **"Save and publish" (D-E3-6, S-107).** PATCH, then publish at the PATCH answer's version. A publish refused or
   blocked after the PATCH says `edit.savedNotPublished` over its reasons, and the PATCH answer is the base. A lost
   PATCH found landed doesn't publish; a lost publish found PUBLISHED is done; a publish 412 re-reads. Each step
   checks first that the page is still mounted: a sign-out between the PATCH and the publish sends no publish.
9. **"Still correct" (`EditStamps`, D-E3-5, E3-UX3, S-75).** Each stamped fieldset starts with e1's freshness words
   (`Freshness`, moved to `Stamp.tsx`). "Still correct" shows when the stamp isn't FRESH, the group is unchanged and
   the person may confirm; a changed price or stock says `edit.confirms.{part}`. The confirm is e1's attempt: a key
   kept only at the same part and version, so a lost confirm's next press sends the same key. Its answer moves the
   stamps and the version only and keeps what was typed; focus goes to the stamp line, and the status region says
   `wp.catalog.done.*`. A replay reads the offer again; a 412 re-reads and shows what moved.
10. **The notice and the list (E3-UX15, E3-UX7a).** `SavedNotice` is now `CreatedNotice | EditedNotice`; the list
    says `edit.saved.{status}` (or `.published`, or `.other`) with "Confirmed as correct today: {parts}" from
    `Intl.ListFormat`, and no "Add another". Each row's title is a link to the editor around its `<bdi>`. The leave
    guard compares the draft with the base and says `edit.leave.body`.
11. **Shared parts.** `editor-page-parts.ts` holds what the create and edit pages share (`useHeldBranches`,
    `useScope`, `wordedProblems`, `useUnsavedGuard`); `FieldFrame` takes `alsoDescribedBy` (a flag) and `Group` an
    optional header (a stamp); `ErrorSummary` takes a heading.
12. **Decided in the build:**
    - a detail's value with a unit reads "1200 mm" (`wp.offer.edit.valueWithUnit`); e2's `attr.withUnit` is the
      label's "Sweep (mm)";
    - a flagged group's link focuses its first input (the price type for Price);
    - `save` also refuses a read-only offer itself, though no Save is drawn then (S-105); `useOfferEdit.test.ts`
      calls it;
    - the e2e's scripted API now allows the `If-Match` header (no PATCH had been scripted before);
    - the editor's fieldsets take `min-width: 0` and their inputs `max-width: 100%`: the 200 % Kannada e2e found
      the Price fieldset 46 px past a 360 px screen (a fieldset is as wide as its content by default), on the
      create page too;
    - E3-UX18's axe pass came after e3b, once the owner approved axe (`e2e/accessibility.spec.ts`; developer
      notes). The 200 % Kannada check is in the e2e.
13. **Tests.** Unit: `offer-edit`, `offer-edit.rebase`, `edit-answers`, `EditParts`, `useEditWrites`,
    `useOfferEdit`. Page tests through the route: `OfferEditPage.test.tsx` (the gate, S-102, S-103, the language,
    every read-only case pressing every button and sending nothing, the hints, the cleared and dropped lines),
    `.late.test.tsx` (answers after the route moved on), `.save.test.tsx` (the body per group, D-E3-1, D-E3-2,
    D-E3-4, every answer), `.publish.test.tsx` (the chain, and a landed PATCH), `.conflict.test.tsx`
    (412 and lost, flags, held, locks, leaving) and `.stamps.test.tsx` (confirm, lost, replay, 412, refused,
    locked); `CatalogPage.add.test.tsx` for the edited notice and the title's link. The e2e `provider-offer-edit.spec.ts` at 360 px: the
    list's link, a 412 rebased and saved at the new version with only the name sent, S-82's scan with
    `document.title`, a catalog editor reading neither 40.7 nor the schedule, and Kannada at 200 % text with no
    sideways scroll. 100 % lines and branches; each guard broken and caught (the commit lists them).
14. **After the reviews (UX build review, security code review; 2026-12-22).**
    - A service's details forced by a detail the category no longer asks for count as changed: the stamp says
      "Saving confirms the service details as correct today." and offers no "Still correct" (E3-UX-B1); the dropped
      line says any save removes them, with a plural in both languages (B9).
    - "Use the saved version" moves focus to its group's first input (B2, `useSavedFocus` in `EditView`).
    - "Saved, not published" with nothing to fix is one full sentence with the next step (B3); the conflict summary
      carries the same sentence when the PATCH landed and something else moved (S-111).
    - A refused "Still correct" says its refusal, or "Couldn't save – try again.", never "reload" (B4).
    - A category lock lets "Still correct" through; an unmanaged lock offers none (B5).
    - `applyRebase` names what moved elsewhere on every path (S-111); `save(true)` needs `canPublish` and an offer not
      PUBLISHED (S-112); `confirm` refuses a changed group (S-113).
    - The list's title link is a 48 px target (B6), a typed name or description has its `lang` (B7), `.offer-flag`
      is styled like a notice (B8), the way back sits in the read-only reason (B10), and the verification hint shows
      only for an offer not published (B12). B13 and B14 reword the copy.
    - The state's types moved to `edit-model.ts`, and the page tests were split by describe block (CS-10).
    - The e2e asserts no request URL holds the SKU, the quantity or the typed name, drops its `no-store` check
      (`OfferApiTests.cs` is the proof), and the scripted API exposes `X-Correlation-Id` and `Idempotent-Replayed`
      as `Program.cs` does (S-114).

## 45. Slice e3b as built (web: identity, "Change price" and "Renew", 2026-12-22)

The rest of SCR-WP-10's edit half, as §43.11 binds it for e3b, with the review round in item 10.

1. **What makes it this product (`IdentityGroup`, D-E3-3, E3-UX6).** The group is now the form's own fieldset:
   brand, model and the category's identity details, under "What makes it this product" (or "…this service"), the
   name the conflict summary and "Use the saved version" use too. `edit.identityHint` (or `…Service`) always shows
   under the legend and describes every input in the group. After a change, `edit.identityChanged` (or `…Service`)
   shows above Save as static text, and both Save buttons include it in their `aria-describedby`. A read-only offer
   still shows the group as text (`ReadOnlyOffer`'s own `IdentityText`).
2. **What is sent (`offer-edit.ts`, §43.3's identity row).** The identity group's body is a partial `newItem` over
   the offer's item: `brand`, `model` and the identity attributes, never its kind, category or `gtin`. Whenever
   identity is sent, `titleOverride` and `titleOverrideKn` go with it as the names shown (D-E3-3), so an item found
   under another name doesn't rename the offer. `withGroup` takes identity's attributes from one draft and the
   details' from the other, so a rebase keeps each group's own.
3. **Its answers (`edit-fields.ts`, `offer-errors.ts`).** `newItem.brand`, `newItem.model` and `newItem.attributes*`
   belong to identity. A 409 on `catalogItemId` is drawn at the brand in edit's words
   (`err.conflict.catalogItemIdEdit`). `item_limit_reached` uses the existing `refused.itemLimit`. A 412 that moved
   the brand flags identity like any other group.
4. **A service's details (D-E3-11).** Identity sends `newItem.attributes`, which states a service's details, so
   `DETAILS_GROUPS` (description, identity, details, batches) decides both what a save confirms and when the
   details stamp says "Saving confirms the service details as correct today."
5. **Renewing an ended offer (`EditRenew.tsx`, D-E3-10, E3-UX7).** An EXPIRED offer that can be changed shows a
   `section.notice` titled "To show it to customers again:" (an h2 that can take focus) with three steps:
   1. a new end date, or none;
   2. the price confirmed or changed;
   3. "Once steps 1 and 2 are done, press “Save and publish”.", or `renew.step3Draft` for someone who may not
      publish.

   Each of the first two steps says "(done)" in words once done, and has a "Go to…" button that focuses its field.
   `renewStepsOf` decides "done": the end date is empty or from today on, and the price was confirmed on this visit
   or changed. `canPublishOf` (`edit-model.ts`) is the one rule for "Save and publish": the view draws it by it and
   `save(true)` sends nothing without it. The date field says "Ended on {date}." under its hint, in its
   `aria-describedby`, and "Once published, customers see it until…" only for a date from today on.
6. **The list's ways in (`OfferRow`, D-E3-9, E3-UX7 a).** "Change price" in the price cell and, for an EXPIRED
   offer, "Renew" in the status cell. Both are links to the editor, 48 px (`.catalog-link`), described by the row's
   title, and shown when the person may write, the category is open and the offer isn't SUSPENDED.
7. **Where the editor starts (S-104, E3-UX9).** A plain click on a link leaves `{scope, offerId, focus}` in the
   shell's notice store (`putFocus`), never in the URL; a modified or middle click, which opens another tab, leaves
   nothing. The entry is refused for another person and cleared by a change of person. `useStartFocus` peeks while
   rendering and takes the entry in the mount effect, only if it is still the same entry for this offer. "Change
   price" focuses the amount, or the price type chosen when that type takes no amount, or its first choice when
   none is chosen. "Renew" focuses the box's h2. A page that draws neither (read-only, or no longer EXPIRED) starts
   nowhere.
8. **The server (S-115).** `OfferPlanner.DraftTarget` no longer carries the current item's GTIN into a new identity:
   a changed brand or model makes an item with no barcode unless one is sent, and the same identity finds the
   current item with its own.
9. **Decided in the build:**
   - `focusInput`'s scroll-and-focus is now `focusElement`, shared with the price type's radios;
   - the field mapping (`groupOfField`, `editFieldOf`, `DETAILS_GROUPS`, `confirmedPartsOf`) moved from
     `offer-edit.ts` to `edit-fields.ts`, and the summary's problems to `shownProblemsOf` in `edit-answers.ts`
     (CS-10);
   - `EditParts.flagIdOf` is now `describedByOf` (a flag, and identity's hint), with `endedOn` beside it;
   - S-104's closed list is `"price" | "renew"`, not `"price" | "validUntil"`: E3-UX7 starts "Renew" at the box
     that names both steps, and the box's buttons reach the date; it is still a closed list mapped to fixed ids;
   - `wp.offer.edit.identityFixed*` are gone with the text group they described, and `edit.identity.legend` with
     the second name it gave the group.
10. **After the reviews (UX build review, security code review; 2026-12-22).** Taken: E3b-UX-M1 (no promise for a
    past date), M2 (the ended line in the date field), m1 (step 3 says when), m2 (one name for the identity group),
    m3 (the hint describes each identity input), m4 (the price type's first choice), m5 and S-116 (no entry from a
    modified click), m6 (the e2e in Kannada at 200 % text), S-115 (item 8) and S-117 (a test that a focus entry
    starts Add in no category). Not taken: N1 to N3 (developer notes).
11. **Tests.**
    - Unit: `offer-edit` (the identity body and names), `offer-edit.rebase` (`withGroup` identity, `confirmedPartsOf`
      identity), `offer-notice` (the focus slot, `useStartFocus`, and the two slots apart) and `useOfferEdit` (no
      publish before renewed).
    - Page tests: `OfferEditPage.identity.test.tsx` (the body, the hint on every input and the sentence, the 409,
      the item limit, the length check, a service's stamp, a 412 kept and taken back, a service's 412 named, a
      suspended service's text) and `OfferEditPage.renew.test.tsx` (the box, each step, the date field's lines, the
      renewal, a draft creator, the "Go to" buttons, and every start focus).
    - `CatalogPage.add.test.tsx` for the links and modified clicks; `OfferPatchTests` for S-115.
    - The e2e `provider-offer-edit.spec.ts`: "Change price" focuses the amount with nothing in the URL and a reload
      starts at the top; an ended row and the renew box in Kannada at 200 % text fit 360 px, and "Renew" focuses
      the box's title.
    - 100 % lines and branches; each guard broken and caught (the commit lists them).
