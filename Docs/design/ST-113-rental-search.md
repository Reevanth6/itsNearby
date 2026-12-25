# ST-113: everyday rental words in search, and an honest empty answer

RENT-09, RENT-10, 01 §3.2, SRCH-02, SRCH-03, 08 §5 Q5, DEC-077, DEC-090. Builds on ST-031 (query understanding), ST-032
(search) and ST-110. The owner approved the screens on 2026-12-25.

## 1. What was wrong

95 everyday phrases, run through the interpreter on the migrated catalog (2026-12-25). Only a phrase written as an alias
worked: "bike rental" did, "bike on rent" didn't.

| Typed | Understood as |
|---|---|
| house on rent | nothing; offers "Did you mean Maids & housekeeping?" |
| bike for rent | nothing; offers Car wash & detailing |
| sofa on rent | Furniture (shops that sell) |
| lehenga on rent | Ethnic wear (shops that sell) |
| scooty rent, car hire | nothing |

An alias for each phrase would need every thing times every way to say "on rent", and "sofa" would still find Furniture.

## 2. Data (migration 0073)

- **Rental words:** `taxonomy.search_synonyms` rows of a new kind, `RENTAL`, that expand to nothing: "on rent", "for rent",
  "rent a", "rent", "rental", "on hire", "hire", "for lease" and the like.
- **Things people rent:** a new table, `taxonomy.category_rented_items`: a category, a term ("sofa") and `is_home`. A term may
  be in several categories: a chair is rented from tent houses and from event equipment rentals.
- English only (the owner, 2026-12-25). Kannada words are rows to add later, not code.

Rejected:
- **Category aliases** ("sofa rental"): typeahead and "Did you mean" read those, so "sof" would offer a rental to everyone
  who wants to buy one.
- **Synonym rows for the things:** a running older API reads every synonym that isn't a filler as another form of the word,
  so during a deploy "sofa" itself would find rentals. It doesn't read a new table, and a `RENTAL` row has no other form.

## 3. How a query is read

After the place and the filler phrases are taken:

1. Find the rental words, by exact text only: by sound, other words would count as them.
2. Find rented items in the words left, longest first, as categories are matched (exact, by sound, misspelt). An item
   right **after** the rental words wins over one before them: "rent a bike", and "house rent **agreement**", which is a
   notary's. Else it is the one nearest before them. A category named nearer, or by more words, is what is meant instead:
   "car **driver** on hire", "**guest house** on rent".
3. **An item is found:** its categories are the query's, and no others ("sofa" no longer finds Furniture). The rental words
   leave the keywords, so "bike" is searched, not "on rent".
4. **Only a misspelt one, below the threshold:** offered as "Did you mean …?", as before.
5. **None:** the query is read as before ("driver on hire" finds personal drivers), but a category is no longer offered for a
   misspelling: that is where "Maids & housekeeping" came from.

`Normalized` keeps the rental words. The zero-result report and the interpretation sample must say "bike on rent", not
"bike".

## 4. What is searched

When an item is found, only documents in its categories are searched: the word "bike" alone also names every bike mechanic.
This uses the category filter that exists; a category the visitor chose stays as chosen. No new query, no new input to
ranking (INV-02).

## 5. The answer

`query.rental` is `ITEM` or `HOME` when an item was found, absent otherwise. `HOME` is a house, flat or room. It is what the
screens go by; no text of theirs depends on a category's id.

| | Something found | Nothing found |
|---|---|---|
| `HOME` | a note: PGs, hostels and service apartments; no single houses or rooms | "No PG or rental business nearby yet", and the note |
| `ITEM` | as every search | "No business in “{category}” nearby yet" |

Both empty answers say how far the search looked, offer a wider one when there is one, and "Browse categories". With a
filter on, the filter may be why nothing was found, so the message of every search stays. House agents aren't searched
(DEC-090); they can't join in the pilot (DEC-078).

## 6. Shared state, failures and rolling deploy

- The new rows are part of the taxonomy snapshot, which is replaced whole and never changed: no new cache or lock.
- An older API ignores the table, and reads a `RENTAL` row as a phrase with no other form, so it finds what it did.
- An API that starts before the migration fails its readiness check, as with every migration.
- The web and Android take a missing `query.rental` as "not a rental".

## 7. Measured by

- `RentalQueryTests` (unit) for the rules, and the phrases above on the migrated catalog.
- The relevance corpus gets rental shops and rental queries, so a later change that breaks them fails the nightly.
