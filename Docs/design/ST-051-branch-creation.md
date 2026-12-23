# ST-051 Branch creation: shop location without a map, service areas, privacy: design

Story: ST-051 (PROV-04, ADR-13.1, ADR-13.3, LOC-05, D008, INV-03). Requirements: 01 §4.4 and J06; 03 §2
(`provider.branches`, `branch_private_addresses`, `service_areas`, `branch_contacts`), DB-02.1–02.3, §4.5 (the
permission model), API-40.6–40.9, API-40.6a, API-40.13, API-40.14, EVT-09; 06 ADR-06, ADR-13.1 steps 1–4; 07 SD-2,
SD-3, SQ-8; DEC-018, DEC-024, DEC-041, DEC-046. Status: DRAFT, with the owner's answers (DEC-046); for the
architect, security and UX reviews (§10) before any code.

Out of scope, with the story that owns it: hours, special hours and live status writes (API-40.10–40.12, ST-053);
the provider dashboard screens (ST-053) and Android provider mode (ST-054); offers and their documents (ST-060, which
also pages a branch's offers when a branch changes, below); the branch-phone OTP (`BRANCH_PHONE_VERIFY`, ST-053 with
the contacts screen); the least-privilege `provider_private` database role (launch item D6, ST-084); running Photon
(ST-084, DEC-046); a screen that draws a polygon (none, DEC-046).

## 1. What exists

- Migration 0032 has `provider.branches`, `service_areas`, `branch_contacts` and `v_public_branches` as 03 §2 has
  them, written only by seeds and tests. `branch_private_addresses` doesn't exist; `private_address_id` is a bare
  column. Nothing records how a point was found.
- `taxonomy.localities` (centroid, boundary where mapped) and `taxonomy.service_regions` (`BLR`).
- `IGeocoder` exists with only `FakeGeocoder`; no Photon adapter.
- `FieldEncryption` (AES-GCM, `key_version`) encrypts the GSTIN (ST-050); reuse it.
- `identity.role_assignments` holds OWNER, BRANCH_MANAGER and CATALOG_EDITOR rows with their business and branch;
  nothing evaluates the 03 §4.5 permissions yet (`ProviderScope`).
- The search indexer takes a source per document kind (`ISearchDocumentSource`, DEC-018); no branch source yet.

## 2. Slices

| Slice | What | APIs |
|---|---|---|
| 1 | Permissions (`ProviderScope`), schema (migration), create, read and patch a branch with its location: GPS or geocoded address, the private address encrypted, location checks and the change limit | API-40.6, API-40.7 |
| 2 | Geocode an address: the Photon adapter behind `IGeocoder`, matched to our localities | API-40.6a |
| 3 | Service areas from localities or a radius, generalised and clipped to Bengaluru; contacts | API-40.8, API-40.9 |
| 4 | Publish, unpublish, archive; `BranchUpdated`; the branch search document source; the web refresh hook | API-40.13, API-40.14, EVT-09 |
| 5 | Flagged locations: the staff list and its clear and reject actions, API and admin console (DEC-046) | new, §8a |

Each slice is its own PR, to 100 % coverage, with its own reviews. Nothing reaches search before slice 4, so slices
1–3 change no public answer. Until slice 5, a flagged branch keeps its old public point (or can't be published).

## 3. Who may do what (03 §4.5)

`ProviderScope.HasAsync(userId, permission, businessId, branchId?)` reads the caller's ACTIVE `role_assignments`:
OWNER holds every permission on its business; BRANCH_MANAGER holds `branch.*` on its branch only. A business's draft
creator (`created_by`, while the business has no OWNER) may create and edit branches on that draft (API-40.6 "draft
creator"): those branches can't be published until the business is VERIFIED. Anyone else gets `404 not_found`,
never 403 (cross-tenant, API-04.2). Staff read through the admin console only (not here).

| Action | Permission |
|---|---|
| Create a branch | `business.profile.edit` on the business, or draft creator |
| Read, patch; service areas; contacts | `branch.profile.edit` on the branch (OWNER through the business) |
| Publish, unpublish, archive | `business.profile.edit` |

A pending claimant never edits a public listing (INV-04): a claim gives no permission until it is APPROVED and the
OWNER row exists.

## 4. Schema (one migration)

- `provider.branch_private_addresses` as 03 §2: `address_ciphertext` (AES-GCM JSON `{line1, line2, landmark,
  pincode}`), `point_ciphertext`, `key_version`, bound to the row by associated data (branch id) as the GSTIN is.
- `provider.branches` adds `location_source` (`OWNER_GPS`, `GEOCODED_ADDRESS`), `location_accuracy_m`,
  `location_confirmed_at`, `location_review_reason` (`GPS_FAR_FROM_ADDRESS`, `CHANGE_LIMIT`; null when none),
  `pending_public_point`, and a foreign key on `private_address_id`. Listed for the 03 §2 update in ST-086.
- `provider.branch_location_changes` (append-only: branch, old and new source, distance moved, actor, at) counts the
  last 30 days' changes (01 §4.4 "max 3 location changes per branch per 30 days without review").
- `v_public_branches` is unchanged: it never joins the private table (DB-02.1).

## 5. Location (slice 1, 01 §4.4, ADR-13.1)

- **STOREFRONT and HYBRID** need `publicLocation {lat, lon, addressText}` plus `localityId` and `pincode`, and a
  `locationSource`: `OWNER_GPS` with `accuracyM` (worse than 100 m → `422 location_accuracy_too_low`, the client
  retries) or `GEOCODED_ADDRESS` (the point slice 2's endpoint returned). (0, 0) and a point outside the `BLR`
  boundary → `422 coverage_outside_service_region`. A `GEOCODED_ADDRESS` branch shows distances as "~" and gets the
  "Confirm your shop location" task: a later `OWNER_GPS` point sets `location_confirmed_at`.
- **SERVICE_AREA_ONLY** refuses `publicLocation` (`400 public_location_not_allowed`) and needs `privateAddress`
  (`line1`, `line2?`, `landmark?`, `pincode`, `lat?`, `lon?`): encrypted, never in a public view, event, log or search
  document. Its `localityId` (the area shown publicly) is the locality whose boundary holds the private point, or the
  one the owner picks.
- **GPS against the address:** when a GPS point is more than `Provider:Location:ReviewDistanceMetres` (300) from the
  geocoded address, the branch is saved with `location_review_reason = GPS_FAR_FROM_ADDRESS` (§8a).
- **Change limit:** a 4th location change in 30 days is saved with `CHANGE_LIMIT`. Limits in config
  (`Provider:Location:*`).
- **While flagged:** the new point waits in `pending_public_point`; a PUBLISHED branch keeps showing its old point
  until staff clear the flag (§8a), and a DRAFT branch can't be published.
- **Branches per business:** `Provider:MaxBranchesPerBusiness` (50, OD-12) → `422 branch_limit_reached`, counted under
  the business row's lock (`FOR NO KEY UPDATE`) so two creates can't pass together.
- Patch takes `If-Match` (`412 version_conflict`); create takes an `Idempotency-Key`.

## 6. Geocoding (slice 2, API-40.6a)

`POST /v1/provider/geo/geocode-address {line1, landmark?, localityId, pincode}` → `{point, confidence, source}`.
`PhotonGeocoder` calls our self-hosted Photon (`Adapters:Geocoder:Photon:BaseUrl`) with a timeout, retry and circuit
breaker and the `external_calls_total` metric (ARC-06), restricted to the `BLR` bounding box; a result outside the
chosen locality's boundary gets low confidence, and with no result the locality's centroid comes back with
confidence 0 (the client asks for GPS). 20 calls per user per day. Locally and in CI the fake answers; Photon (its
image and the India extract) runs from ST-084's deployment (DEC-046).

## 7. Service areas and contacts (slice 3)

- `PUT …/service-areas {areas: [{kind: LOCALITIES, localityIds} | {kind: RADIUS, radiusKm}]}` replaces the set in one
  transaction. LOCALITIES: 1–30 localities, each with a mapped boundary (`422 locality_boundary_missing`, 07 SQ-8);
  coverage is the union of their boundaries. RADIUS: 1–25 km (01 §4.4; 03 allows 0.5 km, the stricter rule wins);
  the centre is never the client's: a HYBRID branch's public point, or for SERVICE_AREA_ONLY the centroid of the
  locality holding the private point, else a 1 km grid cell (DB-02.2), and at least 2 km there.
- Coverage is clipped to the `BLR` boundary (outside parts trimmed, `trimmed: true` in the answer); fully outside →
  `422 coverage_outside_service_region`. Clipping bounds the location cells the indexer writes (DEC-024): Bengaluru
  holds about 100 geohash5 cells.
- POLYGON (DEC-046): a GeoJSON Polygon or MultiPolygon, ≤ 500 vertices, valid (`ST_IsValid`, else `400`), clipped
  and generalised like the others. No screen draws one; it serves imports and support. To keep a tight polygon from
  outlining a home (LOC-05.1), a SERVICE_AREA_ONLY polygon must cover at least `Provider:ServiceArea:MinAreaKm2`
  (3 km², about a 1 km circle) after generalisation, else `422 service_area_too_small`.
- `PUT …/contacts {contacts: [{kind, value, isPrimary}]}`: 1–3 public phones, one primary, a WhatsApp flag; the
  table's checks already hold the formats.

## 8. Publish, events and search (slice 4)

- Publish (`Idempotency-Key`): business VERIFIED, ≥ 1 public phone, location complete (point or coverage by type),
  not under location review; else `422 invalid_state_transition` with `errors[]`. Hours missing is a warning.
  Unpublish and archive take a reason; archive keeps history (PROV-04.3).
- Every write that changes what a branch shows publishes `BranchUpdated {branchId, businessId, changedFields,
  status, sourceVersion}` in the same transaction (ARC-04); private address changes publish nothing public
  (`changedFields` never names it).
- `BranchDocumentSource` (Search) reads `v_public_branches` in the indexing transaction: the branch document only.
  ST-060's offer source also listens to `BranchUpdated` and pages its offers as batched jobs, since only it knows how
  many there are (DEC-018, the ST-030 cap of 200 a delivery).
- Coverage reaches the document simplified by `Search:Coverage:SimplifyMetres` (500, LOC-05.1).
- The web's profile page refreshes on `BranchUpdated` (DEC-041, DEC-046): a worker consumer calls the web's
  revalidate route (`POST /api/revalidate` with the branch id, a shared secret from config, a timeout and retry
  through an adapter, ARC-06). A failed call leaves the 300 s cache to catch up.

## 8a. Flagged locations (slice 5, DEC-046)

- `GET /v1/admin/branch-locations?cursor=` (MODERATOR or PLATFORM_ADMIN with the staff factor, as the verification
  queue): branches with a `location_review_reason`, oldest first: the business, branch, reason, the old and the
  pending point (public points only; a SERVICE_AREA_ONLY branch has none) and the distance between them, the recent
  changes.
- `POST /v1/admin/branch-locations/{branchId}/decision {decision: CLEAR|REJECT, note}` with `If-Match`: CLEAR moves
  the pending point to `public_point` and publishes `BranchUpdated`; REJECT drops it and keeps the old one. Both
  write `admin.audit_events` in the transaction (ARC-05). Nobody decides their own business's flag (as OPS-01.3).
- Admin console: a "Shop locations to check" page beside the verification queue, English only as the console.

## 9. Concurrency and privacy

- Create counts branches under the business lock; patch, service areas, contacts and publish lock the branch row
  (`FOR NO KEY UPDATE`) and check `version`. Race tests for two creates at the limit and a patch against a publish.
- The private address is decrypted only for OWNER and BRANCH_MANAGER of that branch (API-40.7); logs carry no
  address, point or coordinates beyond 3 dp of public points (ARC-09.1).
- LOC-05.3: the privacy scanner test grows to cover the new provider DTOs' public counterparts, events and the search
  document of a SERVICE_AREA_ONLY branch.

## 10. Questions for the owner and the reviews

Owner's answers (DEC-046, 2026-12-16): Photon adapter now, Photon running from ST-084; GeoJSON polygons accepted;
the flagged-location list in this story (slice 5); the revalidate hook in slice 4. Slices as §2.

1. **Architect:** the permission check's shape and where it lives (Provider, reading `identity` through a
   contract), the business lock for the branch limit, and the branch source.
2. **Security:** the private address's encryption and who sees it, the radius centre, the generalisation tolerance,
   the polygon's minimum area, and the GPS-far and change-limit rules against hijacking a location.
3. **UX:** error copy for the new codes (`location_accuracy_too_low`, `branch_limit_reached`,
   `locality_boundary_missing`, `public_location_not_allowed`, `service_area_too_small`) in EN and a KN draft
   (DEC-031), and the "Shop locations to check" page.

## 11. Architect review (design, 2026-12-16)

**Verdict: APPROVE WITH CHANGES.**

**Summary.** The design keeps to the stack and ADR-13: no map, the geocoder behind `IGeocoder`, Photon self-hosted
(ADR-06), outbox events, and search reading the `v_public_branches` view (ARC-02.3). The five slices answer §10 q1:
each can ship on its own, and nothing is public before slice 4. What I traced: two row locks (the business, the
branch) and their order across create, publish and the staff decision; one transaction per write with the outbox
and audit inside it; two external calls (Photon in an API request, the web revalidate from the worker), neither
inside a transaction; one per-user daily counter, shared across replicas; the polygon's vertex and cell bounds. The
changes below are about lock order, where the permission check reads `identity`, and keeping the external calls out
of transactions.

**Findings (most severe first)**

- **[MAJOR] §5, §8, §8a: one lock order (CS-45).** Create locks the business, then inserts; publish reads the
  business's verification and locks the branch; a ST-052 decision locks the business. Publish must lock the business
  (`FOR KEY SHARE`, enough to stop a concurrent verification change; corrected in §13 to `FOR SHARE`) **before**
  the branch, the same order as create and the staff decision, and read `verification_status` under that lock, not
  before it. Write the order (business, then branch) in the design and in a comment on the lock helper. Race test:
  publish against a revocation of the business's verification.
- **[MAJOR] §3: `ProviderScope` reads `identity.role_assignments` (ARC-02.1, ARC-02.3).** Provider may not read
  Identity's tables. Add `IProviderRoles.RolesOnAsync(userId, businessId, ct)` to `Identity.Contracts` (as
  `IStaffQueries`), returning the ACTIVE roles with their branch; `ProviderScope` maps roles to the 03 §4.5
  permissions. When it runs inside a write's transaction it takes the connection and transaction (as
  `CaseParticipants` does), so a role revoked mid-write is seen consistently.
- **[MAJOR] §8: the revalidate consumer makes an HTTP call (CS-45, ARC-06).** `EventDeliveryJob` runs a consumer
  inside the transaction that records its inbox row, so a slow web holds that transaction. Record the branch ids to
  refresh in the transaction (a `web_revalidations` row, or a job), and make the call from a job outside any
  transaction, with the adapter's timeout and circuit breaker. A web that is down must not retry for ever: after the
  adapter's retries the job gives up, and the 300 s cache catches up (lesson: what a retrying loop does while what it
  depends on is down).
- **[MINOR] §7: generalise in metres.** `ST_SimplifyPreserveTopology` on 4326 degrees isn't 500 m. Simplify in a
  metric projection (UTM 43N, EPSG:32643, covers Bengaluru) and transform back; name the SRID in config with the
  tolerance. The same projection for the polygon's minimum area.
- **[MINOR] §5: what counts toward 50 branches.** Count branches that aren't ARCHIVED (an archived branch keeps its
  history, PROV-04.3, and shouldn't block a new one); say so, and test an archived branch not counting.
- **[MINOR] §6: the 20-a-day limit.** Count in the database (as `DuplicateCheckLimiter`) so two API replicas share it
  (CS-46); an in-process counter would allow 20 per replica.
