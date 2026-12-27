# ST-116 How long the words of a claim are kept: design

Status: APPROVED WITH CHANGES by the security-privacy and architect reviews (2026-12-27); every change is taken, §11.
Story ST-116; DEC-099 (the owner's answers). Requirements: AC-ID-05.a, OD-11, 05 §4, LEG-04 (C5), 01 PROV-02.3, 03 SM-02;
security review BUG-032 S-6. Builds on `Docs/design/ST-050-business-claims.md` §6 and `Docs/design/ST-093-appeal-files.md`
§4.3 (BUG-022).

## 1. What changes, in one paragraph

A claim's words are deleted when its papers are, in the same transaction: 1 year after a refusal, a withdrawal or an
expiry, 3 years after an approval. A claim that was started and never sent in is closed 90 days after it was started; its
words go at that moment and its papers with the next daily run, and its page says the date from the start. The claim itself
stays, with its dates, statuses and reason codes. `identity.data_exports.content`, the clear column of the release before
0077, is dropped.

## 2. The words, and where each one is

| Words | Column | Who wrote them |
|---|---|---|
| The note a claim starts with | `provider.claims.note` | claimant |
| The message with a decision or an information request | `provider.claims.decision_note` | staff, to the claimant |
| A reply to an information request | `provider.claim_responses.note` | claimant |
| An appeal's reason | `provider.claim_appeals.reason` | claimant |
| The message with an appeal's decision | `provider.claim_appeals.decision_note` | staff, to the claimant |
| Internal notes on the case | `provider.verification_case_notes.note` | staff |
| A copy of an escalation's and a link's internal note | `admin.audit_events.reason_text`, 3 years | staff |

Looked for and not found, by this design and by the security review: outbox events and job payloads carry ids and codes;
a decision's audit row carries codes. Short-lived copies: the person's data file (7 days, sealed) and an answer kept for
`Idempotency-Key` (24 h).

**The audit copy stops.** `CaseActions.AuditAsync` writes the note into an append-only row kept 3 years, where the words of a
refused claim would outlive DEC-099. The row gets the note's id instead (`noteId`, added to the audit diff's allowlist), so
an investigation still finds the note while it is kept. This replaces security ST-052 S-14, which had asked for the
copy, and for these two actions the `note` of OPS-01.1 and the free text of ARC-05.3 live with the case. Rows written
before keep theirs for their 3 years; no environment has any.

## 3. When

`claims.closed_at` says when the claim got its present closed status, NULL while it is open. A trigger sets it whenever the
status changes, with the `now()` its history row takes (never before words that are gone, C-9), so no path can forget it and nothing falls back on `updated_at`,
which every write moves. One SQL expression, `ClaimRetention.KeepUntilSql`, gives a claim's **keep-until**, read by the job, the
gauges and the data file:

- `closed_at` + 1095 days for APPROVED and REVOKED, + 365 for REJECTED, WITHDRAWN and EXPIRED;
- `closed_at` itself for a claim **closed because it was never sent in**: EXPIRED, `submitted_at IS NULL`, and no verification
  case. All three, so a row put in by hand can't lose its papers at once;
- NULL for an open claim.

## 4. Closing a claim that was never sent in

- `ClaimExpiryJob` (hourly) gets a second rule: a DRAFT whose `created_at` is more than `Provider:Claims:DraftDays` (90,
  PROVISIONAL, checked at start-up) old becomes EXPIRED, reason `NOT_SENT`, with its history and audit row, at most 100 a
  run, `FOR UPDATE SKIP LOCKED`. The same UPDATE clears `claims.note`, the only words such a claim has, and sets
  `words_deleted_at`. SM-02 gains `DRAFT -> EXPIRED` for the system only.
- Counted from the start, not from the last change, so the date a person reads never moves. It is closed once that day is over in
  India: the page says a day, and all of it is the person's (security review C-1).
- API-40.21 gains `submitBy`: a time while DRAFT, else null. The claim page on the web and on Android says it.
- "Closed – no reply within 14 days" is untrue here; EXPIRED gets one text that is true for both.

## 5. Deleting the words

`ClaimEvidenceRetentionJob` stays the one daily job, for papers and words:

