# ST-040 slice 2: search cards from the profile, `openNow` and `liveStatus` filters: design

Status: architect APPROVE WITH CHANGES (applied, §8); search-relevance APPROVE (§9); security APPROVE WITH CHANGES
(`Docs/security/reviews/ST-040.md`, slice 2: S-5 and S-6 built with the code, §5). Redesign of the filters after
the 5 lakh measurement (§11): architect APPROVE WITH CHANGES (§12, applied, §14), search-relevance APPROVE (§13).
Scope: DEC-030 item 2, DEC-019.
Owner rule (2026-12-10): search must be fast; other requests may give way to it.

## 1. What this slice builds

1. **Hydration (07 SR-2 step 4).** After ranking, the page's branch ids (≤ 20, one query batch) get the details a
   card needs from the Provider module: the branch name (an offer card's `name` is its branch's), `localityName`,
   `openNow`, `todayHours`, `liveStatus`, `managementStatus` and `operationalStatus`. The card's text, price, stock,
   rank and distance stay the search document's (DEC-019). `primaryPhone` stays out until ST-041 (DEC-030 item 3),
   `imageUrl` until media (ST-061).
2. **Filters (01 §3.5, API-20.1).** `openNow=true` and `liveStatus=AVAILABLE` stop answering 400 and filter inside
   the search SQL, so the radius probe, the counts and keyset paging (SR-5) see the same set as the page.
3. **Perf:** a run before and after, plus the `search-filters` scenario gaining the two filters, and a new
   `branch-profile` scenario for the slice 1 endpoints (NFR-01, other APIs p95 ≤ 300 ms).

Not in this slice: `primaryPhone` (ST-041), the emergency-service filter (01 §3.5, no column yet), the 5-minute
profile-card cache of SR-6 (measured first: §6), the branch and offer document sources (ST-051, ST-060).

## 2. The open-now filter: options

The rule (01 §4.6, PROV-05.1, AC-PROV-05) already exists once, in `OpeningHours` (slice 1): weekly OPENING hours
(else SERVICE), special rows overriding (CLOSED wins, EMERGENCY_ONLY adds nothing), unknown hours and a closed
business never open. The design note of slice 1 says search must use it, not a second rule. The filter has to run
in the SQL before ranking, for every candidate in the probe and the rank query.

| | A. Search-owned table of open periods per branch (recommended) | B. Columns on `search_documents` | C. Join the provider hours at query time |
|---|---|---|---|
| What | `search.branch_availability(branch_id PK, open_periods tstzmultirange, live_available_until timestamptz, periods_until timestamptz)`, written from `OpeningHours.OpenPeriods` | Same two values on every document | SQL reading `provider.branch_hours` and special rows through a view |
| The rule | Once, in C# (`OpeningHours`); SQL only asks `open_periods @> now()` | Once, in C# | **A second rule in SQL** |
| Filter cost | A primary-key probe per candidate, only when the filter is on | A column test, no join | Several joins per candidate |
| Writes | One row per branch; an hours change rewrites one row | An hours change rewrites every offer of the branch; the daily roll rewrites every document (5 crore at ADR-02 scale) | None |
| Roll forward | A daily job extends each branch's periods | Same, over all documents | None |
| Cross-module | Search owns the table; Provider supplies the periods through a contract | Same | Search reads Provider tables on the hot path |

**Recommendation: A.** B makes hours a write amplifier over offers; C breaks "one rule" and puts provider joins in
every probe. A keeps the rule in one place and the extra cost to a key lookup that only filtered searches pay.

### 2.1 The table (migration 0034, Search schema; numbered 0033 until main took 0033 for ST-050)

```sql
CREATE TABLE search.branch_availability (
  branch_id uuid PRIMARY KEY,
  open_periods tstzmultirange NOT NULL,       -- OpeningHours.OpenPeriods from now to periods_until (UTC instants)
  periods_until timestamptz NOT NULL,         -- the end of what open_periods covers
  live_available_until timestamptz,           -- AVAILABLE and shown (MANAGED, not closed): its expires_at; else NULL
  computed_at timestamptz NOT NULL);          -- when the source was read (the writers' order is the row lock, §2.3)
CREATE INDEX ix_branch_availability_until ON search.branch_availability(periods_until);  -- the roll job's scan
```

- A branch with no hours, a closed business or a non-public branch gets an empty `open_periods` (never open), so
  "unknown hours excluded" (01 §4.6) holds without a special case in SQL.
- `periods_until` = now + **8 days** (`Search:Availability:PeriodDays`, provisional): the roll job runs daily and a
  missed day still leaves a week. Past `periods_until` the SQL treats the branch as closed (fails closed). Every run
  logs a warning with the count of rows due within 2 days and sets the gauge `search_branch_availability_expiring`
  for the alert; a run whose source fails leaves the rows already written untouched (architect, §8).
- An offer document filters on its branch's row (`d.branch_id`); offers carry no copy.

