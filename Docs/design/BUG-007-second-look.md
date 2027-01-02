# BUG-007, 009, 011, 012: a search that asks for a shop, and a second look when nothing is found

Status: built, 2026-12-30. Reviewed by the architect before the code (2026-12-29: APPROVE WITH CHANGES; all 12 findings are taken in
below). Changed while building: a second look makes two tries, not one (§3); what isn't part of a name (§2); a query of only a place (§2).
Changed after the first relevance run: what a shop is (§2), and three rules of the catalog's words (§3.1): which name something, from which
length two letters may differ, and which spelling is shown.
Owner: "Go with 1, 2 and 3 in order. START" (2026-12-29), to the four search faults. Decision: DEC-110.
Requirements: SRCH-01, 02, 03.2, 05; 01 §3.2 steps 5a, 6, 7; 01 §3.3; 07 SR-2, SR-5, SR-7, §4.5; NFR-01, NFR-05; D002.

## 1. What is wrong

| Bug | Query | Today |
|---|---|---|
| 012 | "electrical shop", Jayanagar | Two shops far away, whose description says "electrical shop". "shop" must be in the document, and Balaji Electricals has it nowhere |
| 011 | "grocery store", Hesaraghatta | Three packets of atta and dal 20 km away, above the grocery store 0.4 km away: it is an offer against a "may sell" |
| 009 | "asian paints emulsion urgent" | Nothing: every word must be in a document |
| 007 | "carpentar", "plywod" | Nothing, or only "Did you mean", when the word isn't one of migration 0030's rows |

A query that names a category finds its shops whatever its other words ("havells ceiling fan cheapest", "best plumber"): that worked before.

Migration 0030 fixed the corpus's own words by listing them. This is the general case.

## 2. A shop word (BUG-012, BUG-011)

- **Data:** `search_synonyms.kind = SHOP` (migration 0088): shop, shops, store, stores, showroom, showrooms, dealer, dealers, and "shop" in
  Kannada in both scripts. Matched by exact text, as RENTAL is. The two Kannada rows stay FILLER too, so those words always leave the query.
- **A query with a shop word outside its place asks for shops** ("medical store" too): `QueryInterpretation.AsksForShop`.
- **The word is left out of the keywords** when other words remain and the catalog knows each of them (§3.1). "Electrical shop" searches
  "electrical"; "Lakshmi store" keeps both words, as that may be a name. The words of a place that was only offered, of a rental, and common
  words ("for") are no part of a name. Category matching still sees every word ("medical store" is the Pharmacy alias), and `Normalized` keeps it, as it keeps
  rental words.
- **`SearchPlan.ListsShops`** = the query asks for shops and names no brand (so no model either), it isn't a query of only a place ("angadi in
  Whitefield" lists what is there, as before), providers may be shown, no filter is one only an offer passes, and the sort isn't PRICE_LOW.
  Then:
  1. A branch is a PROVIDER, never "may sell": a shop is what was asked for (01 §3.3).
  2. **Shops come first, then the businesses that only come to you, then offers.** A shop is a branch with premises within the radius
     (`SearchCandidate.HasPremisesNearby`); a SERVICE_AREA_ONLY business has none, and a HYBRID one may have them farther away. The first run
     took every branch for a shop: a repair service for the whole city, with no shop, came before the electrical shops nearby. D002 puts a confirmed offer first because the item was asked for; here the shop was. This departs from
     D002's order (07 §4.5, 03 §4.7, 01 §3.3) for these searches alone, and DEC-110 records it. "Havells dealer" and "Samsung showroom" name
     what is wanted, so they keep D002's order and the "may sell" label.
  3. An offer whose branch is on the list is left out, so a shop is listed once. It mirrors the rule that a branch with an offer on the list
     isn't also shown as one that "may sell" it. Decided over all candidates, before the page is cut, so paging is stable.
  4. A ring is enough at 3 shops (`MinExact`), or at 10 branches of both kinds (`MinCount`), and offers don't count. Ten shops would send
     "medical store" with 4 pharmacies nearby to 50 km, where distance hardly counts any more. The cut at `RankCandidateLimit` takes them in
     the order of item 2.
- A search without a shop word is as before.
- **Clients:** the web draws its groups in the order they come from the API, no longer in a fixed one. Android already does.

## 3. A second look (BUG-009, BUG-007)

When the first page of a typed search read its last ring and found **no candidate at all**, other words are searched, at most two tries, until
one finds something:

