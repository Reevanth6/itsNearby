# The pilot's journeys on the real system, round two (2026-12-25)

What round one (`pilot-journeys-2026-12-24.md`) left out, in the same way: a production web build against the real API, worker,
database and file storage (main a8dba927), a browser session for each person. **Not real here:** the sign-in code, the malware
scan, the address lookup. For the rental shop and the locations, staff approvals were written into the database.

| Case | IDs | Result |
|---|---|---|
| TC-J2-001 Staff ask for more information; the owner reads what and by when, adds a photo and replies | J03, PROV-03 | PASS |
| TC-J2-002 Staff reject with a note; the owner reads the reason and the last day to appeal | J03, PROV-03.2 | PASS on the claim's page; BUG-033 on the overview |
| TC-J2-003 The owner appeals; only a platform admin may decide it | J10, API-90.4 | PASS (403 for two moderators); BUG-034 |
| TC-J2-004 The appeal is upheld and the claim approved | J10, PROV-03.2 | **FAIL: BUG-031.** The API approves it; the page can't |
| TC-J2-005 A second person looks for the verified shop, by its name and by its phone | J03, D038 | PASS: "already has a verified owner", with a way to support. Before it is verified it isn't shown to others |
| TC-J2-006 A suspension and its lifting | OPS-01 | PASS: gone from the API and search within 7 s and back within 7 s, with the history. The owner is told and led to support |
| TC-J2-007 A rental: finding the category by "bike rental", the rent, terms and papers; the customer's page | ST-110, DEC-085 | PASS |
| TC-J2-008 The QR standee, and where its code leads | ST-098, DEC-083 | PASS: `/b/{id}` leads to the shop's page. Printing wasn't tried |
| TC-J2-009 The redrawn staff pages: queue, case, decision, business | ST-097 | PASS |
| TC-J2-010 An owner deletes their account | ID-05.1, ID-05.2 | The account: PASS, within 9 s, signed out, and the phone can sign up again. The shop: **FAIL, BUG-032** |
| TC-J2-011 Logs of the API and the worker | NFR-09 | PASS: no error, and no phone in them |

## Missing, for the product owner

1. **No page of the web or the app deletes an account or downloads its data.** The API does both (ST-011, ST-015), and
   launch-readiness B4 needs them; no story in the backlog builds the screens.
2. **The pilot needs two platform admins:** an appeal can't be decided by whoever rejected the claim.
3. A rent left empty says "Enter the price."; "Enter the rent." would fit.

## Still to run

Two people claiming one listing that nobody owns (none exists until listings are seeded, ST-083), stock going stale, locking and
unlocking an account, printing the standee, Android, and all of it on staging with real codes.
