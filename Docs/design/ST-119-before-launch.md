# ST-119: what the tested stories still miss, before the launch

Design, 2026-12-28. Scope: DEC-102, DEC-104. Launch: 15 January 2027. The owner approved the drawings (§3)
and the rule on reports (§2.3) on 2026-12-28. Each slice is one PR.

## 1. Slices

| Slice | What | From | Needs |
|---|---|---|---|
| s1 | A plain keyword search when reading the words fails; how complete a listing is, in the ranking | ST-032 | relevance check |
| s2 | Open serious reports, in the ranking | ST-032, ST-071 | speed run; security review |
| s3 | Finding a double by its address and phones, for staff | ST-050, ST-052 | security review (S-3 of ST-050) |
| s4a | "Nearby" on the home; removing one recent search; the place shown while typing: the API and the web | ST-033 | drawings 1 to 3; speed run |
| s4b | The same on Android | ST-033 | drawings 1 to 3 |
| s5 | The nearest area for a place outside Bengaluru; "Confirm your shop location" | ST-024, ST-051 | drawings 4 and 6 |
| s6 | A category page's further shops, and its questions | ST-042 | drawing 5 |
| s7 | A claimant's private draft of an existing listing (§4) | ST-050 | drawings 7a and 7b; security review |

## 2. Without a drawing

### 2.1 When reading the words fails (07 SR-7)

`SearchService.SearchAsync` calls `QueryInterpreter.Interpret` and an exception there is a 500 today.

- `QueryReader` calls the interpreter; a test replaces it to make it fail. The reading is pure and in memory, so no
  cancellation passes through it.
- On an exception: count it (`search_interpretation_failures_total`, with an alert), log its type and stack but not its
  message, which may repeat the person's words (ARC-09.1), and search the text as plain keywords: no category, place,
  brand or rental, and nothing offered.
- The plain words use none of the interpreter's parts, which may be what failed, except the list of place markers: a
  required "near" would make every document miss.
- With no origin but the place in the words, the answer is the usual `400` "choose an area".
- Suggestions already hide on a failure (SCR-MC-04).

### 2.2 How complete a listing is (01 §3.6, f_quality)

`quality_score` exists and is 0 on every real document. Weight 0.10, half of it the rating (`RatingShare` 0.5), so a
complete listing gains at most 0.05 over an empty one: it decides between near equals, never against a better match.

Only what an owner may leave out counts. Publishing already needs a phone and a place, so those tell no two listings
apart; photos don't exist yet.

| Document | One share each |
|---|---|
| Branch | a description; weekly hours; an exact place (GPS at the shop, or a service area; not a place found from the typed address) |
| Item | a description; a brand, model or other detail; a price (not "on quote") |

- One pure function (`ListingCompleteness`), from what the document sources read. `v_public_branches` gains `has_hours` at
  its end (migration 0083, additive).
- An item's score holds nothing of its shop: else every change of the shop's hours would rewrite all its items.
- A change of hours, place or profile already sends `BranchUpdated`, and a change of an item `OfferingChanged`, so a score
  follows its facts.
- A document keeps 0 until it is indexed again. Nothing is deployed yet, so only a local database needs a rebuild.
- No plan, payment or entitlement is read (D010, `SearchContractTests`).

### 2.3 Open serious reports (01 §3.6, f_trust; RPT-02.1; DEC-104)

A report is a claim, not a fact, and a rival can send one. So:

