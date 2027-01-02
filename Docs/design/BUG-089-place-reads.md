# BUG-089, BUG-090: a place read stops when it has enough

Status: built as written here. The architect reviewed the first version on 2027-01-02: APPROVE WITH CHANGES, all taken
in.
Owner: "2" (2027-01-01), to "Fix the three small search bugs found in the speed runs: BUG-089, BUG-090 and BUG-091".
Requirements: NFR-01 (p95 at most 500 ms), SRCH-X1, LOC-05; 07 SR-2, SD-3, SD-7. Builds on DEC-024 and DEC-117.

## 1. What is wrong

Both bugs are in one statement, `PlaceSearchSql.PlaceCandidatesSql`: the candidates of a query of only a place, which
the home's "Nearby" is too (ST-119). It lists at most 1,000 (`RankCandidateLimit`): offers first, then by distance,
where a service area that covers the place counts as 0 km, then by id.

One request at a time, 5 lakh documents, every page in memory (`EXPLAIN ANALYZE` of the statement the API sent):

| Step | Home, launch-like shape (94 ms) | "jayanagar", full catalogs (235 ms) |
|---|---|---|
| Areas that cover the place | 58 ms: 150,651 verified listed, 5,805 opened | 188 ms: 33,895 opened, 22,052 sorted |
| Storefronts nearest first | 20 ms for 1,000, all thrown away | 11 ms for 1,000, all thrown away |
| The cards' columns | 11 ms for 2,000 rows, half of them thrown away | 12 ms for 2,000, half thrown away |

## 2. What changes

The list is the same, row for row, and now also where storefronts tie at the cut (§4). Four changes:

1. **Areas are checked in the order of the list, until it is full.** The documents in the place's cell that pass the
   filters, and whose area's bounding box holds the place, are put in order first. Then each area itself is checked in
   that order, and the read ends at the limit.
2. **Storefronts are read only when the list has room** after the service areas of their kind and everything before
   them.
3. **The list is cut before the cards' columns are read.** The order is stated again after that join, which doesn't
   keep it.
4. **Verified documents are indexed by the cells they serve**, `gix_sd_verified_cells` (3.7 MB at 5 lakh, 3 in 10
   verified), in place of `ix_sd_verified`, which lists them by kind.

### 2.1 The form of the ordered check

```sql
FROM unnest((SELECT array_agg(d.ctid ORDER BY d.id) FROM search.search_documents d
    WHERE <cell, filters, the area's bounding box holds the place>)) WITH ORDINALITY AS in_cell(row_place, position)
CROSS JOIN LATERAL (SELECT d.id, d.doc_kind FROM search.search_documents d
  WHERE d.ctid = in_cell.row_place AND <area covers the place, storefront out of the radius> OFFSET 0) AS covering
ORDER BY in_cell.position LIMIT <limit>
```

Each part is needed. Simpler forms gave the same rows and were slower:

- **A sub-query with `ORDER BY d.id`:** the planner expects the limit soon and walks an index in id order. Verified
  only: 99 → 479 ms.
- **A `MATERIALIZED` CTE:** Postgres 16 doesn't know that a CTE's rows are in order, so it checks every area and sorts
  again: 217 → 340 ms.
- **The id in place of `ctid`, and no bounding box:** each row is found again through the primary key, and areas that
  only share the cell are opened. Slower than the old statement where few areas are thrown away (launch-like data).

`ctid`, the row's place in the table, holds for one statement: its snapshot keeps the row version from being removed.

The array's numbering states the order, and the aggregate has its rows read by what the filters cost, not by the
limit. `OFFSET 0` keeps the area's check beside the one row it is for.

### 2.2 Why `ix_sd_verified` goes

With it, the planner reads every verified document to find those in one cell: it takes the comparison of two cell
lists to be nearly free. That read took 450 ms, and 27 ms with the index gone. 0026 made it for a filter that passes
few documents; the new one serves that too (§3).

### 2.3 The two storefront reads state their limit differently