### 2.2 The filter SQL (one fragment, `SearchSql.PassesFilters`)

```sql
AND (NOT (@openNow OR @liveAvailable) OR EXISTS (
      SELECT 1 FROM search.branch_availability a
      WHERE a.branch_id = d.branch_id
        AND (NOT @openNow OR a.open_periods @> @now::timestamptz)
        AND (NOT @liveAvailable OR a.live_available_until > @now::timestamptz)))
```

One probe of the row when both filters are on (architect NIT).

`@now` is the request's clock (`TimeProvider`), passed once, so the probe, the rank and the card agree and the tests
control time. `liveStatus` accepts only `AVAILABLE` (API-20.1); any other value stays 400 `validation_failed`.

### 2.3 Who writes it

- **Provider** gains, in `ItsNearby.Modules.Provider.Contracts`, `IBranchAvailabilitySource` (implemented with
  the same rows and `OpeningHours` as the profile, many branches per batch):
  - `ReadAsync(branchIds, now, until, transaction, ct)`: each public branch's open periods from `now` to `until`
    and its live-status expiry when AVAILABLE and shown; a branch not public is left out;
  - `ListPublicBranchIdsAsync(afterId, limit, transaction, ct)`: public branch ids in uuid order, for the job.
  Both take the caller's connection and transaction, like `ISearchDocumentSource`.
- **Ordering of writers (CS-46, CS-47), as the indexer (07 SD-7, `search_index_state`):** each write runs in one
  transaction that first takes the branch's row lock (`INSERT … ON CONFLICT DO NOTHING` a placeholder, then
  `SELECT … FOR UPDATE`, branch ids in ascending order when a batch locks several, CS-45), then reads the source,
  then writes or deletes. The later writer always reads the later state; no version column. A race test holds the
  lock on one connection while the source changes and checks the second writer writes the new state (CS-48).
- **Writers:**
  - the daily `BranchAvailabilityRollJob` (`RecurringJob(…, TimeSpan.FromDays(1))`, the platform jobs, so two worker
    replicas never run it twice): pages the public branch ids in batches of `Search:Availability:BatchSize` (200),
    each batch in its own transaction; rewrites rows missing or due (`periods_until` within 2 days); deletes rows in
    the batch's id range whose branch the source no longer lists (architect lesson on rows nothing deletes). A crash
    resumes from the next batch on the next run;
  - event deliveries through the inbox (ARC-04.5), once the events exist: `BranchUpdated` (EVT-09, hours and special
    hours touch the branch, ST-053), `LiveStatusChanged` (EVT-11, Search is its consumer in 03),
    `BusinessManagementChanged` and the business's status changes (UNMANAGED hides live status, V2-LIF-03.1; a
    temporary closure or suspension closes every branch), a business event fanned out to its public branches up to
    `Search:Indexing:MaxDocumentsPerEvent`, else to batched jobs.
- Until ST-050..053 publish those events, the daily job is the only writer: a business-level change reaches the
  filter within a day (developer notes). The tests seed rows.
- **Host.Worker** registers Provider's read contracts (no endpoints); a startup test resolves every job handler.

## 3. Hydration

