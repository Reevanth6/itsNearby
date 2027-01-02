# ST-083: starter listings for Bengaluru (plan)

**APPROVED by the owner on 2027-01-01 (DEC-124). Slice 1 of 4 is built (§9.7): nobody can see anything yet.** DEC-051, DEC-078 items 3 and 4, DEC-093 item 3, DEC-113,
DEC-122, BUG-102; lawyer pack 2 L-41, L-42, L-67; 08 §3.26 and §5. §7 holds the owner's choices. §9 is the technical
design, reviewed twice by the architect and by security-privacy on 2027-01-01 (both: approve with changes; the changes are in). The
security review is `Docs/security/reviews/ST-083.md`.

## 1. What it is for

A search anywhere in the city finds something, and a shop's owner finds a listing to claim. The shops we sign up ourselves stay the
ones with a phone number, prices and a badge (DEC-113 item 1).

## 2. What the map data holds

OpenStreetMap, read on 2027-01-01 for the box 12.83–13.14 N, 77.45–77.78 E, and counted by slice 1's own rules (§9.4) with the real
command on a throwaway database.

| | Places |
|---|---|
| With a name, of any kind the query asks for | 35,179 |
| …edited on the map since 2024 | 17,561 |
| …of an allowed kind, and of no barred one | 9,080 |
| …not somebody's home or a place to stay, as far as the map tells | 8,202 |
| …with a name we may show, and no barred word in it | 8,089 |
| **…in our region and no double: the starter listings** | **8,024** |
| of these, shops | 7,111 |
| of these, banks and ATMs (DEC-078: shown, never claimable) | 913 |

