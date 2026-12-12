# ST-037 design note: searches counted by area and catalog name

Status: DRAFT, for the architect and security-privacy reviews that DEC-027 asks for before any code.
Story: ST-037 (R0). Decisions: DEC-027 items 2 and 4-7, DEC-026 item 11. Requirements: ANA-01.1, ANA-01.2, AC-ANA-01,
03 §3.9, LOC-01.4, LOC-01.7, D010, D023, ARC-04.8, DEC-025 item 2.

## 1. What is built

1. **Counting (DEC-027 item 2).** From launch day, an answered, typed first page that the API understood as a
   catalog name adds one to that name's count for its Indian day and locality. Nothing else is kept.
2. **The zero-result report's minimum count (DEC-026 item 11).** A report row counted fewer than the minimum
   times is shown without its locality, not hidden.

Not built here: the "Most searched near you" section (step 2b, R1, future backlog), reading the counts for it, and
the admin's "hide a name" (item 6), which only matters once something shows the counts.

## 2. What counts

A search adds to the counts only when all of these hold. Each is a test.

| Rule | Source |
|---|---|
| `q` is not empty (a category opened without typing adds nothing) | DEC-027 item 2 |
| First page: no `cursor` and no `searchStateId` (a later page or a list restored on Back adds nothing) | item 2 |
| The API answered it: a refused (503, 429) or failed search adds nothing | item 2 |
| The interpretation **applied** a category or a brand; a "Did you mean" suggestion is not applied and adds nothing | item 2, SRCH-03.2 |
| At least one result? **No**: a name searched and not found is still demand. Proposed; see question 3 | — |

**The names counted:**
- each **category** the interpretation applied, by its id (usually one);
- the **brand** the interpretation applied, by its canonical name from the taxonomy's BRAND synonyms;
- **items** (DEC-027 item 4) once the catalog has items; there are none to match today.

A query with a category and a brand ("crompton fan") adds one to each. Typed words, a provider's name and a
locality are never counted as names (item 4).

## 3. The row

Proposed table (the architect names it; 03 has none, listed for ST-086):

```sql
CREATE TABLE search.searched_names (
  id uuid PRIMARY KEY,
  day date NOT NULL,                       -- Indian day (IST), as zero_result_searches
  locality_id uuid NULL,                   -- NULL: no locality near enough (counts for the city only)
  name_kind text NOT NULL CHECK (name_kind IN ('CATEGORY','BRAND')),
  category_id uuid NULL,
  brand_name text NULL CHECK (char_length(brand_name) <= 100),
  search_count integer NOT NULL CHECK (search_count > 0),
  CHECK ((name_kind = 'CATEGORY') = (category_id IS NOT NULL)),
  CHECK ((name_kind = 'BRAND') = (brand_name IS NOT NULL)),
  UNIQUE NULLS NOT DISTINCT (day, locality_id, name_kind, category_id, brand_name)
);
```

- **No user, session, device, IP, coordinates, typed text, filters or time of day** (ANA-01.1, item 2). Unlike the
  zero-result row, not even `last_searched_at`: nothing reads it.
- **Locality:** picked as the zero-result count picks it (`ZeroResultLog.LocalityOf`): the place named in the query,
  else the locality the client chose, else the nearest locality centre within `MaxLocalityDistanceKm`. Shared, not
  copied.
- **Search, not Analytics.** The Analytics module is an empty shell with no schema; the zero-result count, the
  nearest thing, is Search's. Writing through the outbox to Analytics would add an outbox row to every search.
  Moving the table to `analytics` when that module has a home is a later decision.
- **Migration:** `0031_search_searched_names.sql`, forward-only (no other branch uses 0031 on 2026-12-12).

## 4. Writing it, and "at the same moment"

- **Best effort** through `BestEffortWriter` (DEC-025 item 2): at most `RecordTimeoutMs` for a connection and as long
  again to write; a failure is a warning and the answer stands. Search comes first.
- **One upsert per name**, `ON CONFLICT ... DO UPDATE SET search_count = search_count + 1`: two replicas counting the
  same row meet on the unique key and both counts are kept (as `zero_result_searches`).
