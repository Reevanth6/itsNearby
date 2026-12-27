# Sign-off of the stories in test (2026-12-27)

The owner asked for the 38 stories in `IN_TEST` to be tested and set to `DONE` where possible. **18 are DONE, 20 stay**, each with its reason in the backlog.

**A story is DONE here when:** every acceptance criterion in its scope has a test that checks it, or a run on the real system;
`requirements_trace.py --story` passes; no S1 or S2 bug of it is open; and what the web shows of it was tried on a real stack.

**The system:** a production web build against the API, worker, database and file storage built from main ca82848f, as a compose project
of its own with its own ports, in Chromium, one browser for each person: an owner of two businesses, a second owner, two customers, two guests,
a moderator and two platform admins. **Not real here:** the sign-in code (the test inbox), the malware scan and the address lookup.

**Not covered, and why:**
- **Android on a phone.** Its widget tests and the emulator's smoke test pass in CI; nobody has yet run the app on a phone against the real API,
  and this laptop has no Android SDK. Stories that are only Android stay. Mixed stories are signed off on their tests, and the phone is
  one round with ST-085: the dialer, maps, Share, the location prompt, coming back after "Don't keep activities".
- **Screen readers, a print of the standee, and a Kannada reader:** each needs a person.
- **Kannada screens and iOS** are out of R0 (DEC-071, DEC-031).

## What was run

| Case | IDs | Result |
|---|---|---|
| TC-S-001 An owner signs in over the home page, adds a business with a hidden character in its name, then without | ST-013, S-83 | PASS: refused with "This has hidden characters…" |
| TC-S-002 Documents and a photo that holds a GPS position, sent for review | J03, B5 | PASS: the stored file has no EXIF |
| TC-S-003 Staff get a role and an authenticator, open the evidence, approve | ST-091, ST-090, J10 | PASS: each step is in the audit log; the log refuses update, delete and truncate |
| TC-S-004 A shop by the phone's GPS, checked by staff, hours, phone, published, a product | J04, ST-051, ST-060 | PASS. Weekly emergency hours reach no customer: BUG-039 |
| TC-S-005 A guest finds "havells fan", opens the item and the shop; no phone number in any answer | J01, ST-041, ST-037 | PASS: the brand and the category were counted |
| TC-S-006 A customer signs in on the shop's page and gets Call and Directions | ADR-12 | PASS: the tap is recorded |
| TC-S-007 The script policy, the old Kannada addresses, the standee's short address | ST-092, ST-096, ST-098 | PASS. The home has no `WebSite` data: BUG-043 |
| TC-S-008 "Report wrong info": hours by a guest, a fraud by a customer; the owner answers, staff close | ST-071 | PASS: the owner hears of the hours and never of the fraud |
| TC-S-009 A home-visit branch: its private address in 146 answers and files of 11 pages and calls | LOC-05.1 | PASS: nowhere |
| TC-S-010 Location refused, an area chosen and kept, suggestions, filters and Back, recent searches | ST-022, ST-024, ST-033, ST-035 | PASS |
| TC-S-011 A complaint by a guest, seen by staff | ST-080 | PASS |
| TC-S-012 "Get my data" and "Delete my account" | ST-115 | PASS: the file holds that person only; anonymised in seconds. A file whose job died: BUG-036, reopened |
| TC-S-013 A claim refused, appealed with a file, taken by an admin, upheld, approved | ST-093, J10 | PASS |
| TC-S-014 The owner deletes the account; another person claims the shop, is refused, appeals, is denied | ID-05.2, J10 | PASS. Who refused a claim can take its appeal, though not decide it: BUG-040 |
| TC-S-015 A scooter for rent: the rent by the day, deposit, papers, a date it is free from | ST-110 to ST-113 | PASS: rent and availability are confirmed apart. BUG-042 |
| TC-S-016 A women's PG room in a shop that shows its address, then in a branch that shows only its area | ST-114, LOC-05 | PASS: refused, then listed without the address |
| TC-S-017 New Terms while an owner is signed in | DEC-006 | **FAIL: BUG-038** |
| TC-S-018 A branch manager works in the branch, and opens another branch, a claim and staff pages | API-04.2 | PASS: 404, 404 and refused |
| TC-S-019 A possible seller's card, exact offers first, a chosen distance, five wrong codes | the always-run checks 1, 4, 7, 9 | PASS |
| TC-S-020 The logs of the API and the worker, and the columns that could hold an address or a point | AC-LOC-01.7, ARC-09.1 | PASS: no phone, code, point or IP; IPs are kept as keyed hashes only |

The 22 bugs verified and closed carry their steps in [bugs.md](../../../../Docs/delivery/bugs.md).

## For the owner to decide

1. **OD-04** (ST-021): other companies' listings in the results. Not built; take it out of the first launch?
2. **LOC-01.8** (ST-024): clear the kept area when someone signs out, and a "Clear location data" button. Build, or leave out?
3. **Filters** (ST-032, ST-035): by live status, by emergency service, sorting by rating, counts beside categories. After the launch?
4. **ENG-02** (ST-033): a switch for "don't remember my searches". The API has it. Build the switch, or later?
5. **Claims** (ST-050): choosing the branches in a claim, and checking a business again after a year. After the launch?
6. **Search upkeep and load** (ST-030, ST-034): an hourly check of the search index, a button to repeat a failed job, a two-hour load run and a run at 150
   searches a second. With the hosting (ST-084)?

## Seen, not bugs

- "Nothing needs your attention" shows on the overview of a verified business that has no shop yet; the line below says customers can't find it.
- A deposit typed as "2000" is shown as "2000": it is a free text by design, and "₹2,000" as its example would help.
- An owner of an electrical shop who searches the categories for "electrical" finds an electrician, cables and panels, and no shop.