- **Phone numbers are rare:** about 9 in 100 have one, and 10 in 100 have opening hours (the plan's count).
- **Food leads:** 2,629 restaurants and 718 cafés. **Home trades are almost missing:** the plan counted 45 plumbers, electricians and carpenters
  in all years. Only our visits bring those.
- 1,301 of the 8,024 have a street and 1,160 a Kannada name; they lie in 863 localities. The plan counted 416 within 2 km of Jayanagar, 222 of
  Koramangala and 196 of Bellandur.
- "Edited since 2024" means that somebody changed the entry, not that somebody saw the shop. §6 checks that by eye.

## 3. What is left out

A place is imported only when a list of allowed kinds names it. So a kind nobody thought of stays out. The figures are the plan's, over
all years unless they say otherwise, from a script with hand-made rules; what the built rules left out is under the table.

| Left out | Why | Places |
|---|---|---|
| Doctors, clinics, hospitals, dentists | closed (DEC-078) | 2,678 |
| Labs, physiotherapy, blood banks, counselling | by invitation only (DEC-078 item 2) | 165 |
| Lawyers, notaries, accountants, estate agents, insurance, money services, spas | closed or barred (DEC-078, BUG-103, L-42), or left out to be safe | 372 |
| Liquor, tobacco, weapons, fireworks, bars and pubs | 08 §3.26 | 576 |
| A barred word in the name (wine, hookah, crackers, loans, advocate, scan…) | L-41, L-67 | 298 |
| The same name within 60 m | doubles | 128 |
| PGs, hostels, guest houses; places that may be somebody's home | LOC-05, DEC-091, the security review | 312 since 2024 |
| Tailors, beauty parlours, cake shops, boutiques, photographers, interior decorators, play schools, day care | often run from home; out until §6, point 2 | 452 since 2024 |
| No category of ours fits for certain (schools, temples, offices, hotels, fuel…) | no guessing | 11,500 |

- **Left out by the built rules,** each place counted once, by the first rule that applies: not edited since 2024 17,618; not an allowed kind
  7,003; a barred kind 1,478; maybe a home 878; a barred word 101; a double 64; a name we can't show 12; outside our region 1.
- The word list is the one BUG-100 needs for names and items: one list, used by both.
- **A record is kept of every place read:** taken or left out, by which rule, and when (L-67).
- E-mail addresses and the map's "operator" names aren't taken: they can name a person.

## 4. What a customer sees

- **Label,** on the card and the page: **"Not verified"**. On the page also: "This listing comes from OpenStreetMap. The business hasn't
  confirmed it." with "© OpenStreetMap contributors" linked to its licence page. Never a "Verified business" mark.
- **Directions, no Call** (§7, choice 2). The number isn't imported at all, so it can't show by mistake.
- No price, stock or "open now": nobody confirmed them. A listing says at most "May sell – not confirmed", as today.
- **Order:** it gets the low trust score that listings without a manager have today, so a shop that joined usually comes first. And no
  search loses a shop that it finds today (§9.5).
- **"Is this your business? Claim it"** and **"Ask us to remove it"**. Today's claim link shows only on a listing that lost its
  owner, so it is extended to these.
- Search engines are told not to list these pages until they are claimed: there is too little on them.

## 5. Claims, mistakes and removal

- **Claim:** the flow that exists. Once approved, the owner enters their own details, and the map's label goes.
- **Wrong details:** a report goes straight to staff, as nobody manages the listing (ST-071). Staff can now correct it (RPT-02.2, DEC-093).
- **Removal asked for by the business:** done within 36 hours (L-67), and its name and place are deleted from our database. It doesn't come
  back with a later import (§9.4, rule 8). Nobody can hold it up by starting a claim (§9.6).
- **Second import:** by hand, when we choose to. It never touches a claimed listing.

## 6. Before customers see it

1. The whole import is behind one switch, off at first. Switching it off hides every starter listing at once.
2. **A walk past 50 of them in Jayanagar,** drawn by chance: at least 40 must be there, with the right name and kind. If not, the rule
   "edited since 2024" becomes stricter and another 50 are checked. **One that is somebody's home stops it** until the rules catch such places.
   **The trades often run from home** (§3) have a walk of their own, 50 of them in all three areas, and come in only when none is a home.
3. **The lawyer's answers** on L-67 questions 1, 2 and 4, on §9.8, and on one more: whether keeping OpenStreetMap's shops beside our own in one
   database makes us share our list under its licence (ODbL). Until then each listing keeps its source, and the two are never mixed in
   one record.

## 7. The owner's choices (all three as recommended, DEC-124)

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

## 9. Technical design (third version, 2027-01-01, after two looks each by the architect and by security-privacy)

A **starter listing** is a business with `source = 'ADMIN_SEEDED'` and `management_status = 'NEVER_MANAGED'`. Provider owns everything here. No
new scheduled job, and no request from the product to an outside service. `is_unclaimed_listing` (03 §3.4) stays unused: the management
status already says it, and two answers to one question can disagree.

### 9.1 One switch

- One row in the database, `provider.starter_listing_switch`: shown or not, since when, and by which decision (`DEC-nnn`). No row means off.
  Starter listings are stored PUBLISHED from the start; `v_public_branches` leaves them out while the switch is off.
- So nothing is half hidden: a shop that was claimed is MANAGED and stays visible, whatever the switch says.
- The condition is a plain subselect, not a function. Four readers don't use the view and ask the same: `ClaimService`, `DuplicateFinder` (on its
  outer WHERE), `ProfileStore` and `AddressMatches` (before its limit of 200). It is written once.
- **Off:** search drops the cards at once, as it asks the view; a page on the web goes within 5 minutes (its cache). `hide` also queues the
  search rebuild for branches, as cards dropped after the cut leave pages short.
- **On:** the same rebuild, and after a `read --confirm` too. No event for each listing: thousands of them would hold up the queue that also
  gives owners their role.

### 9.2 The operator's command

`starter-listings <word>` in the worker's image, like `staff-role`, run on the server only. Each run that stores something writes one audit
row with its reason code and counts, and its own row in `starter_reads` (§9.3), both before the first change. It prints counts and ids,
never names. How to run it: `infra/starter-listings/README.md`.

| Word | What it does |
|---|---|
| `read <file>` | Checks the whole file and prints counts, the file's SHA-256, and what staff must look at. The new and changed names go to a file beside the map's. Writes nothing to the database |
| `read <file> --confirm <SHA-256>` | The same for that very file, and stores it, 200 places to a transaction. Started again after a stop, it goes on |
| `show DEC-nnn` / `hide` | The switch. `show` first runs again what needs only stored data: rule 4, rule 5 by category, rules 6 to 8 |
| `sample 50 --near <locality>` | A random list for the walk of §6, with `--home-trades` for the second walk |

