# ST-080 Legal pages, grievances and the breach runbook (design)

Status: owner answers recorded (DEC-047, 2026-12-16); architect and security review next. Story ST-080: LEG-01..05, API-70.12, API-90.21 (with OPS-01.7).

## 1. What is already built, and what this story adds

Already built (ST-012, ST-013, DEC-006):

- **Consent capture (ID-02.0, LEG-02, LEG-04):**
  - `identity.consents` records TERMS, PRIVACY and AGE_18_PLUS with their policy versions;
  - sign-up asks for all three, and "I am 18 or older" is required;
  - the consent gate asks again after a policy version changes.
- **The apps already link to the legal texts:** Android's `LegalLinks` opens `{web}/{lang}/legal/terms` and `…/privacy`
  in the browser. Those pages don't exist yet.

This story adds:

| Part | IDs | Built where |
|---|---|---|
| Legal pages: Privacy Notice, Terms of Use, Grievance Officer, each with version and effective date | LEG-01, LEG-04 | web |
| "Raise a grievance" form and ticket status, for guests and signed-in users | LEG-01, API-70.12 | API, web, Android |
| Grievance queue for staff: list, assign, decide, SLA timers, complainant notified, audited | API-90.21, OPS-01.7 | API, admin web |
| Breach runbook and notification templates | LEG-03 | `Docs/ops/runbooks/data-breach.md` |
| Open legal items tracked, k = 10 kept | LEG-05 | launch tracker C1–C6 |

The texts are **placeholders** until the lawyer reviews them (backlog note; launch C1–C6). They read as drafts, so no
page claims to be final.

## 2. Legal pages (web)

- Routes:
  - `/{locale}/legal/privacy`, `/{locale}/legal/terms` and `/{locale}/legal/grievance-officer`;
  - `/{locale}/grievance` (the form, plus a "check a ticket" field).
  
  The pages are static and indexable. They use the site's layout, and there is no map (ADR-13).
- Each page shows its **version** and **effective date**. These come from the same source as the consent gate's
  current versions, so a page never shows a version users weren't asked to accept. Today the versions are config
  values the API returns (`AccountContracts.CurrentVersions`); the web reads them at build time from a shared module
  that the API test checks against the API's config (one source, CS-17).
- **Text:** English, marked "Draft: legal review pending" on every page. **Kannada** is deferred (owner 2026-12-13):
  `/kn/legal/…` and `/kn/grievance` **redirect** (308) to their `/en/` pages (DEC-047 Q1), so the app's links never 404.
- **Grievance Officer** (LEG-01): name, email and postal address are placeholders in config (`Legal:GrievanceOfficer`).
  They appear on the officer page, in the Terms and in the Privacy Notice. *(Q2)*
- The Privacy Notice covers what LEG-04 lists: purposes, data categories, retention (05 §4, provisional per LEG-05),
  rights, the grievance contact, and that data is stored in India.

## 3. Grievance API (API-70.12)

`POST /v1/grievances`, open to guests and signed-in users, with Idempotency-Key.

Body:

```json
{ "category": "CONTENT|PRIVACY|ACCOUNT|IMPERSONATION|OTHER", "targetType": "?", "targetId": "?",
  "description": "20–2000 characters", "contactEmail": "?", "contactPhone": "?" }
```

Response:

```json
201 { "ticketNumber": "…", "status": "RECEIVED", "acknowledgeBy": "…", "resolveBy": "…" }
```

**Validation:**
- At least one contact for a guest. A signed-in caller may give none: their account is the contact.
- An email is checked for its form; a phone must be an Indian mobile number, written as +91 or as 10 digits.
- `targetType` is one of BUSINESS, BRANCH, REVIEW, MEDIA or USER, and `targetId` is a UUID. The target is not checked
  for existence: a complaint about something already removed is still a complaint.