The list is the same whichever limit a storefront read states, as the cut drops what doesn't fit. The planner isn't: it
knows `@candidateLimit`, and not the room that is left. For a number it can't know it guesses a tenth of the rows, and
prefers the read that gives its first rows soonest.

- **Offers state the known limit**, and a condition on the room skips the read when the list is full. With the room as the
  limit, "rated 5, verified only" within 5 km of Jayanagar walked outward over the point index, past 13,024 offers to
  find 6: 13 → 189 ms. It now reads the 899 documents rated 5 by their index, as before. Stating both limits, one
  around the other, didn't help: it still planned for the unknown one.
- **Branches state the room.** The planner expects 329 of them in reach where there are 10,213. With the known limit, which
  is higher, it read and sorted them all: 56 → 255 ms.

Both are as they were before this change. The first version had the room in both, the second the known limit in both. The
load runs of the first didn't show the slow case among the other searches: it was found by timing each place search by
itself.

## 3. Measured

Median of several runs, one request at a time, in ms; the rows are compared with the old statement's each time.

### 3.1 The statement

42 cases on each shape, three places within 5 and 20 km, ten sets of filters, 3 in 10 verified; each lists the rows of
the version before, which had been compared with every match in order. Other work ran on the laptop, so single figures
can be off by half.

| Asked for, within 5 km of Jayanagar and Whitefield | Full catalogs: before | after | Launch-like: before | after |
|---|---|---|---|---|
| Everything | 238, 199 | 173, 125 | 40, 31 | 44, 38 |
| Everything, verified | 218, 122 | 57, 80 | 83, 75 | 43, 41 |
| Shops | 91, 32 | 42, 35 | 225, 90 | 169, 85 |
| Shops, verified (the home) | 34, 43 | 16, 25 | 105, 90 | 58, 40 |
| Rated 5 | 17, 23 | 16, 21 | 15, 13 | 15, 12 |
| Rated 5, verified | 64, 66 | 49, 15 | 14, 12 | 14, 18 |
| Rated 4 | 235, 170 | 124, 145 | 93, 92 | 100, 89 |
| Price on request | 120, 115 | 66, 56 | 362, 301 | 362, 302 |

- **A search of only a place is about 6 ms slower on launch-like data**, in this run and in quieter ones (34 → 41, 31 →
  37). That is the price of putting the cell's rows in order first.
- **The city's edge, shops within 5 km:** 5 → 9 ms on full catalogs.
- **30 verified shops in all**, the nearest to the launch, 36 cases within 5, 20 and 50 km: up to 28 ms before, 0.3 to
  1.3 after.

### 3.2 The indexes

- **One on the points of verified branches** was built and taken out. It gained the home little or nothing on launch-like
  data and a few ms on full catalogs (16 to 13, 25 to 16), and led "rated 5, verified" on a walk outward: 14 to 43 ms
  near Jayanagar, and its shops 11 to 46. With 30 verified shops it made no difference.
- **One on the points of verified offers** took 11 MB and made no difference with 3 in 10 verified.
- **The probe** (`PlaceProbeSql`, unchanged) also loses `ix_sd_verified`. With 30 verified shops and "shops" asked for, its
  best of seven runs went from 19, 21 and 39 ms to 14 in all three places. With 3 in 10 verified, measured with the
  branch index still there: 31 → 8 ms, 19 → 1 ms.
- **Other searches with "verified only".** Of 33 statements that the API sent for keywords and places, with 30 verified
  shops, 30 are as fast or faster ("ac repair" 121 → 4 ms). Three were 10 to 15 ms slower, in a run beside another
  session's tests. With 3 in 10 verified they were level, measured with the branch index still there.
- **False figures, thrown away:** a first run with 30 verified shops changed 1.5 lakh rows in the transaction that it
  measured in, whose old versions slowed every read.

### 3.3 Under load

`main` (150ccaa1) and the final version (b110485b) on 2027-01-02, one after the other, each on a database of its own; p95
in ms at 10, 20 and 40 req/s. The records are in `perf/history`.

