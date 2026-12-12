# ST-040 Public business and branch profile API: design

Status: reviewed before code (2026-12-12): architect APPROVE WITH CHANGES (section 10, applied), security-privacy
APPROVE WITH CHANGES (`Docs/security/reviews/ST-040.md`, S-1 and S-2 applied below). Scope: DEC-030.

Requirements: API-21.1, API-21.4, API-21.0 (ADR-12), 01 §4.4-4.7 (PROV-04..06, D011, D012, D037), LOC-05,
INV-06, 03 §3.2 (DDL), 03 §4.3 (branch profile GET 120/min per IP), NFR-01 (other APIs p95 ≤ 300 ms).

## 1. Slices

1. **Slice 1 (this design):** the `provider` read tables and `GET /v1/branches/{branchId}` and
   `GET /v1/businesses/{businessId}`, with hours, special hours, open now and the next change, live status with its
   expiry, and the public location rules. Seeded rows and tests only: nothing in the product writes the tables yet.
2. **Slice 2 (designed after slice 1 merges):** search cards hydrated with their branch details (07 SR-2 step 4,
   DEC-019), and the `openNow` and `liveStatus` filters turned on, with perf runs before and after.

Not in ST-040 (DEC-030 item 3): offers (`offersPreview` is `[]` until ST-060), reviews (`ratingSummary` empty until
ST-070), media (`media` is `[]` until the media story), phones (`contacts` is `[]` for everyone until ST-041),
the private address table and every write (ST-050, ST-051, ST-053).

## 2. Schema: migration `0032_provider_registry.sql`

Copied from 03 §3.2 as written, with `[std]` and the `touch_row` triggers (DB-00.14): `provider.businesses`,
`business_categories`, `branches`, `service_areas`, `branch_contacts`, `branch_hours`, `branch_special_hours`,
`branch_live_status`, `live_status_history` (append-only: `forbid_mutation`). Not now: `branch_private_addresses`
(ST-051, with its restricted grants and encryption; `branches.private_address_id` stays a plain uuid column as 03
has it), `claims` and the rest of §3.2 (ST-050, ST-052).

- **`provider.v_public_branches`** (03 §3.15), the cross-module contract for branches: branch id, business id,
  names (en, kn), the business slug, `location_type`, `public_point` and `public_address_text` (null for
  `SERVICE_AREA_ONLY`), `locality_id`, the generalized coverage, public contacts, verification, operational and
  management status, `data_stale_since`, `published_at` and the branch's and business's `updated_at`. No private
  address column. It holds **public branches only** (section 3), so the visibility rule and the location rule live
  in SQL once; the profile reads its branch row through it, and slice 2's search hydration reads it too
  (ARC-02.3). Locality names come from Taxonomy's contract, not a join. A test asserts its column list.
- `day_of_week` is ISO (1 = Monday). A day open all day (01 §4.6 `OPEN_24H`) is one row `00:00`-`24:00`: Postgres
  `time` holds `24:00:00`, and `opens_at <> closes_at` holds. Npgsql 10 reads `time` as `TimeOnly`, which can't
  hold `24:00`, so the store reads `opens_at::interval` into `TimeSpan`; `24:00` is the end of the day.
  `CLOSED` is a day with no row. A branch with no `OPENING` and no `SERVICE` rows has "hours not provided".
- An integration test runs the migration on the PostGIS container and checks the tables against 03 §3.2 (columns,
  checks, indexes) as earlier schema stories did.

## 3. Who sees what

- **A branch is public** when the branch is `PUBLISHED`, its business is `PUBLISHED`, neither is archived, and the
  business is not `SUSPENDED`. Anything else is `404 not_found`, the same answer as an id that doesn't exist (no
  existence oracle). A `PERMANENTLY_CLOSED` or `TEMPORARILY_CLOSED` business stays visible with its status (D036).
- **A business is public** when it is `PUBLISHED`, not archived, not `SUSPENDED`; its `branches` list only its
  public branches.
- **Location (LOC-05):** `publicLocation {lat, lon, addressText}` only for `STOREFRONT` and `HYBRID`. A
  `SERVICE_AREA_ONLY` branch never carries a point, an address or a distance: `serviceArea { summary,
  localityNames[], approxRadiusKm? }` from `service_areas.locality_ids` (names from Taxonomy's contract) and
  `radius_m` rounded to whole km; never `coverage` or `center_generalized`. `HYBRID` has both.
- **Contacts (API-21.0, ADR-12):** until ST-041 every answer is the guest variant: `contacts: []`,
  `contactAccess: "SIGN_IN_REQUIRED"`, `directionsAvailable: false`. ST-041 adds the signed-in variant.
- **The DTO is an allowlist** of named record fields (ARC-02.5); a contract test lists its JSON field names and
  fails on any other.

## 4. Hours, open now and the next change (01 §4.6, PROV-05)

`hours { regular[], special[], openNow, nextChange }`, computed in Asia/Kolkata (no daylight saving) by a pure
`OpeningHours` class given the rows and the time, unit-tested apart from the database.

- `regular`: every row (`scheduleKind`, `dayOfWeek`, `opensAt`, `closesAt`), ordered by kind, day, opening.
- `special`: rows whose `date_to` is today or later, up to 1 year ahead (01 §4.6), ordered by `date_from`.
- **A date's effective intervals:** its special-hours row if one covers it (`CLOSED`: none; `SPECIAL_HOURS`: its
  interval; `EMERGENCY_ONLY`: none, as the emergency schedule counts only for an "Emergency" filter, which isn't
  built), else its weekly `OPENING` intervals; a branch with no `OPENING` rows uses its `SERVICE` rows (a
  service-area provider may give only those).