**Ticket number:** `GRV-` followed by 8 characters from an alphabet without look-alike characters (no 0/O, 1/I),
random and unique (unique index, retry on collision). It is never sequential, so tickets can't be counted or guessed.

**Rate limit:**
- 3 a day per device for guests (03 §4.3), counted by the guest fingerprint the guest scope already uses, and also by
  IP, so a cleared cookie doesn't reset the count.
- 10 a day per signed-in account.
- Over the limit, the answer is 429 `rate_limited` with Retry-After. *(Q3)*

**Idempotency:** this is the first guest Idem endpoint. As `Idempotency.cs` plans, it adds the guest scope (`anon:` +
fingerprint).

**Status:** `GET /v1/grievances/{ticketNumber}?contact=` returns `{ ticketNumber, status, category, acknowledgeBy,
resolveBy, outcome?, outcomeNote? }`. It answers only when `contact` matches the ticket's email or phone; for a
signed-in caller, the ticket must also be theirs. Otherwise the answer is 404, so a ticket number alone reveals
nothing. Wrong contacts are rate-limited like the OTP checks (5 per ticket per hour). *(Q4)*

**Schema** (a new `support` schema; grievances belong to no product module): migration 0050
`support.grievances`:
- `id`, `ticket_number` (unique), `category`, `target_type`, `target_id`, `description`;
- `contact_email_enc`, `contact_phone_enc` (AES-GCM with `key_version`, DB-00.9), and `contact_lookup_hash` (HMAC of
  the normalised contact, for the status check);
- `user_id` (nullable), `status` (RECEIVED, ACKNOWLEDGED, IN_PROGRESS, RESOLVED, REJECTED);
- `acknowledge_by`, `resolve_by`, `acknowledged_at`, `resolved_at`;
- `assigned_to`, `outcome`, `reason_code`, `outcome_note`, `linked_moderation_case_id`;
- `created_at`, `version`;
- plus `support.grievance_history`, which is append-only.

The SLA durations are provisional config values: acknowledge in 24 h, resolve in 7 days (LEG-05 c;
15 until BUG-097). `GET /v1/legal/policies` gives both, and the pages say what it gives.

**Who runs the service (BUG-098):** the same answer has `operator` (legal name, registered office, company number,
customer-care email and phone; `Legal:Operator`) and the officer's `postalAddress`. Both are optional to a client, for
an older API. Outside Development the API doesn't start while one of them is blank or a placeholder.

Whether this is its own module or part of Admin is for the architect. Draft: a small `Support` module with Contracts,
since the admin console only reads it through API-90.21. *(Q5)*

**Privacy:** the description and contact are personal data.
- They are encrypted at rest and never logged; the phone is masked if it is shown.
- Retention is provisional: 1 year after resolution, then anonymised. The retention job is reused.
- The Privacy Notice lists them.

## 4. Staff queue (API-90.21, OPS-01.7)

- `GET /v1/admin/grievances?status&slaBreach&cursor`:
  - shows each ticket's category, status, age, ack and resolve due times with SLA state (as in the verification queue),
    and its assignee;
  - a moderator or platform admin sees the contact masked;
  - a cursor pages the list.
- `GET /v1/admin/grievances/{id}`: the full ticket with its history. Reading the unmasked contact is audited
  (`GRIEVANCE_CONTACT_VIEWED`), as an evidence view is.
- `POST /v1/admin/grievances/{id}/assign` `{ assigneeId }`: the same rules as case assignment. *(Q6)*
- `POST /v1/admin/grievances/{id}/acknowledge`: RECEIVED → ACKNOWLEDGED and stops the acknowledge timer. This is not in
  API-90.21; the 24 h promise needs a recorded acknowledgement. *(Q7)*
- `POST /v1/admin/grievances/{id}/decision` `{ outcome: RESOLVED|REJECTED, reasonCode, note, linkedModerationCaseId? }`,
  with If-Match and Idempotency-Key.
  - The note is required: it is sent to the complainant, so it has to say why (OPS-01.3).
  - The decision is audited (`GRIEVANCE_DECIDED`).
  - It writes an outbox `GrievanceDecided` event.
