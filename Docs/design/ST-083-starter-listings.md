# ST-083: starter listings for Bengaluru (plan)

**APPROVED by the owner on 2027-01-01 (DEC-121). Nothing is built yet.** DEC-051, DEC-078 items 3 and 4, DEC-093 item 3, DEC-113,
DEC-122, BUG-102; lawyer pack 2 L-41, L-42, L-67; 08 §3.26 and §5. §7 holds the owner's choices. The technical design (tables, job, tests)
comes next, with the architect's and the security-privacy review, before any code.

## 1. What it is for

A search anywhere in the city finds something, and a shop's owner finds a listing to claim. The shops we sign up ourselves stay the
ones with a phone number, prices and a badge (DEC-113 item 1).

## 2. What the map data holds

OpenStreetMap, read on 2027-01-01 for the box 12.83–13.14 N, 77.45–77.78 E. Counted by a script that matched the map's kinds to our
categories by hand-made rules, so the figures are estimates until the import's own filter has run.

| | Places |
|---|---|
| With a name, of any kind this read asked for | 35,179 |
| Left after §3's rules | 17,371 |
| …with one clear category of ours | 15,672 |
| **…and edited on the map since 2024** | **7,966** |
| of these, within 2 km of Jayanagar / Koramangala / Bellandur | 459 / 243 / 267 |
| Banks and ATMs (DEC-078: shown, never claimable), edited since 2024 | 944 |

- **Phone numbers are rare:** 733 of the 7,966 (9 %) have one, and 812 (10 %) have opening hours.
- **Food leads:** 2,685 restaurants and 732 cafés. **Home trades are almost missing:** 45 plumbers, electricians and carpenters in all of the
  17,371. Only our visits bring those.
- "Edited since 2024" means that somebody changed the entry, not that somebody saw the shop. §6 checks that by eye.

## 3. What is left out

A place is imported only when a list of allowed kinds names it. So a kind nobody thought of stays out.

| Left out | Why | Places |
|---|---|---|
| Doctors, clinics, hospitals, dentists | closed (DEC-078) | 2,678 |
| Labs, physiotherapy, blood banks, counselling | by invitation only (DEC-078 item 2) | 165 |
| Lawyers, notaries, accountants, estate agents, insurance, money services, spas | closed or barred (DEC-078, BUG-103, L-42), or left out to be safe | 372 |
| Liquor, tobacco, weapons, fireworks, bars and pubs | 08 §3.26 | 576 |
| A barred word in the name (wine, hookah, crackers, loans, advocate, scan…) | L-41, L-67 | 298 |
| The same name within 60 m | doubles | 128 |
| No category of ours fits for certain (schools, temples, offices, hotels, fuel…) | no guessing | 11,500 |

- The word list is the one BUG-100 needs for names and items: one list, used by both.
- **A record is kept of every place read:** taken or left out, by which rule, and when (L-67).
- E-mail addresses and the map's "operator" names aren't taken: they can name a person.

## 4. What a customer sees

- **Label,** on the card and the page: **"Not verified"**. On the page also: "This listing comes from OpenStreetMap. The business hasn't
  confirmed it." with "© OpenStreetMap contributors" linked to its licence page. Never a "Verified business" mark.
- **Directions, no Call** (§7, choice 2). The number isn't imported at all, so it can't show by mistake.
- No price, stock or "open now": nobody confirmed them. A listing says at most "May sell – not confirmed", as today.
- **Order:** it gets the low trust score that listings without a manager have today, so a shop that joined usually comes first. A
  confirmed offer always does (SRCH-01.1).
- **"Is this your business? Claim it"** and **"Ask us to remove it"**. Today's claim link shows only on a listing that lost its
  owner, so it is extended to these.
- Search engines are told not to list these pages until they are claimed: there is too little on them.

## 5. Claims, mistakes and removal

- **Claim:** the flow that exists. Once approved, the owner enters their own details, and the map's label goes.
- **Wrong details:** a report goes straight to staff, as nobody manages the listing (ST-071). Staff can now correct it (RPT-02.2, DEC-093).
- **Removal asked for by the business:** hidden within 36 hours (L-67; BUG-097 has the clocks). A place that was removed never comes back
  with a later import.
- **Second import:** by hand, when we choose to. It never touches a claimed listing.

## 6. Before customers see it

1. The whole import is behind one switch, off at first. Switching it off hides every starter listing at once.
2. **A walk past 50 of them in Jayanagar,** drawn by chance: at least 40 must be there, with the right name and kind. If not, the rule
   "edited since 2024" becomes stricter and another 50 are checked.
3. **The lawyer's answers** on L-67 questions 1, 2 and 4, and on one more: whether keeping OpenStreetMap's shops beside our own in one
   database makes us share our list under its licence (ODbL). Until then each listing keeps its source, and the two are never mixed in
   one record.

## 7. The owner's choices (all three as recommended, DEC-121)

| | Choice | Chosen |
|---|---|---|
| 1 | How many: about 8,000 (edited since 2024), or about 15,700 (all with a clear category) | **8,000**: of the 7,706 older ones, 4,583 were last edited before 2022, and a shop that has gone costs trust |
| 2 | Call button before a shop is claimed: none, or where the map has a number | **None**: 9 in 10 have no number, and it is the lawyer's open question |
| 3 | Build now behind the switch, or wait for the lawyer | **Build now**: only showing it needs the answers |

## 8. Order of work, once approved

1. Technical design with its reviews; the decision (DEC) and BUG-102's other points recorded.
2. The import, its filter and its record, behind the switch.
3. The label, the page without Call, the claim link and "Ask us to remove it", on the web and in the Android app.
4. Staff correct or remove a listing.
5. The walk, then the lawyer's answers, then the switch.
