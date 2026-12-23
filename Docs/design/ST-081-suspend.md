# ST-081, trimmed for the pilot: find and suspend a business or an account

Status: **DRAFT 2, 2026-12-23**, revised once after the architect review (A-1 to A-14: REJECT as first written) and the
security and UX reviews (S-1 to S-11, U-1 to U-8: APPROVE WITH CHANGES). No code before the owner's answers in §10.

Scope from DEC-071 (R0 launch list, item 6): "find a user or business, and suspend it". Feature flags, taxonomy editing
and the rest of ST-081 wait. Sources: OPS-01, OPS-01.1 to 01.3; 01 §1.3, §1.4; 02 UX-AD-01 to 05, AD-13, AD-14;
03 API-90.14, API-90.15, ARC-05.1, SM-03; EVT-13; DEC-020, DEC-037, DEC-040, DEC-053.

Two remedies: a **business** that is fraudulent or impersonates another is taken off the site; an **account** that is
stolen or abusive can do nothing until staff release it.

## 1. What exists today

- **A suspended business is already hidden everywhere public** (`v_public_branches`, API-21.4, duplicate checks). Owners
  can't change the status while it is set, or publish a branch. One gap: a claim on one's own suspended DRAFT is let
  through (`ClaimService`, `DuplicateFinder`); slice a2 closes it (A-11).
- **EVT-13 `BusinessOperationalStatusChanged` does the rest, in both directions:** search deletes and brings back the
  branch and offer documents, and the web refresh takes the pages. Nothing sets SUSPENDED today.
- **`identity.users.status` allows LOCKED**, and the policies, refresh, step-up and sign-in refuse every status but
  ACTIVE. Nothing sets it. Three places don't hold yet: refresh (§8), grievances (§6) and claim approval (§6).
- **Staff access** needs a live staff role, a session verified with an authenticator, and 30 minutes idle at most
  (ST-091).

## 2. Slices

| Slice | Contents |
|---|---|
| a1, backend, accounts | Migration; the staff action record and its limits; the step-up; account lookup, lock, unlock; the refresh race |
| a2, backend, businesses | Business search and page; suspend, reinstate; what the owner's API says |
| b, console and web | `/admin/businesses`, `/admin/users`; what a suspended owner and a locked person see |