- **Complainant notified:** each change of status writes an outbox event. Delivery by email or SMS waits for the
  notifications story (ST-070), as `ClaimLinked` does. Until then, the status page is how the complainant learns.
  *(Q8)*
- **Admin web:** a "Grievances" queue and case page in the console, reusing the verification queue's list, SLA and
  refusal components.

## 5. Android

Settings → Legal: the version and effective date of the Terms and Privacy Notice, the Grievance Officer's contact, and
"Raise a grievance" and "Check a ticket", opening the web pages in the browser as `LegalLinks` does. A native form is
an R1 option. *(Q9)*

## 6. Breach runbook (LEG-03)

`Docs/ops/runbooks/data-breach.md`:
- the steps: detect (privacy canary, alerts), contain, assess, notify the Data Protection Board and affected users,
  then review;
- who does what;
- English notification templates marked for legal approval;
- the quarterly tabletop exercise.

It is a document only, so no code.

## 7. Slices

1. **Grievance API:** migration, module, `POST` and status `GET`, rate limits, guest Idempotency scope, retention.
2. **Staff queue API:** list, read, assign, acknowledge, decide, audit and outbox events.
3. **Web:** legal pages, grievance form and ticket status, admin console queue and case.
4. **Android Settings → Legal**, and the breach runbook.

## 8. Questions for the owner (answered: DEC-047, as drafted except Q1: `/kn/` redirects)

- **Q1:** `/kn/legal/…` serves English with a "Kannada version coming" note, so the app's links work. (Kannada deferred.)
- **Q2:** Grievance Officer name, email and address stay placeholders until legal names them.
- **Q3:** Guests get 3 grievances a day per device and per IP; signed-in users get 10 a day.
- **Q4:** Ticket status needs the ticket number plus the contact given (email or phone).
- **Q5:** A new `Support` module and schema for grievances, rather than putting them in Admin.
- **Q6:** Grievance assignment follows the verification-queue rules (moderator or platform admin; reassign).
- **Q7:** Add an explicit "acknowledge" action so the 24 h promise is recorded. It is not in API-90.21 as written.
- **Q8:** Complainant notifications are outbox events now, delivered with ST-070; the status page covers the gap.
- **Q9:** Android opens the web form in the browser for R0; a native form comes later.

## 9. Architect review (2026-12-16)

```
Verdict: APPROVE WITH CHANGES
Summary: A small Support module with its own `support` schema is right (Q5): grievances are owned by no product
module, Admin only reads them through API-90.21, and ModuleCatalog + ModuleBoundaryTests pick a new module up
automatically. The shape of the API, schema and queue is sound. Before slice 1 the design must fix four things that
the code does not give it today: there is no guest fingerprint anywhere in the backend, every existing rate limiter
except OTP's is in-process (wrong across API replicas), the policy versions have no effective date and no one source
the web can read, and the contact lookup hash as drafted is a per-contact (not per-ticket) secret. Traced in the
code: Idempotency.cs (user scope only, guest scope rejected at line 77–79), Program.cs GuestRateLimitOptions
(in-process token bucket per IP), ContactClicks (in-process, accepted only for a click counter), OtpLimits
(DB-backed, ordered serialisation), FieldEncryption (AES-GCM, key_version), IpHashes/SecretHasher (HMAC pepper),
AuditActions.All and the Diff allowlist, VerificationQueue.AssignAsync (row lock + version + audit), IdentityOptions
TermsVersion/PrivacyVersion, LegalLinks (uses the app language, so /kn/ links). Migration 0050 is free (0049 is last).
Findings (most severe first):
```

