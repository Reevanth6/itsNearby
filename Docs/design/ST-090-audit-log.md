# ST-090 Audit log: design

Status: DRAFT (2026-12-14), for architect and security-privacy review before any code.
Story: ST-090 (DEC-037: pulled forward from ST-082, before ST-091 staff TOTP and ST-052 the verification queue).
Requirements: ARC-05.1 (privileged actions write `admin.audit_events` synchronously, in the same transaction),
OPS-01.1 (the fields; append-only; 3 years, OD-11 provisional), OPS-01.2 (`SENSITIVE_DATA_VIEWED` / `EVIDENCE_VIEWED`),
03 §3.11 (the table), DB-00.14 (append-only guard), ARC-09.1 (no PII in logs: the same rules hold for `diff`).

## 1. Slices

One PR each.

1. **The table and the writer.** Migration `0042_admin_audit_events.sql`: `admin.audit_events` exactly as 03 §3.11
   (partitioned by month, the three indexes, the two views), the DB-00.14 append-only trigger on the parent, and the
   first months. `IAuditLog` in `Admin.Contracts`; Admin's implementation writes on the caller's connection and
   transaction. The worker's `admin.audit-partition-maintenance` job keeps months ahead and drops months older than
   `Admin:AuditRetentionDays` (1095, OD-11). No caller yet except the tests.
2. **The first callers.** Each TODO(ST-082) audit comment in the code today becomes a write: step-up
   (`AUTH_STEPUP`), session revocation (`SESSION_REVOKED`), account deletion request and anonymisation
   (`ACCOUNT_DELETION_REQUESTED`, `ACCOUNT_DELETED`), the claim moves (`CLAIM_CREATED`, `CLAIM_SUBMITTED`,
   `CLAIM_WITHDRAWN`, `CLAIM_RESPONDED`, `CLAIM_APPEALED`, `CLAIM_EXPIRED`), `EVIDENCE_ATTACHED`, `EVIDENCE_PURGED`,
   `BUSINESS_ARCHIVED`. Role grants have no endpoint yet (ops SQL step, DEC-020): ST-091 and API-90.15 audit them.

`AUTH_LOGIN` only for staff sign-ins (ST-091) and security events, not ordinary customer sign-ins (DEC-038).

## 2. Schema (slice 1)

03 §3.11 as written, with these choices:

- **No default partition**, as `analytics_events` (ST-041): a row outside every month fails its insert, so the
  privileged action fails with it (ARC-05.1: no action without its audit). The maintenance job keeps the current
  month and the next two; a missed run for two months is the only way to hit it, and the job's dead letter alerts
  first (`dead_letter_count`).
- **Append-only:** `trg_audit_events_append_only BEFORE UPDATE OR DELETE` on the parent (DB-00.14's
  `platform.forbid_mutation()`), which partitions inherit. Dropping a month is not a row delete, so retention
  still works. There is a single database role today (no ADR-08 app role yet): the trigger is the guard until
  ST-084 adds roles; then the app role gets `INSERT, SELECT` only (devops skill, "least-privilege DB roles").
  `TRUNCATE` bypasses row triggers: `trg_audit_events_no_truncate BEFORE TRUNCATE` raises too.
- `admin.admin_actions` (03 §3.11) is not made now: nothing writes it until the admin console (ST-081).

## 3. The writer

```csharp
// Admin.Contracts
public sealed record AuditEntry(string Action, string Category, string TargetType, Guid? TargetId,
    AuditActor Actor, Guid CorrelationId)
{
    public Guid? BusinessId { get; init; }
    public Guid? BranchId { get; init; }
    public string? ReasonCode { get; init; }
    public string? ReasonText { get; init; }
    public object? Diff { get; init; }          // serialised; see redaction below
}
public sealed record AuditActor(string Type, Guid? Id, string? Role, byte[]? IpHash, string? UserAgent)
{
    public static AuditActor User(Guid id, string? role, byte[]? ipHash, string? userAgent);
    public static AuditActor System { get; }    // jobs and consumers: no id
}
public interface IAuditLog
{
    Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry, CancellationToken ct);
}
```

- **Same transaction, caller's connection** (ARC-05.1, and the ST-050 lesson "under a lock, a call into another
  module uses the caller's connection"). The write is a single `INSERT`; it takes no lock beyond the row's.
