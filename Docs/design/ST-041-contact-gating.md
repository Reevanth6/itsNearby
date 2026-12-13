# ST-041 Contact gating: phones and Directions for signed-in users, contact-click events

Status: DRAFT for review (architect, security-privacy), 2026-12-13. Branch `st-041-contact-gating`.

Sources: ADR-12, API-21.0, API-21.1, API-21.6, ID-01.1, ENG-04, ANA rules (03 §3.9), 03 §4.7 ResultCard,
LOC-05, DEC-030 item 3, DEC-033 (scope).

## 1. Scope

**DEC-033 (owner, 2026-12-13): this story is the API side only.** The Call and Directions buttons, the sign-in on a
guest's tap and the click events the clients send come with the profile pages: web in ST-042, Android in ST-043, on
profiles and result cards.

In:
1. **Profiles (API-21.0 on API-21.1).** A signed-in caller who meets the default policy (a live session and the
   required consents, DEC-006) gets the branch's public contacts, `contactAccess: "AVAILABLE"` and
   `directionsAvailable: true` for a `STOREFRONT` or `HYBRID` branch. Everyone else gets today's guest variant.
2. **Search cards (API-21.0 on API-20.1).** The same caller's first-party cards carry `primaryPhone`; every
   first-party card carries `contactAccess` and `directionsAvailable`.
3. **Contact clicks (API-21.6).** `POST /v1/events/contact-click` for signed-in callers, stored in
   `analytics.analytics_events` with no user id. The table is partitioned by month, with a worker job that keeps
   partitions ahead and drops expired ones.

Out: the buttons and client events (ST-042, ST-043); `POST /v1/analytics/events` (API-21.7, guest batch events);
`analytics_daily` aggregates and the provider's click figures (ANA-01, their own story); WhatsApp links on the
clients; the page-one search cache (ST-034).

## 2. Who counts as signed in

One rule for both reads: **`SignedInUsers.ConsentedIdOfAsync`**, the check search history and suggestions already
use. A caller with no token, an expired or invalid token (the bearer handler leaves the caller anonymous on an
`AllowAnonymous` endpoint), a revoked session or missing consents gets the guest variant. Nothing returns 401
for this: the guest variant is a valid answer, and `contactAccess: "SIGN_IN_REQUIRED"` tells the client what to do.

The check reads the session and the consents (two indexed reads). A guest (no `sub` claim) never pays for it.

## 3. Profiles

- `ProfileStore.ReadBranchAsync` gains the view's `public_contacts` column (already in `v_public_branches`, 0032:
  `kind`, `value`, `isPrimary`; only `is_public` rows).
- `GetBranchAsync` runs the caller check **at the same time** as the profile read when the caller has a `sub`
  claim, then `ProfileBuilder.Branch` takes a `ContactView` (guest or signed in):
  - guest: `contacts: []`, `SIGN_IN_REQUIRED`, `directionsAvailable: false` (as today);
  - signed in: `contacts: [{kind, value, isPrimary}]` in the view's order (kind, primary first),
    `contactAccess: "AVAILABLE"`, `directionsAvailable` = location type is not `SERVICE_AREA_ONLY` (LOC-05).
- `Contacts` gets its type, `PublicContact(string Kind, string Value, bool IsPrimary)`, in place of `object`.
  The email kind is a public contact too (03 API-21.1 lists `contacts: [{kind, value}]`); question 2 below.
- The business profile (API-21.4) has no contacts: unchanged.
- Answers stay `Cache-Control: no-store` (ST-040 security review: no shared cache ever holds a phone).

## 4. Search cards

- **Card fields.** `ResultCard` gains, for `EXACT_OFFER` and `PROVIDER` cards (first party):
  `contactAccess`, `directionsAvailable`, and `primaryPhone` only when the caller is signed in and the branch has a
  public primary `PHONE`. Potential sellers get none of them (03 §4.7: "if licensed"; nothing is licensed).
  `directionsAvailable` is false for a guest and for a `SERVICE_AREA_ONLY` branch.
- **Phones are read in the hydration batch (architect review §10).** `IBranchCardSource.ReadAsync` takes an
  `includePrimaryPhones` flag; when set, `BranchBatch` adds one statement on `provider.branch_contacts`
  (`branch_id = ANY(@branchIds) AND kind = 'PHONE' AND is_primary AND is_public`, served by
  `ux_branch_primary_contact`), and keeps only the rows of branches the view returned, as its other statements do.
  Same round trip, same connection. When ST-034 adds the page-one cache, a cached page gets its phones per request
  after the check (API-21.0); that goes on ST-034's row.