1. It dates the papers of closed claims (`claim_evidence.retention_until`), as today, from `closed_at`.
2. It takes the claimants with due papers **or** due words, the longest due first, at most 100 a round. For each, under
   `TryLockClaimantAsync`: at most 50 due papers, then the words of at most 50 due claims, both chosen `SKIP LOCKED` with their
   keep-until worked out on the locked row (the date of step 1 only finds who is due). A claimant who is busy is left for the
   next day (BUG-022).
3. Rounds repeat until nothing is due, so one account with thousands of claims takes its turn and can't hold up the others. None
   starts later than 2 minutes into the run: one that outlived its 5-minute lease would be rolled back whole. Each turn stands
   alone (a savepoint): a note that the guard refuses undoes that claimant's turn and is told in the log, not everybody's.

The words' part is its own class, `ClaimWordsPurge`. Its order matters to the guard of §6: first `words_deleted_at` and the
claim's two notes on the locked claims, then, in statements of their own, the appeals, the replies and the case's notes. One
audit row per claim, `CLAIM_WORDS_DELETED`, by the system, saying nothing of what was in them. Words are due while `words_deleted_at` is NULL or
older than `closed_at`, so a claim that closes again with new words is found again.

Rows stay, words go: an appeal's row is what allows one appeal per rejection, and the replies' dates and files are the record
DEC-099 keeps. A fault in the words' part also stops the papers; the stuck-job alert shows it.