1. **[MAJOR] §3 Rate limit, "the guest fingerprint the guest scope already uses":** no guest fingerprint exists;
   `Idempotency.cs` only plans it. → Define it in this story: an opaque `X-Device-Id` (UUID the web/app keeps in
   storage) hashed with the server pepper like `IpHashes`, plus the IP HMAC. Say in the design what happens with no
   header (count by IP only). (API-03.2, 03 §4.3)
2. **[MAJOR] §3 Rate limit across replicas:** the 3/day per device, 3/day per IP and 10/day per account limits must
   not use `PartitionedRateLimiter` (Program.cs, ContactClicks are per process: N replicas allow N×). → Count rows in
   `support.grievances` (store `device_hash`, `ip_hash` columns, indexed with `created_at`) inside the insert
   transaction, serialised with `pg_advisory_xact_lock` on the keys in a fixed order (device, IP, user), as
   `OtpLimits` does; or a Valkey INCR+EXPIRE counter. Prefer the DB form: no new dependency, and it is exact. Note
   the window is a rolling 24 h, and that `Retry-After` is computed from the oldest counted row. Add a race test with
   two connections (CS-46, CS-48). Lesson check: the retention job must not delete rows within 24 h (it doesn't:
   1 year after resolution) (lesson: "For a rule computed from stored rows").
3. **[MAJOR] §3 Status lookup limit "5 wrong contacts per ticket per hour":** must also be DB-backed
   (`support.grievance_lookup_failures(ticket_id, ip_hash, failed_at)` or Valkey), and also limited per IP across
   tickets, else one IP can probe many tickets. A limited answer must be 404-equal or 429 without saying whether the
   ticket exists: return 429 for the IP limit only, and for the per-ticket limit keep answering 404 (no oracle).
   Purge rows older than the window in the hourly job. (API-70.12, Q4)