- **Provider** gains `IBranchCardSource` in its Contracts: `ReadAsync(branchIds ≤ 20, locale, now, ct)` returns
  `BranchCardDetails { BranchId, Name, LocalityName, OpenNow, TodayHours, LiveStatus?, ManagementStatus,
  OperationalStatus }`, through `v_public_branches` and one `QueryMultipleAsync` (one round trip), reusing
  `OpeningHours` and `ProfileBuilder`'s rules (closed business: no live status; UNMANAGED: no live status, V2-LIF-03.1).
  A card computes today only (the state at `now` and today's intervals), not the profile's year-long walk.
- **Search** calls it once per page after ranking. A branch missing from the answer (no longer public) is dropped
  from the page: its profile answers 404, so its card must not show. The page may then hold fewer than `limit`
  cards; the cursor comes from the last **ranked** row, so the next page neither repeats nor skips (SR-5; a test
  drops the last ranked row).
- Budget: 07 §1 gives hydration ≤ 20 ms of the 500 ms. If the profile batch misses it, the SR-6 cache is the next
  step (§6), not before.
- A SERVICE_AREA_ONLY branch's card gets no address or point from hydration either (LOC-05.1); the details above
  carry none, and the S-1 scanner of slice 1 is run over search responses too.

## 4. Freshness of what the filter sees

- Hours: an edit is visible to the filter when its `BranchUpdated` is consumed (index lag ≤ 60 s, 07 SR-6), and
  the card (hydrated live) shows it at once. A card can show `openNow=true` while the filter, a minute behind, has
  not yet included the branch: accepted, same lag as every indexed field.
- Live status: the filter compares `live_available_until` with now, so expiry needs no job (INV-06).

## 5. Tests

- Unit: the availability builder (periods to `now + 8 days`, empty for no hours or a closed business, no live
  status for UNMANAGED or closed), the request reader (`openNow=true`, `liveStatus=AVAILABLE` accepted, others
  400), the card merge (dropped branch, offer card takes the branch name).
- Integration: open now across a holiday (AC-PROV-05), overnight hours, a past `periods_until` (fails closed), live
  status expiry, filters with the radius probe and paging (the same set on every page), the version guard, the roll
  job's batches, LOC-05.1 scanner over search responses, the guest-only fields.
- Security S-5: the privacy scanner and a card allowlist test over hydrated search answers; S-6: a branch
  suspended after indexing leaves no name, locality or id anywhere in the answer but the cursor.
- Guard breaks for every new test, as in slice 1.

## 6. Performance

- Before: `search` and `search-filters` on main.
- After: the same, plus `search-filters` with `openNow` and with `liveStatus` at 10 %, 50 % and 90 % of branches
  open (the perf seed writes `branch_availability` rows), and the new `branch-profile` scenario.
- Gate: the existing limits; a filtered search may not exceed the unfiltered search's p95 by more than the gate.
- If hydration's share passes 20 ms at p95: a per-replica cache keyed by branch id and `updated_at` for 60 s
  (bounded, CS-42), a decision for after the measurement.

## 7. Questions for the reviews

1. Option A over B and C?
2. 8 days of periods and a daily roll: enough, or should `periods_until` follow the next special row instead?
3. Drop a card whose branch hydration doesn't find, or keep it with its document data?
4. Search-relevance: `PassesFilters` already runs inside the probe and before the candidate cut, so a filter
   only removes results and the corpus needs no change: agree? Should the radius probe count open branches only
   when `openNow` is on (it does, through the same fragment), so a night search widens to 10 km and beyond?
5. Security: anything in the card details beyond the slice 1 guest variant?

## 8. Architect review (design, 2026-12-13)

**Verdict: APPROVE WITH CHANGES.**

Summary: option A is right. The open-now rule stays in one place (`OpeningHours`), search pays only a primary-key
probe and only when the filter is on, and an hours change rewrites one row instead of every offer of the branch.
The probe, the candidate cut and keyset paging all go through `SearchSql.PassesFilters`, so the filtered set is the
same on every page (SR-5). Traced: 1 new table with 2 writers (event deliveries, the daily job) across worker
replicas, 1 recurring job, 1 new hot-path read (hydration, one round trip per page), no locks in process, no new
singleton state. The changes below are about ordering of the two writers, the rows nothing deletes, the events that
change availability beyond EVT-09/EVT-11, and the worker's registrations.

Findings:
- [MAJOR] §2.3 version guard: `provider.branches.version` doesn't change when hours, special hours or the live
  status change (they are other rows), so two writers holding the same version can both pass `>=` and the older
  read can win. → Order writers the way the indexer does (0017 `search_index_state`, 07 SD-7): in one transaction,
  take the branch's availability row lock first (insert a placeholder `ON CONFLICT DO NOTHING`, then
  `SELECT … FOR UPDATE`), then read the source, then write. The later writer reads the later state. Drop `version`.
  The Provider contract takes the connection and transaction, like `ISearchDocumentSource` (CS-46, CS-47). A race
  test: two connections, the first holds the lock while the source changes; the second must write the new state
  (CS-48).
- [MAJOR] §2.3 events: availability also changes when the business changes (`BusinessManagementChanged` turns live
  status off for UNMANAGED, V2-LIF-03.1; an operational status of TEMPORARILY_CLOSED or a suspension closes every
  branch). → List every event that changes a row and fan a business event out to its public branches, bounded like
  the indexer (`MaxDocumentsPerEvent`, else batched jobs). Until those events are published (ST-050..053) the daily
  job is the only writer: say so, and say the lag it implies (up to a day for a business-level change) in the
  developer notes (ARC-04).
- [MAJOR] §2.3 the daily job: what deletes rows? A branch that leaves `v_public_branches` keeps its row forever
  (CS-42; architect lesson: "For a rule that is computed from stored rows, find what deletes those rows"). → The job
  pages the Provider's public branch ids (a contract `ListPublicBranchIdsAsync(afterId, limit)`), upserts those
  missing or due, and deletes rows whose branch it no longer returns (an anti-join per page by id range). This also
  answers "who creates the first row" before the events exist.
- [MAJOR] Host.Worker registers Search's indexing only (`Program.cs:21`); the Provider implementation of the new
  contracts isn't in the worker. → Register Provider's read contracts in the worker (only the reads, no endpoints),
  and add a worker startup test that resolves every job handler's dependencies.