- **[MINOR] §8a: the staff list's query.** Add a partial index on `provider.branches (updated_at, id) WHERE
  location_review_reason IS NOT NULL` for the cursor, so the list doesn't scan every branch.
- **[MINOR] §4: `branch_location_changes` and account deletion.** The change limit is computed from these rows
  (lesson: find what deletes them). Nothing should delete them inside 30 days; on account deletion keep the rows and
  null `actor_user_id` (as other history tables). Say so in the design and the ST-050 deletion handler.

**Follow-ups (non-blocking)**

- Register `PhotonGeocoder` in the API host only and the revalidate job and its adapter in the worker only; a test
  builds each host (lesson: trace a new entry point to the host's registrations).
- `BranchUpdated.sourceVersion` is the branch's `version`; the branch source can ignore an event older than the
  document's.
- Slice 2: the fake geocoder should answer from `taxonomy.localities` centroids so local runs behave like Photon's
  "no result" path.
- `locality_boundary_missing`, `location_accuracy_too_low`, `branch_limit_reached`, `service_area_too_small` and the
  new columns go into the 03 list for ST-086.

## 12. UX and localization review (design, 2026-12-16)

**Verdict: APPROVE WITH CHANGES.** ST-051 builds the APIs and the staff page; the provider screens that show this
copy are ST-053 (web) and ST-054 (Android). The keys below are defined now so the API's codes map to them, and those
stories take them as they are. Kannada is drafted (DEC-031) for a fluent reader before launch.

**Findings**

- **[MAJOR] "~" distances reach customers (01 §4.4, trust).** A `GEOCODED_ADDRESS` point is less certain than a GPS
  one, and 01 §4.4 asks customers to see "~". That is a public field, not a provider screen: add
  `isLocationApproximate` to `v_public_branches`, the search document's card and the profile answer in slice 4, and
  show "~2.4 km" on web and Android result cards and profiles (`results.kmApprox`). Without it the distance claims a
  precision it lacks. The flag is true until the owner confirms by GPS; it says nothing private.
- **[MINOR] One message per code, tied to its field.** Each 422 maps to the field it is about (location, service
  area, the business), read out by screen readers with the field (`aria-describedby` / Semantics), never only as a
  toast.
- **[MINOR] A flagged location must say why nothing changed.** After `MOVED_FAR`, `GPS_FAR_FROM_ADDRESS`,
  `GPS_UNCHECKED` or `CHANGE_LIMIT`, the provider sees that the new location is being checked and the old one still
  shows, not a silent success (`provider.branch.locationPending`).
- **[MINOR] The trimmed notice names what was kept,** not only that something was cut.

**Copy (EN, with KN drafts)**

| Key | English | Kannada (draft) |
|---|---|---|
| `provider.branch.error.locationAccuracyTooLow` | Your phone couldn't find the shop precisely. Step outside or near a window and try again. | ನಿಮ್ಮ ಫೋನ್‌ಗೆ ಅಂಗಡಿಯ ಸ್ಥಳ ಸರಿಯಾಗಿ ಸಿಗಲಿಲ್ಲ. ಹೊರಗೆ ಅಥವಾ ಕಿಟಕಿಯ ಬಳಿ ಬಂದು ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| `provider.branch.error.branchLimitReached` | A business can have up to {max} branches. Archive one you no longer use to add another. | ಒಂದು ವ್ಯವಹಾರಕ್ಕೆ ಗರಿಷ್ಠ {max} ಶಾಖೆಗಳು. ಬಳಸದ ಶಾಖೆಯನ್ನು ಆರ್ಕೈವ್ ಮಾಡಿ, ನಂತರ ಹೊಸದನ್ನು ಸೇರಿಸಿ. |
| `provider.branch.error.localityBoundaryMissing` | We can't use {locality} as a service area yet. Choose a nearby area, or set a distance instead. | {locality} ಅನ್ನು ಸೇವಾ ಪ್ರದೇಶವಾಗಿ ಇನ್ನೂ ಬಳಸಲು ಆಗುವುದಿಲ್ಲ. ಹತ್ತಿರದ ಪ್ರದೇಶ ಆಯ್ಕೆಮಾಡಿ, ಅಥವಾ ದೂರವನ್ನು ಹೊಂದಿಸಿ. |
| `provider.branch.error.publicLocationNotAllowed` | Service-only businesses don't show a shop address. Your address stays private. | ಸೇವೆ ಮಾತ್ರ ನೀಡುವ ವ್ಯವಹಾರಗಳು ಅಂಗಡಿ ವಿಳಾಸ ತೋರಿಸುವುದಿಲ್ಲ. ನಿಮ್ಮ ವಿಳಾಸ ಖಾಸಗಿಯಾಗಿಯೇ ಇರುತ್ತದೆ. |
| `provider.branch.error.serviceAreaTooSmall` | This area is too small to keep your address private. Add nearby areas or a larger distance. | ನಿಮ್ಮ ವಿಳಾಸ ಖಾಸಗಿಯಾಗಿರಲು ಈ ಪ್ರದೇಶ ತುಂಬಾ ಚಿಕ್ಕದು. ಹತ್ತಿರದ ಪ್ರದೇಶಗಳನ್ನು ಸೇರಿಸಿ ಅಥವಾ ದೂರ ಹೆಚ್ಚಿಸಿ. |
| `provider.branch.error.coverageOutsideServiceRegion` | itsNearby covers Bengaluru for now. Choose a location or area inside Bengaluru. | ಸದ್ಯಕ್ಕೆ itsNearby ಬೆಂಗಳೂರಿನಲ್ಲಿ ಮಾತ್ರ. ಬೆಂಗಳೂರಿನ ಒಳಗಿನ ಸ್ಥಳ ಅಥವಾ ಪ್ರದೇಶ ಆಯ್ಕೆಮಾಡಿ. |
| `provider.branch.error.geocoderUnavailable` | We can't look up addresses right now. If you're at the shop, use your location instead. | ಈಗ ವಿಳಾಸ ಹುಡುಕಲು ಆಗುತ್ತಿಲ್ಲ. ನೀವು ಅಂಗಡಿಯಲ್ಲಿದ್ದರೆ, ನಿಮ್ಮ ಸ್ಥಳ ಬಳಸಿ. |
| `provider.branch.locationPending` | We're checking your new shop location. Customers see the old one until then. | ನಿಮ್ಮ ಅಂಗಡಿಯ ಹೊಸ ಸ್ಥಳವನ್ನು ಪರಿಶೀಲಿಸುತ್ತಿದ್ದೇವೆ. ಅಲ್ಲಿಯವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಹಳೆಯ ಸ್ಥಳ ಕಾಣುತ್ತದೆ. |
| `provider.branch.task.confirmLocation` | Confirm your shop location: tap once when you're at the shop, so distances are exact. | ನಿಮ್ಮ ಅಂಗಡಿಯ ಸ್ಥಳ ಖಚಿತಪಡಿಸಿ: ಅಂಗಡಿಯಲ್ಲಿದ್ದಾಗ ಒಮ್ಮೆ ಟ್ಯಾಪ್ ಮಾಡಿ, ದೂರ ಸರಿಯಾಗಿ ತೋರುತ್ತದೆ. |
| `provider.branch.coverageTrimmed` | We kept the part inside Bengaluru: {kept}. | ಬೆಂಗಳೂರಿನ ಒಳಗಿನ ಭಾಗವನ್ನು ಉಳಿಸಿದ್ದೇವೆ: {kept}. |
| `results.kmApprox` | ~{km} km | ~{km} ಕಿ.ಮೀ |

`{kept}` is the covered localities' names, or "about {km} km around {locality}" for a radius.

**Admin "Shop locations to check" (English only, as the console; SCR-AD style)**

- Columns: business and branch (links to the business), reason (`Moved over 300 m`, `GPS far from the address`,
  `Address not checked`, `4th change this month`), how far it moved, when, changes in 30 days.
- Each row opens both points as "Open in maps" links (deep links, ADR-13: no map in the console) and the decision:
  "Use the new location" / "Keep the old location", with a required note.
- States: loading, empty ("No shop locations to check"), error with retry, the 412 "This branch changed: reload",
  and the refusal for staff tied to the business, as the verification console's `RefusalNotice`.

## 13. Changes after the reviews (2026-12-16)

Taken into the build; where this section and §3–§9 differ, this section holds.

- **Lock order (architect):** business, then branch, everywhere: create (business `FOR NO KEY UPDATE`), patch and
  publish (business `FOR SHARE`, verification and owner read under it: a claim decision's `UPDATE` waits for it,
  which `FOR KEY SHARE` would not do; architect review of slice 1) and the staff decision. A race test pits publish
  against a verification revocation.
- **Roles through a contract (architect):** `IProviderRoles.RolesOnAsync` in `Identity.Contracts`, run in the write's
  transaction; `ProviderScope` maps roles to permissions and answers 404 for anything else (security S-5).
- **The server geocodes (security S-2):** `GEOCODED_ADDRESS` saves send the address only; the server geocodes before
  the transaction. `OWNER_GPS` saves are compared with the server's geocode (`GPS_FAR_FROM_ADDRESS`), or with the
  locality when the geocoder is down (`GPS_UNCHECKED`); a `GEOCODED_ADDRESS` save with the geocoder down → `503
  dependency_unavailable` (the 03 §4.2 code; no new one). Slice 1 calls the existing `IGeocoder` with "address,
  locality, pincode, Bengaluru"; an address it can't find takes the locality's centre and stays approximate, and
  slice 2 adds Photon behind it.
- **A published point moved far (security S-1):** over 300 m → pending, `MOVED_FAR`, old point stays public.
  Reasons: `MOVED_FAR`, `GPS_FAR_FROM_ADDRESS`, `GPS_UNCHECKED`, `CHANGE_LIMIT`.
- **Private address (security S-3):** AAD = branch id + column; decrypted for OWNER and that branch's BRANCH_MANAGER
  only; dropped from request logs; deleted when the branch is archived.
- **Branch fields refuse contact text (security S-6):** `name`, `nameKn`, `addressText`.
- **Branch limit (architect):** branches not ARCHIVED count toward 50.
- **Counters and history (architect):** the geocode limit counted in the database; `branch_location_changes` is
  append-only (`platform.forbid_mutation`) and keeps `actor_user_id` on account deletion, since deletion anonymises
  the user row and keeps its id (DB-01.4), as `claim_status_history` does; a partial index for the staff list.
- **The private address isn't pointed at (slice 1):** `branch_private_addresses.branch_id` is the link; the 03 §2
  column `branches.private_address_id` stays unused, so archiving can delete the row (S-3) with no FK to clear.
- **Service areas (architect, security S-4):** generalised and measured in UTM 43N (EPSG:32643); a SERVICE_AREA_ONLY
  polygon ≥ 12 km²; a radius request with a centre → 400.
- **Revalidation (architect, security S-8):** the consumer records the branch to refresh; a job outside any
  transaction calls the web through an adapter and gives up after its retries; the secret from the secret store,
  compared in constant time.
- **Approximate distances (UX):** `isLocationApproximate` on `v_public_branches`, the search card and the profile in
  slice 4, shown as "~{km} km" on web and Android.
- **Staff decisions (security S-9):** staff factor, not their own business, audit in the transaction.
- **The location type can't change (slice 1):** a PATCH naming another `locationType` → 400; a shop that starts or
  stops showing its address is a new branch, so a public point never lingers on a service-area branch (LOC-05).

### 13.1 Slice 1 as built (2026-12-16)

- API-40.6 `POST /v1/provider/branches` (Idempotency-Key, 201 with ETag), API-40.7 `GET` and `PATCH` (If-Match: 428
  without, 412 when stale); every answer `Cache-Control: no-store`, since it may carry a private address.
- Migration 0051: the location columns, the pending columns with `ck_branches_pending_has_reason`,
  `branch_private_addresses`, the append-only `branch_location_changes`, `v_public_localities` with names and
  boundary, `v_public_service_regions`.
- A draft branch has nothing public to protect: a point needing a check is stored as the branch's point with its
  reason, and only a PUBLISHED branch keeps its old point while the new one is pending. Publishing comes in slice 4,
  so the pending path is tested on a branch set PUBLISHED in SQL.
- Permission first (architect review of slice 1): create and patch check the caller on a short unlocked read before
  validating or geocoding, so a stranger gets 404 for any body and never reaches the geocoder; the transaction
  checks again on the locked rows. No connection is held while the geocoder answers.
- The geocode limit (01 §4.4, 20 a day) is counted per user and India day in `provider.geocode_request_counts`, one
  upsert per call that also drops the user's earlier days. Over it, an address-only save answers 429
  `rate_limited`; a GPS save is checked against its locality, as when the geocoder is down. It counts geocoder
  calls, not saves: a call that ends in a failed save still counts, as it cost a look-up. Slice 2's geocode endpoint
  counts in the same row. Account deletion (EVT-04) deletes the user's rows; a look-up made between the
  deletion request and the account's closing adds a row that the AccountClosed pass deletes.
- A storefront patch that changes `localityId` or `pincode` sends `publicLocation` too (400 otherwise), so the
  point is checked against its new locality.
- Not yet: deleting the private address on archive (S-3) and archiving itself (slice 4); the geocode endpoint
  (slice 2); the staff list that clears a reason (slice 5).

## 14. Slice 2 plan: the geocode endpoint and Photon (2026-12-16)

Builds §6 with security S-7 and the architect's slice 2 follow-ups.

**Endpoint (API-40.6a).** `POST /v1/provider/geo/geocode-address {line1, landmark?, localityId, pincode}`. It answers
`200 {point: {lat, lon}, confidence, source: "GEOCODED_ADDRESS"}` with `Cache-Control: no-store`. The checks run in
this order, so nothing answers before the permission check (developer lesson from slice 1):
1. **Who may call (S-7, the "branch-location flow"):** the caller holds an ACTIVE OWNER or BRANCH_MANAGER role on
   some business, or created a business that is not archived, not verified and has no owner (§3's creator rule).
   Otherwise `403 forbidden`: no resource id is named, so there is no existence to hide (ID-03.1). A BRANCH_MANAGER
   is in because API-40.7 lets them patch their branch's location; S-7 named only `business.profile.edit`, so the
   security delta on this slice confirms it.
2. **The body:** `line1` is required, at most 120 characters after trimming (`BranchFieldRules.MaximumAddressLineLength`);
   `landmark` is at most 120; both on one line; `pincode` is a Bengaluru pincode; `localityId` names a public
   locality. Anything else is `400 validation_failed`.
3. **The daily limit:** the same `provider.geocode_request_counts` row as branch saves (01 §4.4), so 20 look-ups a
   day cover both. Over it: `429 rate_limited`.
4. **The geocoder:** the text "line1, landmark, locality, pincode, Bengaluru". A geocoder that fails or times out
   gives `503 dependency_unavailable`; the client then offers GPS (UX §12 `geocoderUnavailable`).
5. **Confidence:** with no result, the locality's centroid comes back with confidence 0, and the client asks for
   GPS. A result outside the locality (its boundary, or 300 m from its centroid when it has none, as in the save
   checks) gets confidence at most 0.3 (`ShopLocation:OutsideLocalityConfidence`). A result inside keeps the
   geocoder's confidence.

The answer is a preview only. A save never takes a point from the client for `GEOCODED_ADDRESS` (S-2): the save
geocodes the address itself, so a forged preview changes nothing. The text and the point are not logged
(ARC-09.1).

**Photon (`PhotonGeocoder`, ADR-06, DEC-046).** It is selected by `Adapters:Geocoder:Provider = "Photon"`, with
`Adapters:Geocoder:Photon:BaseUrl`. It calls `GET {BaseUrl}/api?q=…&lang=en&limit=5&bbox=…` through a named
`HttpClient` from `IHttpClientFactory` (CS-41).
- **Bounding box:** `Adapters:Geocoder:Photon:BoundingBox` (default `77.36,12.74,77.88,13.24`, the BLR region's
  extent from migration 0016). Photon is asked for it, and any feature outside it is dropped again on our side, in
  case Photon answers outside it (S-7).
- **Confidence:** Photon gives no score, so it comes from the feature's `type`: house 0.9, street 0.7, anything
  else (locality, district, city) 0.4. The values are in config.
- **Fake:** the fake stays as it is. For an address it finds nothing, so local runs take the centroid path, as the
  architect asked.
- Until ST-084 deploys Photon (DEC-046), every environment uses the fake. Production refuses to start with the fake
  (ARC-06.3), so ST-084 must set the provider.

**Resilience (ARC-06).** There is no resilience library in the solution, and adding one needs the owner's go-ahead,
so `ItsNearby.Adapters` gets a small `ExternalCall` helper:
- **Timeout:** a timeout per attempt (`TimeoutMilliseconds`, default 2000).
- **Retry:** one retry for a transient failure (a timeout, `HttpRequestException`, a 5xx or 429).
- **Circuit breaker:** it opens after 5 failures in a row and stays open for 30 s. Each process has its own
  breaker, and API replicas may briefly disagree, which is acceptable (CS-46). While it is open, calls fail at once.
- **Metric:** `external_calls_total` (`System.Diagnostics.Metrics`, meter `ItsNearby.Adapters`), tagged
  `adapter` and `outcome` (success, failure, timeout, rejected).
- **Later adapters:** the OTP and push senders can use the same helper when they get real vendors, as the
  `OtpDispatch` comment expects.

**Hosts.** The API and the worker share `AddItsNearbyAdapters`, and its production check covers every adapter name
in both. So Photon is registered the same way in both hosts, and only the API resolves `IGeocoder`. The worker never
creates its `HttpClient`. This differs from the architect's follow-up ("API only"): splitting the registration
would make the worker's production check fail on the geocoder, or need a special case.

### 14.1 Slice 2 as built (2026-12-16)

As planned above. Two details:
- The look-up checks the caller with `IProviderRoles.HoldsLocationRoleAsync` (a new contract method, on the
  `ix_role_user_role` index), then reads the caller's open drafts (at most 50, newest first, the bound of the
  creator's own list, API-40.1) and asks Identity in one query whether any has no owner
  (`IProviderRoles.AnyWithoutOwnerAsync`).
- `LocationChecks.IsInLocalityAsync` shares its SQL with the save checks (`InLocality`), so a preview and a save
  judge "in the locality" the same way.

## 15. Slice 3 plan: service areas and contacts (2026-12-16)

API-40.8 and API-40.9 as §7, with §13's changes and the owner's DEC-050 (the 01 §4.5 phone rule built here).
Branch `st-051-slice3-service-areas`, migration 0052.

### 15.1 Both endpoints

- `PUT /v1/provider/branches/{id}/service-areas` and `PUT …/contacts` take `If-Match` (428 without, 412 when
  stale) and answer with the branch's new version as the ETag; `no-store`, as the other branch answers.
- Permission first, as slice 1: `branch.profile.edit` (OWNER, the branch's BRANCH_MANAGER, a draft's creator) on a
  short unlocked read, so anyone else gets 404 for any body; then the body; then, in one transaction, the business
  (`FOR SHARE`) and the branch (`FOR NO KEY UPDATE`), the permission and the version again, and the write. Each PUT
  replaces the whole set and touches the branch row, so its `version` moves once.
- `GET …/branches/{id}` gains `serviceAreas` and `contacts`, so the owner can read back what they set.
- Nothing is public before slice 4: no event yet. A branch already PUBLISHED (only in tests and seeds today) shows
  the new set through the profile at once, as slice 1's patch does.

### 15.2 Service areas (API-40.8)

- Allowed for SERVICE_AREA_ONLY and HYBRID; a STOREFRONT → 400. `areas` holds 1–3 areas, at most one of each kind
  (one RADIUS has one centre; one LOCALITIES list and one (Multi)Polygon say the rest). An area with any field
  besides its own (a centre, a point) → 400, not ignored (security S-4).
- **RADIUS:** `radiusKm` 1–25 for HYBRID, 2–25 for SERVICE_AREA_ONLY (01 §4.4, DB-02.2). The centre is never the
  client's: a HYBRID branch's public point (the shop is public), a SERVICE_AREA_ONLY branch's locality centroid (the
  area it is shown in; slice 1 always sets one). `center_generalized` holds it. When a later patch moves the anchor
  (a hybrid's public point, a service provider's locality), the same transaction moves the radius area with it.
- **LOCALITIES:** 1–30 distinct ids; an unknown id → 400; a locality with no mapped boundary → 422
  `locality_boundary_missing`, naming it (07 SQ-8). No locality has a boundary yet (DEC-014), so until they are
  imported this kind is refused in practice, and the error says to use a distance.
- **POLYGON:** GeoJSON `Polygon` or `MultiPolygon` (DEC-046): positions `[lon, lat]` in range, rings closed and of
  at least 4 positions, ≤ 500 positions in all; checked shape first in C#, then `ST_IsValid` (else 400).
  Simplified at 500 m in UTM 43N (EPSG:32643) and transformed back (architect §11).
- **Clipping (DB-02.3):** every kind is clipped to the `BLR` boundary; nothing left → 422
  `coverage_outside_service_region`; something cut → `trimmed: true`.
- **Too small (S-4):** a SERVICE_AREA_ONLY polygon under 12 km² after simplifying and clipping, measured in UTM 43N
  → 422 `service_area_too_small` (simplifying keeps a polygon's topology, so it never empties one).
- **Answer:** `{areas: [{kind, radiusKm?, localityIds?, aroundLocalityId?}], generalizedSummary: {trimmed,
  areaKm2}}`, never a centre or a geometry (no map, ADR-13; LOC-05). `aroundLocalityId` lets the client say "about
  {km} km around {locality}" (UX §12).
- Values in config (`ServiceAreas:*`): the radius bounds, 30 localities, 500 positions, 500 m, 12 km², the SRID.

### 15.3 Contacts (API-40.9, 01 §4.4, §4.5)

- `{contacts: [{kind, value, isPrimary}]}`: 1–3 `PHONE` (one primary); at most one `WHATSAPP`, whose number is one
  of the phones (01's "WhatsApp-capable flag", a link out only); at most one `EMAIL`. Each present kind has exactly
  one primary. Values as the table's checks (`+91` mobiles and Bengaluru `+9180` lines; an email), distinct within a
  kind; otherwise 400. All rows are public, from `PROVIDER`.
- **The phone rule (DEC-050, 01 §4.5):** on a VERIFIED business, a PUT whose set of phone numbers (PHONE and
  WHATSAPP) differs from a non-empty previous set is a phone change. It takes effect at once and is audited
  (`BRANCH_PHONES_CHANGED`, the branch, counts only: no number, OPS-01.1). Each change is a row of the append-only
  `provider.branch_contact_changes` (the previous numbers, the actor), counted under the branch lock; the 4th in 30
  days sets `branches.contact_review_reason = PHONE_CHANGE_LIMIT` for staff, and slice 5's list shows it beside the
  location reasons. A branch's first phones, and changes before verification, aren't counted. On account deletion
  the rows keep `actor_user_id`, as the location changes do. The limit is `BranchContacts:PhoneChangesPer30Days` (3).
- The branch-phone OTP (`verifiedAt`, API-40.9) stays with ST-053.

### 15.4 Tests and breaks

Integration tests per endpoint: the 404 matrix (stranger, sibling branch manager, catalog editor), 428 and 412, each
400 and 422 above, a trimmed radius at the edge of `BLR`, a 12 km² boundary either side, the radius following a
patch, the 4th phone change flagging and audited without numbers, a draft's changes not counted, and two PUTs racing
on one branch (the lock). Unit tests for the request rules and the GeoJSON checks. Each new guard broken once.

### 15.5 As built (2026-12-16)

- **Code:** `ServiceAreaService`, `ServiceAreaRules`, `GeoJsonPolygons` and `ServiceAreaWrites` (areas);
  `BranchContactService` and `BranchContactRules` (contacts and the phone rule); `BranchAccess` holds the two
  permission checks that `BranchService` and both new services share.
- **Service areas:** the shapes travel as WKB from the clipping query to the insert, so nothing is rounded between
  the check and the write. The summary's `areaKm2` is the union of the set (overlaps counted once), to one decimal.
  A branch's location type can't change (API-40.7), so the rules checked on the first, unlocked read still hold
  under the lock. `ST_SimplifyPreserveTopology` never empties a polygon, so there is no "simplified away" answer.
- **Contacts:** every kind sent has exactly one `isPrimary`, also a lone WhatsApp number or email. Values are
  checked with the table's patterns, anchored at the very end (`\z`), since .NET's `$` would let a final newline
  through to the database's check.
- **Phone rule:** the window is configuration too (`BranchContacts:ChangeWindowDays`, 30). The audit row is
  `OWNERSHIP` (it guards who reaches customers through the listing, as claims do), target `BRANCH`, with
  `{from, to, count, reasonCode}`: the numbers of phones before and after, the changes in the window, and
  `PHONE_CHANGE_LIMIT` when this one set the flag.
- **After the architect's review of the slice (2026-12-17):**
  - The localities' boundary check runs before the transaction. If a boundary is cleared in between, the clipping
    query has no shape and a NULL `isOutside`, which Dapper reads as false. It now reports a missing shape as
    outside the region, so the save is a 422 `coverage_outside_service_region`, not a 500 from the insert's
    `NOT NULL` coverage.
  - A radius that follows its anchor can't be clipped to nothing: a patch refuses a public point outside `BLR`
    (DB-02.3) and every gazetteer locality's centre lies inside it, so the circle always holds its own anchor.
  - Both reads have a fixed order, not the order sent: areas by kind (radius, localities, polygon), contacts by
    kind (phones, WhatsApp, email), the primary first, then by value. One save's rows share `created_at` (the
    transaction's time) and UUIDv7 ids are ordered only to the millisecond, so neither keeps the order sent (CI on
    PR #130).
  - Areas and contacts touch the branch through one `BranchRows.TouchAsync`, which also sets the staff review
    reason when one is given and returns the new version (`RETURNING version`), so the answer's version is never
    read separately.
  - **Open for security-privacy:** `branch_contact_changes.previous_phones` keeps a business's old public numbers
    with no end date. Whether DPDP needs a retention period or a deletion path for them (they are a business's
    published numbers, but often a person's mobile) is to be decided and recorded in the ST-051 security review;
    until then they stay, as the location changes do.

## 16. Slice 4 plan: publishing, events, search and the web refresh (2026-12-17)

§8 with §13's changes and the owner's DEC-051. Slice 4 is three PRs, each to 100 % coverage with its own reviews:

| Part | What | Branch |
|---|---|---|
| 4a | Publish, unpublish, archive (API-40.13, API-40.14); `BranchUpdated` (EVT-09) from every write to a public branch; archive deletes the private address (S-3) | `st-051-slice4-publish` |
| 4b | The branch search document source (DEC-018), coverage generalised into the document, `isLocationApproximate` on `v_public_branches`, the card and the profile (UX §12) | `st-051-slice4b-search` |
| 4c | The web refresh: a consumer records the branch, a worker job calls `POST /api/revalidate` through an adapter, the web route (S-8) | `st-051-slice4c-revalidate` |

### 16.1 The owner's answers (DEC-051)

- **An unverified business can't publish (API-40.13):** the publish check lists `business_not_verified`; SM-04's
  `PENDING_VERIFICATION` stays unused. Listings the platform loads itself for the first days are ST-083's: they are
  published unverified as unclaimed listings, and their owners claim and verify them later.
- **Reasons are codes:** unpublish `TEMPORARILY_CLOSED`, `UPDATING_DETAILS`, `OTHER`; archive `CLOSED_PERMANENTLY`,
  `MOVED`, `DUPLICATE`, `OTHER`. They go into the audit row; no free text is taken.
- **A phone-change flag doesn't block publishing:** 01 §4.5 lets the change take effect at once; staff review it
  afterwards (slice 5). A location under review does block it (§5).
- **An owner may archive a SUSPENDED branch** (asked after slice 4a's review): SM-04's "any → ARCHIVED" stands; the
  rows stay as history for staff.

### 16.2 Slice 4a: publish, unpublish, archive

- **Endpoints:** `POST /v1/provider/branches/{id}/publish` (Idempotency-Key, as API-40.13) and `…/unpublish`,
  `…/archive` with `{reason}`. All three take `If-Match` (428 without, 412 when stale), as every branch write.
- **Who:** `business.profile.edit` (the OWNER). A caller who may read the branch but not publish it (its
  BRANCH_MANAGER, a draft's creator) gets `403 forbidden`, since they already know it exists (ID-03.1); anyone else
  `404`. Permission first on a short unlocked read, then the body, then again under the locks.
- **Locks (CS-45):** the business `FOR NO KEY UPDATE`, then the branch `FOR NO KEY UPDATE`. Publish may move the
  business from DRAFT to PUBLISHED in the same transaction, and taking `FOR SHARE` first and upgrading later could
  deadlock two publishes of sibling branches, so the stronger lock is taken at once. Verification is read under it.
- **The publish check (API-40.13),** every failure listed in `errors[]` of a `422 invalid_state_transition`, as
  03 §4.2's `{field, code, message}`:

  | Field | Code | When |
  |---|---|---|
  | `business` | `business_not_verified` | the business isn't VERIFIED |
  | `business` | `business_not_publishable` | the business is HIDDEN or ARCHIVED, or SUSPENDED by staff |
  | `status` | `branch_not_publishable` | the branch is SUSPENDED (only staff lift a suspension) |
  | `contacts` | `public_phone_missing` | no public PHONE contact |
  | `publicLocation` | `public_location_missing` | a STOREFRONT or HYBRID branch with no public point |
  | `serviceAreas` | `service_area_missing` | a SERVICE_AREA_ONLY or HYBRID branch with no service area |
  | `publicLocation` | `location_under_review` | `location_review_reason` is set (§5; cleared by staff in slice 5) |

  Since ST-081 slice 1, a suspended business or branch is refused before this list, with one sentence and no `errors[]`
  (J04); the two rows stay for API-40.6b's `publishBlockers`.

  Hours missing is a warning, `hours_missing`, in the answer's `warnings`. `Error` gains an optional `errors` list
  that problem+json writes only when set, so no other answer changes. Publishing a branch that is already
  PUBLISHED changes nothing and answers 200.
- **Transitions (SM-04):** DRAFT or HIDDEN → PUBLISHED (publish; sets `published_at`; a DRAFT business becomes
  PUBLISHED with it); PUBLISHED → HIDDEN (unpublish; anything else → 422 `invalid_state_transition`); any →
  ARCHIVED (archive; sets `archived_at`, deletes the `branch_private_addresses` row, S-3).
- **An archived branch is gone from the provider API:** every endpoint answers `404 not_found` for it, as
  `BranchRows` already reads `archived_at IS NULL`, and it no longer counts toward the branch limit (PROV-04.2). Its
  rows stay as history (PROV-04.3); only staff see them.
- **Audit:** `BRANCH_PUBLISHED`, `BRANCH_UNPUBLISHED`, `BRANCH_ARCHIVED`, category GENERAL, target BRANCH, diff
  `{from, to, reasonCode}`, in the transaction. GENERAL, not OWNERSHIP: OWNERSHIP feeds
  `admin.security_audit_events` and is for who controls a listing (claims, phone changes); the owner showing or
  hiding their own branch is not that (architect review of 2bbfacb).
- **The business stays PUBLISHED** when its last branch is hidden or archived. Nothing public follows from it,
  since `v_public_branches` lists branches; a later publish of any branch needs no business step.
- **`BranchUpdated` (EVT-09):** `{branchId, businessId, changedFields, status, sourceVersion}` in the write's
  transaction (ARC-04), whenever the branch is PUBLISHED before or after the write: publish, unpublish and archive
  (`status`), and a patch, service areas or contacts on a published branch (`name`, `nameKn`, `location`,
  `locality`, `serviceAreas`, `contacts`; contacts only when the saved set differs). A change to the private address
  alone sends nothing, and `changedFields` never names it. `sourceVersion` is the branch's new `version`. Nothing
  consumes it until 4b.
- **Answer:** publish and unpublish `200 {branch: ProviderBranchDto, warnings: []}` with the new ETag, `no-store`;
  archive `204`, as there is nothing left to read.
- **Tests:** the 404/403 matrix; 428 and 412; each `errors[]` code and several at once; each transition and each
  refused one; the business published with its first branch; the private address deleted on archive; an archived
  branch answering 404; the event's fields on each write and none for a draft or a private-address change; the
  audit rows. Races (CS-48): publish against a revocation of the business's verification; two publishes of sibling
  branches of a DRAFT business (one publishes the business, neither deadlocks); publish against a patch at one
  version.

### 16.3 Slices 4b and 4c (planned with 4a's review)

- **4b:** `BranchDocumentSource` reads `v_public_branches` in the indexing transaction and listens to
  `BranchUpdated` (an event older than the document's `sourceVersion` is ignored). The coverage reaches the
  document simplified by `Search:Coverage:SimplifyMetres` in UTM 43N. `isLocationApproximate` (location source
  `GEOCODED_ADDRESS`, not confirmed by GPS) is added to the view, the card and the profile; web and Android show
  "~{km} km". search-relevance reviews it, with a perf run, since it is the first real document source.
- **4c:** a `BranchUpdated` consumer records the branch to refresh in its transaction; a worker job outside any
  transaction calls the web's `POST /api/revalidate` through an adapter (timeout, retries, circuit breaker; it
  gives up after its retries and the 300 s cache catches up). The secret comes from the secret store and is
  compared in constant time; the route revalidates that profile path only (S-8).

## 17. Slice 4b plan: the branch search document and approximate distances (2026-12-17)

§16.3's 4b in detail. Branch `st-051-slice4b-search`, migration 0054. search-relevance reviews it first (§17.6), with
a perf run; then the architect, and UX for the two copy keys.

### 17.1 The view (migration 0054)

`CREATE OR REPLACE VIEW provider.v_public_branches` appends four columns, so its readers don't change:

| Column | Value | For |
|---|---|---|
| `category_ids` | the business's categories, the primary first, then by id (`business_categories`) | the document's B-weight text and the category filter |
| `is_location_approximate` | `location_source = 'GEOCODED_ADDRESS'` for STOREFRONT and HYBRID; false for SERVICE_AREA_ONLY | the card and the profile (UX §12) |
| `branch_version`, `business_version` | the two rows' `version` | the document's source version |

- Search may not read `business_categories` (ARC-02.3), so the categories come through the view. A branch has no
  categories of its own (no table; 01 §4.4's "⊆ business categories" holds trivially).
- Every write that changes what the view shows updates the branch or the business row, and `touch_row` raises its
  `version`: a patch, service areas, contacts and publication (the branch); the draft edit, categories included, and
  the claim decision (the business). The view's comment says so, for the story that later edits a published
  business.

### 17.2 `BranchDocumentSource` (Search, DEC-018)

- **Kind and events:** BRANCH. `BranchUpdated` changes that branch's document. `ProviderVerified` changes the
  documents of the business's public branches: at most the branch limit (50), under the 200 a delivery may write. An
  unverified business can't publish (DEC-051), so today it finds none; ST-083's unclaimed listings will have some.
  03 §2 also has Search consume `ReviewPublished` and `BusinessManagementChanged`; their stories add them. A business
  suspended, hidden or archived (ST-081 and later) must send an event this source hears: noted on ST-081's row and in
  the developer notes.
- **Load:** one query over `v_public_branches` for the ids asked, in the indexing transaction. A branch the view no
  longer lists (unpublished, archived, suspended, or its business no longer public) is left out, and the writer
  deletes its document.
- **The facts:**

  | Fact | From |
  |---|---|
  | `Title` | the business's name and the branch's: the longer when one contains the other (case and spacing ignored), else "{business} {branch}" (§17.6 q1) |
  | `TitleKn` | the same rule over the Kannada names, a missing one skipped; null when neither has one |
  | `Description` | the business's description (C-weight) |
  | `CategoryIds` | `category_ids` |
  | `PublicPoint` | `public_point`: the view's is already null for SERVICE_AREA_ONLY (LOC-05) |
  | `CoverageGeoJson` | §17.3 |
  | `RegionCode` | `BLR`, the one search region (DEC-017), from a new Taxonomy contract constant that Provider's and Taxonomy's own copies then use |
  | `IsVerifiedProvider` | `verification_status = 'VERIFIED'` |
  | `ManagementStatus`, `OperationalStatus` | the business's |
  | `RatingAvg`, `ReviewCount` | none until reviews (`ReviewPublished`) |
  | `QualityScore` | §17.6 q2 |
  | `IsPublished` | true: the view lists public branches only |
  | `SourceVersion` | `branch_version + business_version`: both only grow, so their sum grows with every change to either |

- **An old or repeated event** is harmless without comparing the payload's `sourceVersion`: the writer locks the
  document's index state, then reads the view (ST-030), so it always writes the current state.
- **Rebuild:** `ListIdsAsync` pages `v_public_branches` by `branch_id`.
- Registered in `RegisterIndexing` (the worker only); a stateless singleton.

### 17.3 Coverage in the document (07 SD-3, LOC-05.1, DEC-024)

- In the load query: the view's coverage (the union of the branch's areas) in `Search:Coverage:MetricSrid` (32643,
  UTM 43N), `ST_SimplifyPreserveTopology` at `Search:Coverage:SimplifyMetres` (500), back to 4326, intersected with
  the `BLR` boundary (`taxonomy.v_public_service_regions`), as GeoJSON.
- Slice 3 simplified only drawn polygons. A radius's circle and a union of localities are simplified here, so every
  document's coverage is generalised whatever its kind (the backlog's "a radius service area is generalised before
  it is indexed").
- Simplifying can move an edge outward by up to the tolerance, so the clip comes after it (SD-3's order). The
  coverage then lies inside `BLR`, which bounds its geohash5 cells (`location_cells`, DEC-024) to the region's,
  about 12 × 12.
- An empty result (not possible while every area is clipped to `BLR` when saved) is stored as no coverage. A
  STOREFRONT branch has no areas and no coverage.

### 17.4 Open now for a branch just published

The writer gives a branch with no `search.branch_availability` row a placeholder (ST-040 slice 2), so a branch just
published would fail the `openNow` and `liveStatus` filters until the daily refresh, up to a day later. 4b adds
`BranchAvailabilityConsumer` (Search, worker, the search-index queue): on `BranchUpdated` it rewrites that branch's
row with `BranchAvailabilityWriter`, which deletes it when the branch is no longer public, in its own delivery. Locks
(CS-45): the row, patterns, then documents, as the refresh job; the indexer takes index state, the row `FOR SHARE`,
then documents. Neither waits for the other while holding what the other wants (ST-040 slice 2 §12), and either order
ends with the document carrying the row's values. ST-053's hours and live-status writes join this consumer (its
backlog row).

### 17.5 `isLocationApproximate` (UX §12, 01 §4.4)

- **Card:** `BranchCard.IsLocationApproximate` from the view; `ResultCard.isLocationApproximate` only beside
  `distanceKm`, so never on a SERVICE_AREA_ONLY card. It comes with the profile's other details (07 SR-2 step 4), as
  the name does: a location confirmed by GPS shows exact at once, even while the document's point is up to a minute
  old.
- **Profile (API-21.1):** `publicLocation.isApproximate` (STOREFRONT, HYBRID).
- **Web and Android:** an approximate distance is "~{km} km" (`results.kmApprox`, UX §12), always in kilometres to
  one decimal, never metres: metres claim a precision an address lookup lacks. The card's spoken label says "About
  {km} km" (`results.kmApproxSpoken`, new): screen readers read "~" as "tilde" or skip it. Profiles show no distance
  (the API sends none), so their screens don't change.

### 17.6 Questions for the reviews

1. **search-relevance: the title.** Business name and branch name (§17.2), so a query for the business finds each of
   its branches, and one for a branch's own name finds that branch. The card shows the branch's name from the profile
   (07 SR-2), so the title is for matching only. Word similarity (`<%`) scores the best-matching part of the title, so
   the longer title doesn't weaken a typo match.
2. **search-relevance: the quality score.** Real branch documents carry 0 until the completeness and photo signals
   exist (03 §4.7 f_quality). Every real document then has the same value, so it reorders none of them.
3. **search-relevance: the seeded documents.** The perf and relevance runs load BRANCH documents with provider rows
   behind them (`perf/data/provider-branches.sql`) that have no categories, areas or description. A BRANCH rebuild or
   a category reindex during a run would rewrite those documents from the thinner rows. Nothing starts either during
   a run (the seeds send no events, a rebuild is an operator's), and the developer notes will say not to. Should the
   relevance seed instead load full provider rows and index its branches through this source?
4. **search-relevance: the runs.** The query SQL doesn't change; the cards' hydration reads one more column. Proposed:
   the search perf scenarios against the last five comparable runs, and the relevance corpus, which should not move.
5. **UX:** the spoken label and its Kannada draft; kilometres below 1 km ("~0.8 km").

### 17.7 Tests and breaks

- **Unit:** the title rule; `Search:Coverage` settings refused at start when they can't work; the card's flag beside
  a distance only; web and Android place text and spoken label.
- **Integration (the source through the indexer):** a STOREFRONT, a SERVICE_AREA_ONLY and a HYBRID branch published
  give their documents (point, coverage simplified and inside `BLR`, cells, title, categories with the primary first,
  verified flag, statuses, source version); a patch, new areas, unpublish and archive rewrite or delete the document;
  `ProviderVerified` rewrites the business's public branches; a rebuild finds them; a branch whose business stops
  being public loses its document on the next rebuild. The availability consumer in both orders with the indexer,
  and against it on two connections (CS-48). The LOC-05.3 scanner over a SERVICE_AREA_ONLY branch's document (no
  private address or point, S-3). The card's and profile's flag for each location source; the view's column list.
- **Perf and relevance:** as §17.6 q4. Every new guard broken once and caught.

## 18. Search-relevance review (slice 4b design, 2026-12-17)

**Verdict: APPROVE WITH CHANGES.** The source fits ST-030's contract and keeps the invariants. The changes are three
MINORs: whole-word title containment, a machine check that protects the seeded runs, and a named "no quality signal
yet" value. I measured the coverage generalisation in PostGIS and kept §17.3 as designed (below).

**Invariants checked**

- **D010, SRCH-04.1:** the view has no plan, entitlement or payment column, and the source reads nothing else. Trust
  comes from `verification_status`, which money can't buy. The architecture test (Search ⟂ Entitlements/Billing) is
  unaffected.
- **LOC-05.1:** a SERVICE_AREA_ONLY document gets no point: the view nulls it and the table refuses it. Its coverage
  is generalised at 500 m in metres. The cells come from the coverage's centroid (SD-4), and the card has no distance.
- **SQ-8:** Provider refuses a locality without a mapped boundary (slice 3), so no coverage is built from a centroid.
- **SQ-9:** `coverage_area_km2` is the generalised polygon's area, as SD-3 says (the writer's `ST_Area`).

**Coverage generalisation (§17.3), measured.** Measured on the local PostGIS: circles from `ST_Buffer` around a
Bengaluru point, simplified at 500 m in EPSG:32643.

| Radius | Declared km² | Simplified km² (points) | Nearest edge | Buffered 500 m first: km², nearest edge, farthest |
|---|---|---|---|---|
| 2 km | 12.5 | 11.3 (9) | 1.85 km | 17.7, 2.31 km, 2.50 km |
| 4 km | 49.9 | 45.3 (9) | 3.70 km | 57.2, 4.16 km, 4.50 km |
| 8 km | 199.8 | 195.9 (17) | 7.85 km | 221.1, 8.33 km, 8.50 km |
| 25 km | 1950.9 | 1913.4 (17) | 24.52 km | 1990.4, 25.01 km, 25.50 km |

Douglas–Peucker inscribes a convex shape, so a document's coverage loses a fringe of 150 m at 2 km and at most the
tolerance at 25 km. I considered buffering outward first, so the document would contain the declared area. I
rejected it: it over-claims up to 500 m, and it moves the round radii providers will pick out of their SQ-9 buckets
(4 km goes from 45.3 to 57.2 km², past 50; 8 km from 195.9 to 221.1, past 200). The plain simplification keeps both
inside. Keep §17.3 as designed, and record these numbers in the design and the developer notes. The relevance seed's
circles aren't simplified, so the corpus doesn't see the fringe (follow-up).

**Findings**

- **[MINOR] §17.2 Title: compare whole words, after the index's normalisation.** A substring test drops a word
  needlessly: business "Ram", branch "Ramesh Stores" would give "Ramesh Stores", and the tsvector would lose "ram".
  Compare the two names' word sequences as `search.normalize_search_text` produces them; equal names give one title.
  Unit cases: equal, one containing the other as whole words, a substring that isn't a word, Kannada with one side
  missing.
- **[MINOR] §17.6 q3 Seeded documents: a check a machine runs, not only a note.** A pending `TaxonomyChanged` left in
  a developer's outbox is dispatched when the worker starts for a run. It would rewrite the seeded BRANCH documents
  from their thinner provider rows and skew the run without anyone seeing it. When `perf/run.sh` and
  `perf/relevance/run.sh` exit, they must check `search.search_index_state` for rows with a seeded document's id.
  The writer makes those rows and the seeds never do, so any such row means a source rewrote a seeded document. The
  run then fails and isn't recorded as comparable. Cover it in `perf/test`.
- **[MINOR] §17.6 q2 Quality: name the missing signal.** `QualityScore` 0 goes in a named constant saying why (no
  completeness or photo signal yet, 01 §3.6 f_quality), with a developer-notes entry for the story that brings them.
  The corpus's quality values (0.5 and per-document) say nothing about real documents until then.

**Answers**

1. **Title:** agreed, with the MINOR. The match feature scores a query whose every keyword is in the A-weight text at
   `titleScore`, so the business's name in the title is what makes "manjunatha plumbing" find each of its branches.
   Word similarity (`<%`) takes the best-matching extent, so the longer title doesn't weaken a typo.
2. **Quality 0:** agreed. It is the same for every real document, so it reorders none. The radius ladder doesn't move
   either: a ring counts results by the match score alone (`MatchProbeSql`'s `relevance.score >= @minRelevance`),
   not by the total.
3. **Seeds:** keep them as direct documents (as now). The corpus depends on ratings, review counts, quality and
   coverage values that no source can produce until reviews and photos exist. Index the relevance seed through the
   real sources when they can, and add the MINOR's check now.
4. **Runs to record, each once on the final commit:**
   - (a) The search perf scenarios against the rolling median. The cards' hydration adds one `CASE` on columns
     already read; `category_ids` is a subquery that runs only when selected, and hydration doesn't select it. No
     gate breach is expected.
   - (b) The relevance corpus. Its score and every segment must equal the last run's: a move means the change leaked
     into ranking, and it blocks.
   - (c) Not a gate: one batch of 200 SERVICE_AREA_ONLY branches with 25 km radii, loaded through the source and
     written by the writer. Put the time in the PR, against the 60 s index lag (SRCH-X1) and the 5-minute job lease.

**Follow-ups (non-blocking)**

- **UX:** a card shows the branch's name alone (07 SR-2 step 4). For a query on the business's name, a card named
  "Koramangala" doesn't say whose it is. Show the business's name too when the branch's doesn't contain it, by the
  same rule as the title.
- **Corpus, once BRANCH documents come through the source:**
  - a branch named after its locality, against a nearer provider of the same category;
  - a misspelt business name finding each branch;
  - a Kannada business name typed in Latin letters;
  - the seed's circles generalised as the source does.
- PERMANENTLY_CLOSED and TEMPORARILY_CLOSED businesses now reach real documents, but nothing sets those statuses
  yet. The story that sets them (01 §4.x: "Temporarily closed" shown, out of "Open now") checks their ranking and
  labels.

## 19. UX and localization review (slice 4b design, 2026-12-17)

**Verdict: APPROVE WITH CHANGES.** The "~" keeps a geocoded distance honest (01 §4.4) and says nothing private:
a SERVICE_AREA_ONLY card still has no distance (LOC-05.1). The changes are the card's name, which real branches now
reach, and how the spoken twin sits inside a web card.

**Findings**

- **[MAJOR] Result cards (web, Android): name the business, not only the branch (02 §1 `ResultCard.Business`,
  `ResultCard.ExactOffer`).** With real data, a card can be named "Koramangala" or "Main branch". A customer
  can't tell whose it is, and an offer card ("…, Koramangala, ₹1,299") hides who sells it. The server builds the
  card's `name` by §18's title rule:
  - the longer name when one contains the other as whole words;
  - otherwise "{business} – {branch}", with a spaced en dash, which screen readers pass over at their default
    punctuation level.

  In Kannada, each part takes its Kannada name, falling back to the English one. Both clients take the name as
  sent, so they don't change; `BranchCard` gains the business's names. Test a branch named like its business, a
  branch named after its locality, and Kannada with one name missing.
- **[MINOR] Web card: the visible "~" and its spoken twin.** The article's `aria-label` takes the spoken form
  ("About 2.4 km"). Browse mode also reads the article's children, so the visible line is
  `<span aria-hidden="true">~2.4 km</span><span className="visually-hidden">About 2.4 km</span>`, as
  `ContactActions` does with its hidden names. Android already leaves the card's children out of its semantics, so
  its card label alone carries the spoken form.
- **[MINOR] Tests in both clients:** an approximate card's visible and spoken text, a distance below 1 km
  ("~0.8 km"), an exact distance unchanged ("850 m", "2.4 km"), and no "~" on a SERVICE_AREA_ONLY card.

**Answers to §17.6 q5**

- **Kilometres below 1 km:** agreed. An approximate point may be a locality's centre (slice 1's fallback), so
  "~800 m" would claim a precision it doesn't have. "~0.8 km" is one decimal, as `results.km`, and "~2 km" has no ".0".
- **The spoken label:** agreed, with the copy below. "~" is read as "tilde" by TalkBack and skipped by NVDA at its
  default level, which loses the meaning both ways.

**Copy (EN, with KN drafts, DEC-031)**

| Key (web; Android ARB) | English | Kannada (draft) |
|---|---|---|
| `results.kmApprox`; `resultsKmApprox` | ~{km} km | ~{km} ಕಿ.ಮೀ |
| `results.kmApproxSpoken`; `resultsKmApproxSpoken` | About {km} km | ಸುಮಾರು {km} ಕಿ.ಮೀ |

"ಸುಮಾರು" matches the profile's `profileApproxRadius`. "ಕಿ.ಮೀ" without a final stop matches `results.km`. A fluent
reader checks both before launch, with the rest of DEC-031's drafts.

**Follow-ups (non-blocking)**

- **Directions to an approximate point.** Slice 1 sends a shop whose address Photon can't find to its locality's
  centre, and Directions would lead there. Before launch, decide with ST-053 (its "Confirm your shop location" task)
  whether the profile says "Approximate location" beside Directions, or passes the address text as the destination
  instead. `publicLocation.isApproximate` (§17.5) is what either needs.

## 20. Architect review (slice 4b design, 2026-12-17)

**Verdict: APPROVE WITH CHANGES.**

**Summary.** The slice keeps to ST-030's contract and ARC-02.3:
- Search reads only `provider.v_public_branches` and `taxonomy.v_public_service_regions`.
- The source only reads, in the indexing transaction.
- No module writes another's tables.

What I traced:
- **Resources:** nothing new to dispose (the source uses the delivery's connection). No caches. Every new singleton
  (the source, the consumer, `Search:Coverage`) is stateless or bound once at start.
- **Transactions:** two, the indexer's delivery and the availability consumer's, with no external call in either.
- **Lock order:** the indexer takes index state, then the batch's availability rows `FOR SHARE` in one statement
  sorted by branch id, then documents. The consumer takes one availability row `FOR UPDATE`, then patterns, then
  documents. The indexer holds no document lock while it waits for an availability row, and the consumer never
  takes index state, so there is no cycle (CS-45). The daily refresh and the consumer use the same writer and the
  same order.
- **Across processes (CS-46):** two worker replicas take turns on the index-state and availability row locks, as
  ST-030 and ST-040 slice 2 already do.
- **The version sum:** both `provider.branches` and `provider.businesses` have `touch_row` triggers (0032), so every
  update raises both versions, and the draft edit of categories updates the business row.

The changes below are about failing loudly, NULLs in the view, where the naming rule lives, and the registrations.

**Findings (most severe first)**

- **[MINOR] §17.3: a missing region must fail the load, not empty it (CS-15).** With an inner join to
  `v_public_service_regions WHERE code = 'BLR'`, a missing row makes the load return nothing. The writer reads that
  as "every branch is gone" and deletes their documents. Take the boundary with a `LEFT JOIN`, or as a scalar, and
  throw when it is null, so the delivery fails and retries. Test it in a transaction that deletes the region and
  rolls back.
- **[MINOR] §17.1: NULLs in the new columns.** A business may have no `business_categories` rows (the perf seeds'
  have none), while the document's `category_ids` is NOT NULL: use `coalesce(…, '{}')`. `location_source` is
  nullable (0051) and NULL on rows from before it and on the seeds: `coalesce(…, false)`. The view's test covers
  both NULL cases.
- **[MINOR] §19's naming rule lives in one C# function in `Provider.Contracts`** (a pure static, as `IndiaWeek`),
  used by Provider's card reader for the card's name and by Search's source for the title, each with its own
  joiner. Provider may not call `search.normalize_search_text` (ARC-02.3). Its word split must treat combining marks
  as part of a word: Kannada vowel signs are `Mn`/`Mc`, and `char.IsLetterOrDigit` alone would cut "ಗಣೇಶ" apart.
  Fold case invariantly and normalise NFKC. Unit cases in Kannada.
- **[MINOR] Registrations (lesson: for a new entry point, trace its services to the host's registrations).** A
  worker test builds `RegisterIndexing`, `RegisterAvailability` and `ProviderModule.RegisterBranchAvailability`
  with `ValidateOnBuild`, and asserts:
  - the BRANCH source;
  - the indexer's event types (`BranchUpdated`, `ProviderVerified`, `TaxonomyChanged`);
  - the availability consumer on the search-index queue, which the shipped queues run;
  - `Search:Coverage` read from `worker-appsettings.json`.

  The API host gets neither the source nor the consumer.
- **[MINOR] §17.2: `ProviderVerified`'s fan-out is the branch limit.** `Branches:MaxBranchesPerBusiness` (the API's
  setting, 50) must stay under `Search:Indexing:MaxDocumentsPerEvent` (the worker's, 200), or a verified business's
  delivery fails every retry. Say so in both options' doc comments. ST-060's batched job (the backlog's "a new job
  type paging by id") is the way past it.

**Follow-ups (non-blocking)**

- **Developer notes:** after 4b is deployed, run a BRANCH rebuild once. The dispatcher fans an event out to the
  consumers that exist when it dispatches it, so 4a's `BranchUpdated` events never reached the indexer.
- **ST-081's row:** a business suspended, hidden or archived must send an event the branch source hears (§17.2).

## 21. Slice 4b: changes after the reviews (2026-12-17)

Taken into the build. Where this section and §17 differ, this section holds.

- **One naming rule (UX §19, architect §20):** `BranchNames` in `Provider.Contracts` compares the business's and
  the branch's names as whole words, after NFKC and an invariant case fold. Letters, digits and combining marks make
  up a word. When one name contains the other, it gives the longer; otherwise it joins them.
  - The document's title joins with a space; its Kannada title skips a missing name.
  - The card's name joins with " – ". In Kannada each part falls back to its English name. Clients take it as sent.
  - **Found in the build:** a Kannada card whose parts were judged one by one could repeat the business. Take
    "Sharma Plumbing" with "Sharma Plumbing Home Visits" (no Kannada name), and a Kannada business name. Judged
    per part, it would show "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ – Sharma Plumbing Home Visits". So the rule picks the parts once, in
    one script: in Kannada when both have Kannada names, otherwise on the English names. Then it shows each picked
    part in Kannada where it has one. `BranchNames.PartsToShow` picks and `BranchNames.Show` shows.
- **Coverage stays as §17.3 (search-relevance §18, measured):** simplified at 500 m in UTM 43N, then clipped to
  `BLR`. A missing region throws, so the delivery fails and retries instead of deleting documents.
- **The view's NULLs (architect):** `category_ids` is `'{}'` for a business with no categories;
  `is_location_approximate` is false when `location_source` is NULL.
- **Quality (search-relevance):** a named constant, 0, "no completeness or photo signal yet"; a developer-notes
  entry for the story that brings them.
- **Seeded runs (search-relevance):** just before recording, `perf/run.sh` and `perf/relevance/run.sh` count the
  `search.search_index_state` rows in the seed's id range. If any exist, the indexer rewrote a seeded document during
  the run, so the run exits 1 and records nothing. Both scripts delete those rows on loading and on exit, so a past
  run's rows can't fail the next one.
- **Web card (UX):** the visible "~2.4 km" is hidden from screen readers, with a visually hidden "About 2.4 km"
  beside it. Android's card label carries the spoken form.
- **Found in the build:** an approximate distance is at least "~0.1 km". Rounded to one decimal, a point 40 m away
  would read "~0 km".
- **Limits (architect):** the doc comments on `MaxBranchesPerBusiness` and `MaxDocumentsPerEvent` say the first
  must stay under the second.
- **Tests added by the reviews:**
  - a 2 km SERVICE_AREA_ONLY radius covers points 1.5 km from its centre on 8 bearings, and none at 2.1 km;
  - the naming rule's cases, Kannada included;
  - the missing region;
  - the view's NULL cases;
  - the worker's registrations, built with `ValidateOnBuild`;
  - the seeded-run check in `perf/test`.
- **After the code review (architect review of 5e94a65, APPROVE WITH CHANGES):**
  - `BranchNames` is a contract of both modules: Search's document title and Provider's card depend on the same rule.
    Changing it is a contract change for both (ARC-08.4): its tests change first, and stored titles need a BRANCH
    rebuild.
  - The limits above are now held by a test that reads both hosts' shipped appsettings.
  - A business's categories reach search only through the business's version. `BusinessDraftService`, the one
    writer, updates the business row in the same transaction. An architecture test fails for any other file that
    writes `provider.business_categories`, and an API test checks that a categories-only change raises the
    version. A trigger on the table was weighed and not taken: the draft service already raises the version in the
    same request, so a trigger would raise it twice.
  - `BusinessBranchesSql` takes no `LIMIT`: a limit of `MaxDocumentsPerEvent + 1` would make the indexer's error
    report that number instead of the business's real count. Its comment names the test that holds the bound.
  - The test cleanup also deletes the branches' `search_index_state` rows, and the race test waits for a session
    blocked by its own first connection.

## 22. Slice 4c plan: the web profile refresh (2026-12-18)

§16.3's 4c in detail. Branch `st-051-slice4c-revalidate`; no migration. The architect and security-privacy review
it first (§22.7). DEC-041 and DEC-046 (4): a branch's web profile refreshes when the branch changes, instead of
waiting up to 300 s for its cache (ARC-07.1). The 300 s cache stays the fallback for every failure.

### 22.1 What refreshes, and what the web caches today

- The profile page `/{locale}/b/{slug}-{uuid}` is dynamic. Its one API read, API-21.1 `GET /v1/branches/{id}?lang=`,
  is cached 300 s by `guestRead` with the tag `branch:{id}` (`web/src/lib/profile-api.ts`, `branchTag`), one entry
  per language. Revalidating that tag refreshes both languages and every slug spelling of the URL, so the route
  revalidates the tag, not a path: a path names one language and one slug, and a slug change would leave the old one
  (S-8's "that profile path only" holds: the tag is that branch's reads and nothing else).
- A not-public branch is cached as `notFound` under the same tag, so publishing a branch shows its page at once, and
  hiding or archiving one turns it into a 404 at once.
- City and category pages (`category-listing`, `sitemap` tags, 300 s and 1 h) are left to their caches: they list
  many branches, and refreshing them per branch event would invalidate them on every edit in the city.

### 22.2 Events (Provider)

- `BranchUpdated` (EVT-09): its aggregate is the branch: refresh that branch.
- `ProviderVerified` (EVT-07): the profile shows the verification badge, so refresh every branch of the business
  that is `PUBLISHED` and not archived (at most `MaxBranchesPerBusiness`, 50; a branch that isn't public answers 404
  either way and gains nothing). Revoking a verification publishes no event today (4b has the same gap for search;
  developer notes); the 300 s cache covers it.

### 22.3 Backend

- **`WebRevalidationConsumer`** (Provider, `IEventConsumer`, its own consumer name and delivery): in the delivery's
  transaction it enqueues one job per branch, `provider.web-revalidate` with payload `{branchId}` and the dedup key
  `web-revalidate:{branchId}`, so a burst of edits to one branch while its job waits is one call (the job reads
  nothing at run time, so the later edits are covered by the same refresh). It makes no HTTP call: a slow web never
  holds a delivery's transaction or its inbox row (architect §11 MAJOR, CS-45). For `ProviderVerified` it reads the
  business's branches from `provider.branches` (its own table) in the same transaction.
- **`IWebRevalidator`** (ItsNearby.Adapters, ARC-06): `RevalidateBranchAsync(Guid branchId, ct)`.
  - `HttpWebRevalidator`: `POST {WebRevalidation:BaseUrl}/api/revalidate`, JSON `{"branchId": "<uuid>"}`, header
    `Authorization: Bearer <WebRevalidation:Secret>`, through `ExternalCall` ("web-revalidate": attempt timeout
    `WebRevalidation:TimeoutSeconds` 5, 2 retries on transient failures, the circuit breaker, `external_calls_total`).
    The `HttpClient` comes from `IHttpClientFactory`. A 2xx is success; 401 and 400 are not transient (a wrong
    secret, a bad id) and fail at once without opening the circuit.
  - `FakeWebRevalidator`: records branch ids, for tests and for local runs without a web.
  - Selection as the other adapters: `Adapters:WebRevalidator` = `Http` or `Fake`; `Fake` is refused in Production
    (ARC-06.3), and `Http` needs a `BaseUrl` and a secret of at least 32 bytes (S-8), checked at startup.
- **`WebRevalidationJob`** (`IJobHandler`, registered in the worker only; the adapter too): calls the adapter.
  - It runs in the job runner's transaction, which holds no lock: the handler writes nothing, so the open
    transaction holds a pooled connection and the job's lease, as `MediaObjectDeletionJob` and the IP database
    refresh already do. §8's "outside any transaction" meant outside the delivery's.
  - **It gives up after the adapter's retries:** when `ExternalCall` throws (timeout, 5xx after its retries, 401,
    or the circuit open) the handler logs a warning (the branch id and `VendorFailures.Describe`, never the secret
    or the URL) and completes. The job is not retried: by the next backoff the 300 s cache has nearly caught up,
    and 10 attempts over up to 30 minutes each would pile up behind a web that is down (lesson: what a retrying
    loop does while what it depends on is down). The failure shows in `external_calls_total{adapter="web-revalidate",
    outcome!="success"}` and `job_runs_total` stays `succeeded`.
- Hosts: the consumer, the job and the adapter are registered in the worker only; the API publishes the events and
  needs none of them. A test builds each host and checks it (lesson: trace a new entry point to the host's
  registrations).

### 22.4 The web route (`web/src/app/api/revalidate/route.ts`, S-8)

- `POST` only (other methods 405 from Next.js). Not under `[locale]`, and outside the middleware's matcher.
- The secret is `REVALIDATE_SECRET`, a server-only environment variable (never `NEXT_PUBLIC_`). Missing or shorter
  than 32 bytes: every request answers 401 and the route logs one configuration error at its first request (the
  process doesn't stop: the site must keep serving pages; ST-084's deploy check sets it).
- Check order: the `Authorization` header against `Bearer <secret>` first, compared in constant time (SHA-256 of
  both, then `crypto.timingSafeEqual`, so the lengths never differ); a mismatch → 401 with no body. Then the body:
  JSON with `branchId` a UUID, else 400. Then `revalidateTag(branchTag(branchId))` → 204.
- Logs: never the header, the secret or the body; a 401 logs nothing (an attacker can't fill the log).
- `Cache-Control: no-store` on every answer.

### 22.5 Configuration and environments

- Worker: `WebRevalidation:BaseUrl`, `WebRevalidation:Secret` (secret store), `WebRevalidation:TimeoutSeconds` (5),
  `Adapters:WebRevalidator`. Shipped `worker-appsettings.json`: `Fake`; Production sets `Http` (ST-084 adds the
  secret to both the worker and the web; DevOps).
- Local compose has no web container, so the worker keeps the fake. A developer running `pnpm dev` can set
  `Adapters__WebRevalidator=Http` and a local secret on both sides (developer notes).

### 22.6 Tests and breaks

- Integration: a published branch's `BranchUpdated` enqueues one job with its id; a second event while it waits
  adds none (dedup); `ProviderVerified` enqueues one per public branch, none for a draft or archived one; the job
  calls the fake with the id; a failing adapter completes the job and records the failure; the job and consumer are
  registered in the worker and not the API.
- `HttpWebRevalidator` against a stub server: the path, body and header; a 401 isn't retried and doesn't open the
  circuit; a 503 is retried twice; the timeout.
- Web (Vitest): 401 for a missing, wrong or same-length-wrong header, and for any request when the secret is unset
  or short; 400 for a bad body or id; 204 and one `revalidateTag("branch:<id>")` for a good one; nothing logged with
  the secret or the header.
- Each guard broken once and caught (the developer skill's rule).

### 22.7 Questions for the reviews

1. Giving up after `ExternalCall`'s retries by completing the job, instead of letting the job runner retry: is a
   counted failure without a dead letter acceptable here?
2. `ProviderVerified` refreshing all of the business's public branches (≤ 50 jobs in one delivery).
3. The tag instead of a path (§22.1), and leaving city pages to their cache.
4. Security: the route's check order, the 401 on a missing secret instead of failing the web's start, and the
   header as the only carrier of the secret.

## 23. Architect review (slice 4c design, 2026-12-18)

**Verdict: APPROVE WITH CHANGES**

**Summary.** The plan answers §11's MAJOR: the delivery only inserts job rows, and the HTTP call runs in a job whose
transaction writes nothing, so it holds no row lock, only a pooled connection and the job's lease, as
`MediaObjectDeletionJob` and the IP database refresh already do. Boundaries hold: the consumer is in Provider and
reads only `provider.branches`; the adapter sits behind `IWebRevalidator` with `ExternalCall` (timeout, retries,
circuit breaker, `external_calls_total`; ARC-06). The tag is the right unit (q3). Resources traced:
- per job, one pooled connection and one empty transaction, held for at most 3 attempts of 5 s plus the retry
  delays, well inside the 5-minute lease; no row or advisory lock;
- one `HttpClient` per call, from `IHttpClientFactory`;
- no static, cache or singleton state beyond the adapter's circuit breaker, which is already locked (CS-43);
- across processes, the job lease is the only exclusivity, and two worker replicas calling the web twice is harmless.

Four MINORs remain: the dedup key's RUNNING window, where the adapter is registered, more than one web instance, and
the pace through an outage.

**Findings (most severe first)**

- **[MINOR] §22.3: the dedup key drops an edit that arrives while the job runs (CS-47).** `ux_jobs_dedup_active`
  covers QUEUED and RUNNING. If an edit commits while a job for the same branch is RUNNING, the new job is not
  inserted. If a page request lands after the web's `revalidateTag` and before the edit commits, the cache refills
  with the old answer and stays stale for up to 300 s. → Drop the dedup key: one job per event. Edits are
  user-paced, and `ProviderVerified` is at most 50 jobs. Or keep it and show the window can't happen; it can.
- **[MINOR] §22.3: registration and the secret, worker only (ARC-06.3).** `AddItsNearbyAdapters` runs in both
  hosts, so the adapter can't be added there without the API checking a secret it never uses. → Add a worker-only
  `WebRevalidation.Register(services, configuration)`, called from the worker's `Program.cs`, in the shape of
  `PrivacyCanaryJob.Register`. In it:
  - read and check the options while registering: with `Http`, a `BaseUrl` and `SecretRules.EnsureStrong` on the
    secret; `Fake` refused in Production;
  - register the consumer, the job and the adapter together, so a consumer never queues jobs that nothing handles.

  Test it by building the real worker host, not a hand-made container (lessons "A secret is checked when the host
  starts", "A secret is checked where it is used", "A command or job is tested as the host that runs it is built").
- **[MINOR] §22.1: more than one web instance (CS-46).** Next.js 15 keeps its data cache per instance unless a
  shared cache handler is configured, so `revalidateTag` clears only the instance that answered the call. The other
  instances keep their copy for up to 300 s. → State that R0 runs one web instance and that the refresh is per
  instance. Add a line to ST-084's notes: before the web runs a second instance, configure a shared cache handler
  (Valkey) or call every instance. Also: Cloudflare must not cache the profile's HTML at the edge, or the refresh
  never reaches users.
- **[MINOR] §22.3: the pace through a web outage (lesson: for a loop that polls or retries, ask what it does while
  what it depends on is down).**
  - The design should say what happens: the first `FailuresToOpen` jobs each take 3 attempts of 5 s on a default
    queue runner, then the circuit answers at once; each job logs one warning, at the rate of edits; nothing piles
    up in `platform.jobs` and nothing is dead-lettered.
  - → Test that a job with the circuit open completes without an HTTP call and records `rejected`.
  - → Choose the default queue knowingly: a 15 s job can hold one of its runners while the circuit closes. That is
    acceptable at its concurrency; say so.

**Answers to §22.7**

1. **Completing the job after the adapter's retries:** yes. The job writes nothing, a later retry would land after
   the 300 s cache had caught up anyway, and the failure is counted in `external_calls_total`, which ST-082 can alert
   on. It isn't a swallowed exception (CS-15): the handler logs it, and the design says why.
2. **`ProviderVerified` refreshing every public branch:** yes. The jobs are inserts in the delivery transaction,
   bounded by `MaxBranchesPerBusiness` (50).
3. **The tag instead of a path:** yes. The tag covers both languages and any slug, and nothing else; leaving the city
   pages to their cache is right.

**Follow-ups (non-blocking)**

- The named `HttpClient`'s request logs: set `System.Net.Http.HttpClient.web-revalidate` to Warning in the worker's
  shipped settings, or the factory logs every call at Information (developer lesson: a library that logs per call
  starts at Warning).
- Revoking a verification publishes no event, which also affects 4b's search source (developer notes). ST-052 or
  ST-081 owns it.

## 24. Security review (slice 4c design, 2026-12-18)

The same text is in `Docs/security/reviews/ST-051.md`.

**Date:** 2026-12-18 · **Reviewer:** security-privacy role · **Scope:** design review before code of
`Docs/design/ST-051-branch-creation.md` §22, with the architect's §23 (branch `st-051-slice4c-revalidate`). It
follows S-8 through.

**Verdict: APPROVE WITH CHANGES.** No CRITICAL, HIGH or MEDIUM finding. S-8's controls are all in the design. Three
LOW findings follow (S-10 to S-12).

**What changes, and who can reach it**

- **The worker** calls the web's `POST /api/revalidate` with a branch id. This is the only caller, and it presents a
  shared secret.
- **Anyone on the internet** can reach the route as long as the web is public. Without the secret they get 401 and
  nothing happens.
- **No personal data** moves: the call carries a branch id, and the refreshed answer is the public profile it
  already was (LOC-05 is unchanged; the API's allowlist decides what the page shows).

**Threats, controls and tests**

| Threat (STRIDE) | Control | Test |
|---|---|---|
| Forged refresh (S) | Bearer secret of at least 32 bytes from the secret store, compared in constant time; 401 before the body is read (S-8) | Missing, wrong and same-length-wrong header → 401, `revalidateTag` not called |
| Secret disclosure (I) | Header only, never a query string; never logged by the route or the worker; not `NEXT_PUBLIC_`; HTTPS in Production (S-10) | Vitest spies on the console for the secret and header; worker startup refuses an `http://` base URL in Production |
| Refresh flood (D) | Invalidation is lazy: a refreshed tag refills only on the next page view, so N calls cost at most what N expired caches cost; 401s are cheap; the route kept off the public edge (S-11) | One good call → one `revalidateTag`, no API read |
| Oversized or malformed body (D) | Read at most 1 KiB after authentication, then parse; else 400 (S-12) | 2 KiB body → 400 with no parse |
| Silent off-switch (R) | A missing or short secret answers 401 and logs one configuration error. The worker counts every 401 in `external_calls_total`. ST-084's deploy check fails without the secret | Route with no secret → 401 and one error line, not one per request |

