# ST-081 Find and suspend: design (the part R0 needs)

Status: APPROVED WITH CHANGES (architect and security-privacy, one combined review, 2026-12-23; all taken, §11). The
owner agreed to §9 and to §4.1's change of DEC-051 (DEC-076). All three slices are built. Scope from DEC-071: find a business or a person, suspend and lock, and undo both. Requirements:
OPS-01, OPS-01.1 to OPS-01.4, RPT-02.3, J04; 02 UX-AD-03, UX-AD-05, SCR-AD-13, SCR-AD-14; 03 API-90.14, API-90.15, SM-03,
SM-04, ARC-05; DEC-040, DEC-053, DEC-056. **Not here, so ST-081's row stays open:** feature flags, taxonomy editing, the
audit log viewer, staff roles from the console, and the rest of Business 360 (location and contact history, private
addresses).

## 1. What exists, and what is missing

- **Exists:** `SUSPENDED` for a business (`operational_status`) and a branch (`status`), `LOCKED` for a user. The public
  views, the profile, the claim search and the search documents leave a suspended business out. Publishing is refused.
  A user who isn't `ACTIVE` can't sign in, and every endpoint that needs a live session refuses them.
- **Missing:**
  - anything that sets or lifts these, and a way for staff to find a business or a person;
  - **the block on the owner's writes.** J04 says a suspended business's provider writes are all blocked except an
    appeal. Today only the profile, the operational status, publishing and setting a live status are. Contacts, hours,
    service areas, new branches, unpublishing, archiving and every offer write go through (D-1), so an owner could change
    phones and prices while suspended, and lifting the suspension would publish them unreviewed.

## 2. Who, and how they confirm

