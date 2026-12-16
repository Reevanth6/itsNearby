# ST-051 Branch creation: shop location without a map, service areas, privacy: design

Story: ST-051 (PROV-04, ADR-13.1, ADR-13.3, LOC-05, D008, INV-03). Requirements: 01 §4.4 and J06; 03 §2
(`provider.branches`, `branch_private_addresses`, `service_areas`, `branch_contacts`), DB-02.1–02.3, §4.5 (the
permission model), API-40.6–40.9, API-40.6a, API-40.13, API-40.14, EVT-09; 06 ADR-06, ADR-13.1 steps 1–4; 07 SD-2,
SD-3, SQ-8; DEC-018, DEC-024, DEC-041. Status: DRAFT, for the architect, security and UX reviews and the owner's
answers in §10 before any code.

Out of scope, with the story that owns it: hours, special hours and live status writes (API-40.10–40.12, ST-053);
the provider dashboard screens (ST-053) and Android provider mode (ST-054); offers and their documents (ST-060, which
also pages a branch's offers when a branch changes, below); the branch-phone OTP (`BRANCH_PHONE_VERIFY`, ST-053 with
the contacts screen); the least-privilege `provider_private` database role (launch item D6, ST-084); the moderator
screen for flagged locations (§10 q4).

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

Each slice is its own PR, to 100 % coverage, with its own reviews. Nothing reaches search before slice 4, so slices
1–3 change no public answer.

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
  `location_confirmed_at`, `location_review_reason` (`GPS_FAR_FROM_ADDRESS`, `CHANGE_LIMIT`; null when none), and a
  foreign key on `private_address_id`. Listed for the 03 §2 update in ST-086.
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
  geocoded address, the branch is saved with `location_review_reason = GPS_FAR_FROM_ADDRESS` (§10 q4).
- **Change limit:** a 4th location change in 30 days is saved with `CHANGE_LIMIT`; a PUBLISHED branch keeps its old
  public point until a moderator clears it (§10 q4). Limits in config (`Provider:Location:*`).
- **Branches per business:** `Provider:MaxBranchesPerBusiness` (50, OD-12) → `422 branch_limit_reached`, counted under
  the business row's lock (`FOR NO KEY UPDATE`) so two creates can't pass together.
- Patch takes `If-Match` (`412 version_conflict`); create takes an `Idempotency-Key`.

## 6. Geocoding (slice 2, API-40.6a)

`POST /v1/provider/geo/geocode-address {line1, landmark?, localityId, pincode}` → `{point, confidence, source}`.
`PhotonGeocoder` calls our self-hosted Photon (`Adapters:Geocoder:Photon:BaseUrl`) with a timeout, retry and circuit
breaker and the `external_calls_total` metric (ARC-06), restricted to the `BLR` bounding box; a result outside the
chosen locality's boundary gets low confidence, and with no result the locality's centroid comes back with
confidence 0 (the client asks for GPS). 20 calls per user per day. Locally and in CI the fake answers. Running Photon
(its image and the India extract) is infrastructure: §10 q2.

## 7. Service areas and contacts (slice 3)

- `PUT …/service-areas {areas: [{kind: LOCALITIES, localityIds} | {kind: RADIUS, radiusKm}]}` replaces the set in one
  transaction. LOCALITIES: 1–30 localities, each with a mapped boundary (`422 locality_boundary_missing`, 07 SQ-8);
  coverage is the union of their boundaries. RADIUS: 1–25 km (01 §4.4; 03 allows 0.5 km, the stricter rule wins);
  the centre is never the client's: a HYBRID branch's public point, or for SERVICE_AREA_ONLY the centroid of the
  locality holding the private point, else a 1 km grid cell (DB-02.2), and at least 2 km there.
- Coverage is clipped to the `BLR` boundary (outside parts trimmed, `trimmed: true` in the answer); fully outside →
  `422 coverage_outside_service_region`. Clipping bounds the location cells the indexer writes (DEC-024): Bengaluru
  holds about 100 geohash5 cells.
- POLYGON is refused for R0 (`400`): a drawn polygon needs a map (ADR-13), §10 q3.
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
- The web's profile page refreshes on `BranchUpdated` (DEC-041): a worker consumer calls the web's revalidate route
  with a shared secret; §10 q5.

## 9. Concurrency and privacy

- Create counts branches under the business lock; patch, service areas, contacts and publish lock the branch row
  (`FOR NO KEY UPDATE`) and check `version`. Race tests for two creates at the limit and a patch against a publish.
- The private address is decrypted only for OWNER and BRANCH_MANAGER of that branch (API-40.7); logs carry no
  address, point or coordinates beyond 3 dp of public points (ARC-09.1).
- LOC-05.3: the privacy scanner test grows to cover the new provider DTOs' public counterparts, events and the search
  document of a SERVICE_AREA_ONLY branch.

## 10. Questions for the owner and the reviews

1. **Slicing (owner):** four slices as §2 (recommended), or one PR.
2. **Geocoding (owner, architect, devops):** A. build the Photon adapter now with the fake locally and in CI, and run
   Photon (a container with the India OSM extract, about 2 GB) from ST-084's deployment (recommended); B. also run
   Photon in the local stack now (a large download: needs your go-ahead to install); C. R0 without address
   geocoding: GPS at the shop, else the locality's centroid with "~" distances.
3. **POLYGON service areas (owner):** refused in R0, since drawing needs a map (recommended), or accepted as GeoJSON
   from an import.
4. **Flagged locations (owner, security):** a far GPS point or a 4th change in 30 days is saved with a review reason;
   until a moderator clears it a published branch keeps its old point. The moderator screen comes with the reports
   queue (ST-071) (recommended), or this story adds a list to the admin console.
5. **Web refresh (owner, architect):** the revalidate hook in slice 4 (recommended), or keep the 300 s cache alone
   until ST-053.
6. **Architect:** the permission check's shape and where it lives (Provider, reading `identity` through a
   contract), the business lock for the branch limit, and the branch source.
7. **Security:** the private address's encryption and who sees it, the radius centre, the generalisation tolerance,
   and the GPS-far and change-limit rules against hijacking a location.
8. **UX:** error copy for the new codes (`location_accuracy_too_low`, `branch_limit_reached`,
   `locality_boundary_missing`, `public_location_not_allowed`) in EN and a KN draft (DEC-031).
