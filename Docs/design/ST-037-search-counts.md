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
- **A write of its own (as built).** The count is its own best-effort write, beside the zero-result count and the
  history entry in the search's `Task.WhenAll`, rather than one batch with the zero-result count: sharing the batch
  would have meant rewriting `ZeroResultLog` and its tests. A first page that found nothing and named a category or
  brand takes one more pooled connection, for at most `RecordTimeoutMs`; a failure of one write no longer loses the
  other (review finding 6 no longer applies). A category and a brand of one search go in one statement, in a fixed
  order (finding 1).
- **Start-up and reload:** the count uses the interpretation of the answered search, so a vocabulary reload never
  splits a search between two snapshots.
- **Cancel:** a request cancelled before the write adds nothing; after it, the count stands. Neither is logged as a
  failure (as today).
- **Retention:** `SearchRetentionCleanup` deletes rows whose Indian day is more than `Search:Retention:SearchedNameDays`
  (90, item 7) days ago, in the same hourly job.

## 5. Settings (DEC-027 item 7, PROVISIONAL)

As built: `Search:ZeroResults:ReportMinimumCount` 10 (ANA-01.2's k) and `ReportMinimumDaysForLocalities` 7 (security
review S-1), both for the report; `Search:SearchedNames:MaxAddressesPerDay` 500,000 (the once-a-day check's cap, past
which every search counts); `Search:Retention:SearchedNameDays` 90. The list's `PeriodDays` 14 and `ListLength` 8 come
with step 2b, which reads them. Each is checked at start-up: a zero or negative value stops the API.

## 6. The zero-result report's minimum count (DEC-026 item 11)

The admin report (`GET /v1/admin/search/zero-results`) already sums each (query, locality, filters) over the range.
A row whose sum is below `ReportMinimumCount`, or any row of a range shorter than `ReportMinimumDaysForLocalities`
days (S-1), comes back with `localityId: null` and `localityHidden: true`, so a single person's search can't be tied to
their area. As built, hidden rows of one query and filters are added up into one row: two rows saying the same thing
with the same blank locality would read as a fault, and their split could hint at the localities. A report for one
locality (`localityId`) over a range shorter than 7 days is refused (400 `validation_failed`). The admin web page shows
"Hidden (too few searches)" and says the rule above the table (the admin console is English only today).

## 7. Questions for the reviews

**Owner's answers (2026-12-12):** question 1 **B** (an address counts once a day per name and locality, in memory
only); question 3 **yes** (searches that found nothing count). Questions 2 and 4 are for the reviews.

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

## 9. Architect review (2026-12-12): APPROVE WITH CHANGES

The design follows the zero-result count (Search-owned table, best effort, upsert on a unique key). Traced: one new
singleton (option B's set), one connection per search shared with the zero-result write, one implicit transaction per
batch; no lock, no outbox, no cross-module write.

Findings, each to be built as stated:
1. **[MAJOR] Upsert order (CS-45).** A batch is one implicit transaction, so two replicas upserting the same rows in
   opposite orders can deadlock. Rows are written sorted by (name_kind, category_id, brand_name); a race test with two
   connections (CS-48).
2. **[MAJOR] The address (CS-46, 03 §1.4 step 1).** The client address is resolved as the rate limiter resolves it:
   a forwarded address only from a configured trusted proxy. Until trusted proxies are configured (before staging,
   as the rate limiter needs), everyone behind the proxy is one address and a name counts once a day per replica:
   counting goes live with that setting. IPv6 counts by its /64. A test sends a forwarded address from a trusted and
   an untrusted peer.
3. **[MINOR] Bounded set (CS-42).** 8-byte truncated keyed hashes (HMAC-SHA256), at most
   `Search:SearchedNames:MaxAddressesPerDay` (PROVISIONAL 500,000, about 25 MB per replica); past the cap a search
   counts as option A. Tested at the cap.
4. **[MINOR] The day boundary (CS-43).** One immutable holder of (Indian day, key, set), swapped atomically when the
   day changes; the key is random, made fresh each day, never logged or written. The row's day and the holder's day
   come from one `IndianDayOf` instant. Tested across midnight.
5. **[MINOR] Marked before writing (CS-47).** An address is marked before its count is written; a write that fails
   loses that count for the day (best effort). The mark is not removed on failure, so a retry can't double count.
6. **[NIT]** One batch for both writes: a failure loses both the zero-result count and this one. Accepted.
7. **[NIT]** Step 2b reads by (locality, day range): its index comes with 2b.

Question 4: the table stays in Search as `search.searched_names` (writing `analytics.demand_daily` would cross the
Analytics module's boundary, ARC-02.3; mapping listed for ST-086). `brand_name` is the canonical name of the BRAND
synonym, never typed text; brand ids, when the taxonomy has them, arrive by expand-contract.

Follow-ups: security-privacy reviews the in-memory hash of the address and the approximate area. Carrier NAT
(many phones on one address) undercounts dense areas; accepted.

## 10. Security review (2026-12-12): APPROVE WITH CHANGES

[`Docs/security/reviews/ST-037.md`](../security/reviews/ST-037.md). Built with the story: S-1, the zero-result report
shows localities only for ranges of 7 days or more. Normalise the address before hashing (IPv4-mapped IPv6 as IPv4).
S-2 (privacy notice) goes with the launch's legal sign-off; S-3 (sensitive categories, hiding, pushing) with step 2b.
Question 2 answered: the approximate area's locality may be counted.