- [MINOR] §2.1 fails closed silently: if the job stops for 8 days every branch reads as closed and `openNow` returns
  nothing anywhere (architect lesson: "For a loop that polls or retries, ask what it does while what it depends on
  is down"). → The job logs a warning per run with the count of rows due within 2 days, a metric
  `search_branch_availability_expiring` for the alert, and a test that runs the job with the source failing and
  asserts the log, the metric and that the rows already written are untouched.
- [MINOR] §2.1 schedule: use the platform jobs (`RecurringJob(..., TimeSpan.FromDays(1))`, as
  `IpDatabaseRefreshJob`), not a timer per replica, so two workers don't run it twice (CS-46). Each batch commits on
  its own and the job resumes from the next id after a crash (CS-47).
- [MINOR] §3 hydration cost: `OpeningHours` walks about 368 days per branch (developer notes, ST-040); a card needs
  only `openNow` and `todayHours`. → The card source computes today only (the state at `now` and today's intervals),
  so 20 cards cost 20 days, not 7,360. The profile keeps the full walk.
- [MINOR] §3 a dropped card: the cursor must come from the last **ranked** row, not the last card shown, or the next
  page repeats or skips rows. Say so and test it (a dropped last row).
- [NIT] §2.2 the two `EXISTS` read the same row: write one `LEFT JOIN LATERAL` or one `EXISTS` with both conditions
  under `@openNow OR @liveAvailable`, so the filter costs one probe when both are on.

Answers to §7:
1. A. B is a write amplifier over offers at ADR-02 scale; C is a second rule and provider joins in every probe.
2. 8 days and a daily job, with the alert above. Following the next special row would not save writes: the job
   would still have to run before the oldest window ends.
3. Drop it. A branch hydration can't find is no longer public (suspended, unpublished, archived): showing its
   document data would show a listing the profile answers 404 for. Cursor from the last ranked row (above).

Follow-ups (non-blocking): the SR-6 profile-card cache only after the perf run shows hydration over 20 ms at p95;
`EXPLAIN (ANALYZE, BUFFERS)` of a broad-word probe with `openNow` at 10 % open, saved with the perf run (SR-3).

## 9. Search-relevance review (design, 2026-12-13)

**Verdict: APPROVE.** Question 4 answered below; the ranking, its weights and its inputs don't change (no plan,
payment or entitlement input, D010).

1. **The corpus needs no change.** Both filters sit in `SearchSql.PassesFilters`, which the probe, the place search
   (`PlaceSearchSql`) and the candidate cut all use, so they only remove documents; no query in
   `perf/relevance/corpus.jsonl` sets `openNow` or `liveStatus`, and its scores can't move. A judged filtered query
   would need hours rows and a fixed clock in the relevance seed, which it doesn't have; what the filter keeps and
   drops (a holiday, overnight hours, an expired live status, an UNMANAGED branch) is a yes-or-no question better
   asked by the integration tests in §5 than graded. Revisit when the relevance seed gains branches with hours
   (ST-051).
2. **The probe counting only branches that pass is right.** 01 §3.4 defines `sufficient(results)` over what
   `retrieve(r)` returns, and a person who asked for "open now" sees only open branches, so a 5 km ring of shut
   shops is not enough and the radius widens (LOC-03.1: the "showing results within 20 km" notice discloses it).
   A manual radius still never widens. Within a ring the scores are unchanged; `f_geo` uses the wider `usedKm`, as
   for any widened search.
3. **What the perf run must report** for `search-filters` with `openNow` and with `liveStatus=AVAILABLE`, at 10 %,
   50 % and 90 % of branches passing:
   - p50/p95/p99 and the error rate, against the unfiltered `search` at the same rate;
   - the probe fallback rate (SR-7: probe over 200 ms → 10 km). A filter that few documents pass makes a ring's
     `LIMIT 10` count read the whole ring, so this is the number most likely to move; the gate's 1 % limit applies;
   - the distribution of `usedKm` (5/10/20/50) and the share of empty pages, filtered against unfiltered;
   - the probe's `EXPLAIN (ANALYZE, BUFFERS)` for a broad word at 10 % open (the architect's follow-up).
   If the 10 % case fails the gate, the first fix to try is reading the open branch ids once per request (a small
   set at night) and filtering by `branch_id = ANY(...)`, before any change to the ranking.

## 10. As built (2026-12-13)

Where the code differs from the sections above, and why:

- **§2.3, the job:** `BranchAvailabilityRefreshJob` (`search.branch-availability-refresh`), not "roll". Each batch
  rewrites **every** public branch in it, not only rows missing or due: it is the only writer until ST-050..053,
  so it must also catch hours, live-status and business changes; about 1 lakh rows a day costs little. Revisit
  with the event consumers (developer notes). The "rows run out within `WarnWithinDays`" alert is a log warning from
  the first batch: there is no metrics pipeline yet.
- **§2.3, the contracts:** the source is split in two. `IBranchAvailabilitySource` (`BranchAvailabilityReader`) has
  no dependencies, so the worker registers it alone; `IBranchCardSource` (`BranchCardReader`) needs the search
  vocabulary for locality names and is registered in the API only. Both read one `BranchBatch` (four statements, one
  round trip). The transaction parameter is `System.Data.Common.DbTransaction`, so Provider.Contracts doesn't depend
  on Npgsql.
