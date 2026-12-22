# ST-093 Files in an appeal: design

Status: APPROVED WITH CHANGES by the architect (third design review, 2026-12-22; changes taken). The first two reviews
rejected §4.3; every finding is in §10. Story ST-093; DEC-064 (R0, designed first), DEC-066 (the owner's four answers); BUG-022. Requirements: 01 PROV-02.3, PROV-03.2, AC-PROV-03; 02 SCR-MP-03, SCR-WP-03, AD-08; 03 API-40.19,
API-40.19b, API-40.21, API-40.23, API-90.2, API-90.4, SM-02, `claim_appeals`, `claim_evidence`.

## 1. What changes, in one paragraph

A claimant whose claim was turned down can, while it is still appealable (API-40.21 `appealable`: within 30 days,
one appeal per rejection, the business not verified by someone else), add up to five new files to it, remove any of
them again, and then send the appeal with its reason and the files it names. The files are optional. The admin
deciding the appeal sees which files came with it. Nothing changes for any other status.

## 2. The owner's decisions (DEC-066, 2026-12-22)

1. **Files are added before the appeal is sent**, on the REJECTED claim, and the appeal names them (as a reply names
   its files, API-40.22). The reviewer gets the whole appeal at once.
2. **An appeal is its own submission:** up to 5 new files, whatever the claim already holds (PROV-02.3 "max 5 files
   per submission").
3. **Files are optional:** an appeal can argue a decision error (`DECISION_ERROR`) with nothing new; the reviewer can
   still deny it with `NO_NEW_EVIDENCE`.
4. **A reply to an information request is its own submission too:** up to 5 new files since that request. A new
   claim's first submission (DRAFT) keeps 5 in all. Asked after review: an upheld appeal returns the claim to review
   with up to 10 files, and the whole-claim cap would block every reply file.

## 3. Terms

- **The rejection time**: the latest `claim_status_history.occurred_at` with `to_status = 'REJECTED'` for the claim.
  The same source as the removal's request time (`ClaimEvidenceRemoval`, latest `INFO_REQUESTED` row), so the
  server and the clients (which read the claim's `history`) agree.
- **Files since the rejection**: `claim_evidence` rows of the claim with `created_at` after the rejection time
  (`created_at` is `clock_timestamp()` taken after the claimant lock, as today).
- **Appealable**: `ClaimFollowUps.IsAppealableSql`, unchanged.

## 4. Backend (slice b, one PR)

### 4.1 Attach (API-40.19)

- `ClaimEvidenceService` allows a REJECTED claim **only while it is appealable**, checked under the claimant lock and
  the claim's `FOR UPDATE`, as the other statuses are. A REJECTED claim that is not appealable keeps
  `422 invalid_state_transition`.
- The cap (DEC-066 items 2 and 4), counted by `AttachProblemAsync` under the claimant lock and the claim's
  `FOR UPDATE` against `EvidenceRules.MaximumPerSubmission` (5, renamed from `MaximumPerClaim`): DRAFT counts every
  row; INFO_REQUESTED counts files since the request (the removal's request time); REJECTED counts files since the
  rejection. The duplicate-file check (`ux_claim_evidence_media`) stays claim-wide. A purge never deletes rows, so a
  count can't change under the lock.
- The attach still only inserts. Purged check unchanged (a rejected claim's rows can't be purged inside the window:
  the start-up check keeps `RejectedRetentionDays > AppealWindowDays`).

### 4.2 Remove (API-40.19b)

- Also allowed on a REJECTED claim that is appealable, for files since the rejection; `409 conflict` once staff viewed
  it (unchanged), `422 invalid_state_transition` for any other file.
- APPEALED and later: no removal (the appeal is in review).
- **A refused removal locks no file** (BUG-022): the status and "since" conditions move into the `FOR UPDATE`
  statement's `WHERE`. No row: a second, unlocked read tells 404 (not on the claim, or purged) from 422 (not
  removable). The view check (security S-39) still follows the row lock.

### 4.3 Retention: the job never waits on a claimant while it holds the stamp's rows (BUG-022, CS-45)

`ClaimEvidenceRetentionJob` stamps (dates or clears) evidence rows and keeps those row locks while `PurgeAsync`
waits on each due claimant's advisory lock. The claimant's paths take the claimant lock first and rows after, so two
cycles exist on main today: the removal locks a file's row before deciding to refuse, and a DENY holding the claim
waits on a stamped row while an attach holding the claimant lock waits on the claim. ST-093 would make the first
more common.

A third, row against row: the stamp is one multi-row `UPDATE` (rows in scan order) and a DENY or UPHOLD with two or
more `evidenceDecisions` updates the same rows in its list's order (`DecisionWrites`), so each can hold one row and
wait on the other.

The fix is in the job, so it covers every path; **the job never waits on a lock while it holds rows**:
1. **The stamp skips rows someone else holds:** `WITH dated AS MATERIALIZED (…)` selects only rows whose date
   changes (the `IS DISTINCT FROM` filter moves into it, so an unchanged row is never locked) with
   `FOR NO KEY UPDATE OF evidence SKIP LOCKED` (no key lock, so a view's foreign-key `KEY SHARE` isn't blocked; no
   claim row locked), and the outer `UPDATE` joins on `evidence.id = dated.id` only, so it touches rows the CTE
   already holds and never waits. A row skipped is dated or cleared on the next run; that is safe because the purge re-checks the claim's status
   under the claimant lock, so an APPEALED claim's rows are never purged on an old date.
2. **`PurgeAsync` takes each claimant's lock by trying:** a new `TryLockClaimantAsync` with
   `pg_try_advisory_xact_lock` in **the same two-key form as `LockClaimantAsync`** (`lockKind, hashtext(id::text)`,
   `ClaimService.cs`), so it excludes exactly the claimant's paths. A busy claimant is left for the next daily run,
   counted in an Information log (no ids), and the batch goes on.
3. The only wait left is the purge's own `UPDATE`, on rows of a claimant whose lock it holds, of closed claims; no
   path holding such a row waits on the job.

**Starvation and backlog:** API transactions hold the claimant lock for milliseconds, so a claimant skipped on many
days running is practically impossible, but it must show: a gauge `provider_claim_evidence_oldest_due_seconds` (the
age of the oldest due, unpurged row, read once per run) with an alert past 2 days, next to the skip count. It also
shows the pre-existing batch backlog (one batch of 100 rows a day, §9 item 4). A second gauge,
`provider_claim_evidence_oldest_undated_seconds`, covers a row the stamp skips day after day (security S-1), read
through the partial index `ix_claim_evidence_undated` (migration 0066). The purge re-checks rows under the lock, as today, so a claimant skipped once is
purged the next day; retention is "decision + 1 year" to the day, so a day late is within the job's existing
granularity (it runs daily).

There is no skip for the appeal's files: the first stamp after an attach on a REJECTED claim dates the file with the
claim's date (rejection time + `RejectedRetentionDays`), which is what DEC-066 item 1 asks for, and the start-up check
(`RejectedRetentionDays > AppealWindowDays`) is unchanged. Once the claim is APPEALED the stamp clears dates as
today. The job's remark is rewritten to state the rule: it may hold rows only while it takes claimant locks by trying.

Tests (CS-48, gated with two connections): a removal holding the claimant lock while the job runs: the job ends,
skips that claimant and purges it on the next run; a DENY holding one of two stamped rows while the job runs: both
finish without `40P01`, and the skipped row is cleared on the next run; the real claimant lock held makes
`TryLockClaimantAsync` fail; a DENY plus an attach plus the job: all three end, none with
`40P01`; a refused removal of a dated row leaves the row unlocked (a second connection's `FOR UPDATE NOWAIT`
succeeds).

### 4.4 Appeal (API-40.23)

- Body: `{ reason (20–2000), evidenceIds?: uuid[] }`. Duplicates are removed first (as the reply does), then at most
  5 ids remain; each must be a file of this claim since the rejection with `purged_at IS NULL`, read under the
  claimant lock and the claim's `FOR UPDATE`; otherwise `400 validation_failed` (the project's validation answer, as the reply's `evidenceIds`), the same answer for an unknown id
  and for another claimant's file (no hint that it exists). Missing or empty is an appeal with no files (DEC-066
  item 3). The ids are stored sorted.
- Migration `0066_claim_appeal_evidence.sql`: `ALTER TABLE provider.claim_appeals ADD COLUMN evidence_ids uuid[]
  NOT NULL DEFAULT '{}'` (additive; the previous release ignores it, ARC-08.4). The appeal row stores the ids, as
  `claim_responses.evidence_ids` does; the audit `CLAIM_APPEALED` gains the count, not the ids' content.
- Files since the rejection that the appeal does not name stay on the claim, visible to the reviewer as any file is
  (as for a reply that leaves one out).

### 4.5 The reviewer (API-90.2)

- `CaseAppealDto` gains `EvidenceIds` (the appeal row's) as its **last** parameter and column (a Dapper positional
  record). A claim can have several appeals (upheld, rejected again, appealed again): the console marks each file
  with the appeal that named it, and only the OPEN appeal's are "New with the appeal". The case read already lists
  every file.
- The decision (API-90.4: `UPHOLD`/`NEW_EVIDENCE`, `DENY`/`NO_NEW_EVIDENCE`) is unchanged.

### 4.6 ReqSec 03 (in the backend PR, citing DEC-066)

API-40.19 (statuses, the appeal's cap), API-40.19b (the appeal's files), API-40.23 (body), `claim_appeals`
(`evidence_ids`), API-90.2 (the appeal's files), and the retention note.

### 4.7 Idempotency

The appeal keeps its `Idempotency-Key` (API-40.23). The server hashes the raw body, so the clients send the ids
**sorted** and key an attempt on the reason **and** the sorted ids: a retry of the same appeal reuses the key, and a
changed file list gets a new one instead of `409 idempotency_key_reused`. A test on each client.

### 4.8 Tests (integration, Testcontainers)

Attach on REJECTED appealable (201), not appealable (window passed, already appealed, business verified: 422); the
cap counts only files since the rejection (5 old + 5 new ok, the 6th new refused), and an INFO_REQUESTED claim's only
files since the request; a DRAFT still 5 in all; removal of a file since the
rejection (204), of an older one (422), after a view (409), on APPEALED (422); appeal with ids (stored sorted, audited
count), duplicates collapsed, an old file's id, a purged id, another claimant's file id (the same 400), 6 distinct ids
(400, refused for its size), with none (201); the stamp dates a new file with the claim's
date; the race tests of §4.3; the case read carries the appeal's ids. BOLA: another claimant's claim id
gives 404 on attach, remove and appeal; another claimant's file id inside an appeal gives 400 (above).

## 5. Web (slice w, one PR)

- **Provider, SCR-WP-03, REJECTED:** while `appealable`, `EvidenceSection` shows (editable, with the "5 of 5" count
  for files since the rejection) above `AppealForm`; the upload chain is unchanged. When not appealable the files
  show read-only, so the claimant can see what was turned down (today REJECTED shows none).
- `claim-text.ts`: `isRemovable` also covers a REJECTED, appealable claim's files since the rejection;
  `EDITABLE_STATUSES` logic becomes a function of the claim (status + appealable).
- `AppealForm` sends `evidenceIds` = the removable files, sorted, through `appealClaim` in
  `web/src/lib/claims-api.ts` (a new `evidenceIds` parameter), with the hint "Add any new files above first" (copy as
  the reply's); its idempotency attempt is keyed on the reason and the ids (§4.7).
- The "n of 5" count and the upload's limit count new files on INFO_REQUESTED and REJECTED (DEC-066 item 4).
- **Admin console (verification case page):** on an APPEAL case, files named by the appeal carry "New with the
  appeal"; the case history line unchanged. No separate `/admin/appeals` route (§9 item 3).
- Copy: EN and KN through ux-localization (KN: web drafts are copied as usual; new strings with no draft are EN-only
  per the Kannada deferral).

### 5.1 As built (2026-12-22), with the UX review (APPROVE WITH CHANGES)

- The count shows only while the claim takes files: "n of 5 files" on a draft, "n of 5 new files" on a reply or an
  appeal. A claim under review shows its files with no count, as it can hold more than 5 in all.
- Taken: W-UX1 (the line saying how many files go is the Send button's description, not a live region), W-UX3 (new
  files read "New."), W-UX4 (a "full" line each for the reply and the appeal), W-UX5 and W-UX6 (the need lines),
  W-UX7 (a closed claim with no files says none are kept).
- Later: W-UX8 (sending while an upload runs leaves that file out; the reply has the same gap; done in slice a, §6.1) and W-UX9
  (`lang="en"` on English fallbacks, with the Kannada deferral). W-UX2, W-UX10 and W-UX11 asked for no change.
- The console marks an earlier appeal's files "Sent with the appeal of {date}" (§4.5).

## 6. Android (slice a, one PR, after w)

- `ProviderClaim.filesSinceRequest` becomes `newFiles`: INFO_REQUESTED → since the request (today), REJECTED and
  appealable → since the rejection, else empty. `EvidenceList` and the reply already use it.
- The claim screen builds `AddEvidence` on REJECTED while appealable (the count is of new files), and the Appeal
  button stays where it is.
- `AppealScreen` sends `evidenceIds` = `newFiles`, sorted, through `ProviderApi.appealClaim` (a new parameter),
  names how many files go with it, and points back to the claim screen to add more; its key is kept per reason and
  ids (§4.7). An account change closes it as the claim screen does (S-22).
- `AddEvidence`'s "n of 5" and limit count `newFiles` on INFO_REQUESTED and REJECTED (DEC-066 item 4).
- Upload chain, GPS strip (DEC-060 item 5), PDFs as they are (DEC-063), offline and busy rules: unchanged.

### 6.1 As built (2026-12-23), with the UX and security reviews (both APPROVE WITH CHANGES)

- W-UX8 is closed on both clients: Submit (web), the reply and the appeal wait for each upload and removal and for the
  claim read after it, also after a cancel or a lost answer during the attach (S-7), and say why they are off.
- A failed read of the claim keeps the page and what was typed, and sends nothing until a retry succeeds.
- The claim screen's button reads "Write your appeal"; "Send appeal" is on the appeal itself (A-UX9). The reason stays
  while the person goes back to the claim for a file, in memory only (A-UX1).
- A file gone elsewhere (`400` with files sent) reads the claim again on Android and offers the reload on the web, for
  a reply and an appeal, keeping the text (S-12, A-UX4, A-UX7).
- The claim screen isn't a lazy list (S-8), says each result first at its top and goes there (A-UX3, A-UX6).
- Open: TalkBack's focus after a successful action is to be checked on a device (A-UX6).

## 7. At the same moment

| Who else | What happens |
|---|---|
| Two tabs or the phone and the web adding files | Each attach takes the claimant lock and counts under it; the 6th is refused. |
| An attach or removal while the appeal is sent | All three take the claimant lock then the claim `FOR UPDATE`; the appeal reads the files under it, so a file removed first is a 422, one added after is not in the appeal (and the claim is APPEALED: no more removal). |
| The window ends mid-way | Each action checks `appealable` under the lock; the clients show the server's refusal and read the claim again. |
| The retention job | §4.3: the job only tries claimant locks, so it never waits while holding rows; the race tests prove it. |
| A rival claim approved (CONFLICT_RESOLVED) | The attach doesn't lock the business, so an attach that commits as the rival is approved keeps its file; the claim is then not appealable (business verified), so a later appeal and removal are refused (422) and the file goes on the claim's schedule. Harmless. |
| The previous release during a rolling deploy | The column has a default; the old attach refuses REJECTED. The old appeal **ignores unknown JSON members**, so a new client calling an old replica would get a 201 with its files dropped: **deploy order** is slice b on every replica first, and the web (w) and Android (a) only after it. |

## 8. Security (for the security-privacy review of slice b)

Assets: claim evidence (personal and business documents). New entry: evidence on a REJECTED claim. Threats: adding
files to a claim one can't appeal (refused by `appealable` under the lock); a claim turned down for SUSPECTED_FRAUD
gathering more uploads (bounded: 5 per rejection, 20 uploads a day per user, a different admin decides); naming
another claim's files (400, the same answer whether or not the file exists); keeping files past retention (§4.3, dated with the claim);
a reviewer missing the new files (marked). Logs and audit carry ids and counts only.

## 9. Open items (not blocking)

1. **API-90.5 vs the built decision** (`/claim-appeals/{id}/decision`, `UPHELD|DENIED`, AD-08 "Uphold, Overturn",
   02 §9.1 Appealed → Approved) differs from the built API-90.4 (DEC-045). Unchanged here; the ReqSec drift is noted
   for the product owner.
2. **SCR-AD-08 `/admin/appeals`** is not a route; appeals are decided on the case page (ST-050). Unchanged.
3. **Claimant deletion withdraws an APPEALED claim but leaves its appeal OPEN** (`ClaimantDeletion.cs`): seen in the
   review; not changed here, for the backlog.
4. **Retention throughput:** one batch of 100 rows a day (pre-existing); past about 20 rejected claims a day the
   backlog grows. The §4.3 gauge shows it; loop over batches before growth (ADR-02).
5. **No total cap across rounds:** 5 per request or appeal (DEC-066), bounded by the rounds moderators run; the case
   read and `ClaimDto` stay unpaged.

## 10. Architect design review (2026-12-22): REJECT, then revised

| Finding | Taken in |
|---|---|
| BLOCKER: the stamp/removal and stamp/decision/attach cycles; the skip doesn't close them | §4.2 (a refused removal locks nothing), §4.3 (the purge tries claimant locks; the skip dropped), BUG-022 |
| MAJOR: an upheld appeal's claim can't take reply files under the whole-claim cap | DEC-066 item 4 (owner), §4.1 |
| MAJOR: the appeal's key is reason-only, the body now has ids | §4.7 |
| MAJOR: an old replica drops the ids silently | §7 deploy order |
| MINOR: dedup before the cap; ids under the claim lock, not purged; one 422 for unknown and foreign ids | §4.4, §4.8, §8 |
| MINOR: several appeals per claim; `EvidenceIds` last in the positional record | §4.5 |
| MINOR: the rival-approval row's wording | §7 |
| MINOR: the start-up margin if the skip stayed | not needed (skip dropped) |
| NIT: name `appealClaim` and the mobile call; OpenAPI is generated | §5, §6, §4.8 |
| Second round, BLOCKER: the stamp's and a decision's multi-row updates lock rows in opposite orders | §4.3 item 1 (`SKIP LOCKED`), test |
| Second round, MINOR: the try-lock's key form | §4.3 item 2, test |
| Second round, MINOR: starvation and backlog not visible | §4.3 gauge and alert, §9 item 4 |
| Third round (APPROVE WITH CHANGES), MINOR: lock only rows whose date changes; `MATERIALIZED` | §4.3 item 1 |
| Third round, MINOR: `FOR NO KEY UPDATE`, not `FOR UPDATE` | §4.3 item 1 |