- **Ownership:** only Admin's code writes `admin` (ARC-02.3); other modules reach it through `IAuditLog`, as Media
  reaches Provider through `IClaimEvidenceHolds`. An architecture test checks that no module but Admin names
  `admin.audit_events` in SQL.
- **Actions and categories** are constants in `Admin.Contracts` (`AuditActions`, `AuditCategories`), the names of
  03 §3.11 plus the new ones in §1 (added to 03 §3.11 in slice 2). A CHECK on `category` exists in 03; `action` stays
  free text there, and the writer refuses an action not in `AuditActions` (unit test), so a typo fails a test, not
  production.
- **Redaction (ARC-09.1, OPS-01.1 "redacted"):** `diff` holds ids, statuses, reason codes and counts only. Never a
  phone, OTP, GSTIN, evidence content, address or name. The writer takes `Diff` as an object, and a unit test runs
  every caller's diff type through an allowlist of property names; a new property fails until it is reviewed.
- **IP:** `ip_hash` is the HMAC the Identity module already computes for sessions and OTP limits (never the IP);
  `user_agent` is cut to 256 characters.
- **Correlation id:** the request's, or the job's / event's (`GetValueOrDefault(job.Id)`, as AccountClosed).

## 4. Partition maintenance

`AuditPartitionMaintenance` in Admin, daily, the same shape as `EventPartitionMaintenance` (ST-041): make the
missing months, drop months that ended more than `Admin:AuditRetentionDays` (1095) ago, each attach or drop under a
1 s lock timeout. Rather than copy the class, slice 1 moves the month logic into Infrastructure
(`MonthlyPartitions`: names, months from now, the catalog read, attach and drop), and both jobs use it; the analytics
tests keep passing unchanged.

## 5. Tests

- Integration: a write lands with every field; an `UPDATE`, a `DELETE` and a `TRUNCATE` raise; a rolled-back caller
  transaction leaves no row (same transaction); a row for a month with no partition fails; maintenance makes and drops
  months (clock moved), and a repeat changes nothing; the two views filter by category.
- Unit: unknown action refused; the diff allowlist; actor factories.
- Architecture: only Admin names `admin.` tables in SQL.
- Slice 2: each caller writes its row in its transaction (one assertion per action), and a failure after the write
  leaves none.

## 6. Questions

1. **Retention 3 years** (OD-11 provisional) as `Admin:AuditRetentionDays` = 1095. V2 financial audit needs 8 years
   (security skill): out of scope until R4, noted in the option's comment.
2. **`AUTH_LOGIN` on every sign-in:** 03 lists it; for customers it is a row per sign-in (tens of thousands a day
   at growth) holding only an id and an IP hash. Recommended: audit sign-ins of **staff** only (ST-091) and of a
   session reuse that revokes a family (security), not every customer sign-in. Owner decision.
3. **Who reads it:** API-90.16 (the audit viewer, read access itself audited) comes with ST-081, not here.

## 7. Architect review (design, 2026-12-14)

Verdict: **APPROVE WITH CHANGES**

