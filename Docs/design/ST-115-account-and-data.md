# ST-115 Delete my account, download my data: design

Status: reviewed 2026-12-25 by the architect and by security, both APPROVE WITH CHANGES; every finding is taken in (§9), and
the owner has confirmed §8 and the page's drawing (DEC-092 item 4, 2026-12-26).
Requirements: ID-05.1, ID-05.2, ID-05.3, AC-ID-05.a, API-10.6, API-10.10, 02 SCR-MC-15 and SCR-MC-17, V2-LIF-01.2, D036, B4.
Decisions: DEC-008 (both are carried out at once; the file for 7 days), DEC-089 (a deleted owner's shop; the web first), DEC-092
(the file holds everything we have about the person). Android before its own launch.

## 1. What exists, and what is missing

The API does both (ST-011, ST-012, ST-015): `POST /v1/me/deletion-requests` with a fresh code, and
`GET /v1/me/data-exports/{id}`. Missing for a page:

1. **The file can't be found again.** Only the answer to the request names it.
2. **Nobody is told what happens to their shop.** The request answers `blockers: []` always.
3. **The file holds Identity's data only**, in clear text in the database.
4. **BUG-036: a request that failed for good can't be repeated.** After 10 tries its job is dead, the request stays REQUESTED, and
   asking again returns that same request, for a file and for a deletion (A-2).

## 2. The page

"Your data" at `/{locale}/account`, from the Account menu, for signed-in people; a guest signs in and comes back. Not indexed, not
cached; added to the middleware's matcher (A-14).

**Download your data.** What the file holds and what it leaves out (§4). "Get my data" sends a code to the account's own phone;
the person never types the number (§3.3). Then "Preparing your file": the page asks again for up to a minute, and after that says
that it takes longer, and to come back or to ask again (BUG-036). Then "Your file is ready until {date}" with Download. Later, or in another browser,
Download asks for a new code (S-2). The page says that the file stays in the computer's Downloads. It is fetched as a blob whose
address is revoked, and named `peeknear-your-data.json` by the page (A-10, S-9). A file the person didn't ask for is seen here.

**Delete your account.** What goes and what stays (§5), then each shop by name with what happens to it (§3.2):

| Outcome | What the page says |
|---|---|
| `STAYS_UNMANAGED` | **Kaveri Fans** stays on PeekNear as "not managed by its owner". Its phone numbers are removed, and someone else may claim it. (Run from home: its name and area stay too, and how to have them removed) |
| `STAYS_WITH_CO_OWNER` | **Kaveri Fans** stays with its other owner. |
| `STAYS_SUSPENDED` | **Kaveri Fans** stays suspended, and nobody sees it. |
| `REMOVED` | **Kaveri Fans** was never published. It is removed. |

The list is read again when the question opens, as a co-owner may have left meanwhile. Someone who wants a home business's name
removed is told to ask **after** the deletion, as a guest: an open grievance of the account goes with it (S-3). "Delete my account"
asks "This can't be undone", then the code, then the request.

**After it** the browser goes to `/{locale}/account/deleted`, which reads no session and asks nobody to sign in (A-7): "Your account
is being deleted", because the worker does it seconds later. Then the page signs out, and clears the last area, the saved places
and the recent searches of this browser (S-9). When the answer is lost, the page reads the requests again: 401 means that it is
done. As built, another tab doesn't go there: it hears that this browser signed out (DEC-009) and shows "Sign in to see your data",
as a 401 alone may also mean "signed out of all devices", and the page must not say that an account is gone when it isn't. One case
stays: the answer is lost and, in the same moment, the session is ended elsewhere. The API's 401 doesn't say which it was, so the
page then says "being deleted"; whoever signs in again finds the account as it was (accepted, architect hook 2026-12-26).

## 3. The API

### 3.1 The requests and the file

- `GET /v1/me/deletion-requests` (new): the caller's own, newest first, at most 10: kind, status, `requestedAt`, and for a file its
  id and `readyUntil`. No id for a deletion.
- `GET /v1/me/data-exports/{id}`: as today for 15 minutes in the session family that confirmed it with a code. After that, or in another
  session, it needs a new `DATA_EXPORT` grant, else 403 `step_up_required` (S-2). Audited as `DATA_EXPORT_DOWNLOADED`.
- **BUG-036:** a repeated POST enqueues the job again when none is active. The job's dedup key makes that safe.
- A new file replaces the old one.

### 3.2 What happens to the shops

`GET /v1/me/account-closure` (new): `businesses: [{ id, name, outcome, hasPublicPlace }]` for the businesses the caller owns. The
outcome comes from **one rule that `OwnerlessBusinesses` uses too**, in Provider, behind a new read in its contracts; a test
compares the preview with what the deletion then does, for each outcome (A-4, S-8). `blockers` of the POST has the same list as
`SOLE_OWNER` entries. Neither ever refuses, with one exception: the last platform admin is told to hand over first (409
`last_platform_admin`), as `StaffRoleCommands` guards already (A-11).

### 3.3 The code

- A STEP_UP code without a phone goes to the account's own phone. Today the page would have to know the full number, which no
  answer gives it (A-9). With a phone it is checked as now.
- **The action is bound to the code when it is sent** (`purpose` on the challenge) and no other can be done with it (S-7), so nobody can
  ask someone for "the code for your file" and delete the account. The admins' step-up sends its purpose too.

All of it stays in the `/v1/me` group: the session checked again, `no-store`, before consents, as these are rights (DEC-006's
list, `ConsentGateTests`).

## 4. The file

**Sealed.** The whole file is stored encrypted (`FieldEncryptor`, bound to the request's id) with its key version, instead of the
clear `jsonb`, and opened only for the download (S-1). So the worker needs the key: its Development settings (which compose uses),
the tests and the deployment give it, and it refuses to start without it (A-1). `content` stays for one release: a file that the
release before made is still downloaded for its 7 days, and a later migration drops the column (ARC-08.4).

**Parts.** One contract, `IPersonalDataPart`: a section name, and plain reads on the job's connection, without locks (ARC-02.3). As
built it is in Infrastructure, beside `IJobHandler` and `IEventConsumer`, which modules implement and the worker registers too, so
Admin and Catalog need no reference to Identity. The worker registers all of them in one place, `PersonalDataParts`, in the file's
order; the job can't be made without it. All of the file or none. An exception of a part never carries a value: the job stores its message (S-10). A
list holds at most 5,000 rows, the newest (`PersonalDataReader.ListAsync` is the one way to read a list), and the file names each
list that was shortened; sessions are one entry a device (A-8). A test starts the worker's
real registrations and compares the exact set of parts, since a forgotten one would vanish in silence (A-5).

| Part | In the file | Left out, and why |
|---|---|---|
| Identity | the account with its status, consents, one entry a device, requests, roles | hashes, tokens, codes (24 h), authenticator secrets, counters |
| Engagement | recent searches, the recording setting | |
| Provider: claims | what the claim's own page shows: status, dates, notes, replies, appeals, the reference number given, each paper's type, date and how long it is kept | the papers themselves (the file says how to ask for a copy); staff notes, risk, queue, who decided (§8). Built on `ClaimService.ReadAsync`, so it can't say more of a decision than the page (S-6, DEC-068); the messages staff wrote to the person are there as long as they are kept, also once the page has gone on to the next step (BUG-045) |
| Provider: businesses | for an active owner, or the creator of a draft nobody verified or owns, open or archived (what the account's deletion scrubs): profile, names before and waiting, legal name, branches with their place, contacts and earlier ones, private address, notes on days off and on the live status | everything of a business the person only once created: its name and when (A-6, S-4). Never co-owners or staff. Opening hours and service areas: the shop's, not a person's |
| Catalog: offers | the offers of those same businesses (`IPersonalBusinesses`, Provider's answer) | who of the business changed one |
| Support | the person's grievances: text, contact, status, dates, outcome, and the answer staff wrote to them | who handled it |
| Trust | nothing: a report of wrong information is kept without the account, under a key that matches nothing else (ST-071, DEC-093) | the file says so |
| Media | uploads: type, size, date | the files, and what the scan measured of a photo's place |
| Admin | the person's own actions in the audit log: what, when and with which browser | hashes; what or whom it was done to, as a staff member's actions name other people |

A test maps every column that names a user or holds a contact to a part or to a written reason; a new column without either fails
it (A-5, S-5; `PersonalDataCoverageTests`). The file starts with what it leaves out, in English and Kannada (`DataFileNotes`). Its
format is 2.

## 5. What the page says about deletion

Each line is written from the code that does it, and names its test.

- **Goes within minutes:** the phone number and the name; every sign-in; recent searches; roles; grievances; the phone numbers and
  the private address of shops that lose their owner and of unfinished shops.
- **Is closed, and its papers are kept for a time:** a claim that waits is withdrawn; its papers stay a year, an approved claim's three
  (OD-11). A paper may carry the person's name. How long the words in a claim stay is ST-116.
- **Stays:** the public page of a shop (its name, texts, photos); that the account was agreed to and deleted, under a number instead of a
  name; the security log, for 3 years.
- **For a day:** the phone number in the record of the sign-in codes, against misuse.

The lawyer reads the words before the public launch (C1, C5).

## 6. At the same moment

- An export and a deletion of one person take turns on the user's row (built, tested on two workers).
- A co-owner who leaves between the page and the deletion: `OwnerlessBusinesses` decides when it happens; the page read the list again.
- Two tabs: the second request returns the first (`ux_deletion_open`).
- The export holds the user's row for as long as its reads take, which the limits of §4 bound. Measured on the local stack
  (2026-12-26) with 5,000 branches, contacts, offers, searches and actions each: 1.8 s for the job and 0.8 s for the download of
  a file of 13.4 MB.

## 7. Slices

0. **BUG-036**, alone and first: a failed request can be repeated.
1. **1a, the API:** the two reads, the outcomes, the code's action, the last admin; the UUIDv7 ids of BUG-032's cleared live
   statuses (architect hook); and the download's code (S-2), since the list gives the file's id.
2. **1b, the file:** the parts, the key, the encryption. Security review of the code.
3. **2, the page**, as drawn and approved on 2026-12-26:
   - the download box says what the file holds and leaves out; once ready, its last day, Download, that it stays in this device's
     Downloads, and to sign out of all devices if the person didn't ask for it;
   - the delete box says what goes, names each shop with its outcome, and opens "What stays, and for how long";
   - the code's sheet says where the code went and the one thing it does;
   - the question's main button is "Keep my account"; the other sends the code;
   - then "Your account is being deleted", with the way home.

   As built (2026-12-26): `components/account/`; the code's steps are the sign-in's own (`useOneTimeCode`, `CodeStep`), and its sheet
   the sign-in's (`Sheet`). A code that worked is kept for a retry while its request fails, so nobody waits for a second one. The
   focus goes to "Preparing your file" when the button that asked for it is gone.

   UX review (2026-12-26, against the drawing, at 320 and 390 px, light and dark, axe on the page and each sheet): the question is a
   sheet like the code's, not a bordered box (fixed); "What stays" keeps the arrow that says it opens (fixed); the menu's link is as
   large as its neighbours (fixed). Open: the words need the lawyer (C1, C5), and Kannada its native speaker (ST-106).

For ST-086: both new reads, `data-exports/{id}`, the blockers' shape, the challenge's purpose. "Offer a transfer first" (SCR-MC-17)
waits for ST-102.

## 8. Confirmed by the owner (DEC-092 items 2 and 3, 2026-12-25)

1. **Our staff's private notes about a claim, and the risk marks, stay out of the file**, and the file says so. The lawyer
   should confirm it (C1).
2. **Someone who holds a person's unlocked phone could delete the account, and it can't be undone** (BUG-032, S-10). DEC-008 decided
   against a waiting time, and it stays so; the page names the shops and asks twice.

## 9. The reviews' findings

| Finding | Where |
|---|---|
| A-1, S-1 the sealed file, the worker's key | §4 |
| A-2 a failed request locks the person out | BUG-036, §3.1 |
| A-3, S-3 what the page promises | §5, §2 |
| A-4, S-8 the outcomes | §3.2 |
| A-5, S-5 what the file covers | §4 |
| A-6, S-4 "owns or created" | §4 |
| A-7 after the deletion | §2 |
| A-8 limits | §4, §6 |
| A-9 the code without the number; S-7 the action bound to it | §3.3 |
| A-10, S-9 the file's name; shared computers | §2 |
| A-11 the last platform admin | §3.2 |
| A-12, A-13, A-14 ST-086, slices, matcher | §7, §2 |
| S-2 the download's own code | §3.1 |
| S-6 what a claim's page hides | §4 |
| S-10, S-11 audit, one file, the group | §3.1, §3.3 |