- **Speed (search first, owner 2026-12-10).** A guest's search does nothing new: no check, no read. A signed-in
  search starts the caller check when the request arrives, beside ranking, and hydration waits for it (two indexed
  reads, against about 20 ms of ranking). The history recorder takes the check's result instead of running its
  own. A signed-in search now pays for a check on every page, replay and category browse, where today only an
  answered first page with typed text does; the signed-in perf scenario measures it.
  - The early check runs on its own pooled connection. If it fails or times out (`Search:Contacts:CheckTimeoutMs`,
    default the history's bound), the search answers with the guest variant and logs it: a broken check never
    fails a search and never shows a phone.
  - The check's task is awaited on every path (`try`/`finally`), including a search refused as busy, invalid or
    throwing, so its connection never outlives the request (CS-41).
- Perf: `search` (guest, unchanged path) and a signed-in variant of the k6 search scenario (a token for a seeded
  consented user) against main, quiet laptop, `--control`, and the signed-in one at `--rates` on the 5 lakh data.

## 5. Contact clicks (API-21.6)

`POST /v1/events/contact-click` (Analytics module), default policy (signed in with consents; ADR-12, ID-01.1).

- Body: `{ branchId, kind: CALL | DIRECTIONS | WHATSAPP, anonSessionId, resultKind?, rankPosition? }`.
  `anonSessionId` is a uuid; `resultKind` one of the three; `rankPosition` 1..1000
  (`Analytics:ContactClicks:MaxRankPosition`; signed-in users page past the guest cap of 200). Anything else:
  `400 validation_failed`.
- One statement: `INSERT … SELECT … FROM provider.v_public_branches WHERE branch_id = @branchId` (a cross-module
  read through a public view, ARC-02.3), with `business_id` from the view. No row: `404 not_found`, the same
  answer as the profile for an id that isn't public. `DIRECTIONS` on a `SERVICE_AREA_ONLY` branch inserts nothing
  and answers 404 too (there is no Directions to click; LOC-05).
- Stored: `event_name` `CALL_CLICK`, `DIRECTIONS_CLICK` or `WHATSAPP_CLICK`, `occurred_at` = `received_at` = the
  server's time (the body has no time), `anon_session_id`, `branch_id`, `business_id`, `result_kind`,
  `rank_position`; `client` stays null (the access token names no client; ST-042 and ST-043 can send one).
  **No user id, no IP, no phone** (ANA rules). Labelled clicks only (ENG-04).
- `202 Accepted`, no body. Rate limit: the global per-IP bucket, plus a per-user fixed window from config
  (`Analytics:ContactClicks:PerUserPerMinute`, default 30; 03 §4.3 "writes by authenticated user" is 120/min, and
  no person taps Call 30 times a minute). Over it: `429 rate_limited`, nothing stored.
- Not idempotent (03 marks it neither Idem nor C+Idem): a retried click counts twice. Aggregates (later) can
  de-duplicate on `anon_session_id`, `branch_id`, `kind` within a minute if needed.

## 6. Data: migration 0036

```sql
CREATE TABLE analytics.analytics_events ( … exactly 03 §3.9 … ) PARTITION BY RANGE (occurred_at);
CREATE INDEX ix_ae_branch_time ON analytics.analytics_events(branch_id, occurred_at);
-- this month and the next two, as analytics.analytics_events_yYYYYmMM
```

- No default partition: a row outside every partition fails its insert (the endpoint answers 500) rather than
  landing somewhere a later `CREATE TABLE … PARTITION OF` would conflict with.
- **Worker job `analytics.partition-maintenance`** (daily, `RecurringJobScheduler`): creates the partitions of
  this month and the next two if missing, and drops partitions whose upper bound is more than
  `Analytics:RawEventRetentionDays` (90, OD-11 provisional) before now. So raw events live 90 to about 120 days;
  ST-086 lists that.
  - A month is created as a plain table and attached (`ATTACH PARTITION` takes `SHARE UPDATE EXCLUSIVE` and the
    new table is empty), so click inserts don't queue behind it. A drop takes `ACCESS EXCLUSIVE` briefly, under
    `SET LOCAL lock_timeout = '1s'`; on a timeout the job tries again the next day. `DETACH … CONCURRENTLY`
    can't run inside the platform job's transaction: a follow-up once events are many.
  - The months come from `IClock` through one rule (`EventPartitions.MonthsAround(now)`) that the migration's
    first partitions follow too; tests run the job for their clock before they insert.
- The migration number may collide with ST-050's next migration (another session); renumber at merge, as ST-040
  did.

## 7. Resources, concurrency (CS-40..48)

- Search: the early check's connection is disposed on every path (it is `BestEffortWriter`'s); its task is awaited
  before the response on every path, including a refused search, so no work outlives the request.
- Profile: the check and the profile read run on separate pooled connections; both awaited.
- Click insert: one statement, no transaction of its own, no lock beyond the insert.
- Partition job: in the platform job's transaction, with `lock_timeout` on the drop; two workers serialise on the
  job's own row lock (platform jobs), and `IF NOT EXISTS` / `IF EXISTS` make a repeat harmless (tested, CS-48).