1. **What may be a name is kept.** Each word is corrected that the catalog doesn't have as typed and that misspells one it has (§3.1), and a
   shop word that was kept as part of a name is left out ("Lakshmi store" finds "Lakshmi", "Balaji electricals shop" finds "Balaji
   Electricals"). Skipped when it changes nothing.
2. **Only what the catalog knows is kept.** The words it doesn't know in any spelling ("cheapest", "best") are left out too, when one it knows
   remains. The shop word stays: it says what kind of result is wanted.

The review asked for one try. With one, "best electrical shop near me" stayed empty: the only try went to the name "best electrical". That is
too common a way to ask, and the second try is made only when the first found nothing either, inside the same time.

It is decided in memory: whether a document holds a word isn't asked. That costs nothing, and a word the catalog knows is never left out, so
"dog food" with no pet shop near stays the true "nothing found", not a list of food shops.

- The change is made in the query's own text and the whole of it is read anew, so its place, its rental and its shop word count as before. The
  words of a place that was only offered, and the rental words, are never changed: "saree on rent" doesn't become "saree" (RENT-10). A
  changed text that names another place than the first is left out.
- If the second search finds something, it is the answer, and `query.searchedFor` holds the words searched; `query.normalized` stays what was
  typed. Else the first answer stands.
- Web and Android say it: *Nothing found for "carpentar". Showing results for "carpenter".* SRCH-03.2 forbids applying a guess silently: this is
  said aloud, and only when the answer would be empty.

**Time and connections:** all tries share the search's one connection and its one `ReadTimeoutMs`, so a search still holds one connection at a
time (DEC-025) and can't take longer than before. When the time ends during the second look, the answer is the first, true, empty one, not a 503,
and it isn't counted as a refused search. After a probe that ran out of time (07 SR-7) nothing more is tried.
`search_second_looks_total{outcome}` counts the searches that looked again: hit, miss or late.

**Paging:** the cursor holds the changed text, sealed like the rest of it. Its page searches those words and nothing else, so a document or a
word added in between can't change what the pages are of; running out of time there is a 503, as on any later page. The cursor's version goes up.

**Counts:** the zero-result report still counts the search, under the words typed, as they found nothing. The searched names count what the
second reading understood.

### 3.1 What the catalog knows

`CatalogWords` is built once per vocabulary snapshot and never changes: the words of category names, aliases, what categories rent out, and
synonyms with what they stand for.

- It **knows** a word when one of those sounds the same (`SoundKey`). The words of fillers, shop words, rental words, and joining words
  ("and", "for") don't count, though aliases have them ("plywood shop"): they name nothing. While they counted, "best wood shop" was answered
  with "shop", which is every shop there is.
- It **corrects** a Latin word that it doesn't have as typed: 5 to 9 letters by one edit, longer by two (a letter added, dropped, changed, or
  swapped with its neighbour), and always with the same first letter. The nearest wins; then an English word before a Kannada one in Latin
  letters, as the page shows it ("plumber", not "plumbar"); then the word in more terms; then the alphabet. Known misspellings are never
  corrected to. Under 5 letters nothing is: "nike" is one letter from "bike".
- Two edits began at 8 letters until the first relevance run: "asian paints emulsion urgent" stayed empty, as "emulsion" became "emission". Of
  the 10 words of the relevance seed's documents that two edits change, 5 of the 8 with 8 or 9 letters were right as typed ("delivered",
  "starting"); both longer ones were misspelt.

### 3.2 Known limits

- One listing that holds the typo itself is an answer, so the correction isn't tried.
- A query with no word that the catalog knows or an offer is named with stays empty, unless a correction helps.
- "Shops in Whitefield" still needs "shops" in a document, as nothing else is left to search for.

### 3.3 Words only the listings know (BUG-084)

Shops sell far more than the catalog has words for: "toor dal" and "rose bouquet" are in no category, brand or synonym. Beside one more word
("toor dal urgent") such a query stayed empty, as no word was known and so none could be left out.

- **When:** the tries above found nothing, the catalog knows none of the words in any spelling, and there are two or more. So a query with a
  known word costs nothing more and is answered as before.
- **What:** the offers are asked which of the words are in the title, brand or model of one that is searchable and not expired. The others are
  left out. Not a word of a description, which says much that isn't for sale ("free delivery"), and not a shop's name.
