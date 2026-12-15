# ST-091 Staff second factor (TOTP): design

**Story:** ST-091. **Requirements:** 01 §1.3 ("Admin/moderator: additional factor required (PROVISIONAL: TOTP
authenticator) + session max 12 h"), 01 §1.4 ("Staff sign-in needs OTP plus TOTP"), 02 UX-AD-01 (30 min idle),
05 §3 (insider misuse), ADR-08. **Decisions:** DEC-037 (before ST-052), DEC-038 (staff sign-ins audited).

Today a MODERATOR or PLATFORM_ADMIN reaches every `StaffAccess.ModeratorOrPlatformAdmin` endpoint with a phone OTP
alone. ST-052 will let moderators open claim evidence and decide who controls a listing, so a stolen phone session
must not be enough.

## 1. Slices

1. **Backend (this branch).** The schema, TOTP itself, enrolment and verification endpoints, and the staff policy
   requiring a verified factor in the session. Staff sign-in is audited (`AUTH_LOGIN`, DEC-038).
2. **Admin web.** The enrolment screen (QR code and manual key), the code prompt after sign-in, and the idle
   sign-out. The admin console doesn't exist yet, so this slice lands with ST-052's first screen.

## 2. TOTP

RFC 6238 with the defaults every authenticator app supports: HMAC-SHA1, 6 digits, 30-second steps. A code is
accepted for the current step and one step either side (clock drift). A step that has been used once is refused
afterwards (`last_used_step`), so a code seen over a shoulder can't be replayed in the same 90 seconds. The secret is
20 random bytes (`RandomNumberGenerator`), shown once as base32 and as an `otpauth://` URI with issuer `itsNearby`
and the masked phone as the label. Built in-house: it is ~40 lines over `HMACSHA1`, with RFC 6238's test vectors as
unit tests, rather than a new package (architect: prefer a small, well-maintained library or the platform).

## 3. Schema (migration 0043)

```sql
CREATE TABLE identity.staff_factors (
  id                uuid PRIMARY KEY,
  user_id           uuid NOT NULL REFERENCES identity.users(id),
  kind              text NOT NULL CHECK (kind IN ('TOTP')),
  status            text NOT NULL CHECK (status IN ('PENDING','ACTIVE','REVOKED')),
  secret_ciphertext bytea NOT NULL,
  key_version       int NOT NULL,
  last_used_step    bigint,
  failed_attempts   int NOT NULL DEFAULT 0,
  locked_until      timestamptz,
  created_at        timestamptz NOT NULL DEFAULT now(),
  confirmed_at      timestamptz,
  revoked_at        timestamptz
);
CREATE UNIQUE INDEX ux_staff_factors_live ON identity.staff_factors(user_id) WHERE status IN ('PENDING','ACTIVE');
ALTER TABLE identity.sessions ADD COLUMN staff_verified_at timestamptz, ADD COLUMN staff_seen_at timestamptz;
```

- The secret is encrypted with `FieldEncryptor` (AES-GCM, `key_version`, the row id and column as associated data),
  as claim GST references are (DB-00.9). It is never returned after enrolment and never logged.
- One live factor per user. A new enrolment replaces a PENDING one; an ACTIVE one must be revoked first (§5).

## 4. Endpoints

New in 03 §4.15 (API-90.22–90.24), staff role and a live session required, not yet a verified factor:

| ID | Endpoint | Body | Result | Errors |
|---|---|---|---|---|
| API-90.22 | `POST /v1/admin/auth/totp/enrolment` | — (needs `X-Step-Up-Token`, purpose `ADMIN_ACTION`) | `201 { secret, otpauthUri }` | 401 `step_up_required`, 409 `staff_factor_active` |
| API-90.23 | `POST /v1/admin/auth/totp/enrolment/confirm` | `{ code }` | `204`, and this session is verified | 401 `totp_invalid`, 404 (no pending factor), 429 `totp_locked` |
| API-90.24 | `POST /v1/admin/auth/totp/verify` | `{ code }` | `204`, and this session is verified | 401 `totp_invalid`, 409 `staff_factor_required` (none enrolled), 429 `totp_locked` |

- **Enrolment needs a fresh phone OTP** (step-up), so a stolen access token can't enrol the thief's authenticator.
- **Failures:** 5 wrong codes lock the factor for 15 minutes (PROVISIONAL, config), counted on the row under
  `FOR UPDATE`, so parallel guesses from several sessions share one count. The OTP-verify rate limit applies per IP.
- **Verify** sets `staff_verified_at` and `staff_seen_at` on the caller's session only, in the same transaction as
  the `last_used_step` update and the audit row.

## 5. The staff policy