- **One connection, not two.** A first page that found nothing would now make two best-effort writes (this and the
  zero-result count). Both go on the same connection, in one round trip, so the pool use per search doesn't double.
  When one of them doesn't apply, only the other is sent.
- **Start-up and reload:** the count uses the interpretation of the answered search, so a vocabulary reload never
  splits a search between two snapshots.
- **Cancel:** a request cancelled before the write adds nothing; after it, the count stands. Neither is logged as a
  failure (as today).
- **Retention:** `SearchRetentionCleanup` deletes rows whose Indian day is more than `Search:Retention:SearchedNameDays`
  (90, item 7) days ago, in the same hourly job.

## 5. Settings (DEC-027 item 7, PROVISIONAL)

`Search:SearchedNames`: `MinimumCount` 10 (ANA-01.2's k), `PeriodDays` 14, `ListLength` 8. Only `MinimumCount` is used
in this story (by the zero-result report); the others are kept for step 2b so the counts are collected to fit them.
`Search:Retention:SearchedNameDays` 90. Each is checked at start-up: a missing, zero or negative value stops the API.

## 6. The zero-result report's minimum count (DEC-026 item 11)

The admin report (`GET /v1/admin/search/zero-results`) already sums each (query, locality, filters) over the range.
A row whose sum is below `MinimumCount` comes back with `localityId: null` and `localityHidden: true`, so a single
person's search can't be tied to their area. Rows are not merged: two hidden rows of the same query stay two rows.
The admin web page shows "Area hidden (fewer than 10 searches)" in English and Kannada.

## 7. Questions for the reviews

1. **Searches or people (security-privacy, product owner).** ANA-01.2 counts *distinct sessions* in a cell; this
   design counts *searches*, as DEC-027 item 5 words it, because nothing here may know who searched. One person
   searching "plumber" ten times in one area pushes it past the minimum. DEC-027 item 7 asks whether "one address
   counts once a day for a name". Options:
   - A. count searches (as above; simplest, nothing about the searcher kept, a name can be pushed by one person);
   - B. count an address once a day per name and locality, by keeping in each API replica's memory only a keyed
     hash of (address, name, locality) under a key made fresh each Indian day and never written anywhere; lost on
     restart (a few double counts), and each replica keeps its own (an address split over replicas counts once per
     replica); memory bounded (a capped set per day, then counted as A);
   - C. the same as B, but shared across replicas in Valkey with a 24 h expiry: exact, but it writes a hash of the
     address to a shared store, and Valkey isn't used by search today.
   Recommended: **B**: it answers item 7 without storing anything derived from an address, and the counts can't
   be corrected later, so the choice must be made before launch.
2. **The approximate area (security-privacy).** Its locality comes from the visitor's IP (LOC-01.7). DEC-026 item 11
   accepted this for the zero-result count; the same acceptance is asked for here.
3. **Searches that found nothing (product owner).** Proposed to count them: the demand exists whether or not anyone
   offers it. The other choice is to count only searches with results, so the R1 list never offers something that
   finds nothing.
4. **The table's name and module (architect)**, and whether `brand_name` should wait for brand ids in the taxonomy.

## 8. How it will be measured and tested

- **Unit:** every row of section 2's table, each name kind, a category and a brand together, the locality picked,
  the minimum count in the report, settings refused at start-up, option B's set (a fresh key each day, the cap).
- **Integration (PostGIS):** counts from the API, two concurrent counts of one row both kept, the write timing out or
  failing while the search answers 200, retention, the report hiding a locality under 10 and showing it at 10.
- **Contract:** the report's new field; no field of the table reaches a public DTO.
- **Perf:** `perf/run.sh` search and search-signed-in: p95 within 10 % of the median of the last comparable runs, and
  the failed-write count in the API log under the gate (the new warning starts "Could not count a search", which
  `perf/lib/log-readers.sh` already counts).
- **Each new test seen failing** with the guarded line removed, and said so in the commit.