- **§2.1, the zero-result CHECK:** widened in two files, 0034 (`NOT VALID`) and 0035 (`VALIDATE`, drop the old
  CHECK), each with a 5 s lock timeout, as the developer notes ask since ST-033.
- **§3:** the card record is `BranchCard`; hydrated name, management and operational status win over the
  document's; a potential seller's card gets no hours, open now or live status. One `now` serves the filters and
  the cards, so a card can't say "closed" on a page filtered to open branches.
- **§6:** the filtered runs are a new scenario, `search-availability` (sets `open`, `live`, `both`), so
  `search-filters` keeps its mix and its history. The share open is `PERF_OPEN_PERCENT`; runs at another share than
  50 have the dataset version `3-open-<percent>`. `perf/data/provider-branches.sql` puts a business and a branch
  behind every synthetic and relevance document, else hydration would drop every card. The `branch-profile`
  scenario is left for later (perf README "Still to come"); this slice doesn't change the profile.
- **Card and filter can disagree until ST-050..053 (architect review of the code, 2026-12-13):** the card's
  `openNow` and live status are read live; the filters read rows the daily job writes. An hours, holiday or
  live-status edit can therefore show a card with `openNow: false` in an `openNow=true` answer, or leave out a
  branch that just opened, for up to a day. Clients show the card's values; the filter only chooses which cards
  come. The ST-053 backlog row carries the fix (each write rewrites the row).
- **Pages:** each page filters at its own request's moment, as `inStockOnly` does, so a branch that opens or closes
  between two pages joins or leaves the later one. A page can also be short, even empty, while `nextCursor` is set
  (cards dropped, S-6): clients keep paging until `nextCursor` is null, never stopping at a short page. A first page
  emptied that way with more pages to come is not a zero-result search; one with nothing to follow is (no public
  provider answers it).

## 11. Redesign after the 5 lakh measurement (2026-12-13)

### 11.1 What the measurement found

§6's runs passed on the smoke dataset (40 000 documents): `search-availability` p95 104 / 132 / 154 ms at 10 / 50 /
90 % open. On the baseline's 5 lakh documents (4.4 lakh branches, a 73 MB `branch_availability`) the filters do not
hold, on the same stack and dataset (`--rates`, 2026-12-12):

| Rate | `search` p95 (CPU/req, 2026-12-12 04:33) | `search-filters` p95 (CPU/req) | `search-availability` p95 (CPU/req) |
|---|---|---|---|
| 10 req/s | 73 ms (38 ms) | 188 ms (69 ms) | 391 ms (95 ms), fails: `place` 572 ms |
| 20 req/s | 92 ms (38 ms) | 185 ms (65 ms) | 426 ms (98 ms), fails: `both` 505 ms |
| 40 req/s | 110 ms (40 ms) | 247 ms (81 ms) | 655 ms (123 ms), fails |

The plans say why. §2.2's `EXISTS` sits inside `NOT … OR`, so Postgres can't make it a semi-join: it runs as a
correlated SubPlan, one primary-key probe per candidate row, and the planner orders it **before** `ST_DWithin`. The
slowest statement of the baseline's plan pass (318 ms) probed 12 897 times for about 51 000 of its 81 000 buffers.
In a lab on the same data, a browse of every branch within 20 km:

| Variant | Time | Note |
|---|---|---|
| No filter | 0.53–0.78 s | the bitmap heap scan alone |
| §2.2 probe, primary key | 2.4–3.6 s | 270 543 probes, all rows of the GiST bitmap, before the radius check |
| Probe on a covering index (index-only) | 2.2 s | the probe count is the cost, not the index |
| Probe on a hash index | 2.0 s | same |
| Availability as columns on the document | 0.68–0.78 s | no cost, but the daily roll rewrites every document: 2 min for 5 lakh and the heap doubled (51 k → 95 k pages), which slowed the unfiltered scan too |
| Pattern id on the document, hashed `IN` over 2000 patterns (below) | 0.61 s | one 1.2 ms scan of the patterns per query |

A per-candidate probe costs about 5 µs whatever the index, and its count grows with the candidates, so the probe has
to go. Copying today's `open_periods` onto every document fails §2's own test: the window rolls daily, so every
document is rewritten every day.

### 11.2 The design

What the filter needs from a document changes only when a provider changes something, not with the date:

- **A weekly pattern, shared.** New table `search.hours_patterns (id integer identity PK, weekly_open_minutes
  int4multirange NOT NULL UNIQUE)`: the minutes of an IST week (Monday 00:00 = 0, Sunday 24:00 = 10 080) a branch
  is open by its regular hours, overnight hours running into the next day and Sunday's wrapping to Monday. Branches
  with the same hours share a row; patterns are never deleted (they are few and small; revisit if they pass 1 lakh).