- **Never enough on its own:** a word under 3 letters, one with a digit, or a common one ("zubaida 2 kg" doesn't become "kg").
- **Nothing changes** when no offer has any of the words, or when offers have them all: "toor basmati" are two things, and "toor dal" with none
  near is the truth. The place, the rental words and the shop word stay, as in every try.
- **Within reach only:** the offers asked are those within the widest radius the search may use: the one chosen, or the ladder's last. One
  further away couldn't be listed, and another city's offers are no part of this search (ADR-14).
- **Limits:** if one offer within reach is named "Urgent …", "urgent" stays in the query, which is then empty as before. A misspelling of
  such a word isn't corrected.
- Rejected: adding such words to the catalog by hand. The list would never be complete, and each new item would fail until it is added.

### 3.4 General words (BUG-091, 2027-01-01)

"Personal care products" and "milk products" stayed empty: "products" stands in one alias ("cleaning products"), so the catalog knew it and
the second try kept it.

- **Which:** product, item and thing, and their plurals (`CatalogWords.IsGeneral`), as they are written. They say that things are wanted, not
  which. "Supplies", "accessories" and "materials" aren't among them: "painting supplies" and "mobile accessories" are other things than
  "painting" and "mobile".
- **When:** the second try leaves them out, and the listings are asked about the other words (§3.3: "toor dal products").
- **Never when the query names a category:** "cleaning products" with no such shop near doesn't become "cleaning", which is a service.
- **Known limit:** whichever category it is, so "best plumber products" becomes "plumber products" and not "plumber".
  Accepted, as the word is then no worse off than before; `GeneralWordsTests` holds it.
- **Never enough on their own:** "zubaida products" doesn't become "products".
- The first look is as before: a listing that says "milk products" is found by all its words.
- **Relevance** (corpus 50dba23c5e61, 289 queries): 98.3 % and nDCG@10 0.812 before (fc06b2fb), 99.0 % and 0.817 with it (4d9f6d13);
  "personal care products" and "milk products" pass. The three that fail failed before: er-033, eh-064 and eh-092.
- Seen beside it, as before the change: "bakery items" lists three things that bakeries sell and no bakery, though "bakery" lists them.
- Kannada's words for these wait until Kannada is taken up again (DEC-071).

## 4. Cost

**The question to the listings** is one read by the text index, on the same connection and inside the same time limit. It looks at no more
than 1,000 offers of a word and asks about no more than 8 words. Measured on 5 lakh documents (local, 2026-12-30): 1 ms for words nobody has, 43 ms with
"repair" among them, and 123 ms for a word in half of the descriptions and no title, which took 1.1 s without the bound.

Those are from before it was limited to the search's reach. With that limit, on the same 5 lakh documents (it reads by `gix_sd_tsv_cells`, and in a
ring of up to 10 km by that index's location cells too):

| Searched from | One word that a third of the offers have, in no title | Eight of the most common words |
|---|---|---|
| Inside the city, 20 or 50 km | 30 to 38 ms | 60 to 68 ms |
| Inside the city, 5 km | 5 ms | 17 to 20 ms |
| 50 km or more from every offer, or all but a few | 114 to 189 ms | 560 to 633 ms |

The last row is the worst case: every offer with the word is read and none is near enough, so the bound of 1,000 never ends the read. Today only a
search from far outside Bengaluru meets it, inside the search's 2 s. **Measure it again when a second city's offers join** (ADR-14): a
word common there and rare here would then cost this from inside the city.

Only a first page that found nothing pays, with one or two more searches inside the same time limit. In a shop search offers don't count
towards a ring, so it may look further. The `search` scenario has a shop search ("ಸೀರೆ ಅಂಗಡಿ") and none that looks again; those have a
scenario of their own, `search-second-look`, whose worst case reads the whole ladder to 50 km in all three searches.

**Measured** (2026-12-30, local, 40,000 documents): `search` p95 91.3 ms, against 91.0 and 93.5 ms on main (e026b605), with no errors
and no fallbacks. `search-second-look`, whose every query looks again, p95 132.1 ms; its slowest kind (a shop search) 147.3 ms.

**Relevance** (corpus 2e4841dce384, 268 queries): 95.9 % before (2e66a5ec), 97.8 % with the first version (883e4c96), 99.3 % as merged
(349a3456), nDCG@10 0.765, 0.781 and 0.787. The two that fail failed before: er-033 (BUG-010, a Kannada word form) and eh-064 ("hs1200" puts
its regulator first).

**With BUG-084** (2026-12-30, 4d3873e4 against main 67e8d622 in one session): `search` p95 88.6 ms (main 89.6), `search-second-look` 133.8 ms (main
130.3, +2.7 %); its queries all have a word the catalog knows, so it doesn't measure the question itself. Relevance: 99.3 % of 270 queries (corpus
dfb9a89c2b94), nDCG@10 0.787; er-067 and er-068 pass, and the two that fail are the same as before.

**Limited to the search's reach** (2026-12-30, 93f879ef against main 9acbc7de in one session): `search` p95 91.5 ms (main 98.4), `search-second-look`
134.8 ms (main 132.1, +2.1 %), and in it the searches that ask the listings 103.0 ms (main 101.7 and 105.0). Relevance as before, 99.3 % and 0.787.

## 5. Tests

- Corpus, before the code: general typos and unknown words that aren't rows of 0030, name + shop, a shop search in a sparse area, and the
  queries the review feared for ("havells hs1200 dealer", "carpentar shop"). The seed has no pharmacy or pet shop, so "medical store" and
  "dog food" are unit tests.
- Unit: the shop word's rules; the tier, the "once" rule, PRICE_LOW, brand and model; the ring counts; the spelling rule and its ties; each step
  of the second look, its shared limit, a cursor's page, a rental, an offered place.
- Integration: the SQL of the counts and of the cut for a shop search; `query.searchedFor`; the zero-result row.
- Web: the groups' order, the next page's trigger, the line. Android: the line.