Summary: the design follows 03 §3.11 and ARC-05.1. The audit row is written by Admin's code, on the caller's
connection and in the caller's transaction, so an action can't commit without its row and no module writes another's
schema (the ST-050 lesson on cross-module calls under a lock is applied). The slicing works: slice 1 has no callers,
slice 2 replaces the existing TODOs. What I traced:
- **Writer:** 1 transaction (the caller's) and 1 `INSERT` on a partitioned parent. It takes no lock beyond the new
  row, so it adds no new lock order and no deadlock.
- **Maintenance:** 1 daily job with a 1 s lock timeout per attach and per drop, as in ST-041. Two workers run it one
  after the other through its job row.

Neither keeps any memory or state in a singleton. Five changes are needed before code:

Findings (most severe first):
- **[MAJOR] §2, append-only:** a statement-level `BEFORE TRUNCATE` trigger on the parent does not stop
  `TRUNCATE admin.audit_events_y2026m12`, and nothing stops `DROP TABLE` or `DETACH PARTITION` of a month.
  → The maintenance job (and the migration) must add the truncate trigger to each month it creates, and a test must
  truncate one month. State plainly that drop and detach are stopped only by the ADR-08 roles (ST-084: the app role
  doesn't own the table). Until then, tamper evidence rests on the DB owner credential. Add that to the ST-084 notes.
  (DB-00.14, OPS-01.1, 05 §3 insider misuse)
- **[MAJOR] §3, IP hash:** `ip_hash` comes from Identity's `SecretHasher`, which other modules can't reach. Provider,
  and later Admin's own endpoints, would have no way to fill the column.
  → Put a request-scoped `IAuditContext` (actor id, role, IP hash, user agent, correlation id) in Infrastructure,
  filled once per request by middleware that uses the same pepper. Jobs and consumers use `AuditActor.System`.
  Callers then pass only what changed, and none of them hashes an IP itself. (ARC-02.1, OPS-01.1)
- **[MINOR] §2, no default partition:** this fails closed by design, but a stalled maintenance job then blocks every
  audited action (claims, deletion, step-up) once the months run out. → Add a readiness signal or metric for "months
  ahead < 2" next to `dead_letter_count`. Add a test that a write with no partition fails and the caller's whole
  transaction rolls back. (ARC-05.1, NFR-06)
- **[MINOR] §4, shared month logic:** moving `EventPartitions` into Infrastructure changes ST-041 code inside an
  audit story. → Do it as the first commit of slice 1, with the analytics tests unchanged and green on that commit
  alone, so a regression is bisectable. (CS-17)
- **[MINOR] §3, diff allowlist:** an allowlist of property names lets a `note` or `reasonText` field carry free text
  with a phone number in it. → Check `reason_text` with `ContactText.HasContactDetails` and refuse (or mask)
  phone/email-shaped text, or document that moderator notes may hold it and are covered by the 3-year retention.
  (ARC-09.1, DEC-032)

Questions (§6):
1. 3 years as config: agreed. The 8-year financial retention is an R4 note.
2. `AUTH_LOGIN` for staff only, plus refresh-token reuse: agreed on cost grounds. The security reviewer and the owner
   decide.
3. The viewer (API-90.16) with ST-081: agreed.

Follow-ups (non-blocking): add the new action names to 03 §3.11 in slice 2. Each slice 2 caller writes its row
before the outbox write, so that one test can cover both rolling back together.

## 8. Changes after the architect review

- **Append-only (MAJOR 1):** every month gets its own `BEFORE TRUNCATE` trigger when it is made (migration and
  maintenance job), and a test truncates a month. Drop and detach of a month are stopped only once ST-084's ADR-08
  roles exist (the app role won't own the table); until then the DB owner credential is the boundary. This is added
  to ST-084's notes in the backlog.
- **IP hash (MAJOR 2):** `IAuditContext` in Infrastructure, request-scoped, filled once by middleware from the
  signed-in user, the client IP hashed with the existing pepper (`Identity:Pepper` moved behind an
  Infrastructure-level `IIpHasher` that Identity also uses), and the user agent cut to 256 characters. Jobs and
  consumers use `AuditActor.System` with the job's or event's correlation id. `IAuditLog.WriteAsync` takes the entry,
  and the actor comes from the context.
- **Fail closed (MINOR 1):** a test shows that a write with no month fails and rolls back the caller's transaction.
  The repo has no metrics yet (OTel is ST-082), so until then the alert is the maintenance job's dead letter
  (`dead_letter_count`), with three months made ahead; ST-082 adds the `audit_partition_months_ahead` gauge.
- **Month logic (MINOR 2):** the first commit of slice 1, analytics tests unchanged.
- **Reason text (MINOR 3, security S-1):** the writer **masks** phone- and email-shaped runs in `reasonText`
  (`[phone]`, `[email]`, the `ContactText` rules moved to SharedKernel) instead of refusing, so a moderator's
  decision never fails over a note.
- **Who started it (security S-2):** jobs and consumers acting on a user's request write `actor_type` SERVICE with
  the event's `actor_user_id`; SYSTEM only for scheduled work with no user (expiry, retention, sweeps).
- **Deleted accounts (security S-3):** audit rows are kept on account deletion (a security record, 3 years); LEG-04
  lists the audit log.