- **Open now**, in 01 §4.6's priority:
  1. business `TEMPORARILY_CLOSED` or `PERMANENTLY_CLOSED`: closed;
  2. no hours rows at all: `openNow: null` ("Hours not provided", excluded from Open now);
  3. otherwise open when the time falls in today's effective intervals, or in the part after midnight of
     yesterday's effective intervals that cross it (`closes_at < opens_at`). Yesterday's holiday closes its
     weekly overnight tail too (architect review).
- **Next change:** `{ at, isOpenAfter }`, the next moment open now flips, found by walking forward day by day for
  at most 366 days (a long holiday); `null` when nothing changes in that time or hours are unknown.
- `EMERGENCY` rows are listed in `regular` and never change `openNow`.

## 5. Live status (01 §4.7, PROV-06, INV-06, D037)

`liveStatus { status, isCurrent, setAt, expiresAt }` from `branch_live_status`:
- `isCurrent = expiresAt > now` (server time). An expired status is still returned, `isCurrent: false`, so the
  client can say "Status not recently confirmed (last: Available, 3 h ago)" (AC-PROV-06); it is never current.
- Absent when there is no row (never set, or cleared) and always absent for an `UNMANAGED` or `NEVER_MANAGED`
  business (D037).
- `note` is not public (03 lists it only in the table, not in `PublicBranchDto`).
- Absent while the business is `TEMPORARILY_CLOSED` or `PERMANENTLY_CLOSED`: closed comes first (01 §4.6), so
  "Available" never stands beside "Temporarily closed" (architect review of the code).

## 6. The rest of `PublicBranchDto`

| Field | Source in slice 1 |
|---|---|
| `id`, `businessId`, `slug`, `name`, `nameKn`, `businessName`, `businessNameKn`, `description` | branch and business rows; `slug` is the business slug (03 has none on branches; the web URL is `/b/[slug]-[branchId]`) |
| `categories[]` | `business_categories` ids with names (en, kn) from Taxonomy's contract; primary first; a category no longer visible is left out |
| `locationType`, `publicLocation?`, `serviceArea?` | section 3 |
| `isVerifiedProvider`, `verifiedAt` | business `verification_status = VERIFIED` |
| `managementStatus`, `operationalStatus` | business |
| `staleDataNotice?` | `{ since }` from `branches.data_stale_since` when the business is `UNMANAGED` (D037) |
| `ratingSummary` | `{ avg: null, count: 0, histogram: [0,0,0,0,0] }` until ST-070 |
| `thirdPartyRating?`, `media`, `offersPreview` | absent, `[]`, `[]` |
| `lastUpdatedAt` | the latest of the business's and the branch's `updated_at`, its hours' and special hours' `updated_at`, and its live status's `set_at` (that table has no `updated_at`) |

`GET /v1/businesses/{businessId}`: `{ id, name, nameKn, categories[], branches: [{ id, name, locationType,
localityName?, openNow }], isVerifiedProvider }`, at most 50 branches (PROV-04.2), ordered by name. `businessNameKn`
and the business's `nameKn` are additions to 03's DTOs, so a Kannada page has a business name (architect review;
listed for the 03 update in ST-086).

## 7. Reading, caching and limits

- One round trip per answer: a Dapper multi-statement batch (branch + business through the view, categories,
  hours, special hours, live status, service areas), each by primary key or an `ix_*` index; no N+1. The business
  endpoint reads its listed branches' hours in the same batch (`branch_id IN (the same 50 branches)`).
- **No server cache in slice 1.** Open now and live status change with time; a guest-variant cache keyed by branch
  and minute is slice 2's question, measured with search (07 SR-6). Responses send `Cache-Control: no-store` until
  then, so a CDN never holds a phone once ST-041 adds them.
- **Rate limit:** the global guest limiter in `Program.cs` already covers both endpoints (60 a minute per IP,
  burst 20), stricter than 03 §4.3's 120 for profiles. No second policy: it would never be reached. Limits per
  endpoint group come with ADR-08's Valkey limiter.
- `branchId` and `businessId` must be uuids, else `404` (not `400`: an id is an opaque path segment).
- `lang=kn` gives locality names (`serviceArea`, `localityName`) in Kannada, falling back to English. Category and
  branch names carry both languages. `serviceArea.summary` is the first three locality names joined by ", ", then
  "…": no copy words, so the client adds "Covers".

## 8. Tests

- Unit (`OpeningHours`): every rule of section 4 (holiday overrides weekly hours, AC-PROV-05; overnight; a
  holiday yesterday closing yesterday's overnight tail; 24 hours; special hours; temporarily closed; unknown
  hours; `SERVICE` fallback; next change across a week, a holiday, none).
