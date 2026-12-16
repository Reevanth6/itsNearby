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

The SLA durations are provisional config values: acknowledge in 24 h, resolve in 15 days (LEG-05 c).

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