- Only "suspicious or fraud" counts, only from **3 different people** (RPT-02.1's N), and only while the case is open.
- It lowers f_trust from "verified" to "managed" (1.0 to 0.5: at most 0.075 of the score). It never hides a listing.
- It ends when staff decide, or when the time staff have to decide has passed (`staff_due_at`: 24 hours after the first
  report of a possible fraud), whichever is first: staff being late must not punish a shop.
- Staff who are sure already have a stronger tool, suspending the business (ST-081).
- Nobody outside is told: no field of an answer says that a listing is under report, and the owner isn't told by it.

How it is built (slice 2):

- The search asks Trust, through `ISeriousReports` in its contracts, for what is under such a report at the moment it ranks:
  branch ids for shops, offer ids for items. A report on a shop counts for its items; one on an item, for that item alone.
- Nothing is stored on a search document, so no event, no indexing and no job is needed: it ends by itself when the time is up.
- A later page asks for the moment of the first page, as its ranking does, so time running out moves nothing between pages.
  A case that gets its third person, or is decided, between two pages counts at once: the listing can then come twice or be
  missed, as with any document that changes while someone pages (07 SR-5). Accepted.
- Index `ix_report_case_serious` (0084) holds the open frauds only. Measured with 2,400 of them among 50,000 other open cases:
  1.8 ms, and 84 ms without it. The limits on reports keep that number small (at most 100 frauds are taken an hour).
- A page's cursor holds its last result's exact score, and was signed but readable: a shop could have compared its score with
  another day's. Cursors and search states are now encrypted (AES-256-GCM, a key derived from `Search:StateSigningKey`).

### 2.4 A double by its address (PROV-01.1)

A person types the address after the business is made, so the check at that moment, `POST /v1/provider/businesses/
duplicate-check`, has none to compare. The match belongs where a draft is complete and somebody decides: the listings that
staff may link a claimant's draft to (ST-052 design §26.2). That list was promised by "name, phones and locality" and was
found by the name alone.

- **By phone:** the numbers the draft's own page shows. A number its owner keeps private is compared with nothing.
- **By address:** a branch in the same locality, with a public address whose words are mostly the same, and a name at least
  0.4 alike. The address alone never matches: two businesses share a building.
- **The words** (`AddressWords`): whole words in lower case, "5th" as "5" and "rd" as "road", without the locality's name,
  the city, the pincode, "no" and "shop". At least 3 shared, and 60 % of all the words. Two addresses that each have a number
  the other hasn't are two doors of one street. A locality's number says nothing only beside the word it has in the name: in
  Koramangala 5th Block, "5th Block" is the area and "5th Cross" is the street.
- The names in a locality are read by the trigram index, the 200 most alike at most, and compared in memory.
- **The measures stay in code** (0.4 of the name, 60 % and 3 of the words, 200 names), as ST-050's do: staff alone see the
  result and decide, and `AddressWordsTests` holds pairs on both sides of the word measures, so another value comes with
  other cases, not as a setting.
- An address or a phone match is "HIGH", and stands before names that are only alike.
- **The claimant is told nothing** (security S-3 of ST-050): an answer to them would say which address is listed. A
  provider who comes to the customer has no public address, so nobody's home is compared (LOC-05).

## 3. With a drawing

Pictures: outside the repository, on real pages of the product. The owner approved them on 2026-12-28 (DEC-104).

1. **Home, "Nearby"** (ENG-01, SCR-MC-03): up to 10 verified shops near the chosen place in a row that scrolls sideways,
   between the recent searches and the categories. Ordered as the search orders them, never by plan. With none:
   "We're still adding verified businesses near {locality}. Search to see more listings." Nothing before a place is
   chosen, or when the answer fails. On Android a card says nothing of opening hours: the app's result cards don't either.
2. **One recent search** (SCR-MC-03): an × on each, 48 px to touch; the focus goes to the next one.
3. **While typing** (SRCH-03.1): "In {place} · Use my location instead" under the box, outside the list, so that a
   screen reader's list holds suggestions only. The API reads only the place of the words for it (`QueryReader.PlaceIn`), about
   0.2 ms at each keystroke (`perf/history/suggestions`, 2026-12-29).
4. **Outside Bengaluru** (LOC-01.6): "The nearest area we serve is {area}, about {km} km away" and "Search near {area}".
   Only a town or a suburb is named: measured from Hosur, the nearest place of any kind is a hamlet (Billapura, 11.5 km),
   and the nearest town is Sarjapura (13.9 km). Only within 50 km, the widest search: Mysuru's nearest is 109 km away.
   Built in slice 5: API-20.8 answers the area as `nearestServedArea`, kept with the fix on the device, so that the notice is
   there again on the next visit. The tap is the same choice as picking the area by its name.
5. **Category pages** (02 §7): "Previous", "Page 2", "Next" as links with `?page=`, each page canonical to itself; four
   questions with answers that are true today. Built in slice 6:
   - 20 places a page, one per branch over all the pages, and at most 10 pages: a guest's search ends at 200 results
     (SRCH-X4). The first page asks the search once, for 50 results, and says "50+ places" while there are more; the
     further pages say the same count, though they have read more.
   - A further page reads the search's 4 answers by their cursors, as **one** entry of the 5-minute cache under the first
     answer's address. A cursor is new with every answer, so as a key each would be an entry that is never thrown away.
     So a category, or a category in an area, has at most two entries in a language: the first answer's, and the further
     pages' together. The second holds up to 200 results; its size isn't measured.
   - `?page=1` is the plain page. A number that no page has, or a page past the last place, is a 404; a number above 10
     is refused before anything is read.
   - No structured data for the questions: Google stopped showing FAQ results on 7 May 2026 and took the
     documentation away in June.
6. **"Confirm your shop location"** (ADR-13 safeguard 3): a row in the owner's list for each published branch whose place
   came from its typed address, opening that branch's location part. Built in slice 5 on the web's overview and on Android's
   Today, which opens the web page: API-40.6b answers `isLocationApproximate`. Not asked while our staff check a new place, of
   a branch customers don't see yet, or of a person who can't open the branch.

## 4. A claimant's private draft of an existing listing (slice 7; PROV-02.1, INV-04, AC-PROV-02)

Design, 2026-12-29. The owner approved the drawings of the two screens the same day; §4.8 says how the pages behave.

**What is missing.** Somebody who claims a listing that already exists waits up to 3 working days and can prepare nothing.
Whoever claims their own new business already writes in a draft of their own (API-40.4), so nothing changes for them.

**What it is.** The name, the description and the website the claimant would like, kept with the claim. Once the claim is
approved, the owner finds them in the business profile's form, checks them and saves. That Save is API-40.4 as it is today: the
new name waits for staff (DEC-055), the rest is public at once. **Approving a claim publishes nothing of it.**

### 4.1 Who sees and changes it

| Who | May |
|---|---|
| The claimant, while the claim is open (DRAFT to APPEALED) | read and change it |
| The claimant, after a rejection they can appeal | nothing on the page; it is there again after the appeal |
| The claimant, once approved and while they may edit the profile | read it there, use it or throw it away |
| Staff | nothing: it isn't in the case and no count or flag names it, so nobody expects it to be judged |
| Anyone else, customers and the search included | nothing |

### 4.2 The data: `provider.claim_listing_drafts` (migration 0085, additive)

One row per claim: `claim_id` (primary key and foreign key), `display_name` (2 to 120), `description` (at most 2000), `website_url`,
and the standard columns with the touch trigger. A table of its own, not columns of `claims`: it has another reader and a shorter
life than the claim's words, and no public view or search source reads the schema's claim tables.

### 4.3 The API

- **`GET /v1/provider/claims/{id}` and every other `ClaimDto`** gain `listingDraft`, left out unless the claim is open and on an
  existing listing: `{ displayName, description, website, keptAt?, version? }`. A client shows the part exactly when the field is
  there, so the rule lives in one place. With nothing kept it holds, to start from, only what customers can read: the listing's
  name, and its description while the listing is public (`PUBLISHED`, not `SUSPENDED`). Never its website: no public answer has it.
- **`PUT /v1/provider/claims/{id}/listing-draft`** `{ displayName, description?, website? }` keeps it whole. The rules and the field
  codes are API-40.4's for these three fields, from the same functions, so what was kept can be saved later. `404` for another
  person's claim, `422 invalid_state_transition` for a claim that takes none.
- **Two devices:** a kept draft is replaced only at the version read (`If-Match`): none sent is `428`, an old one `412`. The first
  one is kept without a version, and if another device kept one meanwhile, that is `428` too.
- **`DELETE /v1/provider/claims/{id}/listing-draft`**: `204`, whether or not there was one; `404` for another person's claim. In
  any status: these are the person's own words.
- **API-40.4** gains `claimDraft` `{ claimId, displayName, description, website, keptAt }`, only for the claimant of the approved
  claim, and only while they hold `business.profile.edit`. A draft without a description or a website leaves the listing's in the
  form: the claimant was never told that there is a website, nor what a hidden listing says. After a Save, or on "Use the listing's own words", the page deletes the
  draft. The Save and the delete are two calls: if the second fails, the draft is offered once more and nothing is lost.

### 4.4 At the same moment

- The PUT locks the caller's claim row `FOR NO KEY UPDATE`, then writes the draft, in one transaction. A decision, a withdrawal and
  the hourly expiry take that row too, so nothing is kept on a claim that has just closed, and two PUTs come one after the other.
- It takes no other lock, so it adds no lock order. The DELETE is one statement.

### 4.5 A claim that staff link to an existing listing (API-90.4b)

The claimant wrote the name, description and website in a business draft of their own, which the link archives. Those words become the
claim's draft in the link's transaction, or they would have to be typed again. The listing doesn't change (INV-04).

### 4.6 How long it is kept (05 §4, OD-11; PROVISIONAL)

It decides nothing, so it isn't kept as long as the claim's papers and words. The daily retention run deletes it:

| The claim | Its draft goes |
|---|---|
| withdrawn, expired or revoked | with the next run |
| rejected | when the time to appeal is over |
| approved | 90 days after, if it was neither used nor thrown away (`Provider:Claims:UnusedListingDraftDays`) |

Deleting the account deletes every draft of the person at once (EVT-04). The person's own file holds it (ID-05.3). The run skips a
row that another transaction holds and takes it the next day (BUG-022). The existing alert on late deletions covers it, by a gauge of
its own.

### 4.7 Not built

- The categories, the Kannada name, the legal name, photos and branches: the drawing has three fields, and which branches a claim
  covers waits (DEC-101).
- No audit row for a private draft, as for a business draft (ST-053 design §22.4). The Save is audited.

### 4.8 The two web pages

- **The claim's page, "Get your listing ready"** (SCR-WP-03): the three fields of the profile's form, from the same component and with the
  same checks, and "Keep for later". It stands after Submit or Reply and before Withdraw, in every status of an open claim. "Kept on …"
  shows only while the fields hold what was kept.
- **What is typed stays** while the page reads its claim again (after a file, or after Submit). What another device kept is shown when
  nothing is typed here. After a `412` or `428` the page offers "Reload the latest", and only that press replaces what is typed.
- **The business profile, "You wrote this while we checked your claim"** (SCR-WP-04): the words stand in the form already, and nothing is
  sent before the Save. After it the page deletes the draft without waiting. "Use the listing's own words" deletes it first, then puts the
  listing's words in all three fields, also over what was typed since: that is what the button says. A Kannada name typed meanwhile stays,
  because the draft doesn't have one. A draft that says what the listing says isn't offered.
- Android has neither: a claimant there sees the claim as before, and the kept words wait on the web.