4. **[MAJOR] §3 `contact_lookup_hash`:** an HMAC of the contact alone is the same for every ticket of that person and
   links tickets across users if leaked; and a ticket with both email and phone needs two. → Store
   `contact_email_hash` and `contact_phone_hash`, each HMAC-SHA256(pepper, "grv:" + ticket_number + ":" +
   normalised contact), compare in constant time. Normalise exactly: email trimmed and lower-cased (whole address);
   phone to `+91XXXXXXXXXX` from `+91…`/10 digits, ASCII digits only, reject line breaks, inner spaces and other-script
   digits (lesson: "Read a validation pattern for what it lets through"). Encryption reuses `FieldEncryption`
   (AES-GCM, `key_version` column per row) — also encrypt `description` and `outcome_note` (§3 Privacy says the
   description is personal data, the schema list doesn't show it encrypted). (DB-00.9)
5. **[MAJOR] §2 Policy versions "from one source":** versions live in `Identity:TermsVersion/PrivacyVersion`
   (IdentityOptions) with no effective date, and API-10.9 is signed-in only. A build-time shared module checked by
   a test is two sources with a test, and drifts per environment (config can differ per deploy). → Add
   `Identity:PolicyEffectiveDates` (or a `{version, effectiveOn}` pair per policy) and a public, cacheable
   `GET /v1/legal/policies` (Identity, Contracts DTO) returning version + effective date + grievance officer block;
   the web pages read it with ISR/revalidate, Android Settings → Legal reads the same. Keeps "a page never shows a
   version users weren't asked to accept" true per environment. Name the endpoint in `ReqSec/03`. (LEG-04, CS-17)
6. **[MAJOR] §3 Idempotency guest scope:** the guest scope must not be the IP (NAT shares it) and must be the hashed
   device id of finding 1 (`anon:` + hash). Without a device id, reject with 400 `idempotency_key_required`-style
   error or fall back to IP-hash scope and say so. The filter change is in BuildingBlocks and touches every Idem
   endpoint: keep signed-in behaviour unchanged and add a test for both scopes and for a guest key replayed by a
   signed-in caller (different scope, no replay). The stored response holds the ticket number and nothing personal.
7. **[MAJOR] §4 Concurrency of assign/acknowledge/decide:** only `decision` names If-Match. → All three take If-Match
   (`version`), lock the row `FOR UPDATE`, check the state, bump `version`, append `grievance_history`, write the
   audit and the outbox event in the one transaction (CS-47), as `VerificationQueue.AssignAsync` does. Acknowledge
   and decide also take Idempotency-Key. Valid transitions: RECEIVED→ACKNOWLEDGED→IN_PROGRESS→RESOLVED|REJECTED;
   say whether decide from RECEIVED is allowed (it should be, and sets `acknowledged_at` too, so the ack SLA is not
   shown as breached on a resolved ticket). Who moves a ticket to IN_PROGRESS is unstated: make assign do it, or drop
   the state.
8. **[MAJOR] §4 Reuse of verification-queue code:** `VerificationQueue` lives in Provider's implementation and is
   bound to claims (`LockedCase`, `ClaimAuditSubject`); Support may not reference it (ARC-02.1). → Reuse the rules
   and the `IStaffQueries.HoldsRoleAsync` contract (Identity.Contracts), copy the small SLA-state calculation into
   Support (or lift it to SharedKernel only if it is truly identical), and reuse the admin-web components only.
9. **[MINOR] §4 Audit:** add `GRIEVANCE_ASSIGNED`, `GRIEVANCE_ACKNOWLEDGED`, `GRIEVANCE_DECIDED`,
   `GRIEVANCE_CONTACT_VIEWED` to `AuditActions` and `.All`; a target type `GRIEVANCE` and category `PRIVACY`. The
   Diff holds ids, statuses, reason codes only — never the note, description or contact (Diff allowlist). Audit
   rows outlive the grievance's anonymisation; that is fine because they carry no contact. (ARC-05, OPS-01.1)
10. **[MINOR] §3 SLA timers:** store `acknowledge_by`/`resolve_by` at insert from config (as drafted) so a config
    change never moves a promise already made; compute breach as `now > due AND *_at IS NULL`. Index
    `(status, resolve_by)` for the `slaBreach` filter and cursor on `(resolve_by, id)`. No timer job is needed in R0;
    if breach alerts are wanted, a worker job using `SKIP LOCKED`, idempotent, is the shape.
11. **[MINOR] §3 Ticket number:** 8 chars from a 31-char alphabet (~8.5×10^11) is enough; generate with
    `RandomNumberGenerator`, insert, catch unique violation `23505` on that index only and retry at most 3 times,
    inside a savepoint so the transaction (and its advisory locks) stays usable. Status lookup is by
    `ticket_number` case-insensitive: store upper-case, upper-case the input.
12. **[MINOR] §3 Retention:** "the retention job is reused" — there is no generic one (`PlatformRetention`,
    `ClaimEvidenceRetentionJob` are per-table). → Add `GrievanceRetentionJob` on `RecurringJobScheduler`: batch-
    limited, `SKIP LOCKED`, anonymises (nulls `*_enc`, hashes, `description`, `outcome_note`, `device_hash`,
    `ip_hash`; keeps category, status, dates) 1 year after `resolved_at`, config value. Also say what happens to an
    unresolved ticket and to a signed-in complainant's tickets on account deletion (unlink `user_id`, keep the
    ticket: it is a legal record) — security-privacy to confirm.
13. **[MINOR] §3 Outbox:** name the events and payloads: `GrievanceReceived`, `GrievanceStatusChanged`,
    `GrievanceDecided` with ticket id and status only (no contact); the ST-070 consumer decrypts at send time. No
    consumer exists now, so state that the events stay pending/are acknowledged by a no-op handler so the
    "oldest pending > 5 min" alert does not fire (check what `ClaimLinked` does and copy it).
14. **[MINOR] §2 Routes:** `/kn/legal/*` and `/kn/grievance` 308 → `/en/…` belongs in `web/src/middleware` (or
    `next.config` redirects) with a test; `LegalLinks` sends the app language, so this is required for R0. Add the
    `grievance-officer` page and the Android "Raise a grievance"/"Check a ticket" links to the same redirect test.
