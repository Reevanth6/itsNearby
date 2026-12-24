# The pilot's journeys on the real system (2026-12-24)

The first run of the journeys from end to end: a production build of the web against the real API, worker, database and
file storage (main 1ca20995, a compose project of its own), in Chromium, one browser for each person. The e2e suite
scripts the API, so it can't show what this shows. The staff pages changed in #208 the same evening and were not run again.
**Not real here:** the sign-in code (the test inbox), the malware scan, the address lookup (off, so every shop location waits
for staff), and the web's instant refresh.

| Case | IDs | Result |
|---|---|---|
| TC-J-001 A new owner signs in and comes back to the business pages | J04, ID-01 | PASS. A wrong code says how many attempts are left |
| TC-J-002 Adds a business: search, "Is it one of these?", categories, relationship | J04, PROV-01 | PASS, with BUG-024 for whoever stops before the last step |
| TC-J-003 Uploads a document and a shop photo, and submits | J03, PROV-03 | PASS. BUG-026 on the overview afterwards |
| TC-J-004 Adds a shop branch by phone GPS, a phone number, a week's hours, a product | J04, PROV-04, CAT-01 | PASS. BUG-028 |
| TC-J-005 Staff: role and authenticator by the ops commands, the queue, the evidence | J10, DEC-040 | PASS. Opened files carry the reader's id and the time |
| TC-J-006 A moderator can't decide a high-risk case; a platform admin takes it over and approves | J10, API-90.4 | PASS (403), then the owner's role came by itself |
| TC-J-007 Staff accept the location; the owner publishes the branch, then the product | J04, PROV-04 | PASS. BUG-027. In search 1.7 s after the product was published |
| TC-J-008 A guest sets an area, searches "havells fan", opens the product and the shop | J01, SRCH-01, SRCH-05.1 | PASS. Before the product was public the shop was a possible seller, with no price |
| TC-J-009 No phone number reaches a guest; "Sign in to call" signs in over the page and then shows Call and Directions | J01, ADR-12 | PASS |
| TC-J-010 A signed-in stranger opens the owner's business, branch and claim, and a staff case | API-04.2 | PASS: 404 for the first three, 403 for staff |
| TC-J-011 A home-visit branch: no trace of its address, floor, landmark, pincode or phone in 9 public pages and answers | LOC-05.1, J06 | PASS. BUG-025 on its areas |
| TC-J-012 A platform admin suspends the business | OPS-01, DEC-071 | PASS. Gone from the API and search within 4 s, from its web page about 5 minutes later. The owner is told |
| TC-J-013 A lost authenticator is reset; the last admin's needs `--force` | DEC-040 | PASS |
| TC-J-014 Logs of the API and the worker | NFR-09, ARC-09.1 | PASS: no error, and no phone, private address or code in them |

## Seen, not bugs: for the product owner and UX

1. **The category step lists 247 categories** (about 26,000 px on a phone) with Continue under them. Search is there; the list
   could start closed.
2. **A shop's page is titled by its branch.** "Jayanagar" is the heading and the tab's title, and "Sri Balaji Electricals"
   is small under it. As ST-042 designed it (branch name, then the business's), but an owner names a branch by its area.
3. **"Publish" for a draft product is inside "More for …"**, so an owner may take a saved draft for a public one.
4. **A phone shows a product's name against the edge of its card** on the owner's products page.
5. **The authenticator entry is still "itsNearby"**, on purpose (`brand.ts`). Settle it before pilot staff enrol: it stays in
   their app.

## Still to run

A refused claim and its appeal, more information asked, stock going stale, account deletion, lifting a suspension, two
owners claiming one shop, Android, and all of it again on staging with real codes.