- `read` came with slice 1; `show` and `hide` come with slice 2, `sample` with slice 4.
- **`show` refuses** while a TAKEN place was decided by an older version of the rules than the code's (flat numbers and house tags aren't
  stored, so only a new `read` can judge them), and while a listing that a rule now bars has a claim sent in (§9.6).
- One run at a time: a session lock on a connection of its own, as every batch commits.
- **The file** comes from OpenStreetMap by hand, with the query kept in `infra/starter-listings/`. It holds phone numbers and names of people, so it
  stays out of the repository and the image, and is deleted after the run together with the file of names. Tests use invented places.
- Refused: over 64 MB, over 100,000 places, over 200 tags on a place, a text over 300 characters or that isn't valid Unicode, a repeated key or
  place, a point that isn't a number, no date of the map. **And a file with a `remark`:** the map's server adds one when it stopped halfway,
  and a place missing from the file would end its listing.
- The worker gets the registrations it lacks today (category rules, search words), and a test resolves the command from the real host.

### 9.3 What is stored

`provider.starter_reads`, one row for each file that was stored: its SHA-256, the map's date, the version of the rules, when it started and when
it finished (empty when it stopped halfway).

`provider.starter_places`, one row for each place read, its key the map's own type and id: the outcome, the rule that decided, the read that met
it last, the listing's id, and which fields staff corrected. **Never a name.**

`provider.starter_removals`, for a place that staff removed: when, and keyed hashes of its map id and of its names and place (rule 8). Its row in
`starter_places` goes, as the map's id leads to the name on the public map.

The listing: one business and one STOREFRONT branch with the name, the Kannada name when the map has one, the category, the point
(`location_source = 'OSM'`, a new value), the street without a house number, and the nearest locality. `created_by` stays empty. **Never
stored:** phone, e-mail, website, opening hours, operator, house or flat number. A test asserts that no starter listing has a contact.

| State | Becomes | By |
|---|---|---|
| (new) | TAKEN or LEFT_OUT | `read` |
| LEFT_OUT | TAKEN when the rules now let it in; its row goes when a newer file no longer has the place | `read` |
| TAKEN | GONE when a rule now applies or the place left the map: archived and scrubbed (§9.6) | `read`, `show` |
| TAKEN, and suspended or with an open claim | stays as it is, whatever the map says, and is named for staff when a rule would end it; the same shop under a new id is its double | `read`, `show` |
| GONE | TAKEN, as a new listing | `read` |
| TAKEN, or claimed and then left by its owner | removed: archived and scrubbed, for good | staff |
| removed | (the hashes are deleted, so the next `read` may take it) | staff, to undo a mistake: audited, with a reason |
| TAKEN and claimed | never touched again by `read` or `show`, also after its owner leaves (UNMANAGED) | the claim's approval |

- "Left the map" is judged once, after the last batch of a whole file, never from a run that stopped.
- A name that changes on the map changes the listing; its address on our site (the slug) stays.
- **`'OSM'` is not an owner's pin:** the CHECK in 0051 is widened; such a point earns no completeness share in ranking (slice 2, before anything is
  shown: the score reads only whether a place is approximate today); staff's list names it (slice 3: it has no word for it yet). A point corrected by staff gets the source that staff's own entry has today, and the map's credit goes with the map's point.

### 9.4 The rules

`StarterPlaceRules`, without database access. The first that applies decides, and gives the code in the record.

1. TOO_OLD: not edited since 2024.
2. BARRED_KIND: 08 §3.26, looked for in **every** tag of the place, so a restaurant that is also tagged as a bar is out. Of care (`healthcare`)
   only a pharmacy and an optician pass: any other word bars the place, also one we never saw. And what a tag says it is or sells is read for the
   words of rule 7, as the map has values that no list names ("Hookah_Cafe").
3. NOT_AN_ALLOWED_KIND: no line in the list of allowed kinds, which names our category by its slug. A test holds every slug against the
   catalog; one that is hidden or gone later falls under rule 4.