- **On every document** (migration, nullable, no default, so instant): `hours_pattern_id integer` (NULL: hours not
  provided, or the business closed, or no row yet: never open, fails closed), `hours_override_dates datemultirange`
  (the dates its branch's special-hours rows cover; NULL for nearly all), `live_available_until timestamptz` (as
  `branch_availability`'s). Together about 4 bytes on a typical row, against 917 bytes today; a weekly multirange
  on each row would have been 100–190 bytes.
- **The filter** (`SearchSql.PassesFilters`, request values computed once in C#: `@minuteOfWeek` from `@now` in IST,
  `@overrideCheckDates` the IST dates of yesterday and today, since `IsOpenAt` reads both):

  ```sql
  AND (NOT @openNow OR CASE
        WHEN d.hours_override_dates && @overrideCheckDates::datemultirange THEN EXISTS (
          SELECT 1 FROM search.branch_availability AS availability
          WHERE availability.branch_id = d.branch_id AND availability.open_periods @> @now::timestamptz)
        ELSE d.hours_pattern_id IN (
          SELECT pattern.id FROM search.hours_patterns AS pattern
          WHERE pattern.weekly_open_minutes @> @minuteOfWeek) END)
  AND (NOT @liveStatusAvailable OR d.live_available_until > @now)
  ```

  The `IN` is uncorrelated, so Postgres hashes the open patterns once per query (checked in the lab and to be
  checked in the plan pass). The probe of §2.2 stays only for a branch whose special hours touch yesterday or today:
  `open_periods` (still `OpeningHours.OpenPeriods`, still rolled daily in its own table) answers those exactly.
- **One rule.** The pattern comes from `OpeningHours` too: a new `WeeklyOpenMinutes()` returns the effective weekly
  intervals (OPENING, else SERVICE; none for a closed business, null for hours not provided) as minute ranges. A unit
  test checks, minute by minute over a week, for hours with overnight, `24:00`, SERVICE-only and split days, that
  `IsOpenAt` and "the pattern contains the minute" agree on every date without special hours.
- **Who writes.** `IBranchAvailabilitySource.ReadAsync` also returns the pattern's minute ranges and the override
  dates. The availability writer (the daily job until ST-050..053, then the event consumers), in its transaction and
  after its row locks (§2.3): upserts the pattern (`ON CONFLICT DO NOTHING`, then reads the id), writes
  `branch_availability` (which keeps the pattern id and override dates too), then
  `UPDATE search.search_documents … WHERE branch_id = ANY(@batch) AND (… IS DISTINCT FROM …)`, so a day with no
  provider change writes no document. An hours or live-status change rewrites every document of that branch: a
  write cost the owner's rule accepts (search first).
- **The indexer** (`SearchDocumentWriter`) copies the three values from `branch_availability` when it inserts a
  document and never overwrites them on conflict, so a new offer of an open branch passes the filter at once. Lock
  order (CS-45): the indexer, after its `search_index_state` locks, takes `FOR SHARE` on the batch's
  `branch_availability` rows in id order before it writes documents; the availability writer holds them `FOR UPDATE`
  before it updates documents. Both lock a branch's row before any of its documents, so neither waits on the other
  while holding a document: no cycle. A race test holds the availability lock while the indexer inserts an offer and
  checks the offer gets the new values (CS-48).
- **Rollout.** Existing documents get their values on the job's first run after deploy; until then `openNow` fails
  closed. Nothing is in production yet.
- **0033 is edited** (unmerged, only on this branch) rather than adding a new file: developer notes say to reset a
  local database that applied the old 0033. (Renumbered 0034 when ST-050 merged its own 0033.)

### 11.3 Perf to repeat

The smoke runs of §6 (10 / 50 / 90 % open), the 5 lakh `--rates` comparison above, `search` and `search-filters`
with `--control` on main, and the plan pass showing `hashed SubPlan` on `hours_patterns` and no per-row probe. The
perf seed gives each synthetic branch one of a set of weekly patterns and writes the document columns at load,
without an `UPDATE` of the documents (that doubles the heap, §11.1).

### 11.4 Questions for the reviews

1. Architect: the lock order of §11.2 (indexer and availability writer), patterns never deleted, and editing the
   unmerged 0033.
2. Search-relevance: does anything about ranking or the radius ladder change? (The filter still runs in the probe.)

## 12. Architect review of §11 (design, 2026-12-13)

**Verdict: APPROVE WITH CHANGES.**

Summary: the measurement shows that the per-candidate probe, not the index, is the cost. The redesign removes it for
every branch without special hours today or yesterday. The values on each document change only when a provider
changes something, so the daily roll stays in the narrow `branch_availability` table and the hot table isn't
rewritten. The rule stays in `OpeningHours`, and a minute-by-minute equivalence test guards it.

Traced:
- 2 writers of `search.search_documents` (the indexer and the availability writer), 3 lock kinds (`search_index_state`,
  `branch_availability` rows, `hours_patterns` unique inserts) and 1 transaction per batch;
- no caches or in-process locks;
- one per-query hash of the open patterns, bounded by the pattern count.

The lock order of §11.2 has no cycle: the availability writer never takes `search_index_state`, and both writers lock
a branch's availability row before any of its documents. Two gaps remain (MAJOR 2 and MINOR 1). The unique insert
of a pattern waits on another transaction, so it is a lock too.

Findings:
- **[MAJOR] Performance: the documents have no index on `branch_id`.** As written,
  `UPDATE search.search_documents … WHERE branch_id = ANY(@batch)` would scan the whole table for every batch of
  200 branches, about 2 200 scans of 5 lakh rows a day. The indexer's insert has the same problem in reverse.
  Fix: add `ix_sd_branch` on `search.search_documents (branch_id)` in the same migration, and check the job's
  update plan in an integration test or the plan pass. (CS-42; 07 §1 budget)
- **[MAJOR] Concurrency: `FOR SHARE` locks nothing when the branch has no `branch_availability` row yet.** This
  happens to a new branch, or after a branch was deleted and published again. The indexer then inserts a document
  with NULL values while the first availability write is under way. That write's `UPDATE` can't see the uncommitted
  document, so the document keeps NULL, failing closed, until the next daily run.
  Fix: give the indexer the writer's protocol. Insert placeholder rows (`ON CONFLICT DO NOTHING`, ordered by branch
  id), then `SELECT … FOR SHARE` ordered by branch id, then read the values and insert the documents. The insert of
  the placeholder waits on the writer's uncommitted row, and the reverse wait holds too.
  Test: a race test (two connections) for the indexer that inserts an offer of a branch with no row while the
  writer writes that branch's first row. (CS-46, CS-48)
