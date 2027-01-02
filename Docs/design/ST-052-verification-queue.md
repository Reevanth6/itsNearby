# ST-052 Admin verification queue: design

**Story:** ST-052. **Requirements:** 01 OPS-01, OPS-01.1–01.3, §4.3 (PROV-02, PROV-03.1–03.5, SM-02), J10;
02 §10 UX-AD-01..05, AD-01, AD-02/03, AD-08; 03 API-90.1–90.4, §3.11 audit actions, ARC-05.1; 05 §2 (insider
misuse). **Decisions:** DEC-037 (after ST-090 and ST-091, both in test). **Carried in:** security ST-050 S-6 (what
the moderator sees), the backlog note on role grants by the ops SQL step.

ST-050 lets a claimant submit a claim with evidence; its case waits in `provider.verification_cases` with a queue
and an SLA due date, and nobody can act on it. This story gives staff the queue, the case, a restricted evidence
viewer and the decisions, so a claim can end APPROVED and its claimant becomes the OWNER.

Out of scope, with the story that owns it: re-verification triggered by an admin (PROV-03.4, the REVERIFICATION
queue: ST-053, which first freezes provider editing); ownership transfer and the support exception (D038, V2);
other queues on AD-01 (reviews, media, reports: their stories); notifying the claimant by SMS (the events are
written here; NOTIF templates come with ST-070).

## 1. Slices

1. **Queue and case, read-only (backend).** API-90.1 list, API-90.2 case, API-90.3 assign, and the evidence viewer
   endpoint (§5). Every read is staff-only (`StaffAccess.ModeratorOrPlatformAdmin`, which since ST-091 needs a
   verified factor). No state changes except assignment.
2. **Decisions (backend).** API-90.4: approve, reject, request info, and the appeal decision; the effects of an
   approval (§6). Migration for the decision columns.
3. **Admin web.** AD-01 counts for the verification queue, AD-02 the list, AD-03 the case with the viewer and the
   decision form. ux-localization reviews it.
4. **Storefront geotag (S-6, third signal).** Read the GPS point from a storefront photo while the worker scans it,
   keep it encrypted, and show the distance band to the branch. Separate because it touches Media's scan step and
   adds a privacy question (§9 Q3).

## 2. Who may do what

| Action | Who | Otherwise |
|---|---|---|
| List cases, open a case, view evidence | MODERATOR or PLATFORM_ADMIN | 403 (the staff policy) |
| Assign to me / to someone | M/A; the assignee must hold a staff role | 422 `assignee_not_staff` |
| Decide a STANDARD case | MODERATOR or PLATFORM_ADMIN | — |
| Decide a CONFLICT, HIGH_RISK or APPEAL case | PLATFORM_ADMIN (API-90.4); a MODERATOR sees them read-only (A-6); checked in the handler from the session's roles | 403 `forbidden` |
| Decide any case | not the claimant, not someone holding a role on the business (OPS-01: "cannot decide own-related cases") | 403 `conflict_of_interest` |
| Decide an appeal | not the staff member who decided the rejection (PROV-03.2) | 403 `conflict_of_interest` |
| Decide | only the case's assignee; deciding an unassigned case assigns it first in the same transaction | 409 `case_assigned_to_other` |

Role checks on a business and a staff assignee go through an Identity contract (`IRoleQueries`) on the caller's
connection, not a read of `identity.role_assignments` (A-3).

Opening a case by a staff member who is its claimant returns 403 too: they must not see what the other side of a
conflict sent.

## 3. Queue (API-90.1)

`GET /v1/admin/verification/cases?queue&status&assignee=me|none|any&cursor&limit` → items
`{ caseId, claimId, queue, status, priority, slaDueAt, slaState: ON_TRACK|DUE_SOON|BREACHED, businessName,
claimType, submittedAt, assignee: { id, isMe } | null, evidenceCount, hasConflict }`. Ordered by `sla_due_at`, then
id (cursor on both). Default: open statuses (OPEN, ASSIGNED). DUE_SOON is the last business day before the due
date. No claimant phone or name in the list (UX-AD-05: masked by default); the case shows the masked phone.

`GET /v1/admin/verification/summary` → counts per queue and per SLA state (AD-01). One query over
`ix_vcase_queue`.

## 4. Case (API-90.2)

`GET /v1/admin/verification/cases/{id}`:
- **claim:** type, relationship, status, note, submitted and decided times, reason code and note, version;
- **claimant:** user id, masked phone (last 4), account age, the claimant's other claims (open and past, with
  status and business name) — S-6;
- **business:** name, locality, category, verification, publication and management status, whether it is the
  claimant's own draft, `duplicateAcknowledgedAt` and the candidates the creator dismissed (S-6), public phones;
- **evidence:** id, type, status, content type, size, scan result, uploaded at. A GSTIN reference shows only after
  "Reveal" (UX-AD-05), through the evidence viewer endpoint, audited. No file URL in the case;
- **conflicts:** the other claims in the conflict group (claimant masked, status, submitted at);
- **history:** `claim_status_history`, responses and appeals, oldest first;
- **risk signals:** computed at read, not stored: draft created less than 24 h before submit; claimant's account
  under 7 days; phone OTP evidence missing; a dismissed duplicate; the claimant's earlier REJECTED claims. Each is a
  code, never a score (no `risk_score` written in this story).

## 5. Evidence viewer (UX-AD-04)

`POST /v1/admin/verification/cases/{id}/evidence/{evidenceId}/view` `{ reveal?: "reference" }` writes
`EVIDENCE_VIEWED` (PRIVACY, target EVIDENCE, diff `{ evidenceType, reveal }`) and returns either the decrypted
reference or a one-use view id bound to the session, valid 60 s. `GET …/evidence/{evidenceId}/content?view=<id>`
then streams the object through the API under the staff session (security S-1): `Cache-Control: no-store`,
`Content-Disposition: inline`, `X-Content-Type-Options: nosniff`, `Content-Security-Policy: sandbox`. No storage
URL leaves the server. A POST opens it, so a prefetch or a log line can't. At most `Admin:EvidenceViewsPerHour`
(60) views per staff member, then 429 and an Error log (S-3). The web viewer shows the file in an iframe or img with a
watermark overlay of the staff member's id and the time, and no download button. A watermark drawn by the browser
is a deterrent, not a control (§9 Q2).

A purged evidence row (retention, ST-050 slice 3) answers 410 `evidence_purged`. How long the views' rows are kept: §32.

## 6. Decisions (slice 2, API-90.4)