- **Reading a business:** MODERATOR or PLATFORM_ADMIN. **Everything about a person, and every change:** PLATFORM_ADMIN
  only (API-90.14, 90.15; 01's role matrix). A new admin-only policy, and the role is checked again inside the change's
  transaction, before its grant is spent.
- **A code from the authenticator app for every change, not a code by message** (a departure from 01 §1.3 and API-90.14/15;
  the owner's decision, DEC-076). A message goes out on WhatsApp: with the day's codes used up (ST-094) or the provider down, no
  admin could suspend anyone, and using them up would be the way to prevent it. The authenticator needs nothing outside, and
  can't be taken over with a SIM.
  - `POST /v1/admin/auth/totp/step-up { code }` → `{ stepUpToken, expiresAt }`, a grant like those that exist, for the
    purpose `STAFF_ENFORCEMENT`. The change takes it in `X-Step-Up-Token` and spends it in its own transaction, so a refused
    change leaves it unspent. The message route `/v1/auth/step-up` refuses this purpose.
  - It shares the factor's lock and failure count and sets `last_used_step`; it writes `AUTH_STEPUP` (kind TOTP), and
    doesn't extend the 12-hour staff verification (DEC-040).
  - One code allows one change, and a code just used to sign in can't be used again: the form says to wait for the next.
  - Five wrong codes stop changes for 15 minutes, and a third lock in 24 hours needs an ops reset. **So the pilot needs two
    admins**, or someone reachable to run the ops command.
- **Conflict of interest, `403 conflict_of_interest` as the queues answer, checked under the lock:**
  - a business: any active role in it, its creator, or a claim on it by the caller in any status. This holds for reading its
    page too, as the page shows why staff acted;
  - a person: yourself, a PLATFORM_ADMIN (ops commands do that), or anyone who shares a business with the caller, by role or
    claim. Nobody reads their own page.

## 3. Finding

| Call | Who | Answer |
|---|---|---|
| `GET /v1/admin/businesses?q=` | staff | Up to 20 by name (trigram, 3 characters or more, `%` and `_` escaped) or id: id, name, locality, the statuses. A `q` that looks like a phone number is refused; by then it is in the address, so the page checks before it sends (slice 3) |
| `GET /v1/admin/businesses/{id}` | staff, no party to it | Names, also those before the last approved rename (DEC-056); the statuses and version; owners and creator (user id, masked phone, account status); every branch, archived included, with status, version and locality; open review flags; its status history with the staff's reason codes |
| `POST /v1/admin/users/search` `{ phone }` | admin | The account of exactly that number, or nothing: id, masked phone, status, staff or not, created, its businesses with the role. **POST, not `GET ?phone`:** a number in an address ends up in logs and history |
| `GET /v1/admin/users/{id}` | admin | The same, for a link from a business; also a `ROLE_GRANT_SKIPPED` (§6) |

- Phones are always masked. A service-area branch shows its locality, never its private address (LOC-05).
- Each phone search is one row in `identity.staff_user_lookups` (migration 0068: staff id, found user id or null, time) and one
  `USER_LOOKED_UP` audit row, committed with the answer, also when nothing was found; never the number. At most 60 an hour for
  each staff member, counted under a lock per staff member; rows older than a day are deleted.
- New read contracts: Identity gives Provider a business's owners; Provider gives Identity a user's business names.

## 4. Suspending a business or a branch

`POST /v1/admin/businesses/{id}/suspend`, `/reinstate`; `POST /v1/admin/branches/{id}/suspend`, `/reinstate`; with an
`Idempotency-Key`, `X-Step-Up-Token` and `{ reasonCode, note }`.

- **No `If-Match` on suspend (or lock).** Every write raises the version, so an owner who keeps saving, or a person who keeps
  signing in, could keep an admin at 412. The status under the row lock is the guard: a second admin gets `422
  invalid_state_transition`, "already suspended". Reinstating takes `If-Match`, so an admin lifts what they looked at.
- Reasons to suspend: `FRAUD`, `IMPERSONATION`, `PROHIBITED`, `UNLAWFUL_CONTENT`, `SAFETY`, `ACCOUNT_COMPROMISED`, `OTHER`.
  To lift: `RESOLVED`, `MISTAKE`, `OTHER`. The note is staff only, 10 to 1,000 characters; the form says no names or numbers,
  as it is kept 3 years.
- **Business:** any operational status but `SUSPENDED` → `SUSPENDED`. In one UPDATE: `operational_reason_code` and `reopens_on`
  cleared (their CHECKs allow only the owner's codes), the staff's code in the unused `suspension_reason`, and what it was
  (status, reason, reopening date) in three new columns, which a CHECK sets exactly while it is SUSPENDED. Reinstate puts
  them back, leaving out a reopening date that has passed: a shop closed for repairs must not come back as open.
- **Branch:** `PUBLISHED → SUSPENDED → PUBLISHED` (SM-04), keeping `published_at`. A branch in another state can't be suspended:
  the page says to suspend the business.
- **The staff's reason code goes only to the audit row, the history and `suspension_reason`.** The event carries the neutral
  `STAFF_SUSPENDED` or `STAFF_REINSTATED`, and no provider answer carries the code: tested on every provider read.
- **Events.** A business: `BusinessOperationalStatusChanged`, which the branch and offer search sources and the web refresh
  already hear, also for branches the public view no longer lists. A branch: `BranchUpdated[status]` with its new status, which
  hides its offers too.
- **How soon it is gone:** the profile, offers, contact details and claims at once; search and the shop's own pages within the
  outbox's delay. Accepted for the pilot: category pages up to 5 minutes, the sitemap up to an hour, and a page whose refresh
  failed up to 5 minutes. Every link then leads to a 404.
- **Lock order:** the grant, the business `FOR NO KEY UPDATE`, the branch. One transaction with the history, the audit row and
  the event.
- The owner's own limit on status changes doesn't count staff's.

### 4.1 The owner's writes while suspended (J04)

- One refusal everywhere: `422 invalid_state_transition`, "This business is suspended. Contact support.", checked under the
  lock, for a suspended business and for a suspended branch. In `BranchAccess` (every branch write), adding a branch, and
  `OfferAccess` (every offer write, whatever its rule).
- Stay open: every read, a claim already open and its appeal, and clearing a live status. A new claim on a suspended listing
  is a 404, as it isn't public.
- **Account deletion stays open too** (ID-05.1): it archives the draft businesses of the person who left, a suspended one
  among them. Slice 2 answers reinstating an archived business, with a test.
- Accepted: adding or moving a branch looks its address up before the lock, so a suspended owner can spend a look-up, or be
  told the look-up failed instead of the suspension. Nothing is written.
- The suspension is told before a stale version, so the owner isn't sent to read again first; a live status queued on a
  phone is still told that it is stale first (ST-054 design §9.2).
- This changes DEC-051 item 4 (DEC-076): an owner can no longer archive a branch that staff suspended, as that deletes its
  private address and clears its review flags.

## 5. Locking a person

`POST /v1/admin/users/{id}/lock`, `/unlock`, with the same guards and `{ reasonCode, note }`; `ACTIVE → LOCKED → ACTIVE`.
Unlocking takes no `If-Match` either, unlike lifting a suspension: signing in raises the version of a locked account too.

- **Locks:** the user row `FOR NO KEY UPDATE` (`FOR UPDATE` would deadlock with a session refresh), then, in a separate later
  statement, every session revoked. A refresh under way could still commit a session after that, so **unlocking revokes every
  session again** before the account is active: a thief's session can't come back to life with it.
- A deletion request that is open goes on: the job doesn't look at the status.
- Signing in answers `403 This account can't sign in.` after a right code, as for any account that isn't active.
- **It doesn't suspend their shops** (§9): they may have other owners. The page lists their businesses and links to each.
- **Their data rights:** a locked person can't delete or export for themself. They ask through the grievance form, which needs
  no sign-in, and ops carry it out by a written procedure with a named owner, before the pilot.

## 6. A claim by a locked person

Approving one would make the business verified with nobody owning it: the role is skipped for an account that isn't active,
and a later claim is told the business is taken. So `APPROVE` is refused under the lock with `409 claimant_not_active`, and the
case shows the account's status.

**If someone is locked between an approval and the role's grant,** the grant is skipped (`ROLE_GRANT_SKIPPED`). Their page
says `isOwnerRoleMissing`, and **unlocking them gives the role**, once: only for a verified business nobody owns, whose approved
claim is theirs, and never to someone whose owner role was taken away. No runbook step is needed.

## 7. Web

- **Console:** `/admin/businesses` and `/admin/businesses/{id}`; for admins also `/admin/users` and `/admin/users/{id}`. Each
  action opens a form: the reason, the note, what will happen in plain words, the authenticator code, then "Suspend"
  (UX-AD-03, OPS-01.3). The result is said, and focus moves to it. The phone review page and the verification case link to the
  business.
- **A suspended branch** of an open business says the same on its own pages, with "this branch" for "this business".
- **The owner's dashboard:** every page of a suspended business is read-only, with "itsNearby has suspended this business.
  Customers can't see it. Contact support." and the grievance form's link. **The same words for every reason:** leaving a reason
  out only for fraud would itself say "fraud" (D-12). Staff explain, case by case, in the grievance reply. No message is sent:
  R0 has no notifications (ST-070).

## 8. At the same moment

| Who else | What happens |
|---|---|
| The owner saves anything | Both lock the business first; after the suspension the owner gets §4.1's refusal |
| The owner publishes a branch | Refused by the checklist, read under the same lock |
| Two admins suspend at once | One wins; the other gets `422`, and keeps their grant |
| A person signs in while they are locked | The sign-in reads the user row under its lock: it comes first and its session is revoked, or it is refused |
| A session refresh under way during the lock | It may commit one more session, dead while the person is locked, and revoked by unlock |
| A claim is approved on a suspended business | It stays suspended |
| The previous release during the deploy | It neither blocks the owner's writes nor knows the new columns. Suspend once every replica has this release |

## 9. For the owner (all agreed, 2026-12-23: DEC-076)

1. The one sentence a suspended owner sees (§7).
2. Locking a person leaves their shops up (§5).
3. The authenticator app's code instead of a message, for these changes (§2).

Only a full admin can suspend: 01's role matrix already says so.

## 10. Slices and tests

- **Slice 1, backend, the owner's writes (§4.1):** useful on its own, as the state already exists. Every provider write endpoint
  against a suspended business and a suspended branch.
- **Slice 2, backend, find, suspend and lock:** migration 0068, the grant, the endpoints, §6. Every row of §8 with two
  connections, the roles, conflict of interest, branch and offer search for all four actions, the audit rows, no staff code in
  a provider answer or an event, no phone in a log or an address.
- **Slice 3, web:** the console pages and links, and the owner's read-only state. It ships before anyone uses slice 2 on a real
  business: until then hiding a branch of a suspended business says that something else changed.

## 11. The review's findings

| Finding | Taken in |
|---|---|
| D-1 HIGH: a suspended owner's writes go through | §1, §4.1 |
| D-2 HIGH: the factor service can't confirm a change as it stands | §2: a grant |
| D-3 HIGH: unlocking could revive a session; a deadlock | §5 |
| D-4 HIGH: `If-Match` lets the target block the action | §4 |
| D-5 HIGH: the reason's column fails or leaks | §4 |
| D-6 HIGH: approving a locked person's claim strands the business | §6 |
| D-7 HIGH: moderators could look up anyone, or read their own case | §2, §3 |
| D-8, D-9: the events; how soon it is gone | §4 |
| D-10, D-11: conflict of interest; reads across modules, the limit's storage | §2, §3 |
| D-12: a missing reason tells | §7 |
| D-13: deletion and data rights while locked | §5 |
| D-14 to D-19 LOW | §3, §4, §9 |
| Follow-up, not this story: `DeletionProcessing` can deadlock with a refresh in the same way | the developer notes |

### 11.1 Slice 2's code review (2026-12-23)

`Docs/security/reviews/ST-081.md`, S-8 to S-14. What it changed here: a suspension's code, note and date are on the page, for
the business and each branch (§3); unlocking gives a skipped owner role (§6); a role once held is still a conflict of
interest (§2); resetting an authenticator ends what its codes bought (§2).