4. CLOSED_CATEGORY: hidden, or closed to businesses, in the live catalog. Banks and ATMs are the one exception (DEC-078).
5. **MAYBE_A_HOME** (LOC-05, DEC-091). By category: every stay (PGs, hostels, guest houses, service apartments), as a women's PG must never show
   its place; what normally works at the customer's place, or may do either (modular kitchens too); and the **home trades** of §3, a list of its own that a walk can
   open. By the map: any place with a flat or unit number, also one written into any other part of its address, or drawn or used as a house
   (`StarterHomes`). **And by its name,** in any language the map has: a stay ("PG", "P.G.", "Co Living", "ಹಾಸ್ಟೆಲ್") or a home trade ("Boutique",
   "Tailors"). A `shop` tag proves nothing: home businesses get it too. A floor number is no sign: shops in a mall have one. The
   words know 73 in 100 of the stays on the map; the kind's tag and the walk are for the rest.
6. UNUSABLE_NAME: under 2 or over 120 characters, or with a phone number, a link, an e-mail, control, invisible or direction characters, or a
   letter that is neither Latin nor Kannada, as it can look like one. The street may have 300 characters and no contact either, and only the
   street is dropped. Any digit in it counts as a house number ("MG Road, 12"), unless a road or an area is called by it: "5th Cross", "80 Feet
   Road", "Sector 2" (`StarterStreets`).
7. BARRED_WORD, in any of its names, in English and Kannada, accents and digits left off ("Wine2"). The words that 08 §3.26 bars are data, shared with BUG-100's
   screen; those of closed trades are the rule's own, and a trade may use its usual ones: a bank is a small finance bank, a vet has a clinic.
8. OUTSIDE_REGION: in none of our localities. Then DOUBLE: the same name within 60 m of a place already taken, of a shop that joined (also
   one that its owner took off after it was public), or of a **removed** place; never of the listing itself. A joined shop that doesn't say
   where it is counts by its name in the whole city: the map's entry would show its door (LOC-05).
   - The map may draw a removed shop again under a new id, so its hashes are compared. One hash for each of its names together with its
     rough square; a new place is looked up in its own square and the eight around it, and one match is enough.
   - The key is this table's alone, and its version is stored. `read` refuses when a stored version has no key: otherwise removed shops would
     come back without a word.

### 9.5 What the API and the pages change

- The profile and the card get two fields: `dataSource` (`OPENSTREETMAP` or absent) and `isClaimable`. Banks aren't claimable, so they show no
  "Claim it". `dataSource` is a new last column of the view, and the owner's preview has it too.
- **Two rules, one for each text.** "Not verified": the source is there **and** nobody ever managed the listing. The credit to OpenStreetMap: the
  source is there, so also after a claim, for as long as the point is the map's.
- Every place that shows a listing is in the drawings, in English and Kannada, before slice 2: card, page, item pages, "Nearby" on the home page,
  category pages, the shared text, on the web and Android. Today they say "Not managed by owner" or nothing. `show` waits until the Android
  version with the label and the credit is out.
- **Search engines:** a starter listing's page isn't indexed, neither sitemap list has it, and it doesn't count towards the 3 places that make a
  category page worth indexing.
- **Search: switching them on never takes away a shop that the same search finds today.**
  - Today's search runs as it is, without starter listings: its rings, its cut at 1,000 and its second looks. So its results stay the same by
    construction. Counting starter listings out of the rings alone isn't enough: with 2,673 restaurants among them, the cut or a skipped
    second look could still lose a joined shop.
  - Starter listings are then read on their own, in the first ring (or the radius the customer chose), with a limit of their own, and merged by
    the same ranking. Place browsing does the same.
  - Slice 2 starts with the search-relevance review of this, its words when only starter listings are found, and its pages. A test runs the same
    searches with the switch off and on, and the speed run measures the extra read.

### 9.6 Removal, correction and claims

- **Who:** a platform admin, with the step-up code, the check for a part in the business, and the version they read, as for a suspension. Audit names
  the fields that changed, never their values.
- **Remove** archives the listing and scrubs it at once: neutral name and slug, no point, no street. The same scrub serves GONE. It can't be taken
  back from the database: undoing it means a new download and a whole `read`.