| Scenario | Shape | `main` | This change |
|---|---|---|---|
| `discovery-home` | launch-like | 214, 280, 3,571 (24 % failed) | 101, 121, 195 (none failed) |
| `discovery-home` | full catalogs | 87, 111, 134 | 75, 84, 102 |
| `search` | launch-like | 114, 147, 176 | 166, 144, 187 |
| `search` | full catalogs | 299, 323, 635 | 231, 268, 657 |
| `search-signed-in` | launch-like | 162, 138, 203 | 137, 177, 245 |
| `search-signed-in` | full catalogs | 316, 370, 1,457 | 237, 283, 889 |

- **BUG-089 is fixed:** the home holds 40 req/s, with half of `main`'s Postgres time for a request (95 ms, not 183).
- **BUG-090 is fixed in part.** A search of only a place, over full catalogs: 364, 427 and 861 ms became 289, 356 and 872;
  signed in 375, 456 and 1,718 became 278, 320 and 1,083. At 40 req/s `search` misses 500 ms as before, with Postgres at
  4.9 processors (5.4 on `main`), and every kind but three is over it: what is left isn't in the place searches alone.
- **`search` on launch-like data isn't faster.** Four of its six figures, guest and signed in, are 11 to 52 ms slower, two
  are faster, and all are under 250 ms. `main` itself gave 117 and then 183 ms for the first of them on this day, so runs
  differ by as much; a small cost isn't ruled out, as one plain place search reads about 6 ms slower (§3.2).
- The first version (44c8e949) and the `main` of that morning (bfb4e247) are in `perf/history` too. They don't decide
  anything here.

## 4. What could go wrong

- **Ties at the cut.** Offers of one shop share its point: in one case 262 of 1,000 rows were at the same 7.298 km.
  The old statement cut them in the index's order, so which ones were listed hung on the index. Reading only the room
  left would have made that worse. `FETCH FIRST … WITH TIES` reads them all, and the list is cut by document id, as it
  is ordered.
- **A storefront at exactly 0 m** ties with the areas that cover the place. When those fill the list it isn't read,
  though its id may come first. Accepted: it takes a place typed at the shop's own point and 1,000 covering areas.
- **Many areas in the cell, few that cover the place.** The list never fills, so each area whose box holds the place is
  checked, as before, and its row is opened twice. Bounded by the cell.
- **Writes.** The index's column and conditions are in an existing index already, so no update that is HOT today stops
  being so (07 SD-7). `PlaceCutTests` holds its exact definition.
- **Deploying.** `0097` builds the index under SHARE: searches read on, the indexer waits (about 2 s at 5 lakh), with a
  lock timeout of 5 s. `0098` drops the old one in its own file, as 0063 did. That lock stops searches too, so it
  gives up after 1 s. The release before runs on either set: no statement names an index.
- **Shared state, locks, memory:** none added. The array holds at most the rows of one cell (33,895, 0.2 MB) for one
  statement.

## 5. Not in this change

- **Which 1,000 are listed.** Where 1,000 service areas cover a place, they fill the list by id, and no storefront is
  listed, however near. It is so today, and this keeps it. It needs that many home-visit listings over one place, so
  not at launch. What should be listed instead is the owner's question, with judged queries.
- **Other kinds of search** over full catalogs, slow at 40 req/s too (BUG-090). The place searches share the same
  processors, so their part was measured after this (§3.3): they still miss, and BUG-090 stays open for them.

## 6. Tests and runs

- `PlaceCutTests`: the list against a plain query of the same rule, at every cut, for five sets of filters, on documents
  stored highest id first, with hybrids, ties and a triangular area (a square is its own box). Areas are checked, and
  storefronts read, only until the list is full. Each storefront read states its own limit (§2.3). The index is exactly
  as written.
- The relevance corpus before and after.
- Perf, both shapes, on a quiet laptop: `discovery-home`, `search` and `search-signed-in` at 10, 20 and 40 req/s,
  `main` and this.