**Findings**

**S-10 [LOW] The secret travels over HTTPS in Production.** `WebRevalidation:BaseUrl` must be `https://` in
Production, or the worker refuses to start. A private network address may be allowed later by a named exception in
configuration, decided with ST-084. → Developer, slice 4c.

**S-11 [LOW] The route stays off the public edge.** The worker should call the web by an internal address, and
Cloudflare (or the load balancer) should answer `/api/revalidate` from the internet with 403. The secret then guards
a route that only the worker can reach. → DevOps, ST-084. Until then, the 401 and the rate of 401s (the web's access
log) are the control.

**S-12 [LOW] Bound the body before parsing.** The route reads at most 1 KiB of body, after the header check, and
answers 400 beyond it. → Developer, slice 4c.

**Answer to §22.7 q4**

- **Check order:** approved. The header comes first. The compare runs over SHA-256 digests with `timingSafeEqual`,
  so length doesn't leak. Then the body, then the tag.
- **A missing secret:** 401 for every request plus one configuration error is right. Stopping the web would take
  the whole site down over a cache refresh, and a missing secret fails safe, since nothing can be forced. ST-084's
  deploy check makes it visible before launch.
- **The header as the only carrier:** approved. Never in the URL, where proxies and access logs would keep it.

**Follow-ups (non-blocking)**

