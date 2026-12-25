# ST-115 Delete my account, download my data: design

Status: PROPOSED (2026-12-25), for the architect and security reviews, before any code.
Requirements: ID-05.1, ID-05.2, ID-05.3, AC-ID-05.a, API-10.6, API-10.10, 02 SCR-MC-15 and SCR-MC-17, V2-LIF-01.2, D036, B4.
Decisions: DEC-008 (both are carried out at once; the file for 7 days), DEC-089 (a deleted owner's shop; the web first), DEC-091
(the file holds everything we have about the person). Android before its own launch.

## 1. What exists

The API does both (ST-011, ST-012, ST-015): `POST /v1/me/deletion-requests` with a fresh code, and
`GET /v1/me/data-exports/{id}`. Three things are missing for a page:

1. **The file can't be found again.** Only the answer to the request names it. Whoever closes the tab has lost it, though it is
   kept for 7 days.
2. **Nobody is told what happens to their shop.** The request answers `blockers: []` always (a TODO of ST-050).
3. **The file holds Identity's data only:** the account, the consents, the sign-ins and the requests. We also hold recent searches,
   claims and businesses, and grievances of that person.

## 2. The page

"Your data" at `/{locale}/account`, from the Account menu, for signed-in people; a guest is asked to sign in and comes back.
Never indexed or cached. Two parts:

**Download your data.** One sentence on what the file holds; "Get my data". A code is sent to the account's phone and typed in the
same sheet as sign-in. Then: "Preparing your file", and within seconds "Your file is ready until {date}" with Download. A file that
is still there is offered on every later visit, so nobody makes a second one by accident.

**Delete your account.** What goes and what stays, in plain words (§4). Then the shops that lose their owner, by name:

> **Kaveri Fans** will stay on StepNear as "not managed by its owner". Its phone numbers are removed, and someone else may claim it.

For a business run from home the sentence adds that its name and area stay, and how to have them removed (DEC-089 item 3).
Someone with a co-owner reads that the business stays with them. "Delete my account" opens a question ("This can't be undone"),
then the code, then the request. The person is signed out on every device and lands on "Your account is deleted".

## 3. The API

| What | Change |
|---|---|
| `GET /v1/me/deletion-requests` (new) | The caller's own requests, newest first, at most 10: kind, status, `requestedAt`, and for a file `readyUntil` while it can be downloaded |
| `GET /v1/me/account-closure` (new) | `businesses: [{ id, name, isLastOwner, hasPublicPlace }]`: what the page says before the code is asked for (V2-LIF-01.2) |
| `POST /v1/me/deletion-requests` | `blockers` names `SOLE_OWNER` when there is one. It never refuses (ID-05.2) |
| `GET /v1/me/data-exports/{id}` | The file's name says StepNear |

Each is the signed-in person's own data: the session is checked again, `no-store`, before consents, no id of anyone else.

**The file's other parts.** Identity asks each module for its part through one contract, `IPersonalDataPart` (a section name, and a
read on the job's own connection, ARC-02.3). Engagement gives the recent searches, Provider the claims (never staff's notes or who
decided) and the businesses the person owns or created, Support the grievances. The file's `format` becomes 2.

## 4. What the page must say truthfully

- **Goes at once:** the phone number, the name, sign-ins on every device, recent searches, claims that wait, drafts.
- **Stays, without the person's name or number:** what was agreed to and when; that the account was deleted; a decided claim's papers,
  for as long as the Privacy Notice says (OD-11).
- **For a day:** the record of the sign-in codes, against misuse.

Each line names the test that proves it. The words need the lawyer before the public launch (C1, C5).

## 5. Security points to settle in the review

- A code of its own for each action (`ACCOUNT_DELETION`, `DATA_EXPORT`), spent once, as the API does now.
- Someone who holds the phone can delete the account (BUG-032, S-10): the page names the shops first; is a message to the person's
  other devices needed?
- The file is personal data on a shared computer: no copy in the browser's storage; Download asks the API each time.
- The claims part must not tell a claimant anything the claim's page doesn't.

## 6. Slices

1. **The API** (§3) with the file's parts. Also the ids of BUG-032's cleared live statuses (UUIDv7, architect hook).
2. **The web page**, with its screens shown to the owner first.

## 7. For the owner

1. What the file holds: everything we have about the person (DEC-091).
2. **Open: the page's look.** A drawing comes before slice 2 is built.
