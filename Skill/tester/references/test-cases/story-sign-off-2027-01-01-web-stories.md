# Sign-off of nine stories and two bugs, web and API (2027-01-01)

**DONE: ST-013, ST-032, ST-042, ST-050, ST-053, ST-116 and ST-122. BUG-094 and BUG-096 are closed.** ST-033 and ST-119 stay in test: no check
failed, but their Android part hasn't been used ([below](#what-stays-in-test)). No new bug was found.

**The system:** the API, worker, database, file storage and a production web build of main 343232bd, as a compose project of its own, and a second
API and web on the relevance seed. Journeys 01 to 11 of the walkthrough ran first, to the end and without a page error.

**Set in the database, because nothing else can do it in a test:** the age of claims, how many people a report counts for (every test account shares
one network), the copies of a shop that fill a category, and the place that came from a typed address.

**Not real here:** the sign-in code (the test inbox), the malware scan and the address lookup.

**Not covered:** the Android app, which the owner has put on hold, so its parts of these stories rest on their automated tests. Screen readers.
ST-119's plain search when reading the words fails, and how complete a listing is in the ranking, are proven by their automated tests only.

## What was run

| Case | IDs | Result |
|---|---|---|
| TC-S-054 "brush", "colgate brush", "oral b brush", "lock", "godrej lock", "padlock", "lock repair", "cement"; again without migration 0090's words | BUG-094 | PASS: toothbrushes, the padlock first, the key maker, and no "replacement". Without the words "colgate brush" and "oral b brush" find nothing |
| TC-S-055 The console's list at 320, 360, 412 and 599 px | BUG-096 | PASS: every cell starts 16 px in, and nothing is off the screen from 320 to 1,280 px |
| TC-S-056 "Nearby", the place while typing, one recent search removed | ENG-01, ENG-02, SRCH-03.1, LOC-05.1 | PASS: no phone, no distance for a home-visit business; another person's entry is 404 |
| TC-S-057 Pages, cursors, the radius ladder and a chosen radius | SRCH-X4, LOC-03.1 | PASS: nothing twice over 4 pages; a chosen radius never widens |
| TC-S-058 Two people, then three, report a shop; then staff's time is over | DEC-104, RPT-02.4 | PASS: two change nothing; three lower it in 6 judged searches and hide it in none; then the order is back |
| TC-S-059 Hosur and Mysuru | DEC-104 | PASS: Sarjapura, about 14 km, is named for Hosur, and nothing for Mysuru |
| TC-S-060 45 places of a category, and pages that don't exist | SCR-WC-03, UX-WEB-01 | PASS: 20, 20 and 5, none twice; each page canonical to itself; the others 404; the questions are shown |
| TC-S-061 A new claim at a listed address, or with a listed phone | PROV-01.1 | PASS: staff see the listing to link; another name at the same address isn't named; the claimant is told nothing |
| TC-S-062 A claimant's private draft: kept, old versions, others, approved, withdrawn, closed | PROV-02.1, INV-04, DEC-105 | PASS: the public listing and the search never changed |
| TC-S-063 "Confirm its location" in the owner's list | ADR-13, DEC-104 | PASS: shown for a place from a typed address, opens the location part, and goes while staff check the place. The owner's GPS went to staff here, as there is no address lookup |
| TC-S-064 A stolen account: locked, then opened with no proof, one, the same twice, a made-up one and two | API-90.15, OPS-01.3 | PASS: only two different proofs open it; the thief is signed out, and a moderator gets 403 |
| TC-S-065 Claims on each side of 90 days, 1 year and 3 years | AC-ID-05.a, OD-11, DEC-099, DEC-100 | PASS: words and papers go when their time is over, and the result and dates stay; 7 files gone from the storage, 8 kept |
| TC-S-066 Sign-in from a shop's page: short number, missing ticks, five wrong codes, a right one | SCR-WC-12, DEC-009, ADR-12 | PASS: no phone in a guest's page; back on the same shop with Call ready |
| TC-S-067 "View public listing" | SCR-WP-06, DEC-102 | PASS |

The regression tests of both bugs were read: they assert what the bug's page expects. They ran in CI on this commit, not here.

## What stays in test

- **ST-119 and ST-033:** slice 4b, "Nearby", removing one recent search and the typed place on Android, hasn't been used on a phone or emulator.
  ST-119 also cites LOC-04, which has no row in the coverage map.

## Two rows that cited the wrong requirements

The owner agreed on 2027-01-01 to correct them, and both stories then passed the trace.

- **ST-032** cites only what it was to build. The plan gate of SR-3 comes with the hosting (DEC-101) and is in ST-084's row; SR-6 was decided
  out (DEC-019, DEC-025); SRCH-07 was removed by ADR-13.
- **ST-053** cited "SCR-WP-*", which names no requirement. It now names its screens, SCR-WP-01 to SCR-WP-10. Journeys 02, 04 and 06 use them.

## Seen, not bugs

- "oral b brush" from Indiranagar stops at 5 km, with 9 related items of one shop, while the Oral-B toothbrush is 12.3 km away. DEC-117 has this
  under "Revisit when".
- On an unmanaged shop's page "Is this your business? Claim it" stands close under the card.