**Not here, and said to the owner in Q8:** suspending one branch or offer (API-90.14's branch part, ST-071); Business
360's location and phone history (DEC-053 item 3), claims, reports and public preview (AD-13); AD-14's session list,
"Revoke session" and "Remove role"; staff role management; automatic suspension; messages to the owner (ST-070).

## 3. Who, and with what

- **PLATFORM_ADMIN only** ("A" in 03): a new policy, `StaffAccess.PlatformAdminOnly`, with the same session and
  authenticator rules. A moderator gets 403.
- **Step-up on each of the four actions, with a fresh authenticator code** (Q2), not a WhatsApp code. WhatsApp codes
  are limited to 5 an hour and 10 a day for each phone, sign-ins included, so a sixth fraudulent shop within the hour
  couldn't be suspended (A-4, S-3).
  - `POST /v1/admin/step-up` `{code}` checks the code as API-90.24 does: same factor row lock, wrong-code count and
    lock-out, each time step used once. It inserts a `step_up_grants` row with no `otp_challenge_id`, for 5 minutes.
  - A new purpose, `STAFF_ENFORCEMENT`, which API-10.6 (the WhatsApp route) refuses to issue. The grant stays
    single-use, bound to the session and spent in the action's transaction: `IStepUpGrants` doesn't change.
  - This departs from 01 §1.3 ("require OTP"), so it needs a decision entry. An admin who isn't signed in still needs
    WhatsApp to sign in; that cost stays.
- **`Idempotency-Key`** on each; a replay is answered before the step-up is checked. **`expectedStatus`** fences the
  state, checked under the lock: 409 `changed`. Not `version`: every sign-in or profile edit raises it, so the target
  could block the action (A-5).
- **Never:** oneself; a business one holds a role on or has a pending claim for (403 `conflict_of_interest`, as
  `BusinessRenameDecider`); an account that shares a business with oneself (same); an account with an active staff role
  (409 `staff_account`: the role is removed first, by the ops command).
- **`APPEAL_UPHELD` needs a different admin** from the one who suspended or locked (409 `same_admin`, S-6). `MISTAKE` and
  `RESOLVED` may be the same one.

## 4. Finding

| Endpoint | Request | Answer |
|---|---|---|
| `GET /v1/admin/businesses?q=&cursor=` | A name (2 to 120 characters, English or Kannada), or a business or branch id | 20 a page: `{id, displayName, displayNameKn, primaryCategory, localityName, verificationStatus, publicationStatus, operationalStatus, branchCount, createdAt}` |
| `GET /v1/admin/businesses/{id}` | — | The above, its branches `{id, name, status, localityName, isPublic}`, its people `{userId, phoneMasked, role}`, its operational history `{from, to, at}`, and the staff actions on it |
| `POST /v1/admin/users/lookup` | `{phone}` or `{userId}` | One account or 404: `{id, phoneMasked, displayName, status, createdAt, lastLoginAt, staffRoles[], businesses[{id, name, role}], activeSessions, waitingClaims, deletionRequestedAt}`, and the staff actions on it |

- **Staff actions** `{kind, reasonCode, note, ticketNumber, actorUserId, at}`, newest first, 20 at most: an admin on an
  appeal sees why it was done and by whom (U-4).
- **A phone goes in a body, never a URL** (03 says `GET ?phone`): query strings reach access logs. An exact whole
  number, no list. It comes back masked, with no "Reveal". Listed for ST-086.
- **Each account lookup is audited** (`ACCOUNT_LOOKED_UP`, the target's id, or none when not found; never the number).
- **Name search** (A-9): LIKE wildcards are escaped and no regex is built from input; it also matches
  `previous_display_name` and the pending name, since a report may use the old one. Keyset cursor on (name, id) and a
  statement timeout. A scan is fine at the pilot's size; at about 50,000 businesses, add a Kannada trigram index and a
  3-character minimum.
- **Module boundaries** (A-8): business endpoints live in Provider, account endpoints in Identity, with no cross-schema
  SQL. Identity.Contracts gains "active role holders of a business, phones masked"; Provider.Contracts gains "names of
  these business ids" and "claims waiting for this user". Each is bounded and reads on the caller's connection.
- A service-area branch's private address is in no answer.

## 5. Suspending a business

`POST /v1/admin/businesses/{id}/suspend` and `/reinstate`, `{reasonCode, note, ticketNumber?, expectedStatus}`.

- **Migration (A-1, U-1).** What was there before can't be restored from what is stored: `ck_business_reopens_on` clears
  the date, and the history has none. `businesses` gains `suspended_from_status`, `suspended_from_reason_code` and
  `suspended_from_reopens_on`, with a CHECK that the first is set exactly when the status is SUSPENDED. The staff code
  goes in the existing, unused `suspension_reason`, with a CHECK list; `operational_reason_code` is NULL meanwhile.
- **Suspend:** any operational status but SUSPENDED. Reasons: `FRAUD`, `IMPERSONATION`, `UNLAWFUL_CONTENT`, `UNSAFE`,
  `OWNER_COMPROMISED`, `OTHER`.
- **Reinstate:** back to the stored status, reason and date, and the three columns cleared. A reopening date that has
  passed is dropped: the shop is still temporarily closed, with no date. Reasons: `RESOLVED`, `MISTAKE`,
  `APPEAL_UPHELD`.
- **The note** is required (20 to 1,000 characters) and staff-only; it is OPS-01.3's typed reason. The form says: no
  names, phone numbers or document numbers. `ticketNumber` links the grievance, if there is one.
- **In one transaction:** the limits (§9), the business row `FOR NO KEY UPDATE`, state and conflict checks, the step-up
  grant, the UPDATE, `business_status_history`, the staff action, the audit row (`BUSINESS_SUSPENDED`,
  `BUSINESS_REINSTATED`, with the states before and after) and EVT-13.
- **The owner's daily limit** counts every operational history row today. It will leave out rows from or to SUSPENDED
  (A-6).
- **What the owner sees** is a general code, mapped on the server, in the API and in EVT-13 alike (A-13, S-7):
  `UNDER_REVIEW` for fraud, impersonation, a stolen account and other; `CONTENT_RULES` for unlawful or unsafe content.
  Never the staff code or note: `FRAUD` would tip a fraudster off, `OWNER_COMPROMISED` a thief.
- **What stays:** offers, hours, claims, roles and the verification. Offers may end meanwhile.

## 6. Locking an account

`POST /v1/admin/users/{id}/lock` and `/unlock`, `{reasonCode, note, ticketNumber?, expectedStatus}`.

- **Lock:** ACTIVE → LOCKED, and every session revoked in the same transaction, so access stops at the next request.
  Reasons: `STOLEN`, `FRAUD`, `ABUSE`, `OTHER`.
- **Unlock:** LOCKED → ACTIVE, and every session revoked again: a second guard against §8's race, also while the old
  release still runs. Reasons: `OWNERSHIP_CONFIRMED`, `MISTAKE`, `RESOLVED`, `APPEAL_UPHELD`.
- **`OWNERSHIP_CONFIRMED` needs proof that isn't a code or a call to that number** (S-2, Q5): after a SIM swap, whoever
  holds the number passes both. The body adds `proofs`, at least two of `OPERATOR_CONFIRMED`, `KNOWN_CONTACT` and
  `CLAIM_EVIDENCE`; no document is stored. The form warns: "Whoever holds this number can sign in."
- **In one transaction:** the limits, the user row `FOR NO KEY UPDATE`, then sessions; checks; step-up; the staff action;
  audit (`ACCOUNT_LOCKED`, `ACCOUNT_UNLOCKED`, SECURITY). No event: no other module keeps a copy of the state.
- **Its businesses stay as they are** (Q3). The result says "Signed out everywhere. Their 2 shops stay visible." and
  leads to "Review its shops", so a fraudster's aren't left up by mistake.
- **Signing in while locked** is refused only after the right code, so nothing tells a stranger the account is locked. It
  gets its own error code, `account_locked` (today a plain `forbidden`), and the used code is committed as spent; today
  it rolls back and can be replayed until it expires (S-10).
- **Claims (A-7, S-11).** Approving a claim while its claimant isn't ACTIVE is refused (409); today the shop would end up
  verified with no owner, for good. If the lock lands between approval and the role grant, a LOCKED account gets the
  role, which it can't use until unlocked.
- **Grievances (A-10)** read the token without checking the session. They will treat a revoked session as a guest, so a
  thief can't file or read as the victim.
- **Deletion and export (DPDP).** A request made before the lock is carried out, and the account page shows it. A locked
  person asks through the grievance form; staff check the same proof as for an unlock and answer by hand, without
  unlocking. Slice a1 writes that runbook. A suspended owner can still delete the account, which frees the number; the
  business, its history and the staff actions stay, by id. Whether to hold such a deletion is for the lawyer (Q9).

## 7. The console and the web

- **Two entries in the admin home**, for a PLATFORM_ADMIN only. A phone-review case and a grievance link to the business
  or account they name.
- **The action** is one form: the reason, the note, the ticket number and the authenticator code, which the admin reads
  from their own phone. Nothing to wait for, and no number to type (U-3). A failed code or an expired session keeps the
  rest of the form.
- **The confirmation** shows the name, category, area and id, then asks for a tick on what will happen. Retyping the name
  is dropped: OPS-01.3 asks for a typed reason, which the note is, and Kannada names are hard to type on many keyboards
  (U-5). The button says "Suspend {name}", never "Confirm".
- **What will happen, in words:** "Its 3 branches and 42 products leave search and the site within a few minutes. Search
  engines may show old copies for longer. Its owner sees a general reason and can still sign in."
- **A suspended owner** sees "Your business is suspended while we review it" (or "…because its content breaks our
  rules"), and "Ask for a review", which opens the grievance form with its category and the business filled in.
- **A locked person** sees "This account is locked for safety" at sign-in, with a link to the same form and "Give an
  email or number you still control".
- **Accessibility** as in `RenameDecisionForm`: focus on the first wrong field, a status region, focus on the heading of
  each step and on the result, result counts announced, a 409 keeps the note and moves focus to what changed,
  `lang="kn"` on Kannada names, status in words and not by colour alone.

## 8. At the same moment, and on failure

- **Lock against a refresh (A-2, S-1): a real race today.** Refresh locks only its session and reads the user's status
  unlocked, so the lock's sweep can miss the session being inserted. It is refused while LOCKED and works again after an
  unlock. Refresh will read `user_id` by the token's hash without a lock, take the user row `FOR SHARE`, then the
  session `FOR UPDATE`, and check both again. **The order everywhere is user, then sessions.** "Log out all devices"
  has the same race and takes the user row too.
- **Lock against a sign-in:** safe today, since sign-in updates the user row and reads the status back. A race test
  keeps it so.
- **Two admins at once:** the second waits, then gets 409 `changed`; one history row, one event.
- **Suspend against the owner's status change, a publish or a rename:** all lock the business row first, and the second
  sees the first's result.
- **Lock order in an action:** the admin's advisory lock, the target row, sessions, then the grant.
- **After a suspend:** pages can be up to 5 minutes old if the refresh fails, and the sitemap an hour.

## 9. Limits, records, tests

- **One table, `admin.staff_actions`** (append-only: actor, kind, target, reason, note, ticket, proofs, time), behind an
  Admin.Contracts interface that Provider and Identity already depend on for the audit log. It holds the four actions
  and the lookups, so it is both the page's record and the count the limits need across replicas and modules (A-3).
  Kept 3 years, as the audit log (OD-11). It isn't the audit log: each action writes both, in one transaction.
- **Limits per admin** (Q7, provisional): 10 suspensions and locks together a day, 30 account lookups an hour (those that
  find nothing count) and 120 business pages an hour. Counted under a per-admin advisory lock taken before the target
  row. **Reinstate and unlock are never limited.**
- **Alerts:** an Error log line for ST-082's alerts when a limit is hit (once, by a stored marker), on the third action
  within an hour, and when one admin undoes their own suspension or lock.
- Logs hold ids and codes, never a phone, name or note.
- **Tests:** each refusal and its order; moderator, stranger and guest; a step-up missing, used, of another purpose or
  session, and a WhatsApp grant refused; a role removed mid-action; the limits across two replicas; §8's races with both
  sides waiting, the refresh one including an unlock afterwards; a claim approved for a locked claimant; deletion
  against suspend; the public side after a suspend and a reinstate; the previous status with its reason and date; no
  staff code in any owner answer or event; no phone in any log; axe and keyboard on the console's pages.

## 10. Questions for the owner

| # | Question | Recommendation |
|---|---|---|
| Q1 | Who may suspend or lock? | **Platform admins only**, as the requirements say. The cost: one must be reachable at night |
| Q2 | What does an admin confirm each action with? | **A fresh code from the authenticator app**, not WhatsApp: no 5-an-hour limit, no waiting, and it works for a signed-in admin when WhatsApp is down. This changes the requirement |
| Q3 | Does locking an account also hide its shops? | **No**: a stolen phone shouldn't close a real shop. The page leads the admin to the shops |
| Q4 | What is a suspended owner told? | **A general reason and how to ask for a review**, never that we suspect fraud |
| Q5 | What proof unlocks a stolen account? | **Two of three**: the phone company's confirmation, a contact we knew before, the papers from the claim. Never just a code or a call |
| Q6 | Who decides an appeal, and how fast? | **A different admin from the one who acted, within 2 working days.** It needs two admins |
| Q7 | How many can one admin suspend or lock in a day? | **10 in the pilot**, with an alert from the third within an hour |
| Q8 | May the rest of the business and user pages wait until after the pilot (§2's list, DEC-053's history included)? | **Yes** |
| Q9 | May a suspended owner delete their account? | **Yes for now, as today**; ask the lawyer whether we may hold it during a review |

Until ST-070, nobody is told by a message: the owner learns of a suspension on the dashboard. In the pilot, staff phone
the shop.