- Unit (live status): current, expired 10 minutes ago (AC-PROV-06), unmanaged suppressed.
- Integration, privacy scanner (security S-1): walks both answers' JSON and fails on `lat`, `lon`, `addressText`,
  `distance`, `distanceKm`, `pincode` or `coverage` in a `SERVICE_AREA_ONLY` branch's answer, and on any phone- or
  email-shaped value in any answer; the seed has public and non-public contacts and a pincode.
- Integration: the migration; `v_public_branches`' column list (security S-2: public contacts only; no `pincode`,
  `private_address_id`, `created_by`, `legal_name`, `suspension_reason`); `00:00`-`24:00` stored and read;
  each visibility rule's `404`; a `SERVICE_AREA_ONLY` branch's JSON
  holds no `lat`, `lon`, `addressText`, `distance` (LOC-05.1); the field allowlist; contacts empty with
  `SIGN_IN_REQUIRED`; `Cache-Control: no-store`; the business endpoint's branch list.
- Architecture: Provider references only Taxonomy's contracts.
- Coverage 100 % (backend gate), every AC cited.

## 9. Questions for the reviews

1. Is `slug` from the business right for the branch DTO, or should `branches` get its own slug column (an
   addition to 03's DDL)?
2. `SERVICE` hours as the fallback for open now when a branch has no `OPENING` rows: agree?
3. `Cache-Control: no-store` now, the cache with slice 2: agree?
4. Security: anything else public in these rows that must stay out (`set_by`, `note`, `legal_name`,
   `created_by`, `suspension_reason`, `website_url`)? The design leaves all six out; `website_url` is not in
   API-21.1 either.

## 10. Architect review (design, 2026-12-12)

**Verdict: APPROVE WITH CHANGES.** The slices, the schema copied from 03 §3.2, the visibility rules, LOC-05 and the
allowlist are right. Reading Taxonomy's names through `ISearchVocabularySource` respects ARC-02.1 (Search reads it
the same way). Resources: the slice is read-only (pooled connections opened and disposed per request, no lock, no
transaction, no cache, no background work); the only shared state is Taxonomy's immutable snapshot.

Findings:
- **[MAJOR] The public view is missing.** 03 §3.15 makes `provider.v_public_branches` the cross-module contract for
  branches, an allowlist with "SERVICE_AREA_ONLY → point null" and a privacy test on its column list. Slice 2's
  search hydration must read it (ARC-02.3), so slice 1 creates it in `0032`, and the profile reads its branch row
  through it, so the location rule lives in one place, in SQL. → Add the view (03 §3.15's columns; `locality name`
  stays out of SQL, as the name comes from Taxonomy's contract; `public contacts` are in it, and ST-041 decides who
  gets them), read the branch through it, and add the column-list test. (03 §3.15, ARC-02.3, ARC-02.5, LOC-05)
- **[MINOR] The rate limits would stack.** `Program.cs` already puts every request under the global guest limiter
  (60 a minute per IP, burst 20). A named 120-a-minute policy beside it changes nothing: the global one refuses
  first. → No new policy in slice 1. Record that profiles get the global limit, stricter than 03 §4.3's 120, until
  the Valkey limiter of ADR-08 partitions limits by endpoint group. (03 §4.3, CS-16)
- **[MINOR] Overnight intervals across an override need one rule.** Section 4 mixes "today's special row" with
  "yesterday's weekly intervals that cross midnight". Yesterday may itself have been overridden (closed for a
  holiday): its weekly tail must not open today's early hours. → Compute each date's effective intervals first
  (its special row, else its weekly rows), then "open now" is today's effective intervals plus yesterday's
  effective intervals that cross midnight. Test: a holiday yesterday, a weekly 18:00-02:00 interval, 01:00 today
  is closed. (01 §4.6, AC-PROV-05)
- **[MINOR] `24:00` doesn't fit `TimeOnly`.** Npgsql can't read a `time` of `24:00:00` into `TimeOnly`. → Read
  `time` columns as `TimeSpan`, and add an integration test that stores and reads `00:00`-`24:00`.
- **[MINOR] `branch_live_status` has no `updated_at`.** → `lastUpdatedAt` takes its `set_at`. (03 §3.2)

Answers to section 9:
1. The business slug is right: the web's URL carries the branch id beside it, so the page is never ambiguous. No
   change to 03's DDL.
2. Agree: `SERVICE` hours decide open now when a branch has no `OPENING` rows.
3. Agree: `Cache-Control: no-store` now; the cache is slice 2's measured question.
4. For security-privacy; the six fields are rightly out.

Follow-ups (non-blocking):
- ST-053: a write to hours, special hours or live status touches the branch's `updated_at`, so `lastUpdatedAt`
  also moves when a row is deleted.
- ST-042: the web's server-side profile pages call the API from the web server's address. Before they go live, the
  limiter must see the visitor's address (a trusted forwarded header), or one server shares 60 requests a minute.
- `ISearchVocabularySource` now serves Provider too. Rename it to a neutral name when a third module needs it.