**Late words are seen.** Two gauges join the papers' two: `provider_claim_words_oldest_due_seconds` (due and not deleted) and
`provider_claim_draft_oldest_late_seconds` (a DRAFT past its 90 days). Today's alert reads only the first of its two gauges: PromQL's
`or` drops a series whose labels match, whatever its name (run with promtool on 2026-12-27: the second at 259,200 s, the
alert's value 0). The rule reads all four by `__name__`, and a test fires it with each gauge alone.

## 6. Migrations

**0079, claims**

- `claims.closed_at`, `claims.words_deleted_at` (`timestamptz`); the trigger of §3; `closed_at` filled once from the history
  (else `decided_at`, else `updated_at`), with the touch trigger off for that statement as in 0043.
- Partial indexes: `(status, closed_at)` where words are still due to go, and `(created_at) WHERE status = 'DRAFT'`.
- `claim_responses.note`, `claim_appeals.reason`, `verification_case_notes.note`: `DROP NOT NULL`. Their length checks pass
  NULL.
- `claim_responses` and `verification_case_notes` stay append-only. As in 0072, a guard function replaces `forbid_mutation`
  on the two. It lets one UPDATE through: `note` becomes NULL and nothing else changes, the row is **more than 360 days old**, and
  its claim (reached through the case for a case's note) is closed with `words_deleted_at` set. The age is the part that nobody
  with the app's credential can arrange: a note of last week can't be blanked, whatever the claim's row says. So the
  configured periods must be at least 365 days, checked at start-up (the 5 days are for clocks that differ); a shorter one
  needs a migration.

**0080, the clear data files**, a file of its own so it can be held back: rows with only `content` go, `content` is dropped
with its CHECK, `content_ciphertext` and `key_version` become NOT NULL. `DataFileDownload` stops reading it. ARC-08.4 wants two
releases for this; nothing is deployed anywhere, so no release before can run on this schema. The exception is recorded in
DEC-099 and ends with the first deployment (ST-084).

## 7. What people read

- **Claim page, web and Android:** the draft's date (§4); EXPIRED's text; the upload form's "We keep files for 1 year…" says words
  too, and that a claim never sent in loses both when it closes.
- **"Your data", what stays:** papers and messages, 1 to 3 years; and that the claim itself stays, with its dates and result.
- **Privacy page** (`/legal/privacy`), the draft notice in `Docs/legal`, C5 in `Docs/launch-readiness.md`: the same facts.
- **Admin case page:** "The words of this claim were deleted on {date}" in place of empty notes. API-90.2 gains
  `wordsDeletedAt`; its reply, appeal and staff notes may be null.
- **Data file:** a claim's note, replies and appeals may be null, with `wordsKeptUntil` (worked out at the read, NULL while the
  claim is open) and `wordsDeletedAt`.
- **Older and newer versions side by side:** the web takes an absent `submitBy` as null and an absent `wordsDeletedAt` as not
  deleted; the Android app already takes a missing key as null and ignores one it doesn't know.
- **Documents:** 05 §4, 01 PROV-02.3, 03 SM-02, the design of ST-052 (§30, S-14), L-07 of the lawyer's pack.

## 8. At the same moment

| Who | Meets | What happens |
|---|---|---|
| Appeal, attach, removal, submit, link | the daily job | They hold the claimant lock; the job skips the claimant |
| Reply, withdrawal | the daily job | They lock the claim row alone, then refuse a closed claim; the job skips a held row |
| A decision, assign, escalate | the daily job | They lock the claim, closed or not, then the case; they may wait for the job, holding at most advisory locks the job only tries |
| Submit, attach, withdrawal | the draft expiry | One claim row: the second finds EXPIRED (`422 invalid_state_transition`), or the job skips the row or finds it SUBMITTED |
| Two workers | either job | One run a window (`dedup_key`) |
| Account deletion | either job | It holds the claimant lock; a claim it withdraws is closed at that moment |

No path waits for something the job holds while holding something the job waits for: the job waits for nothing.

## 9. Open

- **For the owner:** a claim withdrawn before it was sent in, by the person or because they delete their account. DEC-035 says
  1 year, and §3 keeps to that. Security agrees with deleting at once: staff can't open such a file, and otherwise withdrawing
  keeps for a year what forgetting deletes after 90 days. If the owner agrees, §3's third case takes WITHDRAWN too, the
  withdrawal clears the note as §4 does, and the withdrawal's sheet says so.
- **For the lawyer (L-07):** no hold for one claim under a court order or a dispute (stop-gap in the runbook: raise the setting);
  whether the DPDP Rules' one-year minimum of May 2027 touches the shorter times; the claim's own record has no end.
- Backups keep deleted words until they are overwritten (ST-084), as for every deletion.
- The draft business behind a never-sent claim stays the person's own until they delete the account, which clears it
  (BUG-032 S-3).
- Older than this story (security S-14): a message sent with an approval or an upheld appeal is stored and never shown to the
  person. Reported as a bug, not changed here.

## 10. Tests

Each keep-until on both sides of its date, for every closed status and for never sent in, with a row put in by hand; a claim closed
again after its words went; each race of §8 with both sides proven waiting; the guard refusing a note of 359 days, every other
UPDATE and every DELETE; a marker word in each note, taken through escalate, link, information request, reply, refusal, appeal and
decision, then searched as `row::text` in every table after the run and the 24 h and 7 day purges; one claimant with more due than a
round, and another who still gets their turn; the job in the worker as it is built; each gauge firing the rule alone; the
pages in both languages, with an older API too.

## 11. The reviews

| Finding | Taken as |
|---|---|
| Architect A-1 (MAJOR), security S-2, S-9, S-10: a daily stamped date hides undated claims and can slide | `closed_at` by a trigger, §3 |
| A-2 (MAJOR): two jobs make the second a day late | One job, §5 |
| A-3 (MAJOR), S-1: the alert's `or` hides every gauge after the first | The rule by `__name__`, §5; also a bug of its own |
| A-4, S-5: batches fall behind, or one account fills them | Rounds, §5; a never-sent claim's note goes when it closes, §4 |
| A-5, S-8: `submitted_at` alone decides between 0 days and 3 years | Status and case too, §3 |
| A-6, S-3: the guard's order, its path to the claim, and a row the app itself can flip | §5's order; the 365 days, §6 |
| A-7: the clear files' reader, a file of its own, ARC-08.4 | 0080, §6 |
| A-8: an absent field breaks the web's strict check | §7 |
| A-9, S-4: stopping the audit copy undoes ST-052 S-14 | `noteId`, §2 |
| A-10: rows missing in the table of races | §8 |
| S-6: other texts say how long | §7 |
| S-7: a withdrawn draft against DEC-035 | 1 year until the owner answers, §9 |
| S-11 to S-14 | §10, §9 |
| The code's security review, C-1 to C-12 | `Docs/security/reviews/ST-116.md` |