- **Every scrub writes `BranchUpdated`,** as the search index keeps a title and a point of its own. A test finds no document afterwards.
- **What goes by itself, and when:** the web's copy within 5 minutes, the app's last results within 24 hours, logs and backups by 05 §4. What was
  written in a report stays up to 180 days and its case 2 years (ST-071); a rejected claim's papers and words 1 year (OD-11). The Privacy
  Notice says so.
- **After a restore** the database no longer knows the later removals. So each one also leaves the listing's id, and nothing else, in the
  object storage, for longer than any backup lives; the restore runbook (ST-095) applies them again before the site opens.
- **Correct** changes name, category, street or point, and is refused while a claim is open. A corrected point always gets its area with it, worked
  out from the point as `read` does; were one ever missing, the next `read` takes the area of the map's point, which may be the one beside it.
  The next `read` keeps the corrected fields, but the rules still apply to the listing.
- **"Ask us to remove it"** opens the report page with a reason of its own, for staff alone, with an optional text and **its own due time of 36
  hours**, built here and not waiting for BUG-097. **Its alert comes 12 hours after the request, on every day of the week:** today's reports
  alert comes only once the time is over, and is silent from Saturday evening to Monday.
- Nothing is hidden before staff decide, or a rival could empty a street. Three a day for a device, as today, and staff see how many came
  in the week. The page links to the grievance form for whoever wants an answer, and says that the owner can join at any time.
- **A claim never holds up a removal.** "Open" includes a claim that was started and never sent in, which lives 90 days and which staff can't
  decide. So remove closes the open claims itself, as an approval does with rival claims, and tells the claimants. When one was sent in,
  staff see it first and can decide it instead, with the listing suspended meanwhile.
- **`read` and `show`** close claims that were never sent in, in the same way (slice 3; until then `read` leaves every listing with an open claim,
  and none can be opened while the switch is off). They leave a listing with a claim sent in, or a suspended one, as it is and name it for
  staff; `show` refuses until that is settled.
- **Claims:** nobody can prove one by phone, as there is no number, so each goes to a platform admin (HIGH_RISK). Right for the pilot; to be looked at
  again when claims become many.
- **Locks,** the decider's order for all four (`read`, `show`, remove, correct): the business (`ProviderLocks.LockBusinessAsync`, by id when there are
  several), its claims, their cases, then the rows. Sending in and approving a claim refuse an archived business. Each pair has a test
  with two connections.
- **A `read` that is running** plans from what stood when it began. So remove, correct and suspend of a starter listing take the command's own
  lock too, and say so when they can't have it (slice 3). And a listing that still stands although its place was removed ends, like any
  other that a rule bars, with the code REMOVED.

### 9.7 Slices

1. The tables, the switch (off), the rules, `read`. Nothing can be seen. **Built 2027-01-01.**
2. Search's own read, the speed run with the listings, the drawings, then the label, credit, claim link and pages; `show` and `hide`. From the
   code's review: `read --confirm` queues the search rebuild as well, a map point earns no completeness share (§9.3), and no result holds a
   hidden listing between `hide` and the end of the rebuild.
3. Remove, correct, "Ask us to remove it" with its alert, the line in the Privacy Notice, the restore step; sending in and approving a claim
   refuse an archived business, and `read` closes claims never sent in; the map as a source on staff's pages. From the code's review: the lock
   of §9.6; production refuses the key that local development uses for the hashes; which of the key's versions a
   removal is written with, as the setting has no current one yet; and **how a removal gets all the names of a place,** as we
   keep only the two we show (rule 8 wants a hash for each).
4. The run, `sample` and the two walks. `show` waits for §6.

Each slice's code has its own architect review, and slices 1 and 3 a security review.

### 9.8 From the reviews, kept for the lawyer and the walk

- **We treat a shop's name with its exact point as personal data:** it can be a person's name, or their home. The law's exception for what
  people published themselves may not cover it, as somebody else usually drew the map. The lawyer confirms, and says on what ground we may hold it.
- How long the record of §9.3 is kept, and the hashes of a removed place.