- The per-user click limiter is in process: each API replica allows 30/min, so N replicas allow 30·N. Acceptable
  for a click counter (CS-46: stated), moving to Valkey with the other limits (ADR-08).

## 8. Tests (each AC cites its ID)

- Profiles: guest, expired token, revoked session, missing consents: guest variant (the existing S-1 scanner
  still passes). Signed in: the public contacts, a private contact absent, `AVAILABLE`; `directionsAvailable`
  false for `SERVICE_AREA_ONLY` and true for `STOREFRONT` and `HYBRID`.
- Search: the same callers; `primaryPhone` only on first-party cards of signed-in callers, only the public
  primary phone; never on potential sellers; a failing caller check gives the guest variant; the guest path makes
  no contact read (a test counting statements or a fake source). The card allowlist grows by the three names.
- Clicks: 401 for a guest; 403 consent-gate answer for missing consents; 202 and one row with no user id;
  404 for a non-public branch and for DIRECTIONS on a service area; 400 for each bad field; 429 past the limit.
- Partition job: creates missing partitions, is a no-op the second time, drops only expired ones; a race of two
  runs (CS-48).
- `ConsentGateTests` lists the new endpoint as gated.

## 9. Questions for the reviews

0. Product owner (architect review §10): a `PERMANENTLY_CLOSED` business stays public (UX-WEB-03). Proposed: no
   phone and no Directions for its branches; a `TEMPORARILY_CLOSED` one keeps both. **Owner (DEC-034): no; both
   show whatever the status.** A test pins that a closed branch keeps them.

1. Architect: the early caller check beside ranking (§4), the history recorder taking its result, and the partition
   job (§6). Is a monthly partitioned table worth it now, or a plain table with a daily delete until volume says?
2. Security: is the email a contact a signed-in user should see (03 lists it as a public contact kind), and should
   `WHATSAPP` values show as numbers?
3. Security: a signed-in scraper reads 20 phones a search page and one per profile. Is the global per-IP bucket
   (60/min) enough for R0, or does a per-user cap on phones revealed belong here (T-06)?
4. Security: the click endpoint's 404 for a non-public branch, and what a click row may hold (§5).

## 10. Architect review (2026-12-13)

**Verdict: APPROVE WITH CHANGES.**

Summary: the design keeps the guest path of search untouched, which is the owner's rule, and puts phones behind
the one consent-aware check the API already has. Traced: on search, 1 new task (the early caller check) with 1
pooled connection; on profiles, 1 extra connection for signed-in callers; 1 insert with no transaction on clicks;
1 worker job with DDL locks on `analytics_events`; 1 singleton per-user limiter. All are released on every path
if the changes below are made. Module boundaries hold: Analytics reads `provider.v_public_branches` only and writes
its own schema; Search gets phones through Provider.Contracts.

Findings (most severe first):

