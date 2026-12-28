# Sign-off after the fixes (2026-12-28)

The round after [2026-12-27](story-sign-off-2026-12-27.md): the fixes of #254, #258 and #259 on merged main, and the stories that waited for
them or for DEC-101. **8 bugs are closed, 8 more stories are DONE, 7 stay**, each with its reason in the backlog.

**The system:** a production web build against the API, worker, database and file storage built from main c0fe1688, as a compose project of its own,
in Chromium, one browser for each person: an owner, a claimant, two customers, guests, a moderator and two platform admins. The database held
data from the day before, so migrations 0079 to 0081 ran on it. **Not real here:** the sign-in code (the test inbox), the malware scan and
the address lookup.

**Not covered:** the app on a phone (its widget tests pass in CI; BUG-047 and BUG-048 are open), screen readers, Kannada screens and iOS.

## What was run

| Case | IDs | Result |
|---|---|---|
| TC-S-021 New Terms while an owner and a customer are signed in; again while the owner types | BUG-038, DEC-006 | PASS: both are asked and go on; what was typed is kept and saved; no code is sent |
| TC-S-022 "Get my data" whose job died | BUG-036, ID-05.3 | PASS: "Ask again" after a minute, and at once after a reload; the file comes and downloads |
| TC-S-023 Weekly emergency hours, at a shop and at a home-visit branch, read by a guest | BUG-039, PROV-05 | PASS |
| TC-S-024 A claim refused by an admin and appealed: the same admin, a moderator, a second admin | BUG-040, BUG-034, J10 | PASS: the reason on the page, 403 from the API; the second admin upholds it |
| TC-S-025 The history of that claim, and its listing | AC-PROV-03 | PASS: sent, not approved, appealed, under review again; the listing never became public |
| TC-S-026 Live status lengths, and one that ends tomorrow | BUG-041, DEC-072 item 1 | PASS |
| TC-S-027 A sixth branch, then one archived and another added | BUG-041, PROV-04.2 | PASS: "This business has as many branches as it can. Archive one to add another." |
| TC-S-028 Freshness after migration 0081 on a database with data | BUG-041, DEC-072 item 6 | PASS: stock 1 day, prices 7 days, no category of its own |
| TC-S-029 A scooter saved without its rent; a service apartment's deposit | BUG-042 | PASS |
| TC-S-030 The home for search engines; the picture of a shared link on four kinds of page | BUG-043, 02 §4.2 | PASS |
| TC-S-031 The alert for late claim papers, with the rule of now and of before | BUG-044 | PASS: with the old rule three of four cases give 0 |
| TC-S-032 A sign-out after a search from the phone's position and from a saved Home; then Back, Forward and a reload | LOC-01.8, DEC-101 | PASS: neither point is searched from again |
| TC-S-033 The same with two tabs, and with a session ended from elsewhere; a guest's own area afterwards | LOC-01.8 | PASS: the second tab forgets too; saved places and the guest's area stay |
| TC-S-034 A home-visit branch with emergency hours: its private address in 144 answers and files | LOC-05.1 | PASS: nowhere |
| TC-S-035 A possible seller's card, exact offers first, a chosen distance, five wrong codes, what isn't in the first version | the always-run checks 1, 4, 7, 9, 10 | PASS: an exact offer 4.4 km away stands before a possible seller who comes to the place searched from |
| TC-S-036 No blocked category in the catalog | 08 §3.26, Q1 | PASS |
| TC-S-037 The shop's page as a mid-range phone on 4G (CPU slowed 4x, five cold loads) | UX-WEB-10 | PASS: 1.7 s for its main content (at most 2.5); 147 kB of script by the build's count (at most 150) |
| TC-S-038 A number whose last two codes failed | DEC-005 | **FAIL: BUG-064** |

## For the owner to decide

Small things that the documents name, nobody built and no decision covers. Recommended: all with ST-118, after the launch.

1. **Ranking (ST-032):** open serious reports and an incomplete listing don't lower a shop; when reading the words of a search fails, there is no plain search instead.
2. **Home and search box (ST-033):** a "Nearby" section, removing one recent search, and the place found in the words while typing.
3. **Category pages (ST-042):** more than the first 20 shops, and the FAQ text.
4. **Claims (ST-050):** finding a double by its address; a claimant's private draft of an existing listing.
5. **Two details:** the nearest area we serve, in the notice for a place outside Bengaluru (ST-024); "Confirm your shop location" in the owner's list of things to do (ST-051).

Before the launch, and small: BUG-064 (sending paused), BUG-065 (earlier phone numbers), "View public listing" (ST-053).

## Seen, not bugs

- After a sign-out, a search from a *named area* still has that area's centre in its address, as any address stays in a browser's history. The page says
  "These results are for another place". Accepted in the security review: it is a public place, not the person's own point.
- A new product shows on the shop's page within five minutes (DEC-041); the shop's own details show at once.
- The first sign-in asks for the recent searches a moment before the consents are saved (403), and again right after (200).
- The results page's first load, measured as in TC-S-037, takes 4.7 to 5.3 s; 4.0 s on 2026-12-10 with an API that answered at once. Known (developer notes, ST-035); measure on a real phone.
- "Too many attempts. Try again in 2168 s.": the wait is right, and 36 minutes would read better.
