# BUG-032 A business whose last owner deleted their account: design

Status: built 2026-12-25 (PR #220). The architect and security reviewed the design, both APPROVE WITH CHANGES; every finding is
taken in below (§10). §8 is decided by the owner. Security review: `Docs/security/reviews/BUG-032.md`.
Requirements: ID-05.1, ID-05.2, ID-04.4, AC-ID-05.a, D036, D037, 01 §4.10, PROV-01, 03 SM-02, SM-03, SM-11, V2-LIF-01.1,
V2-LIF-02.2, V2-LIF-03.1, V2-LIF-04.2; ST-060 S-9, S-13, S-14, B-5. Decision: DEC-089 item 1. The pages for deleting an account
are ST-115.

## 1. What happens today

`DeletionRequestProcessor` anonymises the user, revokes their roles and writes `AccountClosed`. `ClaimantDeletion` (Provider)
withdraws their open claims and archives their unverified drafts. Nothing touches a business they own: it stays VERIFIED and
MANAGED, shows their number, and refuses every claim (`transfer_required`).

## 2. What changes

When the last OWNER of a business closes their account, in one transaction per account:

| What | Written | Why |
|---|---|---|
| Management | `management_status = 'UNMANAGED'`, `management_changed_at = now` | D036, S-9 |
| Verification | `verification_status = 'REVOKED'`; `verified_at` kept | DEC-089 (no badge). SM-03 allows only VERIFIED → REVOKED. A claim is refused only while VERIFIED, so it becomes claimable; the approval sets VERIFIED again |
| Operational status, publication, offers, hours | unchanged | ID-05.2, INV-08. What is shown of them follows from UNMANAGED |
| Personal data | the scrub of §4: contacts, private addresses, the owner's legal name, whatever waits for staff | AC-ID-05.a. Otherwise the next owner could read it, or staff could still publish it |
| Never-published branches | archived, their point and address cleared | Never public, but the next owner could read them |
| Live status | moved to history, `cleared_reason = 'UNMANAGED'` | SM-11 |
| Branches | `data_stale_since = now` | D037: the notice on the profile |
| History | `business_status_history`: MANAGEMENT and VERIFICATION rows, reason `ACCOUNT_DELETED` | SM-03 |
| Audit | one `BUSINESS_UNMANAGED` row: both status changes and how many contacts, addresses and phone histories went, never a value (new keys in `AuditDiff.AllowedProperties`). Its own row for each archive and for a dropped rename. Actor as in `ClaimantDeletion` | ARC-05 |
| Event | `BusinessManagementChanged { businessId, from, to, reasonCode }`, aggregate the business | 03 §1.3, V2-LIF-01.1 |

A business that was verified but **never published** (publication DRAFT) has nothing public and nobody who could find it to
claim it. It is archived as well (`BUSINESS_ARCHIVED`), as `ClaimantDeletion` does with an unverified draft.

The old APPROVED claim stays APPROVED: it records why ownership was given. Its evidence follows the claim retention (OD-11).
The free text of claims (notes, replies, appeal reasons) has no retention today; that gap is older than this bug and gets its
own story, ST-116 (S-6).

A **suspended** business becomes UNMANAGED too and stays suspended. It can't be claimed until staff reinstate it.

## 3. Who does it, and when

A new consumer in Provider, `OwnerlessBusinesses` (`provider.ownerless-businesses`), of `AccountClosed` only: at
`AccountDeletionRequested` the roles may still stand. A consumer of its own, not more code in `ClaimantDeletion`, because the
lock order differs (business first there, claimant first here).

1. **Candidates**, read without locks: the businesses the user had an OWNER role on that ended with `ACCOUNT_DELETED` (a new
   read on `IProviderRoles`), and those of the user's APPROVED and open claims. The second set covers an approval whose role
   was never given: `OwnerRoleGrant` skips an account that is no longer ACTIVE, and the business would stay verified with nobody.
2. For each, in id order: `ProviderLocks.LockBusinessAsync`, then its status read **without** a row lock, and anything not
   VERIFIED is left alone. Only then the business row `FOR NO KEY UPDATE`, and the status read again. `ClaimantDeletion` may be
   updating the same user's unverified drafts on the same event; locking those here could deadlock with it (A-6).
3. Under the lock, it is changed only when it is VERIFIED and MANAGED, not archived, nobody holds an ACTIVE OWNER role on it,
   the user held the role or has an APPROVED claim on it, and **no grant is on its way**: no APPROVED claim of an ACTIVE account
   that never had an OWNER role on it. Without the last, a late event could take a reclaimed shop from its new owner in the
   moment before `OwnerRoleGrant` runs (S-7, A-7).
4. The writes are one statement per table for the business, not a loop over its branches.

**At the same moment:**
- *Two owners delete together.* Each `AccountClosed` is written in the transaction that revokes that owner's roles, so the
  later consumer sees no owner. Both seeing none: the second waits for the lock and finds UNMANAGED.
- *A moderator approves the user's claim meanwhile.* `VerificationDecider` takes the same business lock before it checks that
  the claimant is ACTIVE. If it goes first, the claim is APPROVED when the consumer re-reads it. If it goes second, the claimant
  is no longer ACTIVE and the approval is refused.
- *Another owner's edit.* There is no other owner. A write of the leaving owner that waited for the row re-checks the role
  under its lock (S-5) and gets 404.
- *Redelivery.* Nothing is VERIFIED and MANAGED without an owner any more: no change, no second event.

## 4. The scrub

One class, `OwnerDataScrub`, used by `OwnerlessBusinesses` and by `ClaimantDeletion` for the drafts it archives. Those drafts
keep the phone number and the encrypted home address today (S-3, A-4). It covers every branch, archived ones too.

| Data | What happens |
|---|---|
| `branch_contacts` | deleted: phones, WhatsApp, email |
| `branch_private_addresses` | deleted |
| `businesses.legal_name`, `previous_display_name`, `previous_display_name_kn` | NULL |
| The rename that waits for staff (four columns, 0058) | cleared. The queue lists only VERIFIED businesses, so it would come back with the reclaim and could name the new owner's shop after the old owner (S-1, A-3) |
| The location that waits for staff (`pending_*`, `location_review_*`) and `contact_review_*` | cleared, as `BranchPublicationService.ArchiveSql` does |
| `branch_special_hours.note` | NULL; the dates stay |
| `branch_contact_changes.previous_phones` | emptied to `'{}'`; the rows stay, since they are counted |

**Why every contact goes.** Nothing says whether a number is the person's own or the shop's: there is no `is_personal` flag, the
owner typed every value, `verified_at` is never written, and by `AccountClosed` the account's number is already gone.
V2-LIF-02.2 keeps a contact only "if independently valid", and none can be shown to be. The page then has no Call button; it
still gives its address and Directions. The next owner enters their own.

**The website goes too** (DEC-107 item 7, ST-121): it may be the person's own page, as a number may be their own.

**Kept:** the public name, description, photos and offers of a business with a public shop (DEC-089, D036). The write
rules already refuse phone numbers, email addresses and messaging links in the texts. The Privacy Notice must say so, and that a
grievance is the way to have one removed (C5).

## 5. A reclaim

- `ClaimService` already gives `RECLAIM_UNMANAGED` for an UNMANAGED business, and `ProviderVerified` already grants OWNER.
- `DecisionWrites.ApproveAsync` sets `management_changed_at = now` **only when the business was UNMANAGED**, and then clears the
  branches' `data_stale_since`. Never on a first approval (NEVER_MANAGED): it would make every new shop's prices "not
  confirmed" on its first day (A-2; ST-060 rejected it for the same reason).
- `ClaimRouting` sends every claim on a business that **lost its owner** (UNMANAGED with a `management_changed_at`) to HIGH_RISK,
  a platform admin's queue, by a rule of its own; CONFLICT still wins (S-9). A listing we seeded, which nobody owned, keeps
  ST-052's rule: a match with its own phone makes the claim STANDARD.
- Confirmations before `management_changed_at` no longer count for customers (S-9, built). **The owner's own list and page must
  say the same**: `OfferDtos` and the freshness filters of API-50.3 read the cut-off too, else a new owner sees a price or a rental
  as confirmed that customers see as old (architect hook on b761b5c7).

- **While nobody manages it, a confirmation is history** (DEC-073 item 4, V2-LIF-03.1): the item's page and the search card keep
  its date ("Last confirmed price ({date})"), always STALE, and no stock line. After the reclaim it isn't dated any more.

## 6. What follows the event

| Consumer | Today | Change |
|---|---|---|
| `BranchDocumentSource`, `OfferDocumentSource` | follow `ProviderVerified` | also `BusinessManagementChanged`, by the same fan-out |
| `BranchAvailabilityConsumer` | follows live and operational status | also `BusinessManagementChanged`, **as a business event**: its code takes any other event's aggregate for a branch and would do nothing (A-8) |
| `WebRevalidationConsumer` | badge and status | also `BusinessManagementChanged` |
| New in Identity: `StaffRolesOfOwnerlessBusiness` | none | On UNMANAGED, revokes the BRANCH_MANAGER and CATALOG_EDITOR roles given before the event, audited (`ROLE_REVOKED`); a late run can't touch the next owner's staff. DEC-052 item 7 |

Until that has run, `BranchAccess` refuses a role holder's writes while the business is UNMANAGED, as Catalog does (S-14): a
manager could otherwise put a phone number back (A-1). The branches this change
archives were never public, so they send no event.

A reclaim sends `ProviderVerified`, which they follow already; `BranchAvailabilityConsumer` gains nothing from it, as a
reclaimed shop has no live status until its owner sets one.

## 7. Migration (the next free number at the merge)

- `ck_live_history_cleared_reason` gains `UNMANAGED`.
- `branch_contact_changes`: the `cardinality(previous_phones) >= 1` check goes (the insert's code keeps the rule), and the
  trigger gets a guard of its own. An UPDATE passes only from non-empty to `'{}'`, with no other column changed, and only while
  the business is UNMANAGED or the branch or business archived. DELETE stays refused (S-4, A-5).
- No backfill: there is no production data.

A delivery of this consumer that fails for good leaves the number public, so its dead letter must raise the existing alert (S-4).

## 8. A business run from home (the owner's decision, 2026-12-25)

A SERVICE_AREA_ONLY branch has no public shop, so with its number gone what is left is often a person's name and area. Both
reviews advised against listing it. The owner decided that **it stays listed as not managed by its owner, like a shop**
(DEC-089 item 3), which is also what D037 says. Nothing special is built: the scrub (§4) removes the contacts and the private
address, and the name, description and area stay public.

What remains is then the deleted person's data when the business bears their name. The Privacy Notice must say so and name the
way to have it removed, a grievance (C5); the page of ST-115 says it before the last step.

## 9. Tests

Integration (real database): the sole owner of a published shop, each row of §2's table; two owners, one leaving, then the
other; both at once; an approval before, after and during; an approved claim whose role was skipped; a verified draft; a
suspended business; a redelivery; the event's effect on the branch and offer documents, the availability row and the web
refresh; a stranger's claim, its approval and what the new owner sees (no old number, address or confirmation). API: the
public profile and contacts answers. Privacy: no trace of the deleted person's number in any table outside the documented
retention records. End to end on the real stack: the steps of BUG-032.

Also: a first approval keeps the draft's confirmations; a late second event after a reclaim; two drafts and two workers; a waiting
rename and a waiting address, through a reclaim; a manager's write before and after the revocation; the trigger's refusals.

## 10. The reviews' findings

| Finding | Where |
|---|---|
| S-1, A-3 the waiting rename returns | §4 |
| S-2, A-4 more personal fields | §2, §4 |
| S-3, A-4 archived drafts keep the phone and home address | §4 |
| S-4, A-5 the old numbers can't be emptied as first written | §7 |
| S-5, A-1 staff roles (DEC-052 item 7) | §6 |
| S-6 free text in claims | ST-116 |
| S-7, A-7 a late event strips a new owner | §3 |
| S-8 audit content; S-9 routing | §2; §5 |
| S-10 the owner is told which shops, before the code | ST-115 |
| A-2 a first owner's prices | §5 |
| A-6 deadlock; A-11 one statement per table | §3 |
| A-8 the availability consumer | §6 |
| A-9 SM-03 has no REVOKED → VERIFIED | recorded for ST-086. V2-LIF-03.2 (unmanaged shops out of "open now") stays with V2; 01 §4.10 doesn't ask for it |
| A-10 two decisions numbered 088 | this one is DEC-089 |