- [MAJOR] §4 phones on a second connection after hydration. The remaining +9.8 % of ST-040 slice 2 is a second
  checkout after ranking; a third for signed-in searches adds the same kind of cost again. → Read the primary
  phones **in the hydration batch** when the caller passed the check: `IBranchCardSource.ReadAsync` takes a
  `includePrimaryPhones` flag and `BranchBatch` adds one statement (`branch_contacts` by `branch_id = ANY`, kept
  only for the ids the view returned, as the other statements are). No new contract interface. When ST-034 adds
  the page-one cache, it reads phones separately for cached pages, as API-21.0 says (note it on ST-034's row).
  (search speed first, owner 2026-12-10; repeat of lesson: Every statement of a read batch applies the same
  visibility rule)
- [MINOR] §4 "a signed-in search makes the same number of policy checks as today (one)" is not true. The recorder
  checks only answered first pages with typed text; the early check runs for every signed-in search (later pages,
  replays, category browses). → Correct the text, and measure the signed-in scenario at `--rates` on the 5 lakh
  data, not only smoke (architect lesson: a change on the search path is costed at the baseline's size).
- [MINOR] §4 / §7 the early check's task. A search that is refused (503 busy), invalid after reading, or throws
  must still await the check (try/finally), so its connection never outlives the request and no exception goes
  unobserved. → State it, and a test with a signed-in caller and a refused search (CS-41, CS-48).
- [MINOR] §6 the partition job's locks. `CREATE TABLE … PARTITION OF` and `DROP TABLE` take `ACCESS EXCLUSIVE` on
  the parent; while one waits, every click insert queues behind it. → Create each month as a plain table and
  `ATTACH PARTITION` it (`SHARE UPDATE EXCLUSIVE`; the new table is empty, so the check is instant); drop with
  `SET LOCAL lock_timeout = '1s'`. `DETACH … CONCURRENTLY` (it can't run in a transaction, and the platform job
  runs in one) is a follow-up once events are many (CS-45).
- [MINOR] §6 time. `occurred_at` comes from `IClock`, and tests with a fixed clock outside the migration's three
  months would fail their insert. → The tests run the partition job for their clock first, and the migration's
  partitions come from the same rule the job uses (one function, CS-15).
- [MINOR] A status that outranks contacts. A `PERMANENTLY_CLOSED` business stays public (UX-WEB-03). Nothing says
  whether its phones and Directions show. → Ask the product owner. Recommended: no Directions and no phone for a
  permanently closed branch, both kept for a temporarily closed one; a test for each (repeat of lesson: A status
  that outranks others hides every field that would contradict it).
- [NIT] §5 `rankPosition` 1..200: name the guest cap's setting (`Search:Paging:GuestMaxResults`) or a constant of
  its own; signed-in users page further than 200.

**§9 question 1: partition now.** 03 §3.9 gives the table partitioned, and API-21.7 will put every guest event
(impressions, profile views) into the same table. Retention by `DELETE` on that volume bloats and vacuums; dropping a
month is instant. Converting a plain table later means a copy and a swap under load. The cost now is one small job.

Resources and concurrency (CS-40..48): the per-user limiter follows `DuplicateCheckLimiter` (idle partitions are
dropped by the runtime; bounded). It allows 30·N clicks a minute across N replicas: stated and acceptable for a
counter (CS-46). Two workers running the partition job: the job row lock serialises them, and `IF NOT EXISTS` /
`IF EXISTS` make a repeat harmless; test it (CS-48). No transaction spans a check and a write.

Follow-ups (non-blocking): ST-042/043 should send `client` in the click body (03 lists the column); the
`analytics_daily` story decides de-duplication of retried clicks.

## 11. Security review (2026-12-13)

`Docs/security/reviews/ST-041.md`: **APPROVE WITH CHANGES.** Built here: S-1 (the ST-040 scanner over every
public answer for each guest kind, and allowlists for the signed-in variant) and S-2 (strict click body; a
`branchId` that isn't a uuid answers 404, as the profile does). S-3: the owner chose (a) (DEC-034): no cap at
launch; each signed-in answer that shows phones logs the user id and how many it showed, never the numbers. S-4 goes to ST-042 (server rendering never uses the visitor's token), S-5
to ST-053 (email public only by choice), and S-6 is accepted.

## 12. As built (2026-12-13)

- **One check, `ContactViewers` (Infrastructure).** `ViewerOfAsync` answers a guest without a query, and otherwise
  runs `SignedInUsers.ConsentedIdOfAsync` under `ContactGate:CheckTimeoutMs` (300 ms, provisional); a failure or a
  timeout is logged and answers the guest variant. Provider and Search register it once (`TryAddSingleton`).
- **Profiles:** the check runs **before** the read, not beside it: each request then holds one connection at a time,
  and a profile is not the search path. `ProfileStore.ReadBranchAsync` adds the contacts statement only for a
  viewer. `PublicContact(kind, value, isPrimary)`.
- **Search:** the endpoint starts the check after the request is read and passes the task to
  `ISearchService.SearchAsync(query, contactViewer, ct)`; the service awaits it just before the cards' read, which
  takes a `BranchCardRequest` (`IncludePrimaryPhones`). `BranchBatch` reads phones in the same round trip and keeps
  only those of branches the view returned. The endpoint awaits the check in a `finally` (exceptions suppressed),
  so a refused or failing search never leaves it running. The history recorder now takes the user id the check
  gave; a failed or slow check therefore also skips the history write.
- **Counts (DEC-034):** `ContactViewers.RecordPhonesShown` logs "Showed {n} phones to user {id}" for each answer that
  showed phones (a profile counts PHONE and WHATSAPP contacts), never the numbers.
- **Clicks:** `ContactClickEndpoints` (Analytics). A `branchId` that isn't a uuid is a 404 before the other checks
  (S-2). The per-user limiter is `ContactClickLimiter`. `client` stays null.
- **Months:** migration 0036 and `EventPartitionMaintenance` share the rule `EventPartitions.MonthsFrom`. The job
  reads the attached months and their upper bounds from the catalog. Two runs at once rely on the recurring job's
  dedup key (one job a day), as every recurring job does.
- **After the commit review (architect, 1d1eba1):** a card's `directionsAvailable` follows the profile's
  `location_type` (`BranchCard.LocationType`), not the search document's, so a branch that became a service area
  gets no Directions before its document is rebuilt. There is no default partition, so a worker down for more than
  about two months makes every click a 500: devops is to alert when the newest attached month is less than two
  months ahead (developer notes). A signed-in search holds two pooled connections while the check runs beside
  ranking; the pool's sizing is devops' (developer notes).