- Rotation: accept a second, previous secret (`REVALIDATE_SECRET_PREVIOUS`) during a change, so the worker and the
  web can be updated one at a time. ST-084's runbook.
- The web's server reads go to the API as guest requests with the visitor's forwarded IP (`server-api.ts`), so
  refills after a refresh count against the visitor who views the page, never against the web's own address.

## 25. Slice 4c: changes after the reviews (2026-12-18)

- **No dedup key (architect §23):** one job per event. A job for an edit that commits while another is running is
  not lost.
- **Worker-only registration (architect §23):** `WebRevalidation.Register(services, configuration, environment)`,
  called from the worker's `Program.cs`, registers the consumer, the job, the options and the adapter together. It
  checks the options while registering:
  - `Http` needs a `BaseUrl` and passes `SecretRules.EnsureStrong` on the secret;
  - `Fake` is refused in Production;
  - in Production the `BaseUrl` must be `https://` (S-10).
  A test builds the real worker host with each setting. The API registers none of it.
- **One web instance (architect §23):** the refresh clears the cache of the instance that answers. R0 runs one web
  instance. The developer notes and ST-084's backlog row say that a second instance needs a shared cache handler
  (or a call to each instance) first, that Cloudflare must not cache profile HTML, and that the route stays off the
  public edge (S-11).