- **[MINOR] Concurrency: pattern upserts in the writer's transaction can deadlock.** Two writers inserting the same
  two new patterns in opposite orders wait on each other's uncommitted unique keys.
  Fix: upsert the patterns in their own short transaction before taking the availability locks. Use one statement,
  ordered by the multirange, with `ON CONFLICT DO NOTHING`, then `SELECT` the ids. Never use `DO UPDATE … RETURNING`,
  which locks the rows. A committed pattern nobody uses is harmless, since patterns are immutable and never
  deleted. (CS-45)
- **[MINOR] Performance: the pattern scan grows linearly with the pattern count.** The lab measured 1.2 ms for
  2 000 patterns, so 1 lakh would cost about 60 ms per query. Fix: the job logs the count, and the revisit trigger
  is 10 000 patterns (about 6 ms per query). Above it, add a GiST index on `weekly_open_minutes` or prune patterns
  nothing references. (CS-42)
- **[MINOR] Migration: the edited 0033.** It's acceptable: the file is unmerged, `SqlMigrator` keeps no checksums,
  and CI builds fresh databases. Put the new `ALTER TABLE search.search_documents` statements (columns and index)
  after its `SET LOCAL lock_timeout`. Build the index plainly: the table is empty in production, and the migration
  runs in a transaction, so `CONCURRENTLY` isn't possible there. Add a developer note to reset local databases that
  applied the old 0033. (ARC-08.4)

§11.4 question 1:
- **Lock order:** sound once MAJOR 2 is fixed. Every lock on a document comes after its branch's availability row,
  and pattern inserts leave the graph (MINOR 1).
- **Patterns never deleted:** accepted with the 10 000 trigger.
- **0033:** may be edited (MINOR 2).
- **One rule:** `WeeklyOpenMinutes` is computed by `OpeningHours` from the same effective intervals. The
  equivalence test must also cover a closed business (no pattern) and hours not provided (NULL).

Lesson check ("For a rule that is computed from stored rows, find what deletes those rows"):
- a branch that stops being public loses its availability row, but its documents keep their values. That is
  harmless, because hydration drops their cards (S-6);
- when the branch becomes public again, the indexer's insert and the job's `IS DISTINCT FROM` update put the values
  right.

Follow-ups (non-blocking):
- ADR-05 parity: an OpenSearch mapping can't join `hours_patterns`. It will need the minute ranges on the document
  (an `integer_range` field) or a terms query with the open pattern ids. Note this in the OpenSearch story.
- The plan pass should show `hashed SubPlan` in the probe and in the rank statement, with no per-row index scan on
  `branch_availability` for a document whose override dates don't match.

## 13. Search-relevance review of §11 (design, 2026-12-13)

**Verdict: APPROVE.**

Ranking, the radius ladder and the corpus are unchanged.

- **Ranking (01 §3.6, D010):** the redesign changes how the filter is evaluated, not what it keeps.
  - It still only removes rows, and nothing enters the score.
  - The documents' new columns are read only by `PassesFilters`.
  - No plan or payment input appears (SRCH-04.1).
- **Radius ladder (07 SR-2/SR-7, LOC-03):** the fragment stays in `PassesFilters`, so the probe still counts only
  branches open now (or live AVAILABLE). §9's answer stands: a night search widens the ring, and `noAutoExpand`
  still holds it.