`StaffAccess.ModeratorOrPlatformAdmin` gains a `StaffFactorRequirement`, read from the database on every request
like the role. It succeeds when the caller's session has:

- `staff_verified_at` within the last **12 hours** (01 §1.3); after that the staff member verifies again, but their
  customer session goes on;
- `staff_seen_at` within the last **30 minutes** (UX-AD-01 idle), which each passing staff request moves forward
  (at most once a minute, to keep writes down);
- an ACTIVE factor still (revoking the factor ends staff access at once).

Otherwise `403 { code: "staff_factor_required" }`, so the console knows to ask for the code. The enrolment and verify
endpoints use a policy without this requirement. A refresh carries `staff_verified_at` and `staff_seen_at` to the
rotated session row; a new sign-in starts unverified.

**Losing the authenticator.** No recovery codes: another Platform Admin revokes the factor (01 §1.4 keeps at least
two), and the staff member enrols again. Until the role-management API (API-90.15) exists this is an ops SQL step,
like role grants today (DEC-020), and it writes `STAFF_FACTOR_REVOKED` through a small audited command.

**The first Platform Admin** signs in with OTP, then enrols: enrolment needs only the role and a step-up.

## 6. Audit (ARC-05.1, DEC-038)

In the action's transaction, SECURITY category, the staff member as USER actor with IP hash and user agent:

| Action | When | Diff |
|---|---|---|
| `AUTH_LOGIN` | a TOTP verify or a confirmation succeeds | `{ kind: "TOTP" }` |
| `STAFF_FACTOR_ENROLLED` | a factor is confirmed | `{ kind: "TOTP" }` |
| `STAFF_FACTOR_LOCKED` | the 5th wrong code locks it | `{ count }` |
| `STAFF_FACTOR_REVOKED` | the ops command revokes it | `{ kind: "TOTP" }`, reason code |

Wrong codes before the lock aren't audited one by one: the count on the row, and the lock's row, say enough.

## 7. Tests

- RFC 6238 vectors (SHA-1, 6 digits); ±1 step accepted, ±2 refused; a used step refused.
- Enrolment without step-up 401; with an ACTIVE factor 409; the secret stored encrypted (no base32 in the row).
- Staff endpoint: unverified 403 `staff_factor_required`; verified 200; 12 h 1 min later 403; idle 31 min 403;
  factor revoked 403; role revoked 403; a customer session of the same user unaffected.
- Five wrong codes lock it, from two sessions at once (race test, CS-48); the lock ends after 15 minutes.
- A refresh keeps the verification; a new sign-in doesn't.
- Each audit row above, with the session's IP hash.

## 8. Questions for the owner (answered: DEC-040, the recommendations)

1. **Idle timeout.** UX-AD-01 says 30 minutes idle for the admin console; 01 §1.3 says only 12 h. Apply both to
   staff access (recommended), or 12 h only?
2. **Lost authenticator.** Reset by a second Platform Admin and no recovery codes (recommended: fewer secrets to
   leak, and two admins always exist), or also one-time recovery codes?
3. **WebAuthn** (02 UX-AD-01 lists it as an alternative) stays for later. Agree?

## 9. Architect review (design, 2026-12-14)

**Verdict: APPROVE WITH CHANGES.**

**Summary.** The design fits the existing staff policy: a third requirement read from the database on every request,
like `StaffRoleRequirement`, so revoking a role or a factor takes effect at once on every API replica. TOTP without
a new package is right for ~40 lines with the RFC's vectors as tests. Traced:
- a row lock on `staff_factors` per verify;
- a conditional update of `staff_seen_at` per staff request;
- the refresh transaction that copies the verification;
- short transactions with no external call, and no in-process lock or cache.

No BLOCKER. The changes below make the failure count, the replay rule and the refresh copy exact before code.

**Findings**

- [MAJOR] §4, failed attempts. A wrong code returns 401, and the request's transaction must still **commit** the
  incremented `failed_attempts`. An error path that rolls back loses the count, and the lock never comes. → The
  verify reads the factor `FOR UPDATE`, writes the count (and `locked_until` at 5) and commits, then returns 401. A
  test checks the count after a 401. Two sessions guessing at once serialise on the row lock: the race test in §7
  stays. (CS-47, CS-48)
- [MAJOR] §5, the refresh copy. A refresh inserts a new session row in `SessionService.IssueAsync` and revokes the
  old one. `staff_verified_at` and `staff_seen_at` must be read from the old row and written to the new one in that
  insert, inside the refresh transaction. → Add both to `SessionSeed` (null on sign-in) and test it. A reuse that
  revokes the family ends staff access with the family. (CS-47)
