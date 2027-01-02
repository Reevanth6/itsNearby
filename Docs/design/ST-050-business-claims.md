# ST-050 Create a business draft and claim it: design

Story: ST-050 (PROV-01..03, SM-02, INV-04, D004, D016). Requirements: 01 §4.2–4.3 and J03; 03 §2 (`provider.claims`,
`claim_evidence`, `verification_cases`, `claim_appeals`), API-40.1–40.4, API-40.18–40.23, API-60.1, EVT-06/07,
SM-02; 05 §2 (listing hijack, malicious uploads) and §4 (evidence retention). Status: DRAFT, for the architect and
security reviews and the owner's answers in §9 before any code.

Out of scope, with the story that owns it: the moderator's queue and decisions (API-90.x, ST-052), so no claim
reaches APPROVED in this story; branches, contacts and the branch-phone OTP (ST-051); the provider dashboard (ST-053);
ownership transfer of a VERIFIED listing (V2, D038); third-party listings (`third_party_place_id`; none are
imported yet).

## 1. Slices

Each slice is its own PR, green and reviewed on its own.

1. **Business drafts and claims without evidence.** Migration: `provider.claims`, `provider.claim_status_history`
   (append-only, the `history[]` of API-40.21). Endpoints: duplicate check (API-40.2), create draft business
   (API-40.3), list mine (API-40.1), get and patch a draft (API-40.4, draft creator only), create claim
   (API-40.18), list and get claims (API-40.21), withdraw (API-40.20).