- **The same rows as §2:**
  - The minute-by-minute equivalence test (§11.2, extended by §12) guarantees that the pattern and
    `OpeningHours.IsOpenAt` agree on every date without special hours.
  - On days with special hours, the probe of `open_periods` gives the answer, as §2 did.
  - A document whose values haven't been written yet fails closed, as a branch with no row did in §2.
  - So for the same data, the result sets of the filtered searches are identical to §2's.
- **Corpus:** no change. No judged query sets `openNow` or `liveStatus`, and `perf/relevance/run.sh` only needs the
  documents' branches to be public for hydration. Run the corpus once as a regression: the migration touches
  `search_documents`, and the indexer's insert changes.
- **Perf runs should report** (in addition to §11.3):
  - for each filter set and each share open, p50/p95/p99, the empty-page rate and the used radius p50/p95;
  - how many probes still ran: zero in the synthetic seed, which has no special hours.
  - Add one run where about 5 % of branches have special hours today. That share is high for a normal day and
    plausible on a festival day, and it shows what the fallback costs. Its dataset version should be suffixed like
    the others (`-special-5`).
  - The unfiltered `search` with `--control` on main, to show that the three new columns and the `branch_id` index
    cost the unfiltered path nothing measurable.

## 14. As built: the redesign (2026-12-13)

Where the code of §11–§13 differs from them, and why:

- **Pattern inserts run in the writer's transaction (§12 MINOR 1).** The review asked for a separate short
  transaction, but the refresh runs in the platform job's transaction.
  - Every writer now takes the same global order: branch rows `FOR UPDATE` in id order, then the new patterns in
    one insert ordered like the unique index, then the documents.
  - No writer waits on a pattern while holding a pattern another needs, so there is no cycle.
  - The indexer takes no pattern locks.
  - Recorded in the developer notes.
- **The indexer locks once per reindex.** It loads every kind's facts first, then takes all of the batch's branches
  in one sorted step, then writes. Locking per kind could deadlock with the writer's sorted lock. Its upsert copies
  the three values on update too, not only on insert: under the `FOR SHARE` lock they are the branch's latest.
- **A branch no longer public:** the writer's document update takes every branch of the batch (`LEFT JOIN`), so its
  documents' copies go back to null and fail closed. The daily refresh hands the writer the rows of its id range
  whose branches are no longer public, along with the public ones, so their documents are cleared too. Otherwise the
  probe would count cards that hydration drops (architect review of 8ca0439, MAJOR).
- **The "rows run out" warning counts rows by `computed_at`** (older than `PeriodDays − WarnWithinDays` days). For a
  refreshed row this is the same rule, since `periods_until = computed_at + PeriodDays`. It leaves out the indexer's
  placeholders, which are written now and end now. The index is `ix_branch_availability_computed`.
- **Closed business:** `WeeklyOpenMinutes` returns no minutes, and the writer stores no pattern for an empty week,
  the same as hours not provided. Both are never open.
- **Times with seconds** round inwards: the opening time up to the next minute, the closing time down. Whole minutes
  are exact, and the equivalence test covers them.
- **The race is tested both ways.** In one test the indexer waits for an availability write under way, with and
  without a row: there the placeholder insert is what waits. In the other the writer waits for an indexer under way.
  The second test is the only one that sees `FOR SHARE`: when the writer comes first, the indexer's placeholder
  insert waits on the updated row anyway.
- **The place probe** (`PlaceSearchSql`) carries the three columns in its own column list. Its test makes the probe
  run, with too few open offers in the first ring, because a first ring that is already enough skips the probe.
  When the probe's nearest read misses the filter's values, the result is still right, only slower: its fallback
  reads the largest ring. So only the perf run sees that case.
- **The week's encoding** (`IndiaWeek`: minute of the week, the local date) is in `Provider.Contracts`, because Search
  computes the request's minute and Provider builds the pattern.
- **Perf seed:** about 2000 patterns (closed branches' windows vary), `PERF_SPECIAL_PERCENT` for the probe fallback,
  and the documents' copies written by one `UPDATE` followed by `VACUUM FULL`. Dataset shape version 4.

## 13. Follow-up: the weekly-pattern shortcut fails closed (2026-12-13)

An architect review (ST-050 slice 2a, MAJOR) found that §11's filter didn't fail closed on its pattern path. A
document's override dates cover only the window the refresh computed, so once the refresh stops, a later holiday
is unknown and the weekly pattern still says open. The pattern is now used only while every patterned branch's
window covers the request: `min(periods_until) > now`, an uncorrelated subquery that Postgres runs once per query
(an InitPlan), served by the partial index `ix_branch_availability_until` (0041). The indexer's placeholders have
no pattern, so they aren't counted. Otherwise every candidate reads its own `open_periods`, which end with its
window. That is the special-day path's per-candidate cost, paid only while the refresh is late, when
`search_branch_availability_expiring` is already alerting. The test is
`When_the_refresh_stops_a_branch_past_its_window_reads_as_closed`.
