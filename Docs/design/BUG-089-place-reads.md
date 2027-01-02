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
2. **Storefronts are read only for the room that is left** after the service areas of their kind and everything before
   them.
3. **The list is cut before the cards' columns are read.** The order is stated again after that join, which doesn't
   keep it.
4. **Indexes for verified documents by where they are**, in place of `ix_sd_verified`, which lists them by kind:

   | Index | On | Where | Size at 5 lakh, 3 in 10 verified |
   |---|---|---|---|
   | `gix_sd_verified_cells` | gin (location_cells) | searchable, verified | 3.7 MB |
   | `gx_sd_verified_branch_point` | gist (public_point) | searchable, verified, BRANCH | 1.4 MB |

   A third, on the points of verified offers, was tried and left out (§3.2).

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
few documents; the new ones serve that too (§3).

## 3. Measured

Median of several runs, one request at a time, in ms; the rows are compared with the old statement's each time.

### 3.1 The statement

**Full catalogs**, 3 in 10 verified, the final form, within 5 and 20 km. All 24 cases list the same rows in the same order:

| Asked for | Before: Jayanagar, Whitefield, the edge | After |
|---|---|---|
| Everything | 197 and 267, 193 and 181, 113 and 92 | 126 and 131, 123 and 120, 60 and 60 |
| Everything, verified | 206 and 146, 109 and 109, 44 and 80 | 62 and 55, 50 and 50, 29 and 29 |
| Shops | 29 and 29, 23 and 28, 5 and 22 | 24 and 26, 23 and 23, 9 and 20 |
| Shops, verified (the home) | 30 and 45, 29 and 43, 19 and 36 | 14 and 20, 10 and 20, 3 and 16 |

Three cases that stood out were run five times more, and those figures are given. Only the edge's shops within 5 km are
slower, 5 → 9 ms. Finding rows by id without the box is about 10 ms faster here for "everything", and slower than the
old statement on launch-like data, which is what the launch will have.

**Launch-like shape**, 3 in 10 verified, the final form. All 24 cases list the same rows in the same order:

| Asked for | Before | After |
|---|---|---|
| The home: verified shops, two places | 94, 83 | 45, 37 |
| Shops | 81 to 209 | 72 to 141 |
| Everything | 29 to 34 | 35 to 39 |

So a plain place search is about 6 ms slower on launch-like data. That is the price of reading the cell's rows first.

**30 verified shops in all:** every case is faster, or level within 3 ms. In two cases the old statement misses 133 and
165 rows of the true list (ties, §4); the new one misses none.

### 3.2 The indexes

- **Each one's part** (verified only). Without the cells' index: 50 → 81 ms. Without the branches' point index:
  21 → 30 ms. Without one on the offers' points: no change with 3 in 10 verified; with 30 verified shops only the
  city's edge goes from 0.3 to 18 ms. At 11 MB it isn't worth its writes.
- **The probe** (`PlaceProbeSql`, unchanged) also loses `ix_sd_verified`. With 3 in 10 verified: 31 → 8 ms, 19 → 1 ms.
  With 30 verified shops no case of eight is slower by more than the noise (39.4 and 39.5 ms at the edge).
- **Other searches with "verified only".** The 34 statements that the API sent for keywords and categories, with 30
  verified shops, are as fast or faster ("ac repair" 70 → 10 ms). With 3 in 10 verified they are level.
- **False figures, thrown away:** a first run with 30 verified shops changed 1.5 lakh rows in the transaction that it
  measured in, whose old versions slowed every read.

These are single requests. Whether the bugs are fixed is for the runs at 10, 20 and 40 req/s (§6).

## 4. What could go wrong

- **Ties at the cut.** Offers of one shop share its point: in one case 262 of 1,000 rows were at the same 7.298 km.
  The old statement cut them in the index's order, so which ones were listed hung on the index. Reading only the room
  left would have made that worse. `FETCH FIRST … WITH TIES` reads them all, and the list is cut by document id, as it
  is ordered.
- **A storefront at exactly 0 m** ties with the areas that cover the place. When those fill the list it isn't read,
  though its id may come first. Accepted: it takes a place typed at the shop's own point and 1,000 covering areas.
- **Many areas in the cell, few that cover the place.** The list never fills, so each area whose box holds the place is
  checked, as before, and its row is opened twice. Bounded by the cell.
- **Writes.** Every column and condition of the two indexes is in an existing index already, so no update that is HOT
  today stops being so (07 SD-7). `PlaceCutTests` holds their exact definitions.
- **Deploying.** `0095` builds the two under SHARE: searches read on, the indexer waits (about 3 s at 5 lakh), with a
  lock timeout of 5 s. `0096` drops the old one in its own file, as 0063 did. That lock stops searches too, so it
  gives up after 1 s. The release before runs on either set: no statement names an index.
- **Shared state, locks, memory:** none added. The array holds at most the rows of one cell (33,895, 0.2 MB) for one
  statement.

## 5. Not in this change

- **Which 1,000 are listed.** Where 1,000 service areas cover a place, they fill the list by id, and no storefront is
  listed, however near. It is so today, and this keeps it. It needs that many home-visit listings over one place, so
  not at launch. What should be listed instead is the owner's question, with judged queries.
- **Other kinds of search** over full catalogs, slow at 40 req/s too (BUG-090). The place searches share the same
  processors, so their part is measured after this; if they still miss, BUG-090 stays open for them.

## 6. Tests and runs

- `PlaceCutTests`: the list against a plain query of the same rule, at every cut, for five sets of filters, on documents
  stored highest id first, with hybrids, ties and a triangular area (a square is its own box). Areas are checked only
  until the list is full. The two indexes are exactly as written.
- The relevance corpus before and after.
- Perf, both shapes, on a quiet laptop: `discovery-home`, `search` and `search-signed-in` at 10, 20 and 40 req/s,
  `main` and this.