- **Through an outage (architect §23), on its own queue (changed while building):** the first jobs each take at
  most 3 attempts of 5 s; then the circuit is open and a job completes at once, with `rejected` counted and one
  warning logged. A test covers the open circuit. The worker's default queue has one runner, so a 15 s job there
  would hold up every other default job and event delivery each time the circuit half-opens. The jobs therefore
  run on a queue of their own, `web-revalidate`, with one runner (`Jobs:Queues`); the consumer stays on the default
  queue, as it only inserts. `Register` refuses to start when `Jobs:Queues` has no `web-revalidate` entry, since
  jobs on a queue without a runner are never leased.
- **Settings:** `Adapters:WebRevalidator:Provider` (`Fake` by default, `Http`) and `Adapters:WebRevalidator:Http`
  (`BaseUrl`, `Secret`, `TimeoutMilliseconds` 5000, `Retries` 2, `FailuresToOpen` 5, `OpenForSeconds` 60), by the
  adapter convention (`Adapters:{Name}:Provider`). These replace §22.5's `WebRevalidation:*` names.
- **Built (2026-12-18):** `WebRevalidation.cs` (Provider), `HttpWebRevalidator` and `WebRevalidationOptions`
  (Adapters), the route in `web/src/app/api/revalidate/route.ts` with its checks in `web/src/lib/revalidate.ts`.
  Tests: `HttpWebRevalidatorTests`, `WebRevalidationTests` and `route.test.ts`. One change from §22.4: the route
  lower-cases the branch id, so an upper-case id still matches the profile's tag.