15. **[MINOR] §7 Slices — missing:** the device-id header in web and Android (finding 1) belongs in slice 1/3/4;
    the public policies endpoint (finding 5) in slice 1; `ReqSec/03` entries for the new endpoints, error codes,
    tables and audit actions; contract tests for the masked vs unmasked DTOs; coverage-map rows; security-privacy
    review of slice 1 before merge (guest PII, lookup oracle).
16. **[NIT] §3:** `targetType`/`targetId` must be both present or both absent; say so.

Follow-ups (non-blocking): move the guest IP bucket and ContactClicks to Valkey with ADR-08 hardening, as the
Program.cs comment plans, reusing whatever counter shape finding 2 settles on.

## 10. Changes after the architect review (§9) and the security review (`Docs/security/reviews/ST-080.md`)

These change §2–§7; where they differ, this section wins.

**Guest identity and limits (architect 1, 2, 6; security S-1):**
- **Device fingerprint:** the client sends `X-Device-Id`, a random UUID the web and Android keep. The server stores
  only `HMAC(pepper, normalised id)`, the way it already handles IPs.
  - A missing or malformed header counts as "no device": the IP limit still applies.
- **IP key:** the client IP as the trusted proxies resolve it (`TrustedProxies`); an IPv6 address is counted by its /64.
- **Limits are kept in the database, not per process:**
  - guests: 3 a day per device hash, 3 a day per IP key;
  - signed-in users: 10 a day per account;
  - a global cap on guest grievances per hour (config, provisional 200), with an alert log line when it is reached.
  
  They are counted from `support.grievances` rows under a transaction advisory lock per key, as `OtpLimits` does. Over
  the limit: 429 `rate_limited` with Retry-After. A race test runs two requests at the limit.
- **Guest Idempotency scope:** `anon:` + device hash (the IP when there is no device). Signed-in callers keep their
  scope. Both scopes are tested.