`POST /v1/admin/verification/{caseId}/decision` with `Idempotency-Key` and `If-Match` (the claim's version):
`{ decision: APPROVE|REJECT|REQUEST_INFO, reasonCode, note, evidenceDecisions: [{ evidenceId, status }] }`.
`REVOKE` belongs to re-verification (ST-053) and answers 422 here. An appeal case takes `UPHOLD|DENY`
(`CLAIM_APPEAL_DECIDED`): uphold sends the claim back to IN_REVIEW in the APPEAL queue, deny makes the rejection
final.

One transaction, in the one order of §8 (architect A-1):
1. take the business advisory lock (`ProviderLocks.LockBusinessAsync`), then every open claim in the conflict
   group `FOR UPDATE` by id, then their cases; the business row is updated last;
2. check the state against SM-02, the rules of §2, and `If-Match`;
3. **approve:** claim APPROVED; case DECIDED; business `verification_status` VERIFIED, `verified_at`,
   `management_status` MANAGED (publication is unchanged: publishing is the owner's move, ST-053);
   `business_status_history` rows; every other open
   claim in the conflict group REJECTED with `CONFLICT_RESOLVED` (not appealable: see §18), their cases DECIDED;
   outbox `ProviderVerified` and `ClaimApproved`. Identity consumes `ProviderVerified` and grants OWNER (03 §1.2's
   table: "Identity consumes ProviderVerified (grant owner)"). The consumer (architect A-2) inserts with
   `ON CONFLICT DO NOTHING` on `ux_role_scoped_active`, writes `ROLE_GRANTED` (SERVICE on behalf of the moderator,
   the decision's correlation id) in its transaction, and grants nothing to a user deleted since, auditing the skip;
4. **reject:** reason from PROV-03.1; no business change (A-4: a listing never reads "rejected" because one
   claimant failed); note visible to the claimant, so the form says so; `ClaimRejected`;
5. **request info:** claim INFO_REQUESTED, case WAITING_ON_CLAIMANT, the expiry clock of ST-050 starts; the note
   is the question to the claimant;
6. evidence decisions set `status`, `reviewed_by`, `reviewed_at` on this claim's rows only;
7. audit `CLAIM_DECIDED` (OWNERSHIP) with `{ from, to, decision, conflictRejected: n }`, one per claim moved, one
   correlation id.

A note is 10–1000 characters for REJECT and REQUEST_INFO (OPS-01.3), optional for APPROVE. Reason codes are a
closed list per decision; an unknown one is 422.

## 7. Schema (slice 2)

Migration 0045: `provider.business_status_history` as 03 §2 (A-4); `verification_cases.sla_due_at` NOT NULL
(A-7; every case gets one at submit). `provider.claims` gains nothing (decision columns exist). `provider.claim_appeals` uses its
`decided_by`, `decided_at`, `decision_note`. `provider.verification_cases` gains `assigned_at timestamptz` and
`decided_at timestamptz`. `identity.role_assignments` gets the OWNER row from the consumer, with
`granted_reason = 'CLAIM_APPROVED'` and `granted_by` the moderator.

## 8. Concurrency and other processes

**One order for every claim path (A-1):** claimant advisory lock → business advisory lock → claim rows by id →
case rows → business row. Create, attach, appeal, retention and deletion take the claimant lock; submit and the
decision take the business lock; deletion and the decision update the business row last; the draft patch takes
the business row alone. Nothing takes a business row before a claim row.

- Two moderators deciding one case: the case row lock and `If-Match` let one through; the other gets 409
  `version_mismatch`. Tested with two connections.
- Two claims in one conflict group decided at once: both lock the business first, so they serialise; the second
  finds its claim already REJECTED (`CONFLICT_RESOLVED`) and gets 409.
- A claimant withdrawing while a moderator approves: both reach the claim row; the second sees the new status and
  refuses.
- Claimant deletion while a moderator approves the claim on the claimant's draft: both take the claim row before
  the business row; whichever is second sees the claim's new status. Tested gated, both orders, no `40P01`.
- The expiry job and request-info: the job skips claims whose row it can't lock (`SKIP LOCKED`), as it does today.
- Assign: `UPDATE … WHERE id = @id AND (assigned_to IS NULL OR @force)`; a race leaves one assignee.

## 9. Questions

1. **The OWNER grant, synchronous or by event?** Recommendation: the outbox event, as 03 §1.2 says; the approval
   commits with its event, and the role follows within seconds. The provider web shows "Verification approved:
   setting up your access" until the role arrives.
2. **Watermark.** A browser overlay can be cropped. A server-side watermark means re-encoding every image and PDF.
   Recommendation: the overlay now, and every view audited; revisit with the pen test.
3. **Geotag (slice 4).** Keeping the photo's GPS point is new personal data (DPDP minimisation). Recommendation:
   store only the distance band to the branch (`<100 m`, `<1 km`, `>1 km`, `none`), computed by the worker at scan,
   and strip EXIF from the stored file.
4. **Role grants by the ops SQL step** (backlog note) write no audit. Recommendation: a worker command
   `staff-role grant|revoke` like `staff-factor`, with `ROLE_GRANTED`/`ROLE_REVOKED`, in slice 2, so the first
   moderators are granted with an audit row.

## 10. Tests

- Integration: every endpoint × a non-staff user (403), a staff user without a verified factor (403), the
  claimant as staff (403 `conflict_of_interest`); queue filters, ordering and cursor; summary counts; the viewer
  writes one `EVIDENCE_VIEWED` per call and the URL expires; purged evidence 410.
- Decisions: each SM-02 move and each refused move (422 `invalid_state_transition`); the conflict group rejected on
  approval; the appeal reviewer rule; two moderators at once; withdraw against approve; the OWNER grant by the
  consumer, once, after a replay.
- Web: the states of AD-01/02/03 (loading, empty, error, offline), the viewer without a download, the decision
  form's reason codes and note rules.

## 11. Architect review (design, 2026-12-15)

**Verdict: REJECT as written** (one BLOCKER, a deadlock in the decision's lock order); the rest is sound. With
A-1 fixed and the MAJORs taken, APPROVE.

Traced: every path that locks a claim, a case or a business (create, attach, submit, respond, appeal, withdraw,
the expiry job, the retention purge, claimant deletion, the draft patch) against the decision and assign; the
OWNER grant across the API and the worker. Lessons checked: rows a purge deletes (evidence retention vs the
viewer), triggers on `provider.claims` and `provider.businesses` (DB-00.14 bumps `version` on both, so no finding
asks for one).

**What the code does today.** Every claim path takes `pg_advisory_xact_lock` on the claimant (50 001) first;
submit then the business (50 002); then claim rows `FOR UPDATE` by id; then the case. Claimant deletion
(`ClaimantDeletion`) locks the claimant, the user's open claims by id, and only then `UPDATE provider.businesses`
(archiving drafts). The draft patch locks the business row alone. Nothing takes a business row before a claim row.

Findings:
- **[BLOCKER] A-1 §6 step 1, lock order.** "Lock the business row and every open claim" puts the business *row*
  before the claim rows. Claimant deletion takes claim rows before business rows: deletion holds claim C (on its
  draft B) and waits for B's row; the decision holds B's row and waits for C → `40P01`. → The decision takes the
  business advisory lock (`ProviderLocks.LockBusinessAsync`, as submit does), then the group's claims by id
  `FOR UPDATE`, then their cases, and updates the business row last. Write the order in §8 as the one order for
  every claim path, with the deletion and draft-patch rows named. Test: deletion and approval of the same draft's
  claim on two connections, gated, both orders; no `40P01`, one wins. (CS-45, CS-48)
- **[MAJOR] A-2 §6 step 3, the OWNER grant consumer.** Not specified enough to be safe across processes:
  (a) idempotent on the unique scoped-role index (`ON CONFLICT DO NOTHING` on `ux_role_scoped_active`), not on
  "the claim id" alone; (b) it writes `ROLE_GRANTED` (actor SERVICE on behalf of the moderator, same correlation
  id as the decision) in its transaction; (c) a claimant deleted between the approval and the delivery gets no role:
  the consumer checks the user's status and audits the skip. Test each, plus a replay. (ARC-04, ARC-05.1, CS-46)
- **[MAJOR] A-3 §2, cross-module reads.** "Holds a role on the business" and "the assignee holds a staff role" read
  `identity.role_assignments` from Provider. → An Identity contract (`IRoleQueries.HoldsAnyRoleOnBusinessAsync`,
  `IsStaffAsync`) on the caller's connection, like `IAuditLog`. (ARC-02.1, ARC-02.3)
- **[MAJOR] A-4 §6 step 3 and §7, business statuses.** `provider.business_status_history` has no migration yet, and
  submit never sets `verification_status = 'PENDING'`, so the reject path's business move is undefined. → Migration
  0045 creates the history table as 03 §2. Approve: VERIFIED, MANAGED. Reject, info request: no business change
  (UNVERIFIED stays; a public listing must not read "rejected" because one claimant failed). Drop "publish the
  draft if its checklist passes": publication is the owner's move in ST-053, and there is no checklist yet.
- **[MINOR] A-5 §5, viewer vs retention.** Evidence is purged only after a claim closes, and an APPEAL or
  INFO_REQUESTED claim is open, so the viewer can't race the purge on a live case. A closed case opened later may
  find the row purged: the 410 covers it. The presign happens after the commit; if it fails, the audit says
  "viewed" for a view that didn't happen. Accept (over-audit is the safe side) and say so.
- **[MINOR] A-6 §3, PLATFORM_ADMIN-only queues.** The staff policy admits both roles, so the queue check is in the
  handler from the session's role claims; say that a MODERATOR still *sees* CONFLICT and APPEAL cases (read) and
  only the decision is refused, or filter them out. Recommendation: they see them, read-only, with the reason.
- **[MINOR] A-7 §3, cursor.** `(sla_due_at, id)` is right; `sla_due_at` is nullable in 03 §2. → Order with
  `NULLS LAST` and encode the null in the cursor, or make it NOT NULL in 0045 (every case today gets one at submit).

Concurrency, traced: decide vs decide (case row + `If-Match`: one wins, tested); decide vs submit of a new claim on
the same business (both take the business advisory lock: serial); decide vs withdraw, respond, appeal (claim row:
serial, the loser sees the new status); decide vs expiry (`SKIP LOCKED`: the job skips a claim the decision holds);
decide vs retention purge (A-5); assign vs assign (conditional UPDATE: one row); assign vs decide (case row). One
transaction per decision holds state, history, outbox and audit (CS-47).

§9 answers: **Q1** the event, as 03 §1.2, with A-2. **Q2** overlay now; it is security's call. **Q3** distance band
only, as recommended; security to confirm. **Q4** yes, in slice 2, with the same SYSTEM-actor and `--force` rules
as `staff-factor`.

## 12. Changes after the architect review

A-1: §6 step 1 and the order in §8. A-2: §6 step 3. A-3: §2. A-4: §6 steps 3–4, §7. A-5: accepted as written
(over-audit is the safe side). A-6: §2. A-7: §7. Re-checked by the architect: **APPROVE**.

## 13. Changes after the security review

S-1: §5, the file is streamed by the API, no presigned URL. S-2: claims on a published listing without phone-match
evidence, or with a dismissed duplicate, are routed to HIGH_RISK at submit (slice 2). S-3: §5, the view limit.
S-4: the PLATFORM_ADMIN check reads the role live through `IRoleQueries` (slice 2). S-5: an internal note beside
the claimant's note (slices 2–3). S-6: EXIF stripped in slice 4.

## 14. Slice 1 as built

- Migration 0045: `verification_cases.assigned_at`, `sla_due_at` NOT NULL (A-7), `provider.evidence_views` (one row
  per view and per reference reveal: the one-use view and the hourly count, S-1, S-3), and `ix_vcase_open_due`.
- Contracts: Identity's `IStaffQueries` (live role checks, masked user summaries; A-3, S-4) and Media's
  `IStoredEvidence` (a clean claim evidence file's bytes; no storage key leaves Media).
- Assign audits `CASE_ASSIGNED` (added to 03 §3.11) and moves a SUBMITTED claim to IN_REVIEW with a history row.
  It locks the claim row, then the case, as §8 orders.
- The view limit is `Provider:Claims:EvidenceViewsPerHour` (60), next to the other claim review settings, rather
  than the `Admin:` section S-3 named: Provider owns the viewer.
- Deviation from §4: the duplicates the creator dismissed are shown as the time they were dismissed
  (`duplicateAcknowledgedAt`, risk signal `DUPLICATE_DISMISSED`); the candidates themselves were never stored.
  Slice 2 re-runs the duplicate check for the case, if the moderators want the names.
- For slice 3: the file response has `Content-Security-Policy: sandbox`, so the console fetches it with the
  session and shows images in `<img>` and PDFs from a blob URL; a sandboxed frame can't run the browser's PDF viewer.

## 15. Slice 2 as built (2026-12-15)

- `POST /v1/admin/verification/{caseId}/decision` (API-90.4): `VerificationDecider` checks and locks in the §8 order
  (business advisory lock → the business's pending claims by id → their cases by id → the business row), then
  `DecisionWrites` applies the decision. Idempotency-Key required; If-Match on the claim version (428 without, 412 stale).
- Checks: case OPEN or ASSIGNED; UPHOLD/DENY only on an APPEALED claim; conflict of interest (any claimant of the
  group, any role on the business); CONFLICT, HIGH_RISK and APPEAL need a live PLATFORM_ADMIN (S-4); on APPEAL the
  final decider can't review (`claims.decided_by`, set only by APPROVED or REJECTED); a case assigned to another → 409.
- APPROVE: business VERIFIED and MANAGED with two `business_status_history` rows; the group's other pending claims
  REJECTED with CONFLICT_RESOLVED and their cases CLOSED; `ProviderVerified` and `ClaimDecided` in the outbox.
- Internal notes go to `provider.verification_case_notes` (S-5). The claimant reads the note as `decisionNote` on a
  REJECTED claim (owner, 2026-12-15), on an APPROVED one and after an upheld appeal (BUG-045), and as `infoRequested`
  while information is requested.
- Identity's `OwnerRoleGrant` consumer grants OWNER on `ProviderVerified`; a user no longer ACTIVE (or unknown) gets
  no role and `ROLE_GRANT_SKIPPED` is audited (added to 03).
- S-2 at submit: CONFLICT if grouped; else HIGH_RISK for someone else's published listing without a business-phone
  match, or a draft made despite a duplicate warning; else STANDARD.
- Coverage 100% lines and branches (3128 branches).

## 16. Follow-up after slice 1 (architect review, 2026-12-15)

The commit hook reviewed slice 1's code when main was merged into the ST-091 follow-up branch (#105):

- **[MAJOR] OPS-01:** assign checked the claimant and business roles, but not the rival claimants of the case's
  conflict group, which the case read and the evidence viewer do check; a rival claimant on staff could hold a case
  they then can't open. Now one check, `CaseParticipants.IsPartOfCaseAsync`, serves all three.
- **[MINOR] §8:** assign was last-wins, without the conditional §8 asked for. Now a case someone else holds moves
  only with `reassign: true` in the API-90.3 body (else 409 `case_assigned_to_other`); its holder may hand it on.
  The audit diff names `previousAssigneeId`; assigning a case to the person who has it writes nothing. Two staff taking a case at once: the claim row makes them take turns,
  and the second gets 409 (tested gated).
- **[MINOR]** Migration 0047: `evidence_views.evidence_id` is `ON DELETE CASCADE`, so a later hard delete of
  evidence (DB-01.4) doesn't fail on a one-use view.
- **[MINOR]** `EvidenceViewer.OpenAsync` says why the view is spent before storage is read (S-1, S-3).

## 17. Slice 2b as built (2026-12-15)

`ItsNearby.Worker staff-role grant|revoke <userId> MODERATOR|PLATFORM_ADMIN <REASON_CODE> [--force]` (§9 Q4)
replaces the ops SQL step. It locks the user's row first, as `staff-factor` does; a grant needs an ACTIVE account and
is refused when the role is already held; a revoke of the last Platform Admin needs `--force` (the admins' rows are
locked, so two revokes at once can't both pass). Each writes `ROLE_GRANTED` or `ROLE_REVOKED` (SECURITY, SYSTEM
actor, the reason code) in its transaction. Staff access ends on the next request, as the policy reads roles live.

## 18. Follow-up after slice 2 (architect review, 2026-12-15)

The commit hook reviewed slice 2's code when main was merged into the slice 1 follow-up (#107):

- **[MINOR] EVT-07:** an upheld appeal published no `ClaimDecided`, so the claimant would never hear of it. Every
  decision now announces itself; an upheld one with status `IN_REVIEW` and its reason code.
- **[MINOR] D038, PROV-03.2:** a rejected claim stayed appealable after another claim verified the business, so it
  could be reopened against a verified business. A claim is now appealable only while its business is not VERIFIED
  (`ClaimAppeals.IsAppealableSql`, so the claim read shows it), as creating a claim already required; this covers the
  `CONFLICT_RESOLVED` rivals too, which §6 had called appealable. An appeal reads the business without its lock, so
  one can land just after an approval: the decision refuses APPROVE on a VERIFIED business with 409
  `ownership_transfer_required`, checked after who may decide (someone part of the case still gets
  `conflict_of_interest`). `ClaimDecided`'s status is APPROVED, REJECTED, INFO_REQUESTED or IN_REVIEW.
- **[MINOR] API-01.3:** the draft update's 428 now says `precondition_required`. 03's error table names it, and no
  client sends `If-Match` yet, so nothing depended on the old `validation_failed`.
- **[MINOR] ARC-05.1:** the finding that a skipped OWNER grant is audited on every redelivery does not hold: the
  delivery job records the event in `platform.inbox_consumptions` in the consumer's transaction, so a handled event
  never runs again. `OwnerRoleGrant`'s comment now says so.
- **[NIT]** The decision endpoint reads If-Match with `ProviderEndpoints.VersionOf`.

## 19. Slice 4: the storefront geotag (design, 2026-12-16)

The third signal of S-6 and §9 Q3: staff see how far a storefront photo was taken from the business's storefront,
as a band; the point itself is never stored, logged or put in an event, and the stored file carries no EXIF.

**Facts that shape it.** Evidence is attached only once its file is READY (ClaimEvidenceService), so the scan runs
before Provider knows which claim the file is for. The upload request (API-60.1) already carries `businessId`,
which `MediaUploadService` ignores today. Evidence files are JPEG, PNG or PDF (the signature check); HEIC and WebP
are in the column's list but refused at upload. The service is not launched: no real claim evidence is stored yet.

**Flow.**
1. *Upload (API-60.1):* the optional `businessId` is kept as `media_assets.subject_business_id` (new column; not
   `owner_business_id`, which means the business owns the file). Nothing is checked against it here: the claimant
   may not own the business yet, and step 3 never trusts it alone.
2. *Scan (`MediaScanJob`), after the copy, hash and malware checks pass, for a JPEG or PNG:*
   - read the EXIF GPS point in memory (`ExifGps`, below);
   - if the asset has a subject business, read that business's storefront points through a new Provider contract
     `IStorefrontPoints.ForBusinessAsync(businessId)`: the `public_point` of its STOREFRONT and HYBRID branches,
     which are public data already; a service-area-only branch has none, and its private location is never read;
   - the band is the distance to the nearest point: `WITHIN_100_M`, `WITHIN_1_KM`, `OVER_1_KM`; `NO_GPS` when the
     photo has none (never a risk by itself, as security said); `NO_STOREFRONT` when the business has no point;
     `NOT_MEASURED` with no subject business; null for PDFs;
   - strip the metadata (`MetadataStripper`, below) and write the stripped bytes to the scanned key, then set
     `size_bytes` and `content_sha256` to the stripped file's and `geotag_band` and `geotag_business_id` (the
     business it was measured against) in the same final UPDATE as READY. The point goes out of scope there.
3. *Attach (API-50.x evidence):* Provider copies the band into `claim_evidence.geotag_band` only when
   `geotag_business_id` is the claim's business; otherwise `NOT_MEASURED`. So a photo uploaded naming business A
   and attached to a claim on B shows nothing misleading. `IMediaAssetLookup`'s summary gains `GeotagBand` and
   `GeotagBusinessId`.
4. *Case (API-90.2):* each evidence item carries `geotagBand`; the admin web shows it beside a storefront photo
   ("Taken within 100 m of the storefront", "No location in the photo"…). It is staff-only, like the risk
   signals. `OVER_1_KM` also becomes the risk signal `GEOTAG_FAR`.

**EXIF.** `ExifGps` reads the GPS IFD from a JPEG APP1 `Exif` segment or a PNG `eXIf` chunk: TIFF header, IFD0's
GPS pointer, then GPSLatitude/Longitude and their refs as rationals. Every offset is bounds-checked against the
segment, at most 1 000 IFD entries are read, and any malformed structure means `NO_GPS` (never a throw that would
retry the job). `MetadataStripper` rewrites a JPEG without its APP1–APP15 and COM segments (keeping APP0 JFIF and
the image data), and a PNG without `eXIf`, `tEXt`, `iTXt`, `zTXt` and `tIME` chunks. A file it cannot walk is
BLOCKED `decode_failed`, as a bad signature is. Both are ~100 lines of hand-written parsing over the bytes the scan
already holds; no imaging library (ImageSharp's licence is not Apache/MIT, and re-encoding would change the image
staff judge). MetadataExtractor (Apache-2.0) was the alternative for reading; two small walkers over two formats
are less to keep current than a dependency that parses thirty.

**Stored evidence (S-6's "once").** Nothing real is stored before launch, so no backfill: files from before this
slice keep a null band ("not measured") and test data is purged by retention. If that changes before launch, a
worker command can run the same strip.

**Schema (migration 0048).** `media.media_assets`: `subject_business_id uuid`, `geotag_band text` and
`geotag_business_id uuid`, with a CHECK on the band values. `provider.claim_evidence`: `geotag_band text`, same
CHECK. Additive only.

**Concurrency.** The scan reads the storefront points on its own connection before the final UPDATE, no row
locked (as the file reads, CS-45); a branch moved in between changes a band by at most the move, which is
acceptable for a signal. The final UPDATE stays conditional on UPLOADED, so a second scan does nothing.

**Tests.** ExifGps and MetadataStripper on crafted JPEG and PNG bytes: a point, south and west refs, no GPS,
truncated and looping IFDs, offsets out of range; the stripped file has no EXIF/text and the same image segments.
The scan job end to end against Postgres with a published storefront branch: each band, a hash and size that
match the stripped bytes, no point in any log. Attach: band copied for the same business, `NOT_MEASURED` for
another. The case read and the admin web show the band.

**Questions.** Q5: is `NOT_MEASURED` for a photo uploaded without `businessId` right, or should the provider web
always send it for claim evidence (it can: the claim's business is known when the claimant uploads)?
Recommendation: the web always sends it; the API keeps it optional.

## 20. Architect review of §19 (2026-12-16)

**Verdict: APPROVE WITH CHANGES.**

The flow fits the boundaries: Media already references `Provider.Contracts`, the storefront points it reads are
public data, the band is computed in Media's memory, and Provider copies it only for the business it was measured
against. Evidence has one insert path (`ClaimEvidenceService.AttachAsync`; a response references evidence already
attached), so step 3 covers every way a file reaches a claim. Hand-written parsing is the right call for two
formats whose structure is a list of length-prefixed blocks, as long as it is an allowlist and bounds-checked.
Traced: no new lock or transaction; one extra read in the scan; the final UPDATE stays conditional on UPLOADED, so
two workers scanning the same file still write once. A crash after writing the stripped object and before the
UPDATE behaves as today: the retry finds the upload key gone and blocks it.

Findings:
- **[MAJOR] JPEG strip list.** Dropping every APP1–APP15 segment drops APP2 `ICC_PROFILE` and APP14 `Adobe`, which
  change how the image decodes (an Adobe CMYK JPEG without APP14 shows wrong colours), so staff would judge a
  different picture. → An allowlist: keep SOI, APP0 JFIF, APP2 ICC_PROFILE, APP14 Adobe, DQT, DHT, SOF*, DRI, SOS
  with its entropy data, EOI; drop the rest (APP1 Exif and XMP, APP13 IPTC, COM, vendor APPs). Same for PNG: keep
  critical chunks and `PLTE`, `tRNS`, `gAMA`, `cHRM`, `sRGB`, `iCCP`, `sBIT`, `pHYs`, `bKGD`; drop everything else.
- **[MAJOR] The worker builds the new contract.** The scan runs in the worker, so `IStorefrontPoints`'s
  implementation must be registered there, and a test must run the scan through the worker host's own
  registrations. (architect lesson: "For a new entry point, trace its services to the host's registrations")
- **[MINOR] One connection.** `IStorefrontPoints` takes the caller's connection and transaction, as
  `IMediaAssetLookup` does, rather than opening a second pooled connection inside the job (CS-45).
- **[MINOR] The distance is computed in C#** (haversine over the returned points), not by passing the photo's
  point to a PostGIS query, so the point is never a statement parameter a slow-query log could keep.
- **[MINOR] Thresholds in configuration.** 100 m and 1 km are provisional values: `MediaOptions.GeotagNearMetres`
  and `GeotagFarMetres`, defaults as written.
- **[MINOR] The hash.** `content_sha256` becomes the stripped file's hash; say so in the column comment and in
  `IStoredEvidence`, so no one later compares it with what the client sent.

**Q5:** agreed. The API keeps `businessId` optional; every client that uploads claim evidence sends the claim's
business. The provider web has no claim screens yet, so this lands with them; until then uploads read
`NOT_MEASURED`.

## 21. Changes after the architect review

All six findings are taken into §19 as written in §20: the strip is an allowlist for JPEG and PNG; the worker
registers `IStorefrontPoints` and a test scans through the worker host; the contract reads on the job's
connection and transaction; the distance is computed in C#; the thresholds are `MediaOptions` settings; the hash
column documents that it is the stripped file's. Q5 as answered.

## 22. Changes after the security review of slice 4

S-7: APP2 is kept only as `ICC_PROFILE`, and nothing after the main image's EOI (JPEG) or `IEND` (PNG) is written.
S-8: the staff label reads "Location recorded in the photo (can be edited): within 100 m of the storefront", and
the band is never a reason code. S-9: no claimant or media DTO carries the band; a test checks it. S-10: a
launch-readiness row, no stored evidence image without a band at go-live.

## 23. Slice 4 as built (2026-12-16)

- Migration 0048: `media.media_assets.subject_business_id`, `geotag_band`, `geotag_business_id`; a comment on
  `content_sha256` (the stored file's after a clean scan); `provider.claim_evidence.geotag_band`.
- Media: `ExifGps` (the point, in memory), `JpegSegments`/`PngChunks` (bounds-checked walkers), `MetadataStripper`
  (the allowlists of §20 and S-7), `GeotagBands` (haversine; `Media:GeotagNearMetres` 100, `GeotagFarMetres`
  1000). `MediaScanJob` scans, measures, strips and writes the stripped bytes with `IObjectStorage.PutAsync` (new),
  then records READY with the stripped size and hash and the band, in the one conditional UPDATE.
- Provider: `IStorefrontPoints` (contract) and `StorefrontPoints`, registered with the worker's jobs; attach copies
  a storefront photo's band only for the business it was measured against; the case's evidence carries
  `geotagBand`, and `OVER_1_KM` adds the risk signal `GEOTAG_FAR`.
- Admin web: beside a storefront photo, "Location recorded in the photo (can be edited): within 100 m of the
  storefront" (S-8).
- Tests: `PhotoMetadataTests` (reader, walkers, strip, bands, with malformed inputs), `GeotagEvidenceTests` (scan,
  attach, case read, S-9), and `WorkerOpsCommandTests` builds the worker host, so the scan's registration is
  checked.

## 24. Follow-up after slice 2b (architect review, 2026-12-16)

The commit hook reviewed slice 2b's code when main was merged into the slice 2 follow-up (#110):

- **[MINOR] Test isolation:** the last-admin test revoked every other Platform Admin in the shared test database and
  never put them back. It now sets them aside with `RETURNING id`, restores them in a `finally`, and checks a
  bystander admin of its own is ACTIVE again.
- **[MINOR] OPS-01.1:** `--force` is accepted only on a PLATFORM_ADMIN revoke, where it overrides the last-admin
  rule; elsewhere it is a usage error, so the audit's `forced` never suggests an override that didn't happen.
- **[NIT]** The last-admin check reads "only this user holds an active admin row" directly; the test now has a
  colleague admin revoked without `--force`, so a rule that counted any admin fails it.
- **[NIT]** The worker's ternary between its two commands is left until a third (developer notes).

## 25. Follow-up after slice 3 (architect review, 2026-12-16)

The commit hook reviewed slice 3's web code when main was merged into the slice 2b follow-up (#111):

- **[MINOR] CS-40, the queue's "Show more":** its answer wasn't tied to the filter it was sent with, so a late page
  of the old filter could replace the new filter's list. Each listing now has a generation (bumped by a new filter
  and on leaving), and an answer from an older one is dropped.
- **[MINOR] The 412 notice:** a decision refused as `changed` said "Reload the case" with no way to. The action
  notice now has a "Reload the case" button (and "Try again" when unavailable), which reads the case again, so the
  reviewer decides on the version they now see.
- **[NIT]** Take and decide set state after their await without a mounted check. They keep none, with a comment
  saying why: React 18 ignores those calls once the page has gone and `reload()` then starts no read, so no test
  could tell the check was there.

## 26. Follow-up after slice 4 (architect review, 2026-12-16)

The commit hook reviewed slice 4's code when main was merged into the slice 3 follow-up (#113):

- **[MINOR] The strip lost a photo's turn:** a phone records a portrait photo as landscape pixels plus EXIF
  Orientation, so with all of EXIF dropped staff saw storefronts on their side. `ExifOrientation` reads IFD0's
  Orientation (a SHORT, count 1, 2 to 8; 1 is upright and needs nothing) and the strip writes it back as an EXIF
  segment of its own, holding that one tag, after APP0 JFIF (or first, when there is none). A turn says nothing about
  where, when or on what device the photo was taken, so S-6 and S-7 still hold. The bounds-checked TIFF reader moved
  from `ExifGps` to `ExifTiff`/`TiffReader` so both readers share it. A PNG's turn (eXIf) is still dropped: phones
  save photos as JPEG, and a PNG with a turn is rare (developer notes).
- **[NIT] The "kept nowhere in the row" claim:** `GeotagEvidenceTests` now also checks that `media.media_assets` has
  no column of a type a point could be written in (a number with a fraction, spatial, JSON or an array), so a column
  added later for one fails the test.
- **[NIT]** The PDF and broken-PNG test reads each asset once.
- **[NIT] Route prefixes in tests** (from the merge review of the security sign-off, #114): the tests spelt out
  `/v1/admin/verification/...` by hand. `VerificationSteps` now builds every route from one prefix (`Cases`,
  `Summary`, `AssignPath`, `DecisionPath`) and the queue, assign and decision tests use it.

## 27. AD-03 Escalate and Link to existing listing (design, 2026-12-16)

DEC-045: these two AD-03 actions are built before ST-052 is done. Status: DRAFT, for the architect and
security-privacy, then the owner's answers to Q6–Q8.

### 26.1 Escalate

A moderator who can't or shouldn't decide a STANDARD case hands it to the platform admins.

`POST /v1/admin/verification/{caseId}/escalate` with `Idempotency-Key` and `If-Match` (the claim's version):
`{ reasonCode, note }`.
- **Reason codes** (closed list, else 422): `SUSPECTED_FRAUD`, `EVIDENCE_UNCLEAR`, `POLICY_QUESTION`, `OTHER`.
  The note is 10–1000 characters, **internal**: staff read it in the case's history, and the claimant never does
  (S-5).
- **Who:** MODERATOR or PLATFORM_ADMIN, with the §2 rules: not someone who is part of the case, and only the
  assignee. An unassigned case is assigned to the caller first, in the same transaction, as a decision does.
- **From:** a STANDARD case that is OPEN or ASSIGNED. A case in any other queue, or WAITING_ON_CLAIMANT, DECIDED or
  CLOSED, answers 422 `case_not_escalatable`.
- **Effect,** in one transaction, in the §8 lock order (business lock → claim → case):
  - the case moves to HIGH_RISK and is OPEN, unassigned;
  - `escalated_at`, `escalated_by`, `escalation_reason` and `escalation_note` are set on the case;
  - the claim, its business and the SLA due date are unchanged (Q6);
  - audit `CASE_ESCALATED` (OWNERSHIP), diff `{ fromQueue, toQueue, reasonCode }`, without the note.
- **Nothing for the claimant:** no event, no notification, and no field in the claim read. The queue a case sits in
  is a fraud signal.

### 26.2 Link to existing listing

A claimant created a new business (a DRAFT, claim type `NEW_BUSINESS_VERIFICATION`) for a shop that is already
listed. The moderator moves the claim onto that listing, so the shop has one page and one owner.

`POST /v1/admin/verification/{caseId}/link` with `Idempotency-Key` and `If-Match`: `{ businessId, note }`.
- **The target** must be one of the case's **link candidates** (Q8): the duplicates the claimant dismissed, and the
  duplicate check run again at the case read on the draft's name, phones and locality (until ST-119 slice 3 by the
  name alone; how phones and addresses are compared: ST-119 design §2.4). The case read gains
  `linkCandidates: [{ businessId, name, locality, verificationStatus, matchedOn }]`. Any other id answers 422
  `not_a_link_candidate`, so a moderator can't move a claim to an arbitrary business.
- **The target** must be claimable, as at claim creation (ST-050 §2):
  - UNCLAIMED, or unmanaged and never managed;
  - VERIFIED answers 409 `ownership_transfer_required`;
  - SUSPENDED, ARCHIVED, or another user's draft answers 422 `link_target_not_claimable`.
- **From:** a `NEW_BUSINESS_VERIFICATION` claim on the claimant's own DRAFT, in a case that is OPEN or ASSIGNED, in
  the STANDARD or HIGH_RISK queue. Anything else answers 422 `case_not_linkable`.
- **Who:** MODERATOR or PLATFORM_ADMIN. The conflict-of-interest rule applies to both businesses: someone holding a
  role on the target can't link to it.
- **Effect,** in one transaction. The lock order extends §8: claimant lock → both business locks in id order → the
  target's open claims by id, and this claim, in id order → their cases → the draft row, then the target row.
  - The claim's `business_id` becomes the target and `claim_type` becomes `CLAIM_EXISTING`. A
    `claim_status_history` row records the link (status unchanged, `reason_code` `LINKED_TO_EXISTING`).
  - Routing runs again, as at submit:
    - when the target has another open claim, a conflict group, and the case moves to CONFLICT;
    - else the S-2 rule (a published listing and no `BUSINESS_PHONE_OTP` evidence) puts it in HIGH_RISK;
    - else STANDARD.
    The case is OPEN and unassigned, with its SLA due date unchanged.
  - The draft becomes ARCHIVED (`business_status_history` row, reason `LINKED_TO_EXISTING`). It was never public,
    and it is kept for the claim's evidence retention, then purged with it (ST-050 slice 3b).
  - Evidence stays on the claim. A storefront photo's band was measured against the draft, so it reads
    `NOT_MEASURED` from now on: the existing rule, since `geotag_business_id` ≠ the claim's business.
  - Audit `CLAIM_LINKED` (OWNERSHIP), diff `{ fromBusinessId, toBusinessId, toQueue }`, with the note.
  - Outbox `ClaimLinked`, then a notification to the claimant (Q7): "Your claim is now for {listing name}, which was
    already on itsNearby." The claim read shows the new business.
- **The public listing doesn't change.** A link gives the claimant no edit right; only an approval does
  (INV-04, PROV-02.1).

### 26.3 Schema (migration 0049)

`provider.verification_cases` gains `escalated_at timestamptz`, `escalated_by uuid`, `escalation_reason text` (a
CHECK on the four codes) and `escalation_note text`. The case history (API-90.2) shows the escalation, and the link
from `claim_status_history`. Nothing else is added: the link reuses the claim's columns and the two history tables.

### 26.4 Web (AD-03)

- **Escalate:** a button next to the decision form, shown on a STANDARD case to its assignee or to anyone when
  unassigned. It opens a reason select and a note field labelled "Internal note: the claimant won't see this".
- **Link to existing listing:** shown on a `NEW_BUSINESS_VERIFICATION` case with at least one candidate. It lists
  the candidates (name, locality, what matched) and asks for a confirmation that names both businesses.
- Each refusal is explained with its way forward, as the decision's refusals are. ux-localization reviews it.

### 26.5 Concurrency

- Escalate vs a decision on one case: both take the business lock and the case row, so the second reads the new
  queue or status and refuses (a MODERATOR's decision on the now-HIGH_RISK case answers 403).
- Link vs a new claim on the target: both take the target's business lock, so the second sees the other's claim
  and forms the conflict group.
- Link vs the claimant deleting their account: both take the claimant lock first.
- Two links from the same case: `If-Match` lets one through.
- Each race is forced with gated connections (CS-48).

### 26.6 Tests

- Integration:
  - escalate: happy path, every 422, a MODERATOR refused on the escalated case, the claimant's read without it;
  - link: happy path to an UNCLAIMED listing, into a conflict, into HIGH_RISK by S-2, every refusal, the draft
    archived, the band `NOT_MEASURED`, the claimant notified;
  - the races above.
- Web: the two dialogs, their refusals, the candidate list.

### 26.7 Questions

6. **SLA on escalation:** keep the due date, or restart it for the admins? Recommendation: keep it. The claimant
   has waited that long, and HIGH_RISK is already in the summary's breached count.
7. **Notify the claimant on a link?** Recommendation: yes. Their claim now names another business, and they should
   know before a decision arrives.
8. **Link targets only from the duplicate check?** Recommendation: yes, so an insider can't move a claim to any
   business. If the right listing isn't a candidate, the moderator rejects with `DUPLICATE` and the
   claimant claims the listing themselves.

## 28. Architect review of §27 (2026-12-16)

**Verdict: APPROVE WITH CHANGES.**

Summary: Both actions fit the existing case model. Escalate is a one-row move under the §8 order. Link adds one
new lock shape, two business locks taken in id order. Every other path takes at most one business lock, and always
after the claimant lock and before any claim row, so the shape can't deadlock with them.

Traced:
- 1 transaction per action, holding the claimant advisory lock, two business advisory locks, the claim rows (this
  one, then the target's pending ones by id, as submit does) and the case rows;
- the outbox row and the audit row are written in the same transaction;
- no in-process lock, cache or background task.

Two API replicas linking the same case serialise on the business locks, and `If-Match` refuses the second. The
worker's expiry job skips locked claims (`SKIP LOCKED`).

Findings:
- **[MAJOR] §27.2 routing: re-use the rule, don't copy it.** `GroupConflictsAsync` and `IsHighRiskAsync` are
  private to `ClaimEvidenceService` and take a `SubmitScope`.
  → Move them, unchanged, into one `ClaimRouting` class that both submit and link call. One rule, one place.
  (repeat of lesson: A code two modules match on lives once)
- **[MAJOR] §27.2 a link must never lower a case's queue.** Re-routing a HIGH_RISK case (one that was escalated, or
  routed there by S-2 for a dismissed duplicate) could land it in STANDARD. A moderator could then decide a case an
  admin was meant to decide, and a second escalation would overwrite the first one's columns.
  → The queue after a link is CONFLICT when a group forms, else HIGH_RISK when the case was HIGH_RISK or S-2 says
  so, else STANDARD. Add a test that links an escalated case to an UNCLAIMED listing and finds it still HIGH_RISK.
- **[MAJOR] §27.2 the band is stored, not computed.** `provider.claim_evidence.geotag_band` is copied at attach
  (`ClaimEvidenceService.cs:75`), and the case reads that column (`VerificationCaseReader.cs:187`). After a link it
  would still show the distance to the draft's location.
  → In the link transaction, set `geotag_band = 'NOT_MEASURED'` on the claim's STOREFRONT_PHOTO rows, and test it.
- **[MINOR] §27.2 nothing purges an archived draft.** `ClaimEvidenceRetentionJob` purges evidence rows, not
  businesses. Drafts are archived only by `ClaimantDeletion`, and kept.
  → Say that the linked draft is ARCHIVED and kept, as a deleted claimant's drafts are, never public. Purging
  drafts is a retention question for later, out of this story.
- **[MINOR] §27.2 check the candidate rule inside the transaction.** The `linkCandidates` in the case read are
  advisory. → The link re-runs the duplicate match for the draft, under the locks, and refuses an id that isn't in
  it. Compute `linkCandidates` only for a `NEW_BUSINESS_VERIFICATION` case, so the queue's other reads pay nothing.
- **[MINOR] §27.1 / §27.2 the endpoints aren't in 03 §4.** → Name them API-90.4a (escalate) and API-90.4b (link)
  in DEC-045's follow-up, with their error codes, so the contract test and 03 agree.
- **[NIT] §27.3:** `escalation_reason` repeats the closed list. → Its CHECK and the C# set are tested against each
  other, as the decision reason codes are.

Answers:
- **Q6, SLA on escalation:** keep the due date, as recommended. A new clock would hide a breach the claimant
  already sees.
- **Q7, notify the claimant on a link:** yes. It goes through the outbox (`ClaimLinked`), in the link transaction,
  and the notification consumer is idempotent.
- **Q8, link targets only from the duplicate check:** yes. Security-privacy should confirm it is the control
  against an insider moving a claim.

## 29. Changes after the architect review (2026-12-16)

These changes win over §27 where the two differ:
- **Routing** is one `ClaimRouting` class, used by both submit and link. `GroupConflictsAsync` and the S-2 rule
  move there unchanged.
- **A link never lowers a case's queue.** The order is CONFLICT when a group forms, else HIGH_RISK when the case
  was HIGH_RISK or S-2 says so, else STANDARD.
- **The band:** the link sets `geotag_band = 'NOT_MEASURED'` on the claim's STOREFRONT_PHOTO evidence rows.
- **The draft** is ARCHIVED and kept, never public, as a deleted claimant's drafts are. Purging drafts is a
  retention question for later.
- **Candidates:** the link re-runs the duplicate match under the locks. `linkCandidates` is read only for a
  `NEW_BUSINESS_VERIFICATION` case.
- **API IDs:** escalate is API-90.4a and link is API-90.4b. They are added to DEC-045, with their error codes:
  - escalate: 422 `case_not_escalatable`;
  - link: 422 `case_not_linkable`, 422 `not_a_link_candidate`, 422 `link_target_not_claimable`, and 409
    `ownership_transfer_required`;
  - both: 403 `forbidden` and `conflict_of_interest`, 409 `version_mismatch` and `case_assigned_to_other`, 428 and
    412 for If-Match.
- **Escalation reasons:** a test checks the CHECK constraint against the C# set.

## 30. Changes after the security review (2026-12-16)

- **S-11:** `verification_cases.linked_by uuid` (migration 0049). The staff member who linked a claim can't decide
  it (403 `conflict_of_interest`), as with an appeal.
- **S-12:** recorded for ST-051. Phone OTP evidence counts for S-2 only when the verified number is one of the
  claim's business's phones, and a link re-checks it.
- **S-13:** the link notification names only the listing. Its payload is tested, and ux-localization reviews its
  copy.
- **S-14, replaced by DEC-099 (ST-116, 2026-12-27):** both `CASE_ESCALATED` and `CLAIM_LINKED` carried the note. The audit is kept 3 years and never changed, so the note outlived a refused claim's words there. They carry the note's id now (`noteId`).

## 31. Escalate and Link as built (branch st-052-escalate-link)

Built as §27, with the changes of §29 and §30. Departures:

- The escalation note is stored in `verification_case_notes`, like the other staff notes, not in an
  `escalation_note` column. Migration 0049 holds only the reason and who escalated when.
- The `ClaimLinked` outbox event is written with the link; its delivery to the claimant comes with ST-070
  (notifications), which reads the payload that names only the listing (S-13).
- Escalate racing a decision is tested with two connections and no gate: whichever commits first wins, and the
  other is refused on the changed version.
- Routing moved out of `ClaimEvidenceService` into `ClaimRouting`, which both the evidence step and the link use.
- The web shows "Reload the case" for a stale link candidate (`not-a-match`), a status line after each action, and
  the link confirmation resets when its note changes (ux-localization review).

## 32. Deleting one file that shows an Aadhaar number (BUG-106, DEC-128, 2027-01-01)

API-90.2b, `StaffEvidenceDeletion`. The evidence row stays and is purged as the retention job purges one, with a `purge_reason`
(migration 0093), so staff and the claimant read the true cause.

- **Opened first.** The caller needs a used row in `evidence_views`. A deletion can't be undone and says what the file shows; the hourly
  limit of views (S-3) then bounds deletions too. How long ago it was opened doesn't matter.
- **The record of an opening stays as long as the file** (BUG-108, DEC-128, migration 0095). The claimant's removal (API-40.19b) reads it
  too. The claim evidence retention job deletes a view that is over a day old once it was never used or its file is purged. The day
  is for the hourly limit: a deletion must not give a view back. Until BUG-108 the viewer deleted its caller's rows after a day.
- **Every copy.** One file may be on several claims of one person, and Media keeps it while one unpurged row holds it. All are purged, and
  a part in any of those cases is a conflict of interest.
- **Locks:** the claimant, the claims by id, the evidence by id, as every claim path (ST-050 §5). An attach waits for the same claimant
  lock. A decision locks the claim rows, so the two take turns; the claim's version rises, so a decision made on the old page is 412.
  The retention job waits for nobody (BUG-022).
- **Approval:** refused (`409 evidence_deleted`) while a required kind has files, all of them deleted by staff. A paper sent since counts, and a shop needs its own photo, as at the submission (ST-120).
- **No If-Match:** whatever else changed on the claim, the file must go.
- **The claimant** reads `deletedReason` on the file (API-40.21). A decision sends no message today, so the page is where they learn of it.
- **The GSTIN** given with the file goes with it, as in a retention purge; the new paper brings its own.
- **A file that the retention job purged has no `deletedReason`.** It can't be on a claim that still takes files (OD-11): the job purges
  closed claims only, and of those only a rejected one takes files again, within the appeal window, which the API at its start requires
  to be shorter than the time rejected papers are kept (`ClaimReviewOptions`).
- **A retry** with the same idempotency key gets the first answer again, not `410`.