- **The route (S-12):** it reads at most 1 KiB of body after the header check.
- **Logs:** the worker's shipped settings put `System.Net.Http.HttpClient.web-revalidate` at Warning.

## 26. Slice 5 plan: the staff checks of flagged branches (2026-12-18)

Branch `st-051-slice5-staff`. §8a, as planned with DEC-046, with what slices 1–3 left for this slice (developer
notes): the phone-change flag of DEC-050 beside the location flag, and the radius that follows its anchor. For the
architect, security, UX and product-owner reviews (§26.8) before any code.

### 26.1 What exists, and a gap found while planning

- `branches.location_review_reason` (`MOVED_FAR`, `GPS_FAR_FROM_ADDRESS`, `GPS_UNCHECKED`, `CHANGE_LIMIT`; 0051) and
  the `pending_public_point`, `pending_public_address_text`, `pending_location_source` and
  `pending_location_accuracy_m` columns. A **PUBLISHED** branch whose new point is flagged keeps its old point and
  the new one waits in `pending_*` (`BranchService.PlaceAsync`, `IsPending`). A **DRAFT** branch's flagged point is
  written to the public columns with the reason set, and the publish check refuses it (`location_under_review`).
- `branches.contact_review_reason` (`PHONE_CHANGE_LIMIT`; 0052): the 4th phone change in 30 days on a VERIFIED
  business. The phones are public at once (01 §4.5, "effective immediately"); the flag asks staff to look.