- [MAJOR] §5, the idle write. The authorization handler that moves `staff_seen_at` must not take a row lock that a
  concurrent refresh or sign-out of the same session waits on. → One statement, no transaction:
  `UPDATE identity.sessions SET staff_seen_at = now() WHERE id = @sessionId AND staff_seen_at < now() - interval '1 minute'`.
  The check reads first and the write is best effort (a lost update only shortens the idle window by under a
  minute). Two replicas doing it at once is harmless. (CS-45, CS-46)
- [MINOR] §2, replay. "A used step is refused" lets an older step's code (step − 1, still in the window) be used
  after step + 0 was. → Accept only a step **greater** than `last_used_step`. (RFC 6238 §5.2)
- [MINOR] §3, `FieldEncryptor`. It is registered today by `ProviderModule`. Identity can't depend on Provider, and
  two registrations silently pick one. → Register it once in the shared Infrastructure registration that both
  modules call, and use associated data `identity.staff_factors.secret_ciphertext:<id>`.
- [MINOR] §5, the policies. The enrolment and verify endpoints need "staff role and live session, no factor". → Keep
  that policy inside Identity (not in `StaffAccess`), so no other module's admin endpoint can use it by mistake. An
  architecture test lists the endpoints that use it.
- [MINOR] §5, revoking a factor. An "audited command" has no home yet. → A worker console verb
  (`ItsNearby.Worker staff-factor revoke <userId> <reasonCode>`) that writes the REVOKED status and
  `STAFF_FACTOR_REVOKED` in one transaction, with SYSTEM as actor and the reason code required. Tested like a job.
- [MINOR] §6. The new actions go into `AuditActions` and 03 §3.11. `AUTH_LOGIN` targets the SESSION; the factor
  rows target `STAFF_FACTOR`, a new target type.
- [NIT] §4. Name the lock settings `Identity:StaffFactor:MaxFailedAttempts` and `LockMinutes`, PROVISIONAL, with a
  startup check that both are positive.

**Follow-ups (non-blocking)**
- With 5 tries per 15 minutes and 3 codes valid at a time, an attacker who holds a staff member's phone session
  succeeds about once in 700 days of non-stop guessing (480 tries a day × 3 in a million). Every lock is audited, so
  such guessing shows within the first hour. Security review to decide whether repeated locks should escalate
  (for example a longer lock after the third).
- Slice 2 (admin web) needs ux-localization for the QR and code screens.

## 10. Changes after the reviews

From the architect (§9) and security review `Docs/security/reviews/ST-091.md`:

- **Enrolment code (security S-1).** Enrolment also needs a one-time **enrolment code**:
  - It is 128 random bits, stored as an HMAC in `identity.staff_enrolment_codes`.
  - It is valid for 24 hours and for one enrolment.
  - It is made by the role grant (ops step now, API-90.15 later), by a factor reset, and by the first-admin
    bootstrap command, and given to the staff member out of band.
  - API-90.22 takes `{ enrolmentCode }`. A wrong code counts toward the lock.
- **Locks (S-2).** 5 wrong codes lock the factor for 15 minutes. The third lock within 24 hours keeps it locked
  until a Platform Admin resets it. The count is committed even when the answer is 401 (architect). Settings:
  `Identity:StaffFactor:MaxFailedAttempts`, `LockMinutes`, `LocksBeforeReset`, all PROVISIONAL and checked at
  startup.
- **Seed (S-3).** The response is `no-store`, and no body is logged on `/v1/admin/auth/totp/*`. A PENDING factor
  expires after 15 minutes.
- **Replay.** Only a step later than `last_used_step` is accepted.
- **Refresh.** `staff_verified_at` and `staff_seen_at` are added to `SessionSeed`, copied in the refresh
  transaction, and null on sign-in.
- **Idle write.** One conditional `UPDATE`, outside any transaction, at most once a minute per session.
- **`FieldEncryptor`** is registered once in the shared Infrastructure registration.
- **Policies.** The no-factor policy stays inside Identity, and an architecture test lists its endpoints.
- **Revoke and reset.** The revoke and reset command is a worker verb:
  - `staff-factor revoke|reset <userId> <reasonCode>`;
  - it writes `STAFF_FACTOR_REVOKED` and prints the new enrolment code once;
  - it refuses to remove the last Platform Admin's factor without `--force`, and that is audited.
- **Audit names.** The new actions are `STAFF_FACTOR_ENROLLED`, `STAFF_FACTOR_LOCKED` and `STAFF_FACTOR_REVOKED`, with
  target type `STAFF_FACTOR`; `AUTH_LOGIN` targets the SESSION. All go into 03 §3.11.