2. **Evidence and submit**, in two PRs. 2a (built, #84): `media.media_assets`, uploads (API-60.1–60.3) and the
   scan; 2b (built): attach, the encrypted reference, submit and conflict groups (migration 0038). Provider reads
   files only through Media's `IMediaAssetLookup` contract. A GSTIN is AES-256-GCM with the evidence id and column
   as associated data and a `key_version` (`Security:FieldEncryption`, keys from the secret store, checked at
   startup). Submit locks the claimant, then the business, then the claim rows; a claim joins the conflict group of
   any pending claim on the business, and every claim it joins gets a new `version` and its case moves to the
   CONFLICT queue. The case is due `Provider:Claims:DecisionBusinessDays` (3) business days later (weekends skipped,
   holidays not yet). Attach checks the file before its transaction: safe while a READY file is never deleted;
   evidence retention (slice 3) must keep a file a claim holds. For security-privacy with slice 3: key rotation and
   re-encrypting old rows, and what `retention_until` holds. Migration: `media.media_assets`, `provider.claim_evidence`, `provider.verification_cases`.
   Upload for purpose `CLAIM_EVIDENCE` only (API-60.1) to private storage, malware scan in the worker, an encrypted
   reference (GSTIN), attach (API-40.19), submit (API-40.20) with the evidence rule, `ClaimSubmitted` through the
   outbox, a verification case and conflict grouping (PROV-03.3).
3. **After a decision.** Respond to an info request (API-40.22), appeal (API-40.23, `provider.claim_appeals`), the
   14-day expiry of INFO_REQUESTED (worker job), evidence retention (OD-11). Each can be tested by writing the
   decision a moderator would make straight to the table, until ST-052 gives the endpoint.
   Split in two PRs. 3a (built): respond, appeal and the expiry (migration 0039: `provider.claim_appeals` and the
   append-only `provider.claim_responses`). Respond locks the claim row, records the note and the evidence ids it
   points to (only evidence on this claim), moves the claim to IN_REVIEW and its case from WAITING_ON_CLAIMANT to
   OPEN. An appeal locks the claimant, then the claim row; a REJECTED claim may be appealed once per rejection
   within `Provider:Claims:AppealWindowDays` (30) of its decision (`appealable` on the claim read, else 422
   `appeal_not_allowed`), counts toward the open-claim limits, and moves the case to the APPEAL queue with a new
   due date. The hourly `provider.claim-expiry` job expires claims waiting `InfoRequestDays` (14) since their
   INFO_REQUESTED history row (`updated_at` can't date it: the DB-00.14 trigger moves it on every change), 100 a
   run with SKIP LOCKED, and closes their cases. 3b (built, migration 0040): the daily
   `provider.claim-evidence-retention` job dates each closed claim's evidence by the history row of its last move
   (`Provider:Claims` RejectedRetentionDays 365, ApprovedRetentionDays 1095 also for REVOKED, ClosedRetentionDays
   365 for WITHDRAWN and EXPIRED: OD-11 names no time for those, DEC-035), clears it when an appeal reopens
   the claim, and purges up to 100 due rows a run, one claimant at a time under the claimant lock: the encrypted
   reference is removed and `purged_at` set, the media id kept. Files no unpurged row holds go to Media in
   `ClaimEvidencePurged` (EVT-31); Media marks the claimant's own CLAIM_EVIDENCE files deleted and a
   `media.delete-object` job deletes each one's objects, the upload and the scan's copy (BUG-078). Attach now takes the claimant lock too, and refuses a file with a
   purged row (422 `evidence_not_ready`), so a file is never deleted while a claim holds it (raced in a test).
   `provider.claimant-deletion` consumes AccountDeletionRequested (EVT-04, security S-7): the user's open claims are
   WITHDRAWN (reason ACCOUNT_DELETED) and their cases closed, and their DRAFT businesses no claim verified are
   ARCHIVED; evidence keeps the claim retention. A claimant's withdraw now closes a submitted claim's case too.
   After the security review (S-10, S-11): Provider withdraws again on AccountClosed, which Identity publishes with
   the anonymisation; Media deletes claim evidence files no claim holds after `Media:UnheldEvidenceDays` (30,
   DEC-036) and at once on AccountClosed, under the claimant lock, asking Provider through `IClaimEvidenceHolds`;
   attach checks the file only once it holds that lock, on its own connection. The daily sweep queues one job per
   owner (keyset pages of owners), each in its own transaction, so owners whose files are all held never stop it.

## 2. Schema

Tables as 03 §2 names them, with these changes:
- `provider.claims` adds `relationship text NOT NULL CHECK (relationship IN ('OWNER','AUTHORIZED_REPRESENTATIVE'))`
  and `note text CHECK (char_length(note) <= 1000)` (API-40.18 asks for both; 03 §2 has no column for them).
- `provider.claim_status_history (id, claim_id, from_status, to_status, actor_user_id, reason_code, occurred_at)`,
  append-only (insert and select granted only), so the claimant's history and the audit don't depend on later
  updates.
- `media.assets (id, purpose, owner_user_id, business_id, object_key, mime_type, size_bytes, sha256, scan_status
  PENDING|CLEAN|INFECTED|FAILED, retention_until, created_at)`; evidence keys under the `evidence/` prefix, which is
  never public.
- `ux_claim_one_open_per_user` as 03 §2 (one open claim per user and business, PROV-01.3), plus a check in the
  same transaction for "at most 3 open claims per user" (a count under a row lock on the claimant, see §5).

Migration numbers: the next free numbers at merge time (ST-040 slice 2 may take some first).

## 3. Who may do what

| Action | Who | Otherwise |
|---|---|---|
| Duplicate check, create draft business | any signed-in user (C) | 401 |
| Read or patch a DRAFT business | its creator (`created_by`) while it has no OWNER | 404 (not 403: no hint it exists) |
| Create a claim | signed-in; target UNCLAIMED, NEVER_MANAGED, or the caller's own draft | VERIFIED → `409 ownership_transfer_required`; else 404 |
| Read, withdraw, attach, submit, respond, appeal | the claimant only | 404 |
| Upload `CLAIM_EVIDENCE` | the claimant of an open claim on that business | 404 |

Pending claimants never change a public listing (INV-04, PROV-02.1): a patch by a draft creator writes the draft
business only, and a claim on an existing listing gives no edit right at all in this story (the private draft
revision of PROV-02.1 comes with ST-053, which is the first screen that edits a claimed listing).

Create claim, submit and appeal take an `Idempotency-Key` (the ✓ in the Idem column of API-40.18/20/23). They need no
step-up OTP: 01 §1.3 lists step-up for ownership transfer, owner removal, owner grants, account deletion and admin
decisions only, and an approval still needs a moderator (corrected 2026-12-13; an earlier draft misread the column).

## 4. Duplicate check (PROV-01.1)

Candidates from published businesses and the caller's own drafts, at most 5, each with `claimable`:
- the phone, normalised to E.164, equal to a branch's public primary phone;
- the name with `similarity(display_name, :name) >= 0.6` (`ix_business_name_trgm`) and, when lat and lon are given,
  a published branch within 200 m;
- 01 also asks for address-token similarity: left out until ST-051 stores addresses (no data to compare).

The answer never holds a phone, an address or a private location (LOC-05): name, locality name, score, claimable.
`POST /v1/provider/businesses` reruns the check and returns `409 duplicate_business_suspected` with the candidates
unless `acknowledgeDuplicates=true`, which is stored (`businesses.duplicate_acknowledged_at`) for the moderator.
Rate limit: 30 checks per user per hour, so the check can't list the city's businesses.

## 5. Claims, concurrency and the state machine

- Each transition is one transaction: lock the claim row (`FOR UPDATE`), check the state against SM-02, update,
  insert the history row, write the outbox event and the audit row. A transition from a stale state returns
  `409 invalid_state_transition`.
- Creating a claim locks the claimant (`SELECT … FROM identity.users … FOR UPDATE` is another module's table, so
  instead a `pg_advisory_xact_lock(hashtext('claim:' || claimant))`) before the count of open claims, so two
  parallel creates can't both make the fourth claim. The unique index covers the same business.
- Conflict (PROV-03.3): on submit, under `pg_advisory_xact_lock(hashtext('claim-target:' || business_id))`, any
  other SUBMITTED, IN_REVIEW or INFO_REQUESTED claim on the business gets the same `conflict_group_id` and its case
  moves to queue CONFLICT. No claim is approved automatically.
- Rows are locked in one order everywhere: business, then claims by id, then the case.
- **The claimant lock comes before any of them** (`ProviderLocks.LockClaimantAsync`). A path that holds a claim or an
  evidence row never asks for it. Every path was traced on 2027-01-02 (BUG-106's review): all take it first, and a
  decision doesn't take it at all.

## 6. Evidence upload and scan (slice 2)

1. `POST /v1/media/uploads { purpose: CLAIM_EVIDENCE, businessId, mimeType, sizeBytes }`: PDF, JPEG or PNG, ≤ 10 MB
   (PROV-02.3, A-13), else 415 or 413; 20 uploads a day per user (429, security S-5). Returns a presigned PUT,
   valid 10 minutes, with the content type in the signature. S3 presigned PUTs can't bind the length, so
   `POST /v1/media/{id}/complete { sha256 }` checks the object exists at the declared size, sets UPLOADED and
   queues `media.scan` (dedup key per asset). A repeated complete changes nothing.
2. The worker job `media.scan` reads the object (≤ 10 MB, into memory once), checks its magic bytes against the
   declared type and its SHA-256 against the one sent, runs `IMalwareScanner`, and sets SM-07 `READY` or `BLOCKED`
   with `malware_detected` or `decode_failed` (a blocked object is deleted, the row kept). A scanner error throws,
   so the job runner retries; it is never taken as clean. The row is not locked during the scan (CS-45).
   The upload URL is still valid after complete, so the scan first copies the object server-side to `scanned/…`,
   a key no client has a URL for, checks only that copy (reading at most the declared size plus one byte) and
   points the asset at it; the upload key is deleted either way. A missing object is BLOCKED, so a retry after a
   lost commit ends (architect review of 2a). A PUT to the upload key after the scan would leave an object nothing
   references: the hourly purge deletes each scanned file's upload key once more an hour after its URL expired
   (`upload_key_swept_at`). A file marked deleted is marked unswept again, and the same purge deletes both of its
   objects that long after the deletion: a scan still running, a late PUT or a deletion job that gave up leaves
   nothing (BUG-078, migration 0089).
   Uploads never completed are purged hourly after 24 hours (`media.unfinished-upload-cleanup`). Adapters
   (DEC-032): S3 (SeaweedFS locally, Spaces later) and clamd over TCP; compose runs ClamAV under `--profile scan`.
3. `POST /v1/provider/claims/{id}/evidence` accepts only a CLEAN asset of the same claimant and business; at most
   5 per submission. A GSTIN is checked against the pattern of API-40.19 and stored encrypted (AES-GCM with
   `key_version`, key from config, DB-00.9); it is never returned.
4. Submit needs one document plus one storefront photo (API-40.20 default). The phone-OTP evidence waits for
   ST-051 (branch phones).

The claimant sees each evidence's type and status, never the file again (no download URL in this story). Moderator
access, with `EVIDENCE_VIEWED` audit, comes with ST-052.

## 7. Events and audit

`ClaimSubmitted` (EVT-06) on submit, through the outbox. Audit rows (ARC-05) in the same transaction for create,
submit, withdraw, respond and appeal. No consumer in this story: the admin queue is ST-052 and notifications come
later; the events are written so those stories need no backfill.

## 8. Tests

- Integration: each endpoint's happy path; each forbidden caller gets 404; SM-02 transitions, every illegal one
  409; the fourth open claim refused, including two creates raced on two connections (CS-48); conflict grouping
  under two parallel submits; AC-PROV-01 (duplicate warning), AC-PROV-02 (public profile unchanged while a claim
  is pending), the public scanner over responses (no phone, address, evidence).
- Slice 2: an oversize or wrong-type upload, an EICAR file marked INFECTED and refused at attach, a magic-byte
  mismatch, the GSTIN never in a response or a log.
- Unit: the state machine table, the evidence rule, the duplicate scoring.

## 9. Questions for the owner and the reviews

1. **Contact details in names and descriptions** (ST-040 security S-3). A business name or description that holds a
   phone number or an email would be shown to guests, who otherwise see contacts only after signing in (ADR-12).
   Options: (a) refuse such text on save with `422`, (b) accept it and let the moderator see it at review,
   (c) mask it on public display. Recommendation: (a), with a simple pattern for Indian phone numbers and emails.
2. **Storage.** Recommendation: a real S3 adapter for `IObjectStorage` now (SeaweedFS locally, Spaces later,
   ADR-04/15), so evidence is tested against the same API as production.
3. **Malware scanner.** Recommendation: a ClamAV container behind `IMalwareScanner` in compose (profile `scan`) and
   in CI for the EICAR test; the fake stays the default for local runs and is refused in Production (ARC-06.3).
4. **Phone-OTP evidence.** Recommendation: defer to ST-051, where branch phones are entered; until then the rule
   is one document plus one storefront photo.
5. **Who may claim an existing listing in V1.** No business is ADMIN_SEEDED yet. Recommendation: build it now (the
   seeding endpoint API-90.20 is near), and test it with seeded rows.

Owner answers (DEC-032, 2026-12-13): 1 (a), refuse on save; 2 and 3 yes, AWSSDK.S3 and ClamAV; evidence of a deleted
account follows the claim retention (security S-7). 4 and 5 as recommended.

## 10. Architect review (design, 2026-12-13)

Verdict: APPROVE WITH CHANGES

Summary: the slicing is sound. Each slice stands alone and is testable before ST-052, because a moderator's decision
can be written to the table in tests. The schema follows 03 §2, and the two added columns are ones API-40.18
already asks for. The concurrency plan is right in kind: row locks for transitions, transaction-scoped advisory
locks for the two counts the unique index can't express, and one lock order. Transaction-scoped advisory locks
are released at commit or rollback, so none can stay held. They are database locks, so they hold across API
replicas and the worker (CS-46). The changes below are about names, module boundaries and a missing step in the
upload flow. None is a blocker.

Findings (most severe first):
- [MAJOR] §6.3: Provider would read `media.assets` to check that an asset is CLEAN and belongs to the claimant. That
  reads another module's schema (ARC-02.3). → Add a query to `ItsNearby.Modules.Media.Contracts`, for example
  `IMediaAssetLookup.GetClaimEvidenceAsync(assetId, userId, businessId)`, which returns the asset's status. The
  attach transaction stores the id only. A scan that finishes later can't change an asset that was already
  accepted, because only CLEAN assets are accepted.
- [MAJOR] §6: the upload flow has no completion step, so the worker can't tell when the object has arrived.
  → Add `POST /v1/media/{id}/complete { sha256 }` (API-60.2). It checks that the object exists and that its size
  matches, then queues `media.scan` with `dedup_key = asset id` (ARC-04.6). Lease the scan job
  (`FOR UPDATE SKIP LOCKED`), so two workers never scan the same asset. Put a timeout on the scanner call, and when
  the scanner is down, retry with backoff rather than mark the asset CLEAN (ARC-06; repeat of lesson: For a loop
  that polls or retries). An asset that never completes is deleted with its object after 24 h.
- [MAJOR] §5: an illegal transition is `422 invalid_state_transition` in 03 (SM rules, the line after SM-02), not
  409. → Use 422. Keep 409 for `claim_already_open` and for the fourth open claim.
- [MAJOR] §7: `admin.audit_events` doesn't exist yet (ST-082). Identity leaves `TODO(R0, ST-082)` in the same
  place. → Say so in the design. Until then, `provider.claim_status_history` (append-only) is the trail for every
  transition. Each transition writes `TODO(R0, ST-082)` where the audit row will go.
- [MINOR] §3: `409 ownership_transfer_required` is not in 03's error table. → Add it to 03 §3 (409 row) in slice 1,
  citing PROV-01.2 and D038. Otherwise the names in this design and in 03 drift apart.
- [MINOR] §5: `hashtext('claim:' || id)` and `hashtext('claim-target:' || id)` share one 32-bit key space. A
  collision is safe (an extra wait), but it can't be traced. → Use the two-key form
  `pg_advisory_xact_lock(<namespace constant>, hashtext(id::text))`, with one documented constant per lock. Write
  down the order: claimant lock, then target lock, then rows. Today no path takes both, so this keeps it that way.
- [MINOR] §6.3 and §9.1: the GSTIN pattern and any phone or email pattern must reject a value with a line break
  or extra text. Anchor with `\A…\z`, not `^…$` (repeat of lesson: Read a validation pattern for what it lets
  through). → Test each pattern with a value that has a trailing `\n`.
- [MINOR] §2: the limit of 3 open claims per user is counted from `provider.claims` rows. → State that claim rows
  are never deleted, and that evidence retention deletes only the files and the encrypted reference, never the
  claim or its history. Otherwise the count can't drift (repeat of lesson: For a rule that is computed from stored
  rows).
- [NIT] §1 slice 3: "writing the decision a moderator would make straight to the table" belongs in a test helper.
  Name it (`ClaimTestData.DecideAsync`), so ST-052 can replace it.

§9 answers (architecture):
1. Contact text: (a) refuse on save is the simplest option and keeps the public DTO clean. This is the owner's and
   security's call.
2. Storage: agreed. An S3 adapter over AWSSDK.S3 (already the portable choice in ADR-04/15), with path-style
   addressing for SeaweedFS. Presigned PUTs are signed locally, so the API makes no network call to create one.
3. Scanner: agreed. ClamAV over `clamd` TCP (INSTREAM), in a compose profile and in the CI job for EICAR. The
   adapter has a timeout and a circuit breaker (ARC-06), and the worker, not the API, calls it.
4. Phone OTP evidence: agreed, defer to ST-051.
5. Claiming seeded listings: agreed, build it now and test it on seeded rows.

Traced in this review: 2 advisory locks (transaction-scoped, released on commit or rollback), row locks on the
claim and the case (one order), 1 transaction for each transition (state, history and outbox together), 1 worker
job with a lease, and 1 external adapter call outside any transaction. No in-process locks, caches or singletons
holding state.