- The append-only `branch_location_changes` and `branch_contact_changes` (with `previous_phones`).
- Partial indexes `ix_branches_location_review` and `ix_branches_contact_review` on `(updated_at, id)`.
- **Gap (slice 1's code): a waiting point's locality and pincode don't wait.** `BranchService.UpdateTextsAsync`
  writes `locality_id` and `pincode` at once, and `ServiceAreaWrites.FollowAnchorAsync` then moves a radius drawn
  around the locality's centre. So when a published shop is moved far (`MOVED_FAR`), its public locality, its
  pincode and a locality-anchored radius change before staff look, while its point waits. That is the hijack S-1 was
  to stop, in part, and it makes a REJECT leave the branch with the old point in the new locality. Fixed here
  (§26.2).
- **Ordering:** both indexes order by `updated_at`, which every write to the branch moves (`platform.touch_row`): an
  owner's unrelated edit would send a flagged branch to the back of the list. A flag needs its own "since".

### 26.2 Migration 0055 (`0055_branch_review_since.sql`)

```sql
ALTER TABLE provider.branches
  ADD COLUMN location_review_since timestamptz,
  ADD COLUMN contact_review_since timestamptz,
  ADD COLUMN pending_locality_id uuid REFERENCES taxonomy.localities (id),
  ADD COLUMN pending_pincode text CONSTRAINT ck_branches_pending_pincode CHECK (pending_pincode ~ '^[1-9][0-9]{5}$'),
  ADD CONSTRAINT ck_branches_location_review_since
    CHECK ((location_review_reason IS NULL) = (location_review_since IS NULL)) NOT VALID,
  ADD CONSTRAINT ck_branches_contact_review_since
    CHECK ((contact_review_reason IS NULL) = (contact_review_since IS NULL)) NOT VALID;
UPDATE provider.branches SET location_review_since = updated_at WHERE location_review_reason IS NOT NULL;
UPDATE provider.branches SET contact_review_since = updated_at WHERE contact_review_reason IS NOT NULL;
ALTER TABLE provider.branches VALIDATE CONSTRAINT ck_branches_location_review_since,
  VALIDATE CONSTRAINT ck_branches_contact_review_since;
CREATE INDEX ix_branches_location_review_since ON provider.branches (location_review_since, id)
  WHERE location_review_reason IS NOT NULL;
CREATE INDEX ix_branches_contact_review_since ON provider.branches (contact_review_since, id)
  WHERE contact_review_reason IS NOT NULL;
DROP INDEX provider.ix_branches_location_review;
DROP INDEX provider.ix_branches_contact_review;
```

The foreign key follows `branches.locality_id`'s (to check). Additive: old code never reads the new columns, and no
flagged branch exists outside test databases before launch. (The pincode check copies `branches.pincode`'s, to
check against 0032.)

- **Writers:** the location writes and the contact write set `*_since = coalesce(*_since, now)` when they set a
  reason (a flag raised again keeps its place in the list), and clear it with the reason.
- **A waiting locality (the gap):** when the point goes to `pending_*`, the new `locality_id` and `pincode` go to
  `pending_locality_id` and `pending_pincode`, and the public ones stay. `FollowAnchorAsync` then has nothing to
  follow until staff clear the flag. A later owner patch while the flag is up replaces every `pending_*` column
  together. The owner's read (API-40.7) shows the pending values as today's `locationUnderReview` does (to check
  what it shows now).

### 26.3 The lists (`GET`, Provider module, `AdminBranchReviewEndpoints`)

Both: `StaffAccess.ModeratorOrPlatformAdmin` (a live staff role and the staff factor, ST-091), `Cache-Control:
no-store`, oldest flag first, keyset cursor on `(since, id)` signed as the verification queue's, 50 a page,
archived branches left out (their flag no longer matters: the branch answers 404 everywhere).

- `GET /v1/admin/branch-locations?cursor=` (§8a). Each item:
  - `branchId`, `branchName`, `businessId`, `businessName`, `status`, `locationType`, `version`;
  - `reason`, `flaggedSince`;
  - `current`: the public point (`lat`, `lon`), `addressText`, `localityName`, `pincode`, `source` (null for a
    draft that has never had an unflagged point);
  - `proposed`: the waiting point, `addressText`, `localityName`, `pincode`, `source`, `accuracyM` (for a DRAFT, the
    flagged public columns);
  - `distanceMetres` between them (null without both);
  - `recentChanges`: the last 5 rows of `branch_location_changes` (`occurredAt`, `source`, `movedMetres`,
    `reason`, `byOwner`: whether the actor still holds the business's OWNER role, never a name or phone).
  - A SERVICE_AREA_ONLY branch never has a public point, and its private address and point are never shown here
    (LOC-05, DB-02.1): to check whether any rule can flag one; if none can, the list can't hold one.
- `GET /v1/admin/branch-contacts?cursor=`. Each item: the branch and business fields above, `reason`,
  `flaggedSince`, the branch's current public phones, and the last 5 `branch_contact_changes` (`occurredAt`,
  `previousPhones`, `byOwner`) with the count in the last 30 days.

Public points and public phones only: staff see what the public sees, plus what the owner proposed for the public.
Coordinates at full precision (they are, or will be, public), never logged (ARC-09.1).

### 26.4 The decisions (`POST`, with `Idempotency-Key` and `If-Match: <branch version>`)

- `POST /v1/admin/branch-locations/{branchId}/decision {decision: "CLEAR" | "REJECT", note?: string ≤ 500}`.
  - **CLEAR:** a PUBLISHED branch takes the waiting point, address text, source, accuracy, locality and pincode;
    `location_confirmed_at` as the owner's write would set it (`OWNER_GPS` → now); then `FollowAnchorAsync`; the
    flag and every `pending_*` column cleared; one `BranchUpdated` naming `publicLocation` (and `serviceAreas` when
    a radius moved), so search and the web refresh follow. A DRAFT branch keeps its point and loses the flag, and
    can be published; no event (a draft's writes send none, slice 4a).
  - **REJECT:** a PUBLISHED branch drops every `pending_*` column and keeps its public location; no event (nothing
    public changed). A DRAFT branch's flagged point, address text, source and accuracy are cleared too, so the
    owner must set a location again; its locality and pincode stay (they are the owner's address, not the point).
  - Both: the flag and `location_review_since` cleared; `admin.audit_events` in the transaction (ARC-05), new
    actions `BRANCH_LOCATION_CLEARED` and `BRANCH_LOCATION_REJECTED`, category `MODERATION`, target `BRANCH`,
    `ReasonCode` = the flag's reason, `ReasonText` = the note (masked by the audit writer), diff: status, reason,
    `movedMetres` (no coordinates, no address).
- `POST /v1/admin/branch-contacts/{branchId}/decision {decision: "CLEAR", note?}`: clears `contact_review_reason`
  and `contact_review_since`; audit `BRANCH_CONTACT_REVIEW_CLEARED`, `MODERATION`, diff: the 30-day count. No event:
  the phones were public already. What staff do with a hijacked phone is §26.8 q6.
- **Who and in what order** (as `VerificationDecider`): 404 `not_found` for no branch, an archived one or one not
  flagged now; 403 `conflict_of_interest` when the caller holds any role on the business
  (`IStaffQueries.HoldsBusinessRoleAsync`, OPS-01.3); 428 without `If-Match`; 412 `version_conflict` when the
  version moved (the owner patched again: staff must look at the new proposal). Locks: the business `FOR SHARE`,
  then the branch `FOR NO KEY UPDATE` (the order every branch write uses, slice 4a), checks after the locks.
  State, event and audit commit together (CS-47).
- **The owner** sees the outcome on their branch read (no flag, the new or the old location). A notification to the
  owner is not in this slice (§26.8 q7).

### 26.5 The admin console (`web/src/app/(console)/admin/branches/`)

English only, as the console. "Branches to check" on the admin home, beside the verification queue.

- `/admin/branches`: two tables, "Shop locations" and "Phone changes", oldest first, "Show more" by cursor; the
  verification queue page's states (loading, empty "Nothing to check", refusal through `RefusalNotice`, guest
  sign-in link).
- `/admin/branches/locations/{branchId}` and `/admin/branches/contacts/{branchId}`: the item, the decision buttons
  with a note field, and the answer (done, 412 "The owner changed it since you opened it; reload", 403 "You can't
  decide your own business's branch").
- **No map (ADR-13):** coordinates as text, the distance in metres, and a link per point that opens
  openstreetmap.org at the point in a new tab (§26.8 q3).

### 26.6 Concurrency and privacy

- Resources: one connection and one transaction per request; no cache, lock or background work beyond the row locks.
- Race: an owner's patch and a staff decision on one branch: both lock the branch row, the second sees the other's
  version (412 for staff, or the owner's write lands on a cleared flag and is checked afresh). A test holds the
  owner's transaction and checks the decision waits, then answers 412 (CS-48).
- Two staff deciding one branch: the second gets 412 (version) or 404 (no longer flagged).
- Logs: ids and reason codes only; no point, address, phone or note.

### 26.7 Tests and breaks

- Unit: the decision rules (order of refusals), the DTO's distance and null cases.
- Integration: each list's order and paging, archived and unflagged left out, a draft's and a published branch's
  CLEAR and REJECT (columns, `BranchUpdated` or none, audit row), the radius moved by CLEAR, the waiting locality
  and pincode (the gap's fix: public row unchanged until CLEAR), `*_since` kept on a second flag, conflict of
  interest, 404/412/428, the race above, the staff factor (403 without it), BOLA (a provider token gets 403/404).
- Web: both pages and their states, the decision form, the refusals (Vitest, 100 %).
- Breaks: every guard above.

### 26.8 Questions for the reviews

1. **Architect:** the `*_since` columns and indexes (0055); moving the locality and pincode into `pending_*` (the gap)
   and its effect on `FollowAnchorAsync`; the endpoints in Provider beside the verification queue; If-Match plus
   Idempotency-Key on a decision.
2. **Security:** staff seeing the proposed point and address text (public data, proposed) and the previous phones;
   `byOwner` instead of an actor id; the conflict-of-interest rule; the audit's contents; and slice 3's open question
   on how long `previous_phones` is kept (developer notes): this list is what reads it.
3. **Architect and security:** an openstreetmap.org link per point in the console. ADR-13 forbids an in-app map and
   any Google Maps API; a link that leaves the console for OSM's own site draws nothing in it.
4. **UX:** the console pages' wording and states (English only).
5. **Search-relevance (no review needed unless asked):** CLEAR sends `BranchUpdated`, which reindexes the branch.
6. **Product owner:** the phone flag's only action is CLEAR. Should staff also be able to hide the branch, or should
   a hijack go to a support case (D038's support-reviewed exception), or is that a later story?
7. **Product owner:** should the owner be told the decision (a notification, `NOT`), and in which story?
8. **Product owner:** the developer notes say slice 5's staff pages are the only place to see an archived branch's
   history, including a suspension (DEC-051 item 4). This plan shows flagged branches only. Is a staff branch
   history page in this slice, or in the admin story that builds branch search for staff?

## 27. Architect review (slice 5 design, 2026-12-18)

**Verdict: APPROVE WITH CHANGES**

**Summary.** The slice is the right size, and its shape (Provider endpoints beside the verification queue, a `*_since` column per flag, the staff decision under the branch-write lock order) fits the module. I checked its claims against the code, and four need correcting before the build:
- **The gap is narrower than §26.1 says.** A pending patch does write `locality_id` and `pincode` to the public row at once (`BranchService.cs:100`, `:201-213`, which runs before `BranchLocationWrites.WriteAsync`). But only `locality_id` is public: `v_public_branches` has no pincode (0054:25). No radius moves while a point waits. `FollowAnchorAsync` anchors a HYBRID branch on `public_point`, which waits too (`ServiceAreaWrites.cs:24`). A STOREFRONT can't have service areas (`ServiceAreaRules.cs:29`). A SERVICE_AREA_ONLY branch is never flagged, since `PlaceAsync` needs a `publicLocation`.
- **The status split is wrong.** HIDDEN and SUSPENDED branches fall through it, and through them there is a way around the MOVED_FAR rule (F1).
- **The migration's foreign key and pincode check don't match 0032** (F2).
- **The list's cursor isn't signed today** (F6).

On question 1: the `*_since` columns, moving the locality into `pending_*`, the Provider placement, and If-Match plus Idempotency-Key are all sound, with F2 to F8 applied. On question 3: the openstreetmap.org link is allowed (Follow-ups).

What I traced, per request:
- **Resources:** one pooled connection, one transaction and two row locks (the business `FOR SHARE`, then the branch `FOR NO KEY UPDATE`). This is the order used by patch, contacts and service areas (`BranchAccess.cs:43-49`) and by publish (business `FOR NO KEY UPDATE`, then branch). The claim decider takes the business row last, so it can't hold a branch while waiting for the business. No deadlock pair found. Locks end at commit or rollback on every path.
- **No in-memory state:** no in-process lock, cache, static or background task.
- **Across processes:** API replicas meet only at the row locks. The worker sees the decision only through the outbox after commit.
- **Idempotency:** the key is reserved and stored on separate short connections, before and after the handler. They are not nested inside its transaction.
- **Migration:** `SqlMigrator` applies files in ordinal filename order, each in its own transaction with a 30 s `lock_timeout`, and records them by full name (`Database.cs:78`). The two 0054 files (and the two 0051 files) already run in a fixed order, and 0055 is free.

### Findings (most severe first)

- **F1 [MAJOR] §26.4; `BranchService.cs:179`, `BranchLocations.cs:150`: decide by "has a pending point", not by status. Also close the bypass through HIDDEN.**
  - **The bypass:** `isPublished` is `Status == PUBLISHED`, so a HIDDEN or SUSPENDED branch's new point is written to the public columns, and MOVED_FAR is never checked. An owner (or a hijacker with the OWNER role) can unpublish, move the shop any distance, and publish again with no staff check. The change limit only catches the 4th move. This is a hole in S-1 that already exists.
  - **What the plan misses:** a PUBLISHED branch with a waiting point that is then unpublished is HIDDEN with `pending_*` set, and the plan handles only PUBLISHED and DRAFT. A REJECT that clears the public point of a flagged HIDDEN storefront breaks `ck_point_by_type` (0032:71-73) and answers 500.
  - **Required change:**
    - Every status except DRAFT takes the waiting-point path. MOVED_FAR applies to every status except DRAFT.
    - CLEAR and REJECT branch on `pending_public_point IS NOT NULL`. The "flagged in place" path is DRAFT only.
    - `BranchUpdated` is sent only when the branch is PUBLISHED, as §16.2 already says.
    - Add tests for HIDDEN with a waiting point (CLEAR and REJECT), and for unpublish, move far, publish (expect `location_under_review`).
    - Send this to security-privacy before the build. (S-1, LOC-05, CS-47)
- **F2 [MAJOR] §26.2 migration 0055: the foreign key and the pincode check.**
  - **Foreign key:** `branches.locality_id` has no foreign key (0032:57), and no provider table references `taxonomy.*` today. Provider reads localities only through `taxonomy.v_public_localities` (ARC-02.3). A cross-module foreign key would be the first. Drop it: the patch already checks the locality through the view (`BranchService.cs:142-144`).
  - **Pincode:** 0032's check is `'^5[0-9]{5}$'` (Bengaluru), not `'^[1-9][0-9]{5}$'`. Copy 0032's pattern.
  - **New check:** these columns are set and cleared together. Add `CHECK (num_nulls(pending_public_point, pending_locality_id, pending_pincode, pending_location_source) IN (0, 4))` next to `ck_branches_pending_has_reason`. (ARC-02, ARC-08.4, ReqSec/03 names)
- **F3 [MAJOR] §26.2 "Writers": every path that sets or clears a reason must also set or clear its `*_since`, or the new checks answer 500 (23514).** Paths to cover:
  - `WritePublicSql`: the owner's own unflagged patch clears the reason and the waiting columns, so it must also clear `location_review_since`, `pending_locality_id` and `pending_pincode` (`BranchLocationWrites.cs:46-54`).
  - `WritePendingSql`.
  - `BranchRows.TouchAsync`: `contact_review_since` follows `coalesce(@reason, …)` (`BranchRows.cs:98-105`).
  - Both decisions.
  - Archive: clear both flags and the waiting columns too, so the partial index and the "archived left out" filter agree. Today archive leaves them (`BranchPublicationService.cs:153`).
  - Required: one integration test per path, including an owner patch that clears its own flag. (CS-47)
- **F4 [MINOR] §26.1: correct the gap text.** Only the public locality changes early. The pincode is not public. No radius moves while a point waits; the radius moves on CLEAR, for HYBRID only. Moving the locality and pincode into `pending_*` is still right: it stops a public relabel, and REJECT then leaves a consistent row. Required change: the REJECT test asserts both the locality and the pincode.
- **F5 [MINOR] §26.4 CLEAR's event: use `BranchEventWriter.ChangedByPatch(before, after, areasFollowed)`** (`BranchEvents.cs:40-52`). It names `location`, `locality` and `serviceAreas`. `publicLocation` is not a `BranchChangedFields` value, and CLEAR changes the locality too. (EVT-09)
- **F6 [MINOR] §26.3: "signed as the verification queue's" is wrong.** The verification queue's cursor is a plain `ticks_id` (`VerificationQueue.cs:204-217`), with no signature. Use the same format and say so (staff-only keyset, invalid cursor → 400 `invalid_cursor`), or decide to sign both.
- **F7 [MINOR] §26.3: the per-row reads must not run once per row.** `recentChanges` (the last 5) and `byOwner` should not be read per row. Use one `LATERAL` (or window) query per page for the changes. Make one `Identity.Contracts` call with the set of actor ids, inside the list's connection. (repeat of lesson: Ask once for a set)
- **F8 [MINOR] §26.4: the error order should match how it will be built.** 1. The staff policy (401/403). 2. `Idempotency-Key` missing → 400. 3. 428 at the endpoint, before the service, as `AdminVerificationEndpoints.cs:94`. 4. Body validation (400). 5. Under the locks: 404 (no branch, archived, or not flagged now), then 403 `conflict_of_interest`, then 412. A second staff member, or an owner whose patch cleared the flag, gets 404, so the console shows 404 as "Already decided or changed; reload", not as an error.
- **F9 [MINOR] §26.4: define what If-Match plus Idempotency-Key does, and the answer.** The idempotency hash covers the method, the path and the body only, not If-Match (`Idempotency.cs:189-198`). Only 2xx answers are stored, after commit, outside the transaction. The decision's safety comes from If-Match and the "flagged now" check, not from the key: a crash between commit and storing the key makes a retry answer 404 or 412 instead of the stored 200, and nothing is applied twice. Required: the console makes one key per opened version of an item, never one per page. Define the answer (200 with the branch's new `version` in the body, since ETag isn't replayed, or 204).
- **F10 [MINOR] §26.2 "the owner's read":** today `LocationReviewDto(Reason, Pending)` carries only the waiting point and address text (`Branches.cs:74`, `BranchRows.cs:42-44`). The owner sees the old `localityId` and `pincode` with the new point. Required: add the waiting `localityId`, `pincode` and `source` to `locationReview`. State that a patch's defaults come from the public row (`BranchRequestRules.cs:44-46`), so a waiting point is replaced only by a new `publicLocation`. Test a name-only patch while a point waits (the waiting columns are kept) and a `localityId`-only patch (400).
- **F11 [MINOR] `BranchService.cs:100-101`: a patch with a location moves `version` by 2.** `UpdateTextsAsync` and the location write are two UPDATEs, and `trg_branches_touch` bumps the version on each (0001:30, 0032:76). This slice rewrites both statements, so fold the locality and pincode (public or waiting) into the location write as one UPDATE. The decision must be one UPDATE on `branches`; `FollowAnchorAsync` updates `service_areas` only. Add a test that asserts +1. (repeat of lesson: One request moves a row's version once)
- **F12 [MINOR] §26.2 migration mechanics:**
  - `NOT VALID` then `VALIDATE` buys nothing here: the migrator runs the file in one transaction, which already holds ACCESS EXCLUSIVE from the `ALTER TABLE`. Add the columns, backfill, then add the checks (validated).
  - The backfill fires the touch trigger, bumping `version` and `updated_at` on every flagged row, twice for a branch with both flags. Use one `UPDATE … SET location_review_since = CASE …, contact_review_since = CASE … WHERE either reason IS NOT NULL`. `updated_at` in `SET` reads the old value, so the "since" is right. Harmless before launch; say so in the file.
  - The two `DROP INDEX` statements are fine: nothing in the code names the old indexes.
- **F13 [MINOR] §26.6: name the race tests.** Planned: owner patch against decision. Add decision against decision (the second gets 404); decision against publish (publish's business `FOR NO KEY UPDATE` makes the decision wait); decision against unpublish (F1's HIDDEN path). Each uses `DatabaseLocks.WaitUntilBlockedByAsync` to prove the wait, and says what the business `FOR SHARE` holds off: a claim decision's or publish's lock on the business row, so the business and the conflict-of-interest check stay stable. (CS-48, repeat of lesson: A lock is named for what it blocks)

### Follow-ups (non-blocking)

- **Question 3 (the OSM link): allowed.** ADR-13 forbids an in-app map, map SDKs, tiles and any Google Maps API. A plain outbound link to openstreetmap.org draws nothing in the console and calls no API. Use `https://www.openstreetmap.org/?mlat=…&mlon=…#map=18/…/…` with invariant-culture numbers, `target="_blank"` and `rel="noopener noreferrer"`. Security confirms sending a point and a staff IP to OSM is acceptable. Record it as an ADR-13 note: staff console only, never a customer surface (customers keep the Directions deep link).
- **Service-area-only branches are never reviewed.** Changes to their locality and private point have no review rule, and their radius follows the locality at once. Security should decide whether that needs a flag; it is outside this slice.
- **`previous_phones` retention (question 2):** the contact list's 30-day count and last 5 changes read `branch_contact_changes`. A later purge must keep 30 days at least, and the list's test must run with it. (repeat of lesson: For a rule that is computed from stored rows)
- **Optional check:** `status = 'DRAFT' OR location_review_reason IS NULL OR pending_public_point IS NOT NULL` would pin F1 in the schema. Only test databases hold rows that break it.
- **Question 8 (the staff history page):** answered by the product owner. An archived branch's flags are cleared by archive (F3), so this list never shows them.

## 28. Security review (slice 5 design, 2026-12-18)

**APPROVE WITH CHANGES** (`Docs/security/reviews/ST-051.md`, "Slice 5"). No CRITICAL or HIGH finding.

- **S-13 (MEDIUM, slice 5):** the waiting locality and pincode also clear when the owner patches back to a near
  point. A check keeps the pending point, locality and pincode together. CLEAR checks the region again and follows the
  anchor. Nothing public reads `pending_*`.
- **S-14 (MEDIUM, slice 5):** conflict of interest also covers a pending claim and authorship of the flagged changes
  in the window. Cite 01 "Platform staff vs business roles" and J10, not OPS-01.3.
- **S-15 (MEDIUM, product owner before launch):** the decisions protect the public point, not the account. A
  one-time phone hijack is never flagged. Recommended: tell the owners of every phone change and flagged location,
  and add a "suspected takeover" path that can hide the branch and restore the phones. Until then, the console tells
  staff to escalate, not mark as checked.
- **S-16 (LOW):** each decision takes a staff reason code (OPS-01.3). File the phone clear under `OWNERSHIP`.
- **S-17 (LOW):** send `actorRole` (OWNER, BRANCH_MANAGER or NONE, as now) instead of `byOwner`.
- **S-18 (LOW):** in 0055, a service-area-only branch can have no pending point, pending address text, pending
  locality or location flag. The LOC-05.3 scanner covers both lists.
- **S-19 (LOW, before launch):** keep `previous_phones` 90 days, then blank them and keep the row. They are held
  while a phone flag or support case is open. The period goes to OD-11 and legal.
- **S-20 (LOW):** the OSM link is allowed: numbers only, `noopener noreferrer`, nothing embedded.

Q2 (what staff see, the audit) and q3 (the OSM link) are answered in the review.

## 29. UX review (slice 5 design, 2026-12-18)

**Verdict: APPROVE WITH CHANGES.** The plan in §26.5 matches the console's conventions: client-rendered pages, the verification queue's states, `RefusalNotice`, captioned tables and "Show more". Five changes are needed before code. Most come from reusing verification code whose copy is about claims, and from what happens to the page after a decision. The console is English only. Strings go in a new `components/admin/branches/labels.ts`, as `verification/labels.ts` does, with the same `TODO(R0, ST-053)` for `t()`.

**Findings**

- **[MAJOR] `RefusalNotice` speaks of claims and cases (`verification/labels.ts` REFUSAL_TEXT, RETRY_LABELS).** Used as it is, a 412 would say "The claim changed since you opened it. Reload the case", and a 403 would say "You are part of this claim…". Wrong words about the thing being decided mislead staff. → Give `RefusalNotice` a `texts` prop (and retry labels), or move it to `components/admin/` with a text map for each page. Use the branch copy in the table below. The sign-in and authenticator links stay as they are.
- **[MAJOR] After a decision, reloading the item answers 404.** Once the flag is cleared, the item is no longer "flagged now" (§26.4). The verification page's `reload()` after a decision would replace the success message with "not found". → On a 2xx, don't re-read. Replace the form with the outcome: a heading "Decision saved" with `tabIndex={-1}`, and move focus to it. Under it, one sentence on what changed (copy below) and the link "Back to branches to check". The 404 copy is only for opening an item that someone else already decided.
- **[MAJOR] "CLEAR" and "REJECT" are not labels.** "Clear" could mean clear the location, and REJECT does different things to a draft and to a published branch (§26.4). → Name the action by its outcome, change the wording for drafts, and confirm before sending (as "Link the claim" in `CaseActions` does). Use radio buttons in a fieldset with the legend "Decision". The first press of "Save decision" shows a `role="status"` sentence describing the consequence and turns the button into "Confirm". Changing the choice or the note resets the confirmation. A CLEAR on a published branch goes live at once, and neither choice can be undone from the console.
- **[MAJOR] One page, two tables, independent states.** §26.5 gives one empty message, "Nothing to check", for the page. → Each table is its own `<section aria-labelledby>` with an `<h2>`, and has its own loading, empty, refusal and "Show more" state. A refusal or an empty list in one must not hide the other. A page-level "Nothing to check" appears only when both lists are empty.
- **[MAJOR] Phone changes: the only action needs to say what it doesn't do.** The phones are already public (§26.1). Staff must not think "Mark as checked" approves or hides anything. → Use the label and consequence text below. If the product owner adds a hide or support-case action (§26.8 q6), this page is reviewed again.
- **[MINOR] The reason labels from §12 need fixing.** "Address not checked" is wrong: for `GPS_UNCHECKED` it is the GPS that wasn't checked, because the address lookup was down. "4th change this month" is wrong too, because the window is 30 days. "Moved over 300 m" hard-codes a configurable limit: the distance goes in its own column. Use the labels below. An unknown code shows as itself (`labelOf`).
- **[MINOR] The note: staff-only, and required where it matters.** The API allows an optional note (§26.4), while §12 asked for a required one. The owner never sees it (no notification, §26.8 q7). → Label it "Note for the audit log (staff only)". Make it required, at least 10 characters, for "Keep the current location" and "Remove the flagged location", and optional otherwise. Allow at most 500 characters. Add the hint "Don't paste phone numbers or addresses." The error sits under the field (`aria-invalid` and `aria-describedby`, as `DecisionForm` does).
- **[MINOR] Two points without a map (ADR-13).** Show the points in a comparison table, not as prose. The coordinates are text with 5 decimals (about 1 m). The distance is "{n} m" under 1,000 m and "{n.n} km" from 1,000 m. Each OSM link has visible text naming the point and the new tab, with `target="_blank" rel="noopener noreferrer"`. A visible "(opens in a new tab)" serves sighted users and screen readers alike. There is no icon-only link and no aria-label that differs from the visible text (WCAG 2.5.3). URL: `https://www.openstreetmap.org/?mlat={lat}&mlon={lon}#map=18/{lat}/{lon}`. A point that is null shows "None" and no link.
- **[MINOR] `byOwner` is false for a manager and for a former owner alike.** → Show "The owner" or "Not the current owner", never "Someone else".
- **[MINOR] Draft and published branches need context at the top of the item.** A one-line note says what customers see now (copy below), so staff know what they are deciding.
- **[MINOR] Admin home link.** Add `<li><Link href="/admin/branches">Branches to check (shop locations and phone changes)</Link></li>` after the verification queue.

**Accessibility (WCAG 2.1 AA)**

- Each table has a `<caption>`, `<th scope="col">` headers, and the branch cell as `<th scope="row">` containing the link, as on the queue page.
- Loading states use `aria-busy="true"` text. Refusals use `role="alert"`. "Decision saved" and the confirmation sentence use `role="status"`.
- After "Show more", focus stays on the button, or moves to the first new row when the button disappears. When the button is pressed while a load is running, it is disabled and reads "Loading…".
- The decision button is disabled while sending and reads "Saving…".
- Nothing is shown by colour alone. Reasons, draft or published status, and the source of each point are all words.
- Dates use `en-IN`, `Asia/Kolkata`, `dateStyle: "medium"`, `timeStyle: "short"`, as the queue's `DUE` does.

**Copy (English, exact)**

Lists page `/admin/branches`

| Element | Copy |
|---|---|
| h1 | Branches to check |
| Intro | Shop locations and phone changes that need a staff check, oldest first. |
| Guest | [Sign in] to check branches. |
| Session loading | Loading… |
| h2 / caption (1) | Shop locations / Shop locations waiting for a check, oldest first |
| Columns (1) | Branch · Business · Status · Reason · Moved · Flagged on · Changes in 30 days |
| Loading / empty (1) | Loading shop locations… / No shop locations to check. |
| h2 / caption (2) | Phone changes / Phone changes waiting for a check, oldest first |
| Columns (2) | Branch · Business · Phones now shown · Flagged on · Changes in 30 days |
| Loading / empty (2) | Loading phone changes… / No phone changes to check. |
| Both empty | Nothing to check. |
| More | Show more / Loading… |
| Moved, null | Not measured |

Labels

| Code | Label |
|---|---|
| `MOVED_FAR` | Moved far from the current location |
| `GPS_FAR_FROM_ADDRESS` | Phone GPS far from the address |
| `GPS_UNCHECKED` | Phone GPS not checked (address lookup was down) |
| `CHANGE_LIMIT` | 4th location change in 30 days |
| `PHONE_CHANGE_LIMIT` | 4th phone change in 30 days |
| `PUBLISHED` / `DRAFT` | Published / Draft (not published) |
| `OWNER_GPS` | Owner's phone GPS (±{accuracyM} m) |
| `GEOCODED_ADDRESS` | Looked up from the address |
| `byOwner` true / false | The owner / Not the current owner |

Location item `/admin/branches/locations/{branchId}`

| Element | Copy |
|---|---|
| Back link | Back to branches to check |
| h1 | {branchName}, {businessName} |
| Facts (`dl`) | Reason: {label} · Flagged on: {date} · Status: {status} |
| Context, published | Customers see the current location until you decide. |
| Context, draft | This branch isn't published. It can't be published until you decide. |
| h2 / caption | Locations / The current and the proposed location |
| Table columns | (blank) · Current location · Proposed location |
| Table rows | Address · Locality · Pincode · Coordinates · Source · Map |
| Map links | Open the current location in OpenStreetMap (opens in a new tab) / Open the proposed location in OpenStreetMap (opens in a new tab) |
| No point | None |
| Distance (below the table) | The proposed location is {distance} from the current one. |
| h2 / caption | Recent location changes / The last 5 location changes |
| Columns | When · Source · Moved · Reason · Made by |
| Fieldset legend | Decision |
| Published: CLEAR / REJECT | Use the proposed location / Keep the current location |
| Draft: CLEAR / REJECT | Accept the location / Remove the flagged location |
| Note | Note for the audit log (staff only) (required / optional) · hint: Don't paste phone numbers or addresses. |
| Note errors | Choose a decision. / Say why, in at least 10 characters. |
| Button | Save decision → Confirm → Saving… |
| Confirm: use the proposed location | Customers will see the proposed location straight away, and search will update. Press Confirm to save. |
| Confirm: keep the current location | The proposed location will be dropped and customers keep seeing the current one. Press Confirm to save. |
| Confirm: accept (draft) | The owner can publish the branch with this location. Press Confirm to save. |
| Confirm: remove (draft) | The flagged location will be removed. The owner must set a location again before publishing. Press Confirm to save. |
| Done (h2, focused) | Decision saved |
| Done line | The proposed location is now shown. / The current location stays. / The owner can now publish the branch. / The flagged location was removed. |

Phone item `/admin/branches/contacts/{branchId}`

| Element | Copy |
|---|---|
| h1 | {branchName}, {businessName} |
| Facts | Reason: 4th phone change in 30 days · Flagged on: {date} · Changes in 30 days: {n} |
| Context | These phones are already shown to customers. Marking this as checked only removes it from the list. |
| h2 / caption | Phones / The phones customers see now |
| h2 / caption | Recent phone changes / The last 5 phone changes |
| Columns | When · Phones before the change · Made by |
| Button | Mark as checked → Confirm → Saving… |
| Confirm | The phones stay as they are, and this branch leaves the list. Press Confirm to save. |
| Done | Decision saved. This branch is no longer in the list. |

Refusals (branch text map for `RefusalNotice`)

| Refusal | Copy |
|---|---|
| `changed` (412) | The owner changed this branch since you opened it. Reload it and decide again. Button: Reload the branch |
| `conflict-of-interest` (403) | You hold a role on this business, so you can't decide its branch. |
| `forbidden` (403) | You don't have the role for this. Ask a Platform Admin. (as now) |
| `factor-required` | [Enter your authenticator code] to continue. (as now) |
| `not-found` (404) | This branch no longer needs a check. Someone may have decided it, or the owner archived it or changed it back. |
| `invalid` (400/422) | Something in the form isn't valid. Check the decision and the note. |
| `unavailable` | The service isn't answering. Try again in a moment. Button: Try again |
| `signed-out` | [Sign in] to continue. (as now) |

A 428 (missing `If-Match`) is a bug in the page, not something staff can fix: map it to `unavailable` and log it.

**Checked against lessons.md:** no lessons recorded yet. Nothing here touches customer trust labels. No private address, private point or service-area branch appears (§26.3).

## 30. Product owner (slice 5 design, 2026-12-18)

Sources read: §8a, §16.1, §26; DEC-046, DEC-047, DEC-050, DEC-051; ReqSec/01 §1 (ID-04.3, INV-08), §4.4, §4.5, §4.9, §7 (RPT-02.2, RPT-02.3), §10 (NOT), §12 (OPS-01.x); 02 §4.4 (SCR-AD-*); 03 API-90.7, API-90.14, API-90.15, API-90.16; 06 ADR-01; ST-052 and ST-090 designs; backlog ST-053, ST-070, ST-071, ST-081, ST-408; developer notes (slices 3 and 4a).

**Q6. Should staff be able to do more than CLEAR a phone-change flag (hide the branch, open a support case under D038's exception), or is that a later story?**
Recommendation: in slice 5 the phone flag's only action is CLEAR, as §26.4 plans. For a branch that looks hijacked, staff use actions that already belong to other R0 stories:
- **Suspend the branch or business:** API-90.14 (`POST /v1/admin/branches/{id}/suspend`, admin with step-up, reason code and typed reason, OPS-01.3, RPT-02.3). This is ST-081's.
- **Lock a compromised account:** API-90.15. Also ST-081's.
- **Put back a correct phone:** the moderation "edit factual field" correction (RPT-02.2, RPT-02.3, API-90.7 `APPLY_CORRECTION`, contact source `REPORT_CORRECTION`). This is ST-071's.

The flag's detail page should say in plain words what to do when the change looks wrong ("suspend the branch from the business page"). Once ST-081 builds Business 360 (SCR-AD-13), the page links there. CLEAR stays a separate step for when staff are satisfied.

D038's support-reviewed exception does not apply. It covers ownership transfer only (01 §4.9, ID-04.3, V2-OWN-03), it is R4 (ST-408) behind `ownership.supportException`, and it needs four-eyes review (OPS-01.4). Using it for a phone dispute would bend INV-08.

Classification: **Gap → PROPOSED, needs the owner.** 01 §4.5 asks only for a "moderator review flag" and names no action. DEC-050 decided the flag, not the remedies.
Release and story: R0. CLEAR is ST-051 slice 5. Suspension and account lock are ST-081 (whose notes already require a suspension to send `BranchUpdated`). Phone correction is ST-071. Add one note to ST-081: SCR-AD-13 must show a branch's open review flags, and the slice 5 detail page links to it.

**Q7. Should the owner be told the staff decision (NOT), and in which story?**
Recommendation: yes for location decisions, no for the phone flag.
- **Location (CLEAR or REJECT):** slice 5 writes an outbox event in the decision transaction (for example `BranchLocationReviewDecided`: branch id, decision, reason code). It carries no coordinates, address, phone or staff note (01 §10.2 Privacy). ST-052 (`ClaimLinked`) and DEC-047 Q8 set the same pattern: the event is written now and delivery comes later. A REJECT matters most, because the owner must set the location again and a draft can't be published until they do.
- **Delivery:** the in-app message (01 §10.2 step 3, category `MODERATION`, EN and KN templates) comes with the story that builds notification delivery. ST-052 and DEC-047 name ST-070 for that, but ST-070's backlog row lists only reviews. The owner should confirm which story owns the in-app inbox and record it on that row. Push is R3 (ST-302) and SMS/WhatsApp are R3 (ST-303), so neither is R0.
- **Until delivery exists:** the owner sees the result on their branch read (the flag gone, the new or the old point) and in ST-053's dashboard. ST-053 should show "location not accepted, set it again" after a REJECT, in EN and KN.
- **Phone CLEAR:** no message. Nothing changed for the owner. A suspension is notified by ST-081's action, not here.

Classification: **Gap → PROPOSED, needs the owner.** NOT-01/02 define the pipeline and the `MODERATION` category, but no document says this decision is notified. The outbox-now, deliver-later split is the owner's own precedent (DEC-047 Q8).
Release and story: R0. The event and its payload test are ST-051 slice 5. The in-app delivery belongs to the story the owner names as owning notification delivery (ST-070 on current records; the backlog row needs correcting). Push is R3 (ST-302). The new event name goes into 03 through ST-086.

**Q8. Is a staff branch history page (including archived and suspended branches, DEC-051 item 4) in slice 5, or in the admin story that builds staff branch search?**
Recommendation: not in slice 5. Slice 5 lists flagged branches only and leaves archived ones out (§26.3). The history page belongs to ST-081. OPS-01 puts "user/business lookup & suspension" and the "audit log viewer" in the admin console. 02 §4.4 gives them SCR-AD-13 Business 360 (lifecycle, management state) and SCR-AD-18. The ST-090 design moved the audit viewer (API-90.16) to ST-081, and ST-081 owns suspension (API-90.14).

Add to ST-081's acceptance criteria:
- Business 360 lists every branch of a business, archived ones included (PROV-04.3, "history retained").
- Each branch shows its status, suspension and archive history from the audit rows, its `branch_location_changes` and `branch_contact_changes`, and its slice 5 decisions.
- A service-area branch's private address is shown only under OPS-01.2's `SENSITIVE_DATA_VIEWED` audit, as LOC-05 requires.

Then change the developer-notes lines that say slice 5's pages are "the only place" to see this so they name ST-081.

Classification: **Specified** for where it belongs (OPS-01, SCR-AD-13, SCR-AD-18, ST-090 design §3). **Provisional** for archived branches being included: PROV-04.3 and DEC-051 item 4 imply it, but no screen spec says so. That detail needs the owner's confirmation.
Release and story: R0, ST-081 (Epic 8).

One inconsistency for the owner: ST-052 and DEC-047 say notification delivery comes with ST-070, but ST-070's backlog row covers only reviews. No R0 story row clearly owns the in-app notification inbox.

## 31. Slice 5: changes after the reviews and the owner's answers (2026-12-18)

The owner's answers (DEC-053): q6 the phone flag's only action is "mark as checked"; suspending, locking an account
and putting back a phone are ST-081's and ST-071's. q7 the owner is told a location decision: slice 5 writes the
event, ST-070 delivers the in-app message. q8 a branch's full history (archived and suspended included) is ST-081's
Business 360. ST-070 owns the in-app notification inbox (its backlog row says so now).

**The waiting location (architect F1, F4, F10, F11; security S-13, S-18):**
- **Every status but DRAFT waits.** A HIDDEN or SUSPENDED branch's flagged point goes to `pending_*` like a
  PUBLISHED one's, and MOVED_FAR is checked for every status but DRAFT. That closes the unpublish, move, publish
  bypass of S-1 (architect F1; a hole since slice 1). A DRAFT's flagged point stays in the public columns, as now.
- **The locality and pincode wait with the point** in `pending_locality_id` and `pending_pincode`. Corrected gap
  (F4): only the public locality changed early (the pincode isn't public), and no radius moved while a point waited.
- **One UPDATE per request** (F11): the texts and the location (public or waiting) are one statement, so a patch
  moves `version` by 1. A test asserts it.
- **The owner's read** (`locationReview`) adds the waiting `localityId`, `pincode` and `source` (F10). A patch's
  defaults come from the public row, so only a new `publicLocation` replaces a waiting one; a `localityId`-only patch
  while a point waits is refused (400).

**Migration 0055 (F2, F12, S-13, S-18):** `location_review_since`, `contact_review_since`, `pending_locality_id`
(no foreign key: Provider reads localities through `taxonomy.v_public_localities`, ARC-02.3) and `pending_pincode`
(`'^5[0-9]{5}$'`, as 0032). Columns first, one backfill `UPDATE` with `CASE` for both "since" columns (it moves
`version` once, harmless before launch), then the checks, validated: each reason with its "since"; `num_nulls(
pending_public_point, pending_locality_id, pending_pincode, pending_location_source) IN (0, 4)`; a SERVICE_AREA_ONLY
branch has no pending column and no location flag. The new `(since, id)` partial indexes replace the two
`(updated_at, id)` ones.

**Writers (F3):** `WritePublicSql` (an owner's patch that ends their own flag clears every pending column and the
"since"), `WritePendingSql`, `BranchRows.TouchAsync` (the contact "since"), both decisions, and archive, which now
clears both flags and the waiting columns. One integration test per path.

**The lists (F6, F7, S-17, S-18):** the cursor is the verification queue's plain `ticks_id` keyset, not signed
(staff only; a bad cursor → 400 `invalid_cursor`). One query per page reads the last 5 changes (`LATERAL`), and one
`Identity.Contracts` call takes the page's actor ids. `actorRole` (`OWNER`, `BRANCH_MANAGER` or `NONE`, as now)
replaces `byOwner`. The location list leaves out SERVICE_AREA_ONLY branches; neither reader touches
`branch_private_addresses`.

**The decisions (F5, F8, F9, S-13, S-14, S-16):**
- Body: `{decision, reasonCode, note?}`. Location: CLEAR with `LOCATION_CONFIRMED` or `OWNER_CONFIRMED`; REJECT with
  `LOCATION_NOT_CONFIRMED`, `SUSPECTED_TAKEOVER` or `OTHER`. Phones: CLEAR with `PHONES_CONFIRMED`. The note (≤ 500)
  is required for every REJECT and for `OTHER`, at least 10 characters (UX §29).
- CLEAR and REJECT act on `pending_public_point IS NOT NULL`; the "flagged in place" path is DRAFT's only. CLEAR
  checks again under the lock that the point is in `BLR` and the locality public, writes the location in one UPDATE,
  then `FollowAnchorAsync`. A PUBLISHED branch's CLEAR sends `BranchUpdated` from `BranchEventWriter.ChangedByPatch`
  (`location`, `locality`, `serviceAreas` as they changed); other statuses send none.
- Every location decision also writes a new outbox event, `BranchLocationReviewDecided` (branch and business ids,
  the decision, the staff reason code, the flag's reason; no point, address, phone or note), for ST-070's in-app
  message (DEC-053). No consumer yet. A phone CLEAR writes none.
- **Security S-15 (DEC-053 item 5):** every phone change writes `BranchPhonesChanged` (branch and business ids, the
  number of phones before and after, whether it raised the flag) and a newly flagged location writes
  `BranchLocationFlagged` (ids, the flag's reason); never a phone, point or address. ST-070 tells every OWNER.
- Conflict of interest (S-14; 01 "Platform staff vs business roles", J10): an ACTIVE role on the business, a pending
  claim on it (as `CaseParticipants`), or being the actor of any change on this branch in the last 30 days.
- Refusal order (F8): the staff policy; `Idempotency-Key` missing → 400; `If-Match` missing → 428 at the endpoint;
  the body → 400; then, under the locks, 404 (no branch, archived, or not flagged now), 403 `conflict_of_interest`,
  412 `version_conflict`.
- The answer is 200 `{branchId, version}` (F9). If-Match and the "flagged now" check make a decision safe; the key
  only replays a stored 200. The console makes one key per opened version of an item.
- Audit: location decisions `BRANCH_LOCATION_CLEARED` and `BRANCH_LOCATION_REJECTED` under `MODERATION`; the phone
  clear `BRANCH_CONTACT_REVIEW_CLEARED` under `OWNERSHIP`, beside `BRANCH_PHONES_CHANGED`. `ReasonCode` is the staff
  code; the diff holds the flag's reason, the status, `movedMetres` and the 30-day count; the note goes through the
  masking writer.

**Races (F13):** owner patch against decision (412), decision against decision (404), decision against publish (the
decision waits on publish's business lock), decision against unpublish (the HIDDEN path). Each proves the wait with
`DatabaseLocks.WaitUntilBlockedByAsync`. The business `FOR SHARE` holds off a claim decision's and publish's lock on
the business row, so the business and the conflict check stay stable.

**The console (UX §29, S-15, S-20):** UX §29's copy and structure as given: two independent sections, outcome-named
choices with a confirm step, a focused "Decision saved" instead of a reload, a branch text map for `RefusalNotice`,
the staff reason codes as a choice. The phone page adds, until ST-081: "If this looks like a takeover, don't mark it
as checked. Leave it in the list and tell a Platform Admin." The OSM link per S-20 (numbers only, `noopener
noreferrer`). ADR-13 note: an outbound OSM link in the staff console only, never a customer surface.

**Open, not in this slice:**
- **S-19 (before launch):** keep `previous_phones` 90 days, then blank them by a retention job (period to OD-11 and
  legal). Developer notes.
- **Service-area-only branches** have no review rule for their locality or private point (architect follow-up):
  for security, later.

## 32. Slice 5 as built (2026-12-18)

Built as §31, with these differences:
- **Single-item reads.** `GET /v1/admin/branch-locations/{branchId}` and `GET /v1/admin/branch-contacts/{branchId}`
  answer one item in its list item's shape, from the list's own SQL filtered by id (404 when not flagged now,
  archived, or, on locations, SERVICE_AREA_ONLY). The item pages read them instead of paging the list.
- **0055 also replaces `ck_point_by_type`:** a DRAFT or ARCHIVED branch may have no point, because REJECT of a draft
  flagged in place removes its point and archiving it must still succeed.
- **REJECT removes the point in place only for a DRAFT.** A non-draft flagged in place (a row from before slice 5)
  only loses the flag.
- **CLEAR answers 422 `coverage_outside_service_region`** after the 412 check when the waiting point is outside `BLR`
  or its pending locality is no longer public.
- **`BranchPhonesChanged` is written for each counted change** (a verified business replacing phones it had, the
  changes the 30-day rule counts), not for a first phone or an unverified business's change.
- **Conflict of interest by authorship** counts the branch's location and phone changes in 30 days (the two change
  tables), the changes that can raise these flags.
- **Audit:** `actor_role` is `MODERATOR` or `PLATFORM_ADMIN`; the diff is `{count, status, flagReason, movedMetres}`.
- **A point without a source** (saved before 0051) is accepted by the console and shown "Not recorded".
- **The console's own copy** where UX §29 gave none: HIDDEN and SUSPENDED branches, the reason codes' labels, and
  `actorRole` as "The owner", "A branch manager", "No role now". The phone page always sends `PHONES_CONFIRMED`.
  For ux-localization's next pass.
- **Guard breaks:** the lists' `location_type <> 'SERVICE_AREA_ONLY'` filter can't be broken by a test, as
  `ck_branches_service_area_no_pending` already refuses a location flag on such a branch; it stays as a second
  guard. The note rule's `|| reasonCode == OTHER` was removed: OTHER is a REJECT code, so it never changed the answer.