**Status lookup (architect 3, 4; security S-2, S-4):**
- It becomes `POST /v1/grievances/status` `{ ticketNumber, contact }`, so the contact stays out of URLs and logs.
- **The rule:**
  - A signed-in owner of the ticket needs only the number.
  - Everyone else needs the number and the contact.
  - Every miss (unknown ticket, wrong contact, someone else's ticket) gives the same 404 body, and the miss path does
    the same hash work, so the time doesn't reveal which.
- **Failure limits, in the database:**
  - 5 a ticket an hour;
  - 20 an IP key an hour;
  - 10 a contact hash an hour.
  
  Over any of them the answer is still 404.
- **Contact hashes:** `contact_email_hash` and `contact_phone_hash` are each an `HMAC(pepper, ticket number + normalised
  contact)`. Email is lower-cased and trimmed; a phone is normalised to E.164 by Identity's rules.

**Personal data (architect 4, 12; security S-5, S-6, S-7, S-8, S-10, S-11):**
- **Encrypted with `FieldEncryption` (AES-GCM, `key_version`):** contact email, contact phone, description and outcome
  note.
- **Grants:** the `support` schema is granted only to the app role.
- **Never written anywhere else:**
  - validation errors don't repeat input, and request bodies on these routes aren't logged;
  - audit diffs, history rows and outbox payloads hold ids, statuses and codes only;
  - the decision note is the audit `ReasonText`, masked by the writer (as in ST-052 S-14).
- **Staff view:** the contact is masked. Unmasking is a separate `POST …/{id}/reveal-contact` `{ reason }`: audited as
  `GRIEVANCE_CONTACT_REVEALED`, and limited per staff member per hour, as the GSTIN reveal is. The description is shown
  as plain text, with no HTML or auto-links. The target is looked up and shown to staff only; the complainant never
  learns whether it exists.
- **Retention:** `GrievanceRetentionJob` keeps a ticket 1 year after it is decided, then deletes the contact, its
  hashes, the description and the note, and keeps the category, the dates and the outcome. Account deletion
  anonymises the user's tickets the same way (`user_id` set to null).
  - Grievances are added to ReqSec/05 §4's retention table (with ST-086) and to the Privacy Notice.

**Staff rules (architect 7, 8, 9, 10; security S-9):**
- **States:** RECEIVED → ACKNOWLEDGED (acknowledge) → IN_PROGRESS (assign, or the first action of the assignee) →
  RESOLVED | REJECTED (decide).
  - A ticket may be decided straight from RECEIVED or ACKNOWLEDGED; deciding sets `acknowledged_at` too if it was
    missing.
- **Every action:** If-Match on `version`, a row lock, and the state change, history row, audit entry and outbox event
  in one transaction.
- **Conflict of interest (403 `conflict_of_interest`):** a staff member never handles a grievance they raised, one
  whose target user is them, or one about a business, branch, review or media item of a business they hold a role on.
  An ACCOUNT or PRIVACY grievance naming a staff member is PLATFORM_ADMIN only.
- **Reuse:** the staff-role check comes from Identity's contracts. The SLA calculation (due soon, overdue) is copied,
  small, into Support: the verification queue's code is in Provider and tied to claims.
- **SLA:** `acknowledge_by` and `resolve_by` are stored at creation and indexed for the `slaBreach` filter. No timer
  job.
- **Audit actions**, all added to `AuditActions.All`: GRIEVANCE_ASSIGNED, GRIEVANCE_ACKNOWLEDGED,
  GRIEVANCE_DECIDED and GRIEVANCE_CONTACT_REVEALED.
- **Outbox events:**
  - `GrievanceReceived`, `GrievanceAcknowledged` and `GrievanceDecided`;
  - payload: `{ grievanceId, ticketNumber, status, outcome? }`;
  - nothing consumes them yet (as with `ClaimLinked`); ST-070 delivers them.
  - **Security S-3, a condition for ST-070:** send only "your ticket changed, see the status page", at most one
    message a day per contact, under the SMS spend cap, and SMS only to a verified number.

**Policies (architect 5; security notes):**
- `IdentityOptions` gains an effective date per policy.
- A public `GET /v1/legal/policies` returns `{ type, version, effectiveDate }` for TERMS and PRIVACY, plus the
  Grievance Officer placeholders. The web pages and Android read it, so there is one source.
- Publishing the draft texts does not raise any version.
- The placeholder Grievance Officer email uses the project's own domain placeholder from config, never a real third
  party's domain.

**Smaller items:**
- **Ticket number:** made with `RandomNumberGenerator`, retried in a savepoint on a unique clash, stored upper-case and
  looked up case-insensitively (architect 11).
- **Targets:** `targetType` and `targetId` come together or not at all (architect 16).
- **`/kn/` → `/en/` (308)** only for `/kn/legal/{privacy,terms,grievance-officer}` and `/kn/grievance`, with a test;
  never an open redirect (architect 14).
- **Breach runbook:** it adds key rotation, a hold on logs, and grievance data in the data map.

**Slices, revised (architect 15):**
1. **Grievance API:**
   - migration 0050, the Support module, `POST /v1/grievances` and `POST /v1/grievances/status`;
   - device and IP keys, limits in the database, the guest Idempotency scope;
   - `GET /v1/legal/policies`, the retention job and account deletion;
   - ReqSec/03 entries noted for ST-086, contract tests, coverage-map rows, and a security review of the code.
2. **Staff queue API:** list, read, assign, acknowledge, decide, reveal contact; conflict of interest, audit and outbox.
3. **Web:** device id header, legal pages from the policies endpoint, the `/kn` redirect, the grievance form and
   status, and the admin console queue and case.
4. **Android:** device id header, Settings → Legal from the policies endpoint; and the breach runbook.
