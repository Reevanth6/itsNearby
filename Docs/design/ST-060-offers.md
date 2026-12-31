# ST-060 Offers: price types, free-text unit, stock, batches, confirmations and freshness: design

Story: ST-060 (CAT-01, CAT-02, CAT-06, 01 §5.1–§5.4, 08 §2, §4 G-1 and G-3, §5). Requirements: 03 §3.4
(`catalog.catalog_items`, `offers`, `offer_price_history`, `offer_stock_confirmations`,
`offer_service_confirmations`), §3.13, §3.15 (`catalog.v_public_offers`), §4.5, API-50.3–50.6, API-50.8, API-50.11,
API-21.1–21.3, EVT-15, SM-05; 07 SD-5, SD-6, SD-7, SR-4; 05 NFR-02.2, NFR-13; ENT-01; INV-03, INV-04, INV-06; LOC-05;
SRCH-05.1; DEC-018, DEC-024, DEC-032. The backlog row's follow-ups: EVT-15 and the offer document source (DEC-018),
the retention of `search.search_index_state` rows (ST-030 review), the exact-model path on `identity_key` (ST-032,
07 SD-5), the perf documents with a shop's shape (ST-034 review, DEC-024).

Status: APPROVED design (DEC-052, 2026-12-18): the owner accepted every §21 recommendation. Was DRAFT (2026-12-18), reviewed: two architect reviews, each APPROVE WITH CHANGES (§22, §22b), and the
security-privacy review, APPROVE WITH CHANGES (`Docs/security/reviews/ST-060.md`, S-1..S-16, one HIGH: S-13). Every
finding is applied: factual errors in place, the rest in §23, which overrides earlier sections where they differ.
Waiting for the owner's answers (§21) before any code. Branch `st-060-design`.

Out of scope, with the story that owns it:
- CAT-03 templates and API-50.1/50.2 (ST-202, R2); CAT-04/05 imports and API-51.* (ST-201, R2); offer images and
  `mediaIds` (ST-203, R2).
- Promotions, API-50.9, CAT-07's promotion expiry (ST-061).
- One-tap daily reconfirmation, API-50.7 bulk confirm, API-50.10 freshness centre and the freshness reminders
  (EVT-19, ARC-04.8 "daily 09:00 IST") (ST-062).
- Category rules beyond what an offer needs now: credentials, pre-moderation, outcome-claim moderation, the "Not a
  government office" label (ST-064). §11 lists what this story applies.
- Screens: the provider catalog list and offer editor (SCR-WP-09/10, SCR-MP-06; ST-053, ST-054), the profile's
  catalog section (SCR-MC-07; ST-042/ST-043 follow-ups). §19 says what each needs from this API.
- Staff actions on offers (suspend, correct): the moderation stories (ST-071, ST-103).

## 1. What exists today

- **Catalog module:** an empty shell (`CatalogModule` registers nothing; `CatalogEvents` has only its module name).
  No `catalog` table exists: the schema is created by 0001 and nothing else.
- **Provider (ST-050, ST-051 slices 1–4c):** businesses, branches, service areas, contacts; publish, unpublish,
  archive; `BranchUpdated` (EVT-09) on every write to a public branch; `provider.v_public_branches` (0054) with
  `category_ids`, `branch_version`, `business_version`. Permissions: `ProviderScope` maps `IProviderRoles` (Identity
  contract) to two permissions only, `business.profile.edit` and `branch.profile.edit`: OWNER has all, a
  BRANCH_MANAGER `branch.profile.edit` on its branch, a draft's creator both while the business is unverified and has
  no OWNER. `BranchAccess` checks first on an unlocked read (404 to anyone else, before validation), then locks the
  business (`FOR SHARE`, or `FOR NO KEY UPDATE` for create and publish), then the branch (`FOR NO KEY UPDATE`), and
  checks again with the version (412).
- **Identity:** `identity.role_assignments` has OWNER, BRANCH_MANAGER, CATALOG_EDITOR and a `permissions[]` column;
  `ProviderRole` carries only the role and branch. Staff roles and invitations are ST-102 (R1); until then business
  roles other than OWNER are granted by ops SQL. R0 ships "owner and branch manager" (06 R0).
- **Taxonomy:** `category_profiles` (0013; 08 §2: allowed price types, stock tracked, directory only, restricted,
  promotions), `attribute_definitions` (sarees, classes), `freshness_policies` (0004 defaults, 0015 groceries stock
  2 d and class fees 90 d). The snapshot serves the effective profile (`GET /v1/categories/{id}`) and Search's
  `CategoryFreshness` (inherited from the nearest ancestor, else the default).
- **Search (ST-030..ST-035, ST-051 4b):** `search_documents` has every offer column 03 §3.13 lists (price type and
  amount, stock, the three confirmation timestamps, `valid_until`, `identity_key` with `ix_sd_identity`), but no
  price unit, no range maximum and no minimum hours. `ix_sd_branch (branch_id)` exists (0034). The writer locks `search_index_state` rows, then
  `branch_availability` rows, then writes documents; a document the source no longer has is deleted, and its state
  row is kept for good. `BranchDocumentSource` is the only source. Cards compute freshness at query time
  (`FreshnessLabels`: FRESH up to the window, AGING up to twice it, STALE after; never confirmed or not MANAGED is
  STALE) and print `price {type, amount?, currency, confirmedAt, freshness}` and `stock {status, confirmedAt,
  freshness}`. `BranchAvailabilityWriter` updates a branch's documents `WHERE branch_id = …` through `ix_sd_branch`.
- **Profiles (ST-040):** `offersPreview` is always `[]`.
- **Perf (ST-034):** `perf/data/search-documents.sql` (shape version 4) writes synthetic OFFER and BRANCH documents
  directly; about 4 offers a branch, each offer at a point of its own, 72 % of documents are branches. `run.sh`
  already counts `catalog.offers` (absent today, so 0).
- **Shared rules to reuse:** `ContactText` (DEC-032, phone/email/chat-link text), `Idempotency` filter, If-Match
  handling with 428/412 as in the branch endpoints, `OutboxWriter`, `IAuditLog`, `JobScheduler`,
  `platform.forbid_mutation` (append-only tables), `platform.touch_row`.

## 2. Where the documents disagree, and what this design follows

| Topic | Sources | Followed here | Why |
|---|---|---|---|
| Offer statuses | 01 §5.1 `ARCHIVED`; 03 §3.4 and SM-05 `EXPIRED`, `REMOVED`, `SUSPENDED` | 03 | 03 names are authoritative |
| Price unit | 03 DDL: an enum `PER_ITEM…PER_LITRE` and `ck_hourly_unit`; 03 API-50.4, 01 §5.2 and 08 G-1 (approved 2026-11-27): free text 1–20 characters, optional Kannada | Free text (§4) | Approved decision; API-50.4 already says so |
| Description length | 01 ≤ 2000; 03 ≤ 4000 | 2000 in the API, the 03 CHECK in the table | Stricter rule wins, as ST-051 did with the radius |
| Amount ceiling | 01 ≤ 10,000,000.00; 03 CHECK ≤ 9,999,999,999.99 | 1 crore in the API | Stricter wins |
| Range maximum | 01 `amount_max ≥ amount`; 03 `> amount` | `>` | A range "₹299–₹299" says nothing |
| Brand / model length | 01 import ≤ 60 / ≤ 80; 03 ≤ 80 / ≤ 120 | 60 / 80 in the API | Stricter wins |
| Freshness states | 01 FRESH/AGING/STALE; 03 card FRESH/AGING/STALE; 02 UX-DS-03 `fresh/stale/expired/unknown`; 00 Fresh, Stale, Expired, Unknown | §7; owner Q1 | One server rule, two vocabularies |
| When stale | 01 "> 2 × window"; 03 `hide_claim_after` column (seeded 2 × window except the default stock: 72 h and 7 d) | 2 × window, as search does today; owner Q2 | Already built and tested in search |
| Default stock window | 01 §5.4 7 days; 03 72 h (seeded) | 72 h as seeded; owner Q2 | Stricter for INV-06; ST-086 lists it |
| Money in JSON | API-01.1 string decimal; the built search card and both clients use a number | Number, as built; owner Q12 | One shape across answers |
| HOURLY's unit | 08 G-1 (approved 2026-11-27) and API-50.4: a unit may be typed on HOURLY, "defaults to hour"; Q3 proposes "always hour" | The table allows a unit on HOURLY (08); the API enforces Q3's answer (A-7, B-7) | Q3 changes an approved decision, so the owner decides; no migration either way |
| MRP, HOURLY minimum hours, batches, offer attributes, Kannada title override | 01 §5.2, 08 G-3; not in 03 DDL | Columns added (§3), listed for ST-086 | 01 and 08 require them |

Every other name follows 03 exactly. Additions are listed in §3 for ST-086 to copy into 03.

## 3. Data model (migrations 0056, 0059 and 0060)

The next free number was 0055 when this was written; ST-051 slice 5 took it on `main` (2026-12-18), so every number
here and in the reviews below is one higher than first written: slice 1 adds 0056 (Catalog tables), slice 2 adds
0059 (`v_public_offers`), slice 3 adds 0060 (search). (Renumbered 2026-12-19: ST-053 slice a2 took 0057 and slice b0a 0058; the reviews below keep the numbers they were written with.) Each is forward-only and additive (ARC-08.4); an applied migration is never edited, so each slice brings its own.
§23 adds columns and changes CHECKs and triggers listed here (A-3, A-7, A-11, S-6, S-15).

**0056 (Catalog, slice 1):**

- `catalog.catalog_items` exactly as 03 §3.4 (generated `search_vector`, its indexes, `ux_items_identity`), with the
  `touch_row` trigger. ST-060 writes only provider-local items (`origin = 'PROVIDER'`, `owner_business_id` set).
  An item is **never updated** by an offer write (CAT-01, §9.4): a change to what identifies an item points the offer
  at another item.
- `catalog.offers` as 03 §3.4, with these changes:
  - `price_unit text CHECK (char_length(price_unit) BETWEEN 1 AND 20)` replaces the enum CHECK (08 G-1);
    `price_unit_kn text CHECK (char_length(price_unit_kn) BETWEEN 1 AND 20)`;
  - `ck_hourly_unit` is replaced by `ck_unit_needs_amount CHECK (price_type IN ('FIXED','STARTING_AT','HOURLY') OR
    (price_unit IS NULL AND price_unit_kn IS NULL))` (QUOTE has no unit; the CHECK keeps 08 G-1's approved rule, and
    the API enforces owner Q3's answer on HOURLY, A-7)
    and `ck_unit_kn_needs_unit CHECK (price_unit_kn IS NULL OR price_unit IS NOT NULL)`;
  - added: `title_override_kn text CHECK (char_length(title_override_kn) <= 200)`;
    `mrp_amount numeric(12,2)` with `ck_mrp CHECK (mrp_amount IS NULL OR (price_amount IS NOT NULL AND
    mrp_amount >= price_amount))` (01 §5.2, products only in the API);
    `price_min_hours smallint CHECK (price_min_hours BETWEEN 1 AND 24)` with
    `ck_min_hours_hourly CHECK (price_min_hours IS NULL OR price_type = 'HOURLY')` (01 §5.2);
    `attributes jsonb NOT NULL DEFAULT '{}'` (the offer's own, non-identity attributes, §9.4);
    `batches jsonb NOT NULL DEFAULT '[]'` with `ck_batches_array CHECK (jsonb_typeof(batches) = 'array' AND
    jsonb_array_length(batches) <= 10)` (08 G-3);
  - every other column, CHECK and index as 03: `ux_offer_branch_item_active`, `ux_offer_branch_sku`,
    `ix_offers_branch_status`, `ix_offers_item_status`, `ix_offers_expiry`. **Not** `ix_offers_stock_fresh`: its key
    is `stock_confirmed_at`, so every stock confirmation would be a non-HOT update for an index only the reminder
    sweep reads; ST-062 adds it with that sweep, measured.
  - `touch_row` trigger.
- `catalog.offer_price_history` and `catalog.offer_stock_confirmations` as 03 (`price_unit` there is free text, no
  CHECK), each append-only (`platform.forbid_mutation`, DB-00.14), with `price_unit_kn` added to the history.
- `catalog.offer_service_confirmations` (named in 03 §1.3, no DDL): `id uuid PRIMARY KEY, offer_id uuid NOT NULL,
  branch_id uuid NOT NULL, actor_user_id uuid NOT NULL, source text NOT NULL CHECK (source IN
  ('MANUAL','ONE_TAP','IMPORT','ADMIN')), confirmed_at timestamptz NOT NULL DEFAULT now()`, index
  `(offer_id, confirmed_at DESC)`, append-only. Shaped as `offer_stock_confirmations`.
- `taxonomy.category_profiles.are_batches_allowed boolean` (NULL inherits; the platform default row `false`), set
  `true` on the Classes & learning cluster's root categories (owner Q9). The default-complete CHECK gains it.

**`catalog.v_public_offers` (slice 2, migration 0059, 03 §3.15):** the allowlist every public reader uses, written once (developer
lesson "every statement of a read batch applies the same visibility rule, written once"): offers `PUBLISHED`,
`valid_until IS NULL OR valid_until > now()`, the item active, **and** the branch in `provider.v_public_branches`
(a Catalog view reading Provider's public view, ARC-02.3). Columns: offer id, `branch_id`, `business_id`,
`catalog_item_id`, the item's `category_id`, `kind`, `brand`, `model`, `identity_key`, title
(`coalesce(title_override, canonical_name)`), Kannada title (`coalesce(title_override_kn, canonical_name_kn)`),
attributes (`item.attributes || offer.attributes`), description and its Kannada, the price columns (type, amount,
maximum, unit and its Kannada, minimum hours, MRP, `price_confirmed_at`), `stock_status`, `stock_confirmed_at`,
`service_details_confirmed_at`, `valid_until`, `batches`, `published_at`, `updated_at`, the offer's `version` and the
branch's `branch_version`, `business_version`, `management_status`. **Not:** `sku`, `stock_quantity` (provider-only,
§5), `import_job_id`, any actor id, anything of the branch's location (readers that need it take it from
`v_public_branches` themselves, §13).

**0060 (Search, slice 3):** `ALTER TABLE search.search_documents ADD COLUMN price_max_amount numeric(12,2),
ADD COLUMN price_unit text, ADD COLUMN price_unit_kn text, ADD COLUMN price_min_hours smallint` (no index, so
freshness and price writes stay HOT-able; A-12), and a one-off `DELETE` of `search_index_state` rows whose document
no longer exists (§13.4), under `SET LOCAL lock_timeout` as 0034 does. No new index: `ix_sd_branch (branch_id)`
already exists (0034, not partial), and the branch reindex reads a branch's at most 1,001 indexed ids through it,
unsearchable ones included, and sorts them.

Listed for ST-086 (03 §3.4, §3.13, §3.15): the price-unit change, the added offer columns, the
`offer_service_confirmations` DDL, `are_batches_allowed`, the four search columns, the view's columns, and the
additions and error codes of §23.

## 4. Price types and the unit (CAT-02, 01 §5.2, 08 G-1)

| `priceType` | Amount | Maximum | Unit | Other | Display (clients) |
|---|---|---|---|---|---|
| `FIXED` | required | — | optional | `mrp` (products) | "₹2,499", "₹1,500 / month" |
| `STARTING_AT` | required | optional, > amount | optional | — | "Starting from ₹299" + "Final price depends on job"; "₹299–₹999"; "Starting at ₹18 / sq ft" |
| `HOURLY` | required | — | none (always "hour", owner Q3) | `minHours` 1–24 | "₹400 / hour" |
| `QUOTE` | none | none | none | — | "Price on request — call for quote"; no number ever |

- Amounts: 0 < amount ≤ 10,000,000.00, at most 2 decimals (a third → 400, never rounded); INR only
  (`currency` is not taken from the client). Field codes: `required_for_price_type` (03 §4.2 example),
  `price_forbidden_for_quote`, `range_requires_starting_at`, `range_not_above_amount`, `mrp_below_amount`,
  `mrp_products_only`, `min_hours_hourly_only`, `unit_not_allowed` (QUOTE, HOURLY).
- **Unit** (G-1): after NFKC and trimming, 1–20 characters; letters of any script, digits, spaces and `. / - ²`;
  not digits only; no URL-shaped text (`://`, `www.`, a dotted domain) and nothing `ContactText` refuses
  (`contact_details_not_allowed`, DEC-032). The Kannada unit only with an English one. It is shown in the
  request's language when the Kannada exists, else the English (not translated, G-1). Price filter and sort compare
  the amount only (unchanged in search).
- **Category rule (08 §2):** the price type must be in the category's effective `allowed_price_types`; an empty list
  means the category takes no offers at all (§11). **Kind rule (01 §5.2):** a PRODUCT offer takes FIXED, QUOTE or
  STARTING_AT (STARTING_AT for variants is PROVISIONAL in 01; the profile governs, owner Q4); HOURLY is services only.
  A SERVICE offer takes all four. Failing either → 422 `price_type_not_allowed`.
- **Price history (01 §5.2, API-50.5):** every write that names a price field appends `offer_price_history` with the
  whole price (type, amount, maximum, unit, Kannada unit): `SET` on create, `CHANGED` when any value differs,
  `RECONFIRMED` when they are equal or through confirm (§7); source `MANUAL`. It sets `price_confirmed_at = now()`
  (server time). A write that names no price field touches neither.

## 5. Stock (01 §5.3)

- Only a PRODUCT offer whose category's effective `is_stock_tracked` is true takes stock fields; otherwise
  `stockStatus` or `stockQuantity` → 400 `stock_not_applicable` (03 import code `stock_not_applicable_to_service`
  for services). Q3 pharmacies have `is_stock_tracked = false` already (DEC-012), so no per-medicine stock.
- `stockStatus` ∈ IN_STOCK, LOW_STOCK, OUT_OF_STOCK, ON_ORDER, UNKNOWN. A stock-tracked product needs one to be
  published (`stock_missing`, owner Q8); UNKNOWN is an allowed, explicit answer and is never shown as available.
- `stockQuantity` (optional, 0–1,000,000) is the provider's own note (semantics PROVISIONAL, OD-07): it is in the
  provider DTO only, never in a public answer, event or search document.
- Setting `stockStatus` appends `offer_stock_confirmations` (source `MANUAL`) and sets `stock_confirmed_at = now()`.
  Stock is shown as current only while FRESH (§7); `availabilityConfirmed` stays search's rule (fresh and IN or LOW).

## 6. Class batches (08 G-3)

- `batches[]`, at most `Catalog:MaxBatchesPerOffer` (10), only on SERVICE offers whose category's effective
  `are_batches_allowed` is true (else 400 `batches_not_allowed`). Each batch: `days` (1–7 distinct of
  `MON…SUN`), `startTime` and `endTime` ("HH:mm", Asia/Kolkata, end after start on the same day), `ageGroup?` and
  `level?` (the codes of the class attribute definitions: `UNDER_5…ALL_AGES`, `BEGINNER…ALL_LEVELS`, DEC-012 §6),
  `note?` (≤ 100 characters, `ContactText` applies).
- Information only (D001, INV-01): no booking, seats, enrolment or capacity field; nothing about a batch is
  searchable or filterable. Changing batches is a change to the service details (§7).

## 7. Confirmations and freshness (CAT-06, 01 §5.4, 07 SD-6, SM-05)

**Timestamps.** Each of price, stock and service details has its own `*_confirmed_at`, set only by the server,
only by a write that states that fact: price fields (§4), stock fields (§5), or, for a SERVICE offer, a change to
its description, its Kannada description, attributes or batches (the service details), owner Q7. Changing only the
title, SKU or validity touches none (CAT-06, API-50.5). Live status keeps its own (Provider).

**Confirm (API-50.6).** `POST /v1/provider/offers/{id}/confirm {fields: [PRICE|STOCK|SERVICE_DETAILS], stockStatus?,
stockQuantity?}` with an `Idempotency-Key` and an optional `If-Match` (412 when stale; one-tap clients send it so
nobody confirms values they didn't see). It sets the named timestamps to now and nothing else, except a
`stockStatus` given with STOCK. PRICE appends a `RECONFIRMED` history row (QUOTE too: "price on request" still
holds); STOCK appends a stock confirmation; SERVICE_DETAILS a service confirmation. A field that doesn't apply
(STOCK on a service, SERVICE_DETAILS on a product) → 400. Allowed in DRAFT, PUBLISHED, PAUSED and EXPIRED; refused
(422 `business_unmanaged`) when the business isn't MANAGED (API-50.6).

**States: one rule, computed at read time, never stored (07 SD-6; SM-05 "derived, not a state").** A new pure
function `OfferFreshness` in `Catalog.Contracts` (as `BranchNames` is shared from `Provider.Contracts`) replaces
Search's `FreshnessLabels`; Search's cards and ranking, Catalog's public and provider answers all call it, with the
windows from Taxonomy's `CategoryFreshness` (inherited per 01 §5.4):

| State | When | Who sees it |
|---|---|---|
| `FRESH` | confirmed, age ≤ window | everyone |
| `AGING` | window < age ≤ 2 × window ("Confirmed 9 days ago — may have changed") | everyone |
| `STALE` | age > 2 × window, **or** the business isn't MANAGED (01 §5.4 "or unmanaged") | everyone |
| `UNKNOWN` | never confirmed (the timestamp is null) | provider answers; public answers show it as `STALE` (owner Q1) |
| `EXPIRED` | the offer's `valid_until` has passed | provider answers (each field reads EXPIRED); public answers never list an expired offer |

Fields are independent (CAT-06 AC: stale stock and a fresh price show each as it is). Who moves them: nobody; the
clock does. The only stored move is the offer status `PUBLISHED → EXPIRED` (§8), and freshness reminders are
ST-062's.

**Where the window ends.** 2 × `fresh_for` (01 §5.4, as search does today), not `hide_claim_after`: today they
differ only for the default stock window (72 h fresh, 7 d hide, so 6 d vs 7 d). Owner Q2.

## 8. Offer states (SM-05) and the expiry job

```
create (publish=false) → DRAFT          create (publish=true, checks pass) → PUBLISHED
DRAFT | PAUSED | EXPIRED --publish--> PUBLISHED      PUBLISHED --pause--> PAUSED
PUBLISHED --valid_until passed (job)--> EXPIRED      any --DELETE--> REMOVED
PUBLISHED --moderation--> SUSPENDED --moderation--> PUBLISHED   (no endpoint in ST-060)
```

- **Publish checks** (all failures in `errors[]` of `422 invalid_state_transition`, as API-40.13 does):
  `stock_missing` (§5), `price_type_not_allowed` (the category's profile changed since), `category_not_available`
  (category hidden, directory-only or restricted, §11), `valid_until_passed`, and from EXPIRED
  `price_not_recently_confirmed` (SM-05 "new valid_until + reconfirm": the provider confirms, then publishes). The
  price semantics are the table's CHECKs, so they can't be broken by then. Publishing a PUBLISHED offer → 200,
  nothing written. SUSPENDED → 422 (only staff lift it).
- **Pause:** PUBLISHED → PAUSED; PAUSED → 200, nothing written; anything else → 422.
- **DELETE:** any status → REMOVED, `removed_at = now()`, 204. A REMOVED offer is gone from the provider API (404 on
  every endpoint, as an archived branch), and frees its SKU and item for the branch (the unique indexes exclude it).
- **The branch's own status doesn't limit offers:** a provider prepares offers on a draft branch; they reach the
  public only through `v_public_offers`, which requires the branch to be public. An archived branch's offers stay
  as rows, unreachable (404 through the branch) and never public; no cross-module write is needed.
- **Expiry job** `catalog.expire-offers` (worker, `default` queue, every `Catalog:Expiry:IntervalMinutes` = 5,
  ARC-04.8, single-run by dedup key per window): `SELECT … WHERE status = 'PUBLISHED' AND valid_until <= now()
  ORDER BY valid_until, id LIMIT @batch FOR NO KEY UPDATE SKIP LOCKED` (`ix_offers_expiry`; A-8, B-13), sets `EXPIRED`, bumps `version`, writes
  `OfferingChanged` per offer, in one transaction per batch of `Catalog:Expiry:BatchSize` (500), and queues the next
  batch when full. It takes only offer rows and never waits (SKIP LOCKED), so it can't be part of a lock cycle
  (§14); an offer locked by an edit is taken by the next run. Public answers don't wait for it: `v_public_offers` and
  search filter on `valid_until` at read time (03 §3.13).
- **`validFrom`** is not taken in ST-060 (400 `validation_failed`, field `validFrom`, code `not_available`): a
  start in the future would need a job at that moment for search; scheduled starts belong to promotions (ST-061).
  Owner Q11.

## 9. Provider API (03 §4.11)

All under the fallback policy (signed in, current consents). Every answer `Cache-Control: no-store` (drafts, SKU and
quantity are the business's own), and an `ETag` of the offer's version where one offer is returned.

| # | Endpoint | Permission | Idem | Version |
|---|---|---|---|---|
| API-50.3 | `GET /v1/provider/branches/{branchId}/offers?status&freshness&q&cursor&limit` | `catalog.offer.edit` | — | — |
| new | `GET /v1/provider/offers/{offerId}` (needed for the ETag; for ST-086) | `catalog.offer.edit` | — | ETag |
| API-50.4 | `POST /v1/provider/offers` | `catalog.offer.edit` on `branchId` | ✓ | — |
| API-50.5 | `PATCH /v1/provider/offers/{offerId}` | `catalog.offer.edit` | — | If-Match (428/412) |
| API-50.6 | `POST /v1/provider/offers/{offerId}/confirm` | `catalog.stock.confirm` | ✓ | optional If-Match |
| API-50.8 | `POST …/{offerId}/publish`, `POST …/{offerId}/pause`, `DELETE …/{offerId}` | `catalog.offer.edit` | — | If-Match (as the branch transitions, ST-051 §16.2) |
| API-50.11 | `POST /v1/provider/offers/copy` (slice 5) | `catalog.offer.edit` on both branches | ✓ | — |

### 9.1 Create (API-50.4)

`OfferUpsert { branchId, catalogItemId? | newItem?: {categoryId, kind, name, nameKn?, brand?, model?, gtin?,
attributes{}}, titleOverride?, titleOverrideKn?, description?, descriptionKn?, sku?, priceType, priceAmount?,
priceMaxAmount?, priceUnit?, priceUnitKn?, priceMinHours?, mrpAmount?, stockStatus?, stockQuantity?, attributes?{},
batches?[], validUntil?, publish: bool }`.

- Exactly one of `catalogItemId` and `newItem` (400). `templateId`, `validFrom` and a non-empty `mediaIds` → 400
  `not_available` (R2 / ST-061).
- `catalogItemId` must be an active item owned by **this business** (`owner_business_id`) or a platform item
  (`owner_business_id IS NULL`); anything else is `404 not_found`, the same as a missing one, so no business learns
  another's item names (BOLA, API-04.2).
- `newItem`: `name` 2–150 and `nameKn` ≤ 150 (NFKC, `ContactText`); `brand` ≤ 60, `model` ≤ 80, `gtin`
  `^[0-9]{8,14}$`; `categoryId` visible and taking offers (§11); `kind` PRODUCT or SERVICE matching the category
  (MIXED takes either); `attributes` validated against the category's effective definitions (types, enum values,
  required keys). The item is found or created by `(owner_business_id, identity_key)`:
  `identity_key = brand|model|categoryId|kind|key=value…` (lower-cased, NFKC, digits of every script folded to
  ASCII, spaces and punctuation removed from brand and model, identity attributes sorted by key; the model segment
  always ends with `|`) only when **both** brand and model are given, else
  `name:<normalised brand>|<normalised name>|<categoryId>|<kind>` (A-2; §23).
  Insert with `ON CONFLICT DO NOTHING`, then read; two branches creating the same item at once share it.
  When the found item's name differs from `name`, the offer stores it as `titleOverride`.
- `sku` 1–64 `[A-Za-z0-9._/-]`; unique per branch among offers not REMOVED (409 `conflict`, field `sku`).
- One active offer per item per branch (`ux_offer_branch_item_active`): 409 `conflict`, field `catalogItemId`.
- `titleOverride` 2–150, `description` ≤ 2000, their Kannada ≤ the same: NFKC, `ContactText` (DEC-032; a phone or
  link in an offer would pass the ADR-12 sign-in gate, as business text would).
- Branch limit: at most `Catalog:MaxOffersPerBranch` (1,000, ENT-01 PROVISIONAL) offers not REMOVED, counted under
  the branch lock (§14) → 422 `offer_limit_reached`.
- `publish: true` runs the publish checks (§8) on the new offer; on failure nothing is created (422 with
  `errors[]`). `201 ProviderOfferDto`, `Location`, `ETag`.

### 9.2 Read and list (API-50.3)

`ProviderOfferDto { id, branchId, businessId, catalogItemId, kind, categoryId, title, titleKn, titleOverride,
titleOverrideKn, brand, model, gtin, attributes, description, descriptionKn, sku, status, price {type, amount,
maxAmount, unit, unitKn, minHours, mrp, currency, confirmedAt, freshness}, stock? {status, quantity, confirmedAt,
freshness}, serviceDetails? {confirmedAt, freshness}, batches, validUntil, publishedAt, version, createdAt,
updatedAt }`, freshness in FRESH | AGING | STALE | UNKNOWN | EXPIRED (§7).

List: newest first (`ORDER BY id DESC`, UUIDv7), cursor on the id, `limit` ≤ 50 (API-01.4); REMOVED never listed;
`status` filters one status; `q` (1–60) matches the title, brand, model or SKU (ILIKE over the branch's at most
1,000 rows; the cap bounds it); `freshness=STALE_PRICE|STALE_STOCK|STALE_DETAILS` lists offers whose price, stock,
or (a service's) details are not FRESH (AGING, STALE, UNKNOWN or EXPIRED: what the provider should reconfirm). The
windows come from Taxonomy's snapshot and are passed to the query as parameters per category; no Catalog SQL reads
Taxonomy's tables (ARC-02.3). Added by ST-053 slice e0 (DEC-062): `categoryId` lists one category, and
`stockStatus` one stock status as the answer shows it (`UNKNOWN` also lists a product of a stock-tracked category
with no stock set); an unknown value of either is a 400 field error. Since DEC-062 the text rules also refuse what
SharedKernel's `VisibleText` refuses (controls, separators, format and blank-looking characters; line breaks pass in
descriptions; the Kannada joiners pass, and the link checks read across them), after the contact and link checks.

### 9.3 Patch (API-50.5)

Partial `OfferUpsert` without `branchId` and `publish`, with `If-Match` (428 without, 412 stale). Any field may be
set; `null` clears an optional one (`titleOverride`, `sku`, `validUntil`, `priceMaxAmount`, `priceUnit`, …). The
price is checked **as a whole** after merging (`priceType` changed to QUOTE with an amount left → 400; to change type
send the new type and its fields together), and any price field in the body counts as stating the price (§4). The
same for stock (§5) and the service details (§7). REMOVED → 404; SUSPENDED → 422 `invalid_state_transition` (the
provider may not edit around a moderation decision).

### 9.4 Branch independence (CAT-01)

Branches never share a mutable row: an offer write changes only its own offer and appends its own history. The item
is shared within the business only for identity (dedup and the exact-model path), and is never changed by an offer
write. A PATCH of `newItem`-level identity (`categoryId`, `brand`, `model`, `gtin`, or an identity attribute) finds
or creates the matching item and points the offer at it (409 when the branch already has an active offer for that
item); a PATCH of `kind` → 400 (create a new offer). The title, Kannada title and non-identity attributes live on the
offer (`title_override*`, `offers.attributes`), so renaming in one branch never renames another (CAT-01 AC).

## 10. Permissions, BOLA, idempotency and versions

**Permissions (03 §4.5, 01 §1.5).** `ProviderScope.Grants` gains the catalog permissions:

| Role | `catalog.offer.edit` | `catalog.stock.confirm` |
|---|---|---|
| OWNER | every branch of the business | every branch |
| BRANCH_MANAGER | its branch (`catalog.*`) | its branch |
| CATALOG_EDITOR | its branch | its branch |
| Draft creator (business unverified, no OWNER) | the draft's branches, only while the branch is not PUBLISHED (INV-04) | the same |
| Anyone else, staff included | 404 | 404 |

Delegated `permissions[]` overrides wait for ST-102 (R1): until then each role has its 03 §4.5 defaults, and
`ProviderRole` is unchanged. A caller who holds a role on the branch but lacks the permission (only possible after
ST-102) gets `403 forbidden`, since they already know the branch (as ST-051 §16.2); anyone without a role, 404.

**The contract Catalog calls (ARC-02.1).** Catalog can't reach `BranchAccess`. `Provider.Contracts` gains
`ICatalogBranchAccess`, implemented in Provider over `ProviderScope` and `BranchRows`, on the **caller's connection
and transaction** (developer lesson "under a lock, a call into another module uses the caller's connection"):

- `CheckAsync(connection, caller, branchId, permission)` → `CatalogBranch? {branchId, businessId, branchStatus,
  businessManagementStatus}`: the unlocked check made **first**, before the body is validated or anything else is
  read (S-5 of ST-051: no validation error tells a stranger that a branch exists).
- `LockAsync(connection, transaction, caller, branchId, permission)` → the same, after locking the business
  `FOR SHARE` and then the branch `FOR NO KEY UPDATE` (§14), with the roles read in the transaction, or null (404).

**BOLA.** 404 for: an offer of another business or of a branch the caller has no role on; a `branchId`,
`fromBranchId` or `toBranchId` of another business; a `catalogItemId` of another business (§9.1); an offer of an
archived branch; a REMOVED offer. The matrix test covers every endpoint × (another business's ids, a sibling branch's
ids as a BRANCH_MANAGER or CATALOG_EDITOR of one branch).

**Idempotency.** Create, confirm and copy carry `Idempotency-Key` (API-03; replay → the stored answer). **Versions.**
`offers.version` (`touch_row`) is the ETag; PATCH, publish, pause and DELETE need `If-Match`. `OfferingChanged`'s
`sourceVersion` is the offer's new version.

## 11. Category behaviour: what applies now, what waits for ST-064

Read from the effective profile in Taxonomy's snapshot through a new `Taxonomy.Contracts` interface,
`ICategoryRuleSource.GetAsync(categoryId)` → `{isVisible, kind, allowedPriceTypes, isStockTracked, isDirectoryOnly,
isRestricted, areBatchesAllowed, attributeDefinitions, freshness}` (the snapshot is up to `Taxonomy:CacheSeconds`
old, so a profile edit reaches offer writes within 5 minutes; stated, not a bug).

| Rule (08 §2, §5) | ST-060 | Later |
|---|---|---|
| Allowed price types; empty = no prices (Q4 lawyers, Q11 banks) | Enforced on create, patch and publish | — |
| Directory only (Q4, Q11) | No offers at all: 422 `category_directory_only` | — |
| Stock tracked (Q3 pharmacies: no) | Enforced (§5) | — |
| Kind (PRODUCT / SERVICE / MIXED) | Enforced (§9.1) | — |
| Attribute definitions | Validated (§9.1) | — |
| Batches (G-3) | `are_batches_allowed` (§6) | — |
| Restricted (Q2 doctors, Q5 PGs, Q6, Q10, Q13, cluster 3.21, 3.25) | Offers refused: 422 `category_restricted` (owner Q5) | ST-064 decides per rule (e.g. Q2 consultation fees STARTING_AT) |
| Required credential (Q2, Q5, Q8, Q9) | Not checked here (it is a verification rule) | ST-064 |
| Pre-moderation (Q8), outcome claims (Q2, Q10) | — | ST-064 / moderation |
| Promotions allowed (Q4, Q11, Q14) | — | ST-061 |
| Any category, or only the business's own? | Any visible category that takes offers (a kirana sells toothbrushes in personal care), owner Q6 | — |

## 12. Public reads (API-21.1, API-21.2, API-21.3)

- **`offersPreview` in `GET /v1/branches/{id}`** (Provider): up to 10 `OfferCard`s through a `Catalog.Contracts`
  interface `IOfferCardSource` (Catalog builds the cards, Provider only places them), newest confirmation first.
  No offers → `[]` (UI "No products listed yet. Call to ask.").
- **`GET /v1/branches/{branchId}/offers`** (Catalog, guest): paged `OfferCard`s of a public branch; a branch that
  isn't public → `404 not_found` (as API-21.1). Order by title, then id; cursor on both.
- **`GET /v1/offers/{offerId}`** (Catalog, guest): `OfferDetailDto` = `OfferCard` + `description`, `descriptionKn`,
  `attributes`, `batches`, `price.mrp?`, `serviceDetails? {confirmedAt, freshness}`,
  `branch {id, name (BranchNames), slug, locationType, localityName, isVerifiedProvider}`. An offer not in `v_public_offers` → 404. No
  `priceHistorySummary` (P1).
- **`OfferCard`** (allowlist, API-01.5): `{id, title, categoryId, brand, model, price {type, amount?, maxAmount?,
  unit?, minHours?, currency, confirmedAt, freshness}, stock? {status, confirmedAt, freshness}, validUntil?, images:
  []}`. Title and unit in the request's language. QUOTE → no `amount` (AC-CAT-02). `stock` only for stock-tracked
  products and only for a MANAGED business (V2-LIF-03.1). Freshness from `OfferFreshness`, public vocabulary (§7).
  The MRP is on the detail only (`price.mrp`, products, owner Q17). Never: SKU, quantity, actor ids, any location.
- **Invariants:** only first-party offers exist, so SRCH-05.1 (POTENTIAL_SELLER never carries price, stock, model or
  `availabilityConfirmed: true`) is unchanged: those cards come from BRANCH documents, and its contract test stays.
  INV-06: every public answer computes freshness at read time with the same rule as search. INV-01: nothing to book.
- **Rate limit and cache:** the host-wide per-IP token bucket (60 a minute, burst 20, per replica), which is what
  API-21.1 has today; no separate anti-scrape bucket exists (S-10). The answers hold no contacts (ADR-12), so the
  guest variant is the only one.
- **Web profile refresh:** an offer change does **not** queue a web revalidation in ST-060; the profile's 300 s cache
  catches up (owner Q14). Search is current within the indexer's lag.

## 13. Search indexing (DEC-018, 07 SD-1..7)

### 13.1 Events (EVT-15)

`OfferingChanged {offerId, branchId, businessId, catalogItemId, status, changedFields[], sourceVersion}` is written
by every offer write **in its transaction** (ARC-04.1) when the offer is PUBLISHED before or after the write
(create-and-publish, publish, pause, DELETE of a published offer, a PATCH or a confirm of a published offer, the
expiry job). Drafts send nothing. `changedFields` names public fields only (`status`, `title`, `price`, `stock`,
`serviceDetails`, `validity`, `description`, `attributes`, `batches`, `category`), never a value. No payload holds a
location, SKU, quantity or actor beyond the envelope's.

`OfferPublished` / `OfferExpired` (EVT-16), `AvailabilityConfirmed` (EVT-17) and `PriceReconfirmed` (EVT-18) have no
consumer before ST-062 and ST-301; they are published by the story that adds the first consumer (owner Q13).

### 13.2 `OfferDocumentSource` (Search)

- `DocKind` OFFER; `EventTypes` {`OfferingChanged`, `BranchUpdated`, `ProviderVerified`}.
- `OfferingChanged` → the one offer document.
- `BranchUpdated` (EVT-09) and `ProviderVerified` (EVT-08) change every offer document of the branch (location,
  coverage, status, verified badge): a branch can hold 1,000 offers, over `MaxDocumentsPerEvent` (200), so the source
  returns **none** and queues `search.reindex-branch-offers {branchId, afterId}` jobs in the delivery's transaction
  (as the interface's contract says, and as `CategoryReindexJob` does): one for a `BranchUpdated`, one per public
  branch of the business for a `ProviderVerified` (≤ 50).
- `LoadAsync(ids)`: the offers from `catalog.v_public_offers`; their branches' place (point, generalised and clipped
  coverage, location type, verification, management and operational status) from `v_public_branches` **once per
  distinct branch** in the batch, through a reader shared with `BranchDocumentSource` (one generalisation per
  branch, not per offer; the same 500 m UTM 43N rule, LOC-05.1). Facts: title, Kannada title, brand, model,
  `identity_key` only when both brand and model exist (the exact path, §13.5), category = the item's, description and
  attribute values as C text, the price columns including the new maximum and units, the three confirmations,
  `valid_until`, `IsPublished = true`, `SourceVersion = offer.version + branch_version + business_version` (each only
  grows, as ST-051 §17.2).
- `ListIdsAsync`: `v_public_offers` ids in uuid order (the rebuild).

### 13.3 `BranchOffersReindexJob` (`search.reindex-branch-offers`, queue `search-index`)

Each batch: the source's ids for the branch after `afterId` (`v_public_offers WHERE branch_id = …`), and the
indexed ids (`search_documents WHERE doc_kind = 'OFFER' AND branch_id = … AND id > afterId`, `ix_sd_branch`), up to
`Search:Indexing:BatchSize` (200) each, cut as `SearchRebuildJob.CutBatch` does; `writer.ReindexAsync` in the job's
transaction; the next batch queued when either list was full. So a branch that stopped being public loses its offer
documents (the source no longer lists them), and one that became public gains them. No dedup key: `platform.jobs`
dedups queued **and running** jobs, so a running batch would swallow a later change (accepted cost: a burst of
branch edits queues a few redundant jobs).

**Between the event and the job** a hidden branch's offer documents are still in the table. They are never shown:
search fills cards from `IBranchCardSource`, which drops a branch that isn't public (ST-040 slice 2). A test hides a
branch, runs a search before the job, and sees no card from it.

### 13.4 Retention of `search_index_state` (ST-030 review)

The writer deletes a document's state row **in the same statement batch** that deletes the document, for every kind.
It is safe: the state row only serialises writers of a document, and every writer reads the source's current facts,
so no older event can bring a deleted document back. A writer waiting on the row when it is deleted is retried by
`INSERT … ON CONFLICT` and inserts a new row (race test, CS-48). 0060 deletes today's orphans once. With this, a
purged offer (owner Q10) leaves nothing in search, and the table holds one row per live document.

### 13.5 The exact-model path (07 SR-4, SD-5; ST-032 follow-up; slice 6)

When the query interpretation finds a known brand (the BRAND synonyms) and a model-like word run (contains a digit;
up to 3 consecutive words joined without spaces or punctuation, e.g. "hs 1200" → `hs1200`), search adds an arm that
fetches OFFER documents by `identity_key` prefix `brand|model` within the used radius, ahead of the text candidates
(D002, SRCH-01.1). `ix_sd_identity` is rebuilt with `text_pattern_ops` so the prefix uses the B-tree. At most
`Search:Query:MaxModelKeys` (3) keys a query. search-relevance designs the detection and judges it on the corpus;
perf measures it at 5 lakh (§17). Not taken by any other arm, so a query without a brand costs nothing more.

### 13.6 The card

`CardPrice` gains `maxAmount?` and `unit?` (Kannada when the language is `kn` and one exists), additive. The
POTENTIAL_SELLER card is unchanged (SRCH-05.1).

## 14. Locking order (CS-44..CS-48)

**Every path that locks a business or branch row today, and the new ones:**

| Path | Locks, in order |
|---|---|
| Branch create (`BranchService.CreateAsync`) | business `FOR NO KEY UPDATE` (count) → insert branch |
| Branch patch, service areas, contacts (`BranchAccess.LockAsync`) | business `FOR SHARE` → branch `FOR NO KEY UPDATE` |
| Branch publish (`BranchPublicationService`) | business `FOR NO KEY UPDATE` → branch `FOR NO KEY UPDATE` |
| Branch unpublish, archive | business `FOR SHARE` → branch `FOR NO KEY UPDATE` |
| Business draft patch (`BusinessDraftService.UpdateAsync`) | business `FOR UPDATE` |
| Verification decision (`VerificationDecider`) | advisory business-claims → claims (id order) → cases (id order) → business `FOR UPDATE` |
| Case escalation | advisory business-claims → claim → case |
| Claim link (`ClaimLinking`) | advisory claimant → advisory business-claims (sorted) → claim → case → business (`UPDATE`, archives the draft) |
| Claimant deletion (worker, EVT-04) | advisory claimant → claims (id order) → businesses (`UPDATE` of drafts) |
| Claim evidence | advisory claimant → advisory business-claims → claim |
| **Offer create, patch, publish, pause, DELETE, confirm (new)** | business `FOR SHARE` → branch `FOR NO KEY UPDATE` → offer `FOR NO KEY UPDATE` → item insert (`ON CONFLICT`) → history, outbox |
| **Offer copy (new, slice 5)** | business `FOR SHARE` → both branches `FOR NO KEY UPDATE` in id order → source offers `FOR SHARE` (id order) → items `FOR KEY SHARE` (id order) → offer inserts (§23.12) |
| **Expiry job (new)** | offers `FOR NO KEY UPDATE SKIP LOCKED` only; never waits |
| Search indexer, availability writer, reindex jobs | no Provider or Catalog row locks (plain reads of views); index state → availability → documents |

**The one order:** advisory locks (claimant, then business-claims sorted) → claims → verification cases → the
business row → its branch rows (id order) → offer rows (id order) → catalog items, histories, outbox, audit, jobs
(inserts). No path takes a lock to the left of one it holds. Search's locks (index state → availability →
documents) are disjoint: no path that holds a Provider or Catalog lock takes a search lock, and the indexer holds
none of theirs.

Why each offer lock:
- **Business `FOR SHARE`:** verification, owner and publication can't change mid-write: a claim decision's
  `UPDATE`, a publish (`FOR NO KEY UPDATE`) wait for it; offer writes in sibling branches still run side by side.
- **Branch `FOR NO KEY UPDATE`:** serialises offer writes of one branch, which makes the 1,000-offer count and the
  one-offer-per-item check exact (CS-46: two API replicas meet in the database), and makes an archive or a patch of
  the branch wait for the write (or the write wait for it, then find the branch archived → 404). The cost is that
  offer writes of one branch take turns: at about 10 ms each, 100 a second per branch, far above one person's edits.
  ST-201's import commits batches of 200 per transaction under the same lock.
- **Offer `FOR NO KEY UPDATE`:** the version check and the expiry job (which skips it).

Each transaction makes no external call (no geocoder, no web), stays short, and records state, history, outbox and
(when any) audit together (CS-47). Race tests (CS-48, each proving both sides waited, developer lesson): two creates
at the limit; two creates of the same new item in two branches (one item, two offers); a create in one branch against
an archive of it; a patch against the expiry job; a publish against a verification revocation; the writer's
state-row deletion against a waiting writer (§13.4).

## 15. Audit, events and logs

- **Audit (ARC-05):** offer CRUD and confirmations by the business's own people are not privileged actions in 03's
  minimum set, and at catalog volume they would bury the audit log. Each change is recorded in the append-only
  histories (`offer_price_history`, the two confirmation tables, with `actor_user_id`) and the outbox envelope's actor.
  ST-060 writes **no audit row** for them (owner Q15). An authorisation refusal is a 404 like any missing row; 03's
  `AUTHZ_DENIED` audit (AC-ID-03.a) is not built anywhere yet and is not added here. Staff actions on offers
  (ST-071, ST-103) will be audited.
- **Account deletion (EVT-04):** offers belong to the business, not the user. History rows keep `actor_user_id`
  (the anonymised user keeps its id, DB-01.4), as `branch_location_changes` does. No Catalog consumer.
- **Logs (ARC-09.1):** offer ids and branch ids only; no title, description, unit or batch note (free text can hold
  anything a provider types), no SKU or quantity.

## 16. Limits and configuration

| Setting | Value | Source |
|---|---|---|
| `Catalog:MaxOffersPerBranch` | 1,000 | ENT-01 PROVISIONAL |
| `Catalog:MaxBatchesPerOffer` | 10 | provisional |
| `Catalog:MaxOffersPerCopy` | 50 | provisional |
| `Catalog:Expiry:IntervalMinutes`, `:BatchSize` | 5, 500 | ARC-04.8 |
| `Catalog:RemovedRetentionDays` | 180 | provisional, owner Q10 |
| Amount ceiling 10,000,000.00, unit 1–20, name 2–150, description 2000, preview 10 | constants | 01 §5.2, 08 G-1, API-21.1 (approved, not provisional) |
| Freshness windows | `taxonomy.freshness_policies` | OD-07, admin-managed |

Every value is checked at host start (lesson "a value marked PROVISIONAL lives in configuration"). The worst case a
business can reach: 50 branches × 1,000 offers = 50,000 offer documents, each branch's reindex at most 5 jobs of 200.

## 17. Performance

- **Write path (NFR-02):** create, patch and confirm are one short transaction each, p95 ≤ 300 ms; 05 NFR-02.2
  names "offer update" in the load suite, so slice 2 adds a k6 `provider-offer-update` scenario (PATCH and confirm
  on seeded offers) with its own history series.
- **Search path:** the query adds four unindexed columns to the card read of the page's cards only (not to
  `SearchSql.CandidateColumns`, A-13) and nothing to the candidate SQL, until slice 6 adds the exact-model arm (one
  B-tree probe a query with a brand and a model). `BranchAvailabilityWriter` already finds a branch's documents
  through `ix_sd_branch` (0034); its cost now grows with the branch's offers, which slice 3 measures (A-6).
  Slices 3 and 6 each run `perf/run.sh` on the 5-lakh baseline with
  `--rates 10,20,40` next to the scenarios they touch (developer lesson; architect lesson "costed per candidate row").
- **Writes to `search_documents`:** a confirmation rewrites one document and its state row. No new column is
  indexed, so such updates can stay HOT; slice 3 measures 20,000 confirmations on the baseline (HOT share, WAL, time)
  as the developer notes ask of ST-060 for `fillfactor` 90.
- **Perf documents (DEC-024), dataset shape version 5:** shops hold their offers at the shop's point (STOREFRONT,
  HYBRID) or share its generalised coverage (SERVICE_AREA_ONLY); about 100 offers a shop (ADR-02; from 1 to the
  1,000 cap, with a few 1,000-offer shops side by side, as DEC-024 measured), so branches are about 3 % of documents,
  not 72 %. Every price type with the new maximum and units, confirmations from fresh to stale, never-confirmed
  stock, expired offers. Still written directly by SQL (a 5-lakh rebuild through jobs would take minutes per run);
  `provider-branches.sql` keeps one public branch per shop. Version 5 starts a new baseline series in every scenario
  (perf README rules).

## 18. Privacy (LOC-05, INV-03)

- An offer has no location of its own: every public reader takes the branch's public view. A SERVICE_AREA_ONLY
  branch's offers have no point (`ck_sd_service_area_has_no_point`), their coverage is the branch's generalised one,
  their cards show `coversYourArea` and no distance, and `OfferDetailDto.branch` has no address or point.
- `v_public_offers` has no location column; events carry ids only; logs no free text (§15).
- The LOC-05.3 scanner test grows to cover API-21.2, API-21.3, the profile's `offersPreview`, `OfferingChanged` and an
  OFFER document of a SERVICE_AREA_ONLY branch.
- Provider-only data (SKU, quantity, drafts) never reaches a public answer: the public DTOs are allowlists with a
  contract test (ARC-02.5) listing their fields.

## 19. What later stories need from this

- **ST-053 / ST-054 (provider screens):** the endpoints of §9 with their error codes (EN and KN copy for
  `price_type_not_allowed`, `category_directory_only`, `category_restricted`, `offer_limit_reached`, `stock_missing`,
  `price_not_recently_confirmed`, `batches_not_allowed`, `unit_not_allowed`, `contact_details_not_allowed`), the
  effective profile from `GET /v1/categories/{id}` to shape the form (price types, stock, batches), If-Match on every
  edit and a "reload" on 412, the five freshness states.
- **ST-035 / ST-036 / ST-042 / ST-043 (customer clients):** render `maxAmount` ("₹299–₹999"), `unit`
  ("₹1,500 / month"), `minHours`, QUOTE with no number, the profile's catalog section and offer detail, and the batch
  list as information only.
- **ST-061:** `catalog.promotions` references `offers`; `OfferCard.promotion?` is added there.
- **ST-062:** bulk confirm (API-50.7) and the freshness centre (API-50.10) over §7's rule; reminders (EVT-19); the
  `ix_offers_stock_fresh` index; a bulk event so 200 confirmations don't make 200 deliveries.
- **ST-064:** replaces "restricted → refused" (§11) with each rule; credentials.
- **ST-086:** the 03 additions (§3) and the conflicts of §2.
- **ST-201 / ST-202:** imports and templates reuse §4–§6 validation, the item find-or-create and the branch lock.

## 20. Slices

Each slice is its own PR to 100 % coverage, with its own architect review (and security review where marked). Nothing
is public until slices 3 (search) and 4 (profiles), which **deploy together** (B-12). Slice 2's `OfferingChanged`
events do **not** wait in the outbox: the dispatcher marks an event with no consumer as published, so they never reach
slice 3's indexer. Slice 3's deploy runbook therefore runs a one-off OFFER rebuild after the deploy and checks that
the number of `v_public_offers` rows equals the number of OFFER documents (A-4, B-12; developer notes).

| Slice | What | Migration | Reviews |
|---|---|---|---|
| 1 | Catalog tables, with the guarded history and offer triggers (§23.4.1), attribution columns (S-6), `expired_at` and `suspended_at`; `category_profiles.are_batches_allowed` through Taxonomy's snapshot, `GET /v1/categories/{id}`, the admin profile editor and `TaxonomyChanged` (A-15); `ProviderScope`: the catalog permissions exactly (S-2), the draft-creator rule narrowed for branch and catalog permissions alike (S-13), permission names in `Provider.Contracts` (B-6); `ICatalogBranchAccess` (S-1); the VERIFIED-and-MANAGED rule for role holders (S-14); `ICategoryRuleSource`; `OfferFreshness` in `Taxonomy.Contracts` with the boundary test against search's in-stock SQL (B-6, A-14); create (draft only), get, list, patch; price, unit, stock, batches, attributes and contact-text validation (S-3, S-11); item find-or-create with the A-2 key and the item cap; branch limit; per-user write limit on every `/v1/provider/*` write (S-5); start-time checks of every setting (B-9) | 0056 | architect, security |
| 2 | Publish (no publish by a draft creator, S-2; "recently confirmed", A-11), pause, DELETE (not of SUSPENDED, S-4); confirm (API-50.6); the histories; `OfferingChanged` (EVT-15); `v_public_offers` and `management_changed_at` in `v_public_branches`; the expiry job (A-8); the purge and history retention (§23.4.1, S-7); the category-change pause (§23.4.3, if the owner agrees to Q18); the `provider-offer-update` k6 scenario across several users | 0059 | architect, security (S-12) |
| 3 | `OfferDocumentSource` (reindex only for `status`, `location`, `serviceAreas` and `ProviderVerified`, A-6/B-5); coalesced `BranchOffersReindexJob` (§23.4.2, S-5); the location-change window closed (§23.4.4, S-16/B-3); index-state retention; search columns incl. minimum hours; card `maxAmount`, `unit`, `minHours`, no stock for non-MANAGED (S-9); perf dataset v5 with real catalog rows and a branch-heavy profile, control run, HOT measurement, seed guard on document counts (A-13, B-2, B-10); runbook: OFFER rebuild after deploy and the count check (A-4). Deploys together with slice 4 (B-12) | 0060 | architect, search-relevance, security (LOC-05) |
| 4 | Public reads: API-21.2, API-21.3, `offersPreview` (S-8, S-10, A-21); the LOC-05.3 scanner and DTO contract tests; freshness after a reclaim (S-9). Deploys together with slice 3 | — | architect, security |
| 5 | Copy to branches (API-50.11), all ids in one business, no SUSPENDED or REMOVED source (S-1, S-4) | — | architect, security (S-12) |
| 6 | Exact-model path (§13.5, as corrected by A-16 and B-8) | index change on `ix_sd_identity` only if `datcollate` isn't `C` | architect, search-relevance, perf |

R0 is 2027-01-01: slices 1–4 make offers usable and searchable; 5 and 6 can follow (owner Q16).

## 21. Questions for the owner

1. **Freshness states.** The server computes FRESH, AGING, STALE, UNKNOWN (never confirmed) and EXPIRED (offer past
   `valid_until`). *Recommendation:* provider answers carry all five; public answers keep 03's FRESH, AGING, STALE,
   with UNKNOWN shown as STALE ("Not recently confirmed", as 02 §9.2 renders both) and expired offers never listed.
   No client change is needed for public answers.
2. **When a fact turns stale, and the default stock window.** 01 says after twice the window and a 7-day default
   stock window; 03 seeds 72 hours and a separate `hide_claim_after` (7 days for stock). *Recommendation:* twice the
   window, as search already does, and keep the seeded 72 hours (stricter, so stale stock is never shown as current,
   INV-06); ST-086 aligns 01 and 03.
3. **HOURLY's unit (a change to approved 08 G-1).** 08 G-1 (approved 2026-11-27) and API-50.4 let HOURLY carry a
   typed unit, defaulting to "hour". *Recommendation:* always "hour" (shown in the reader's language); a typed unit
   on HOURLY is refused by the API, since "₹400 / session" is a FIXED price with a unit. Updated per the architect
   review (A-7, B-7): the table's CHECK keeps G-1's permissive rule and only the API enforces this answer, so if the
   owner keeps G-1 instead (a unit allowed, default "hour") no migration is needed; ST-086 records the outcome.
4. **STARTING_AT on products** (01: "for variants, PROVISIONAL"). *Recommendation:* allowed wherever the category's
   profile allows it; the profile is the admin's switch.
5. **Offers in restricted categories before ST-064.** *Recommendation:* refused (`category_restricted`) until ST-064
   applies each rule; a restricted business still lists, with hours and contacts.
6. **Which categories an offer may use.** *Recommendation:* any visible category that takes offers, not only the
   business's own (a kirana sells toothbrushes, a hardware shop paint), with restricted and directory-only refused.
   *Note (added by the architect review):* this lets a business appear in searches for categories outside its own;
   **search-relevance is to be consulted before the owner answers**. Security sees category stuffing as a moderation
   and relevance matter, bounded by the S-5 caps. *Search-relevance (2026-12-18, before slice 1 closed, as DEC-052
   asks): AGREE WITH CONDITIONS*, nothing needed in slice 1; the conditions are slice 3's (§23.7).
7. **Service details.** *Recommendation:* editing a service's description, attributes or batches confirms its
   service details (sets the timestamp), as setting a price confirms the price.
8. **Stock to publish a product.** *Recommendation:* a stock-tracked product needs a stock status to be published;
   "Unknown" is an allowed answer and is never shown as available.
9. **Which offers may list batches.** *Recommendation:* a profile switch, `are_batches_allowed`, set on for the
   Classes & learning cluster's categories and admin-changeable for others.
10. **Removed offers.** *Recommendation (updated per A-3, S-15, S-4, S-7):* kept 180 days (for support and the
    price history), then deleted with their histories by a daily job in slice 2; nothing of them stays in search
    (§13.4). The append-only histories can be deleted only through a guarded trigger that checks the offer itself
    (REMOVED past a floor, never suspended), never through a caller's switch (§23.4.1). Offers of an archived branch
    or business are purged on the same clock from the archive date; an offer that has ever been SUSPENDED is kept
    until ST-071 sets the moderation retention; provider items no offer references are deleted with them.
11. **Scheduled start (`validFrom`).** *Recommendation:* not in ST-060; time-bound offers come with promotions
    (ST-061). An end date (`validUntil`) is supported.
12. **Money in JSON.** API-01.1 says amounts are strings ("2499.00"); the search card and both clients already use
    numbers. *Recommendation:* numbers everywhere, as built; ST-086 corrects API-01.1.
13. **Events with no consumer yet** (EVT-16 `OfferPublished`/`OfferExpired`, EVT-17 `AvailabilityConfirmed`, EVT-18
    `PriceReconfirmed`). *Recommendation:* published by the story that adds their first consumer (ST-062, ST-301);
    ST-060 publishes `OfferingChanged`, which search needs.
14. **Web profile refresh on offer changes.** *Recommendation:* none in ST-060; the profile's 5-minute cache catches
    up, search is current. Revisit with ST-053 if owners expect instant profile updates.
15. **Audit of offer edits.** *Recommendation:* no audit rows for the business's own catalog edits; the price and
    confirmation histories, and the offer's `created_by`, `updated_by` and `removed_by` (S-6), record who did what.
    Staff actions on offers will be audited. *Note:* the architect review asked for the security-privacy sign-off;
    **the security review agrees, with S-6's attribution columns** (`Docs/security/reviews/ST-060.md`).
16. **R0 scope.** *Recommendation:* slices 1–4 before 2027-01-01; copy to branches (5) and the exact-model path (6)
    right after.
17. **MRP and minimum hours.** 01 §5.2 has an optional MRP for products and minimum hours for HOURLY; 03 has
    neither. *Recommendation:* store both; MRP shown on the offer detail only (not cards), minimum hours on both.
18. **Published offers when a category's rules change** *(added by the architect review, A-5 and B-11)*. Publish
    checks the category's rules once; if an admin later makes a category directory-only (08 §5 Q4 lawyers: no prices,
    for legal reasons), restricted or hidden, or removes a price type or batches, the offers already published stay
    public. *Recommendation:* pause them on `TaxonomyChanged`: a Catalog consumer moves the affected PUBLISHED offers
    to PAUSED (reason "category rules"), in batched jobs, with `OfferingChanged`, so they leave the public answers and
    search, and the provider sees why (§23.4.3). The alternative, filtering the public view on a Taxonomy view of the
    effective rules, hides them without telling the provider and costs a per-row check of inherited rules.
19. **Staff roles when the last owner leaves or verification is revoked** *(added by the security review, S-14)*.
    When the last OWNER leaves (ID-05.2) or verification is revoked, should the business's BRANCH_MANAGER and
    CATALOG_EDITOR roles be revoked too (EVT-02 `RoleRevoked`), so a reclaim starts with no staff? *Recommendation:*
    yes, in the story that builds revocation and EVT-04's "last owner" consumer; until then S-14's check (role holders
    write only to a VERIFIED, MANAGED business) is the control. No decision in the decision log settles it.
20. **Confirmation-history retention** *(added by the security review, S-7)*. Each confirmation row ties a user id to
    a working time, and a daily confirmation of 1,000 offers is 365,000 rows a year per branch. *Recommendation:*
    365 days (`Catalog:HistoryRetentionDays`, to be confirmed with OD-11): stock and service confirmations older than
    that are deleted, the price history is kept (ST-301 may need it) with its `actor_user_id` nulled after the same
    period; the offer keeps its current state. ST-086 adds the periods to 05 §4's inventory.

## 22. Architect review (design, 2026-12-18)

**Verdict: APPROVE WITH CHANGES.** No BLOCKER: the lock order holds against every path in the code, and each offer
write keeps state, histories and EVT-15 in one transaction. Fix findings 1–5 in this document before slice 1 starts.
Findings 6–16 can be fixed in the slice that builds the part they name, and the slice's review checks them.

**What was traced.** Lock order: `BranchAccess.LockAsync` and `ProviderScope.BusinessAsync` (business `FOR SHARE` or
`FOR NO KEY UPDATE`, then branch `FOR NO KEY UPDATE OF branch`), `BranchPublicationService`, `BranchService` create,
`BusinessDraftService` (`FOR UPDATE OF business`), `VerificationDecider`, `DecisionWrites`, `ClaimLinking`,
`ClaimantDeletion`, `BranchLocationWrites`. Search: `SearchDocumentWriter` (state rows `INSERT … ON CONFLICT DO
UPDATE` in key order, then availability `FOR SHARE`, then documents), `BranchAvailabilityWriter` (availability
`FOR UPDATE`, then documents), `CategoryReindexJob`, `SearchRebuildJob`. Infrastructure: `JobScheduler` and
`RecurringJob`, `OutboxDispatcher`, `Idempotency`.

No path takes a business row after a branch row, and none takes a Provider or Catalog row while it holds a search
lock. The new offer paths add rows only to the right of the branch, so §14's single order holds. §13.4's claim is
right: a writer waiting in `INSERT … ON CONFLICT DO UPDATE` on a state row that another transaction deletes retries
the insert and gets a new row.

Lesson "find what deletes those rows": the 1,000-offer limit counts offers that are not REMOVED, and the Q10 purge
deletes only REMOVED offers, so the limit still holds after the purge.

### Findings

1. **[MAJOR] §1, §3, §17: `ix_sd_branch` already exists.** Migration `0034_search_branch_availability.sql:55`
   creates it, and nothing drops it. So 0057's `CREATE INDEX ix_sd_branch` would fail on apply, and §17's claim that
   it fixes a sequential scan in `BranchAvailabilityWriter` is wrong.
   → Remove the index from 0057 and correct §1, §3 and §17. Check every index and column the design names against
   `infra/db/migrations` (developer lesson "A comment that names an index … is checked against the migrations").
   §13.3's indexed-ids read already has this index.

2. **[MAJOR] §9.1, §9.4: `identity_key` merges different products.**
   - The `brand|model|attrs` form is used when brand *or* model is given. Two products of one brand with no model
     ("Tata Salt" and "Tata Tea", no identity attributes) get the same key, so they share one item. The second offer
     in a branch is then refused with 409 by `ux_offer_branch_item_active`.
   - A found brand+model item in another category, or of another kind, silently gives the offer the item's category.

   → Use the `brand|model|…` form only when both brand and model are given. Otherwise use the `name:` form with the
   brand included. When the found item's category or kind differs from `newItem`, treat it as a different item: add
   the category after the model segment, so SR-4's `brand|model|` prefix still works. Always end the model segment
   with `|`, so that `hs1200` doesn't prefix-match `hs12000`. Normalisation tests include digits of other scripts,
   full-width characters and surrounding whitespace (architect lesson "Read a validation pattern for what it lets
   through", BUG-015).

3. **[MAJOR] Q10 and slice 2: the purge can't delete append-only rows.**
   - Every append-only table here uses `BEFORE UPDATE OR DELETE … platform.forbid_mutation()` (0010, 0032, 0033,
     0039, 0042). No code path in the repo deletes from such a table.
   - The ST-061 `catalog.promotions` table will reference `offers(id)`.

   → Before slice 2, design the purge:
   - The history triggers refuse UPDATE always, and refuse DELETE unless the offer is REMOVED and past
     `Catalog:RemovedRetentionDays`. The trigger checks that, rather than trusting a caller's switch.
   - The purge job runs in id-ordered batches with `SKIP LOCKED`, and its tests show it moves past rows it keeps.
   - Promotions are deleted first once ST-061 exists.

   Otherwise, move the purge out of slice 2 until the design is settled.

4. **[MAJOR] §3, §20: slice 2 has no migration, and slice 2's events don't wait.**
   - `v_public_offers` is slice 2's, but the slice lists no migration. 0056 has been applied by then, and an applied
     migration can't be edited (ARC-08.4).
   - `OutboxDispatcher` marks an event that nobody consumes as published. So slice 2's `OfferingChanged` events are
     gone before slice 3's consumer exists; they don't wait in the outbox.

   → Create the view in 0056 (slice 1; it's harmless while no offer is PUBLISHED), or give slice 2 the number 0057
   and search 0058. Make the OFFER rebuild after slice 3's deploy a runbook step, with a check that the number of
   `v_public_offers` rows equals the number of OFFER documents.

5. **[MAJOR] §8, §11: a published offer can outlive a change to its category's rules.** Publish checks the profile
   only at publish time, and `v_public_offers` doesn't look at it. If an admin then makes a category directory-only
   (08 §5 Q4 lawyers: no prices, for legal reasons), restricted or hidden, or removes a price type or batches, the
   published prices stay public.
   → Add owner question Q18 and design the answer. Recommended: a Catalog consumer of `TaxonomyChanged` moves the
   affected PUBLISHED offers to PAUSED, in batched jobs as `CategoryReindexJob` does, with `OfferingChanged`. Or the
   public readers filter on a Taxonomy `v_public_*` view of the effective rules, costed per row on the search path.

6. **[MINOR] §13.2: too many branch updates reindex every offer.**
   - `BranchUpdated` with only `contacts`, `name`, `nameKn` or `locality` changes nothing in an offer document, yet
     the design queues jobs that rewrite up to 1,000 documents (tsv, coverage, category terms).
   - `BranchAvailabilityWriter` also updates every document of a branch whose hours or live status changed. Its
     cost grows with the number of offers, and nobody has measured it.

   → Queue the reindex only when `changedFields` includes `status`, `location` or `serviceAreas`, or when the event
   is `ProviderVerified`.

   Slice 3's perf measures a `BranchUpdated` for a branch with 1,000 offers, both through the availability writer and
   through the reindex.

   Option: when a status change leaves the branch non-public, set `is_searchable = false` on its documents in the
   delivery itself (one `UPDATE … WHERE branch_id`, bounded at 1,000 rows), so §13.3's window closes at once
   (developer lesson "Every path that removes a row also clears what was copied from it").

7. **[MINOR] §3, Q3: the HOURLY unit narrows an approved decision.** 08 G-1 (approved 2026-11-27) and 01 §5.2 let
   HOURLY carry a unit ("HOURLY defaults to hour"). `ck_unit_needs_amount` forbids it.
   → Keep the table's CHECK at the approved rule (a unit allowed on FIXED, STARTING_AT and HOURLY) and enforce Q3's
   answer in the API. Then an answer of "no" doesn't need a migration. Reword Q3 so it says it changes G-1.

8. **[MINOR] §8: fixes to the expiry job.**
   - Take the rows with `FOR NO KEY UPDATE SKIP LOCKED`, not `FOR UPDATE`. The job changes no key, and
     `FOR UPDATE` blocks the FK `KEY SHARE` of ST-061's promotions (developer lesson "A lock on a parent row …").
   - Order by `valid_until, id` to match `ix_offers_expiry`.
   - Queue the continuation batch with `JobScheduler.EnqueueAsync` and no dedup key, as
     `BranchAvailabilityRefreshJob` does. With the window's key, `EnqueueForWindowAsync` would drop it.
   - Build the `RecurringJob` from `Catalog:Expiry:IntervalMinutes` so `RecurringJob.EnsureValid` checks the value
     at worker start.
   - Race tests: the job against a confirm, and the job against a publish.

9. **[MINOR] §9.1: a replayed create loses Location and ETag.** `Idempotency` stores only the status and the JSON
   body, and its doc says that Location and ETag are not replayed. So a replayed create returns 201 without them.
   → Drop both from the create answer (the DTO carries `version`), or extend the stored entry first. Either way, a
   test replays a create.

10. **[MINOR] §4, §5, §8, §10: error codes.** These codes are not in 03 §4's error table: `business_unmanaged`,
    `offer_limit_reached`, `price_type_not_allowed`, `category_directory_only`, `category_restricted`,
    `price_not_recently_confirmed`, `stock_missing`, `batches_not_allowed`, `unit_not_allowed`.
    → List each in §3's ST-086 list with its status, and say whether it is a top-level code or a field code inside
    `errors[]`. Use 03's existing `stock_not_applicable_to_service` instead of the new `stock_not_applicable`, or
    say why both are needed.

11. **[MINOR] §8: "Recently confirmed" is not defined.** The publish check `price_not_recently_confirmed` has no
    rule for when a price counts as recent.
    → Define it, for example `price_confirmed_at` later than the moment the offer moved to EXPIRED, or the price is
    FRESH. Test both sides of the rule.

12. **[MINOR] §12, §13.6, Q17: minimum hours are missing from search cards.** Q17 says minimum hours are shown on
    cards, but 0057 adds no `price_min_hours` and `CardPrice` gains only `maxAmount` and `unit`.
    → Add the column and the field, or say that search cards leave minimum hours out.

13. **[MINOR] §17: perf method.**
    - Run the current main code on dataset v5 (a control worktree) before slice 3's code, so the change in data and
      the change in code are measured apart.
    - The worker runs during perf. Once the OFFER source is registered, any category reindex, rebuild or branch
      reindex deletes synthetic OFFER documents that have no `catalog.offers` row. Seed matching items and offers
      (this also makes `run.sh`'s count real and lets slice 4's reads be measured), or state that the risk is
      accepted.
    - The new card columns would go into `SearchSql.CandidateColumns`, which is read for every candidate (up to
      1,000). Read them for the page's cards only, or measure them there (architect lesson "costed per candidate
      row").

14. **[MINOR] §7: freshness windows come from two caches.**
    - Search takes its windows from `QueryVocabulary`, and Catalog from Taxonomy's snapshot through
      `ICategoryRuleSource`. After a policy edit, a search card and a profile can briefly show different states;
      state that this is accepted.
    - `SearchSql.PassesFilters` (in stock) states the FRESH rule a second time, in SQL. When `OfferFreshness` moves
      to Catalog, one test must pin that the SQL rule and the C# rule agree.

15. **[MINOR] §3: the `category_profiles` change in 0056.**
    - Set the default row's `are_batches_allowed`, then drop `ck_category_profiles_default_complete` and add it
      again with the new column, in the same migration.
    - Taxonomy's snapshot, `GET /v1/categories/{id}`, the admin profile editor and `TaxonomyChanged` must carry the
      new field. These are Taxonomy changes in slice 1, so list them there.

16. **[MINOR] §13.5 (slice 6): the exact-model prefix lookup.**
    - Check the database's `datcollate` before rebuilding `ix_sd_identity` with `text_pattern_ops`. Under `C` the
      current index already serves the prefix lookup.
    - If a rebuild is needed, create the new index under a new name, then drop the old one, with `lock_timeout` as
      0034 sets it.
    - The prefix ends in `|` (finding 2).

17. **[NIT] §9.2:** escape `%`, `_` and `\` in `q` before the ILIKE.

18. **[NIT] §14:** the offer copy's `FOR SHARE` on source offers only holds off the expiry job, since the branch
    lock already orders edits. Say so.

19. **[NIT] §10:** the draft creator's limit "only while the branch is not PUBLISHED" can't be reached today:
    API-40.13 needs a VERIFIED business, and verification ends the creator's access. Keep it as a defence, but note
    that `ScopeCheck` must then carry the branch's status, and test it.

20. **[NIT] §9:** branch publish requires an `Idempotency-Key` in the code (`BranchEndpoints.MapPublication`), but
    offer publish follows 03's "—". Say that the difference is deliberate.

21. **[NIT] §12:** say which language "order by title" sorts in for API-21.2.

### Follow-ups for the slice reviews

- Each request moves the offer's `version` once. A PATCH that changes the item, the fields and the confirmation
  timestamps is a single UPDATE (developer lesson "One request moves a row's version once").
- Add these race tests to §14's list: an offer write against a branch publish (business `FOR NO KEY UPDATE`), and an
  early return after the lock (404 or 412) followed by the next write to the same branch.
- §21:
  - Q1, Q2, Q4–Q9 and Q11–Q17: no objection from the architecture, subject to findings 3, 7 and 12.
  - Q6 (any category) lets a business appear in searches for categories outside its own. Ask search-relevance to
    look at it before the owner answers.
  - Q15 needs the security-privacy sign-off.

## 22b. Architect review (second reviewer, 2026-12-18)

**Verdict: APPROVE WITH CHANGES.**

**Summary.** The design keeps to ADR-03/ADR-05 and ARC-02: Catalog owns its tables, reaches Provider only through a
`Provider.Contracts` interface on the caller's connection, Search reads `catalog.v_public_offers` and
`provider.v_public_branches`, and every write records its state, history and outbox row in one transaction. What I
traced, against the code and not only the design:
- **Locks.** Every path in Provider that locks a business or branch row (`BranchService` create, `BranchAccess`
  patch/areas/contacts, `BranchPublicationService` publish/unpublish/archive, `BusinessDraftService`,
  `VerificationDecider`, `CaseEscalation`, `ClaimLinking`, `ClaimEvidenceService`, `ClaimantDeletion`), plus the
  claim-only paths (`ClaimExpiryJob`, `ClaimFollowUps`, `ClaimRouting`, `CaseActions`, `VerificationQueue`) that touch
  neither. The §14 table is complete for business and branch rows, and the one order holds: no existing path holds a
  branch, offer or search lock and then waits for a business, claim or advisory lock, and the new offer paths take
  nothing to the left of what they hold. No pair can deadlock. Branch `FOR NO KEY UPDATE` is the right lock: it
  serialises the branch's offer writes (the 1,000 count is exact across API replicas), conflicts with the branch
  writes that must wait (patch, archive, publish), and still lets child inserts' `KEY SHARE` (areas, contacts) through,
  as the developer lesson on parent rows asks. Business `FOR SHARE` stops a verification decision and a publish without
  serialising sibling branches. `catalog.offers` has no foreign key to Provider (03 §3.4), so no hidden `KEY SHARE`
  crosses modules. Item find-or-create inserts at most one item per transaction, so its unique-index wait can't
  cycle.
- **Transactions.** One per offer write (state, history, outbox); the indexer's delivery and each reindex job; one per
  expiry batch. No external call in any of them: the category rules come from the in-memory Taxonomy snapshot.
- **Search locks.** Indexer: index state → availability `FOR SHARE` → documents; availability consumer: availability
  `FOR UPDATE` → documents; the new reindex job takes the indexer's order. Two chains of reindex jobs for one branch
  lock state rows in key order per batch. No cycle, and no Provider or Catalog row lock on that side.
- **§13.4.** Deleting a state row with its document is safe under READ COMMITTED: a writer waiting in
  `INSERT … ON CONFLICT DO UPDATE` on a row that is then deleted retries the insert, and every writer reads the
  source after its lock, so nothing older comes back. The race test the design names is the right one. But see
  finding 2: the perf harness reads those rows.
- **Caches and processes.** The Taxonomy snapshot per replica (up to 300 s, stated); the web's 300 s profile cache.
  Expiry across worker replicas: window dedup plus `SKIP LOCKED`.

The changes below are a wrong fact about an index, a perf guard the retention change defeats, a privacy window in
search cards, a purge the append-only triggers forbid, and smaller points on sources, contracts and the perf shape.

**Findings (most severe first)**

1. **[MAJOR] §1, §3, §17: `ix_sd_branch` already exists (ARC-08.4).** Migration 0034 (line 55) created
   `ix_sd_branch ON search.search_documents (branch_id)` for the availability writer. 0057's `CREATE INDEX` would fail
   the migration at deploy, and §1 ("no index on `branch_id`") and §17 ("fixes today's per-event sequential scan")
   are wrong. → Drop it from 0057. Correct §1, §3 and §17. The reindex job's indexed-ids query reads at most a
   branch's 1,001 rows through the existing index and sorts them; say so (repeat of lesson: A comment that names an
   index, a table or a setting is checked against the migrations).
2. **[MAJOR] §13.4, §17: the perf seed and its guard (architect lesson "for a rule computed from stored rows, find what
   deletes those rows").** Once an OFFER source exists, a rebuild, a category reindex (`TaxonomyChanged`) or a
   branch-offers reindex deletes every seeded OFFER document with no `catalog.offers` row: the 5-lakh seed (v4, and v5
   as §17 writes it, "still written directly by SQL") and the relevance seed (`9100-*`). Today `refuse_reindexed_seed`
   (`perf/lib/stack.sh`) catches a rewrite by counting `search_index_state` rows in the seed's range. §13.4 now deletes
   the state row with the document, so a run over a seed half-deleted by a reindex counts 0 and gets recorded. → v5
   (and the relevance seed) also write `catalog.catalog_items` and PUBLISHED `catalog.offers` rows whose ids equal
   the documents', on the `provider-branches.sql` branches, so the source agrees with the seed and a reindex
   rewrites rather than deletes. And the guard also compares the seed's document count before and after the run. A
   perf test makes a reindex delete one seeded document and expects the run to refuse to record.
3. **[MAJOR] §13.3: the window before the reindex job shows a distance for a service-area-only branch (LOC-05.1).**
   §13.3 relies on `IBranchCardSource` dropping a branch that isn't public. That covers an unpublish, not a change of
   location type. When a STOREFRONT branch becomes SERVICE_AREA_ONLY, its BRANCH document is rewritten in the delivery.
   Its up to 1,000 OFFER documents keep the old point and `location_type` until the jobs run. `SearchCards.CardOf`
   decides the distance from the document's `LocationType`, and `WithBranch` replaces the name, slug and statuses but
   not the distance. So for the job's lag (seconds, or minutes behind a rebuild) offer cards show "1.2 km" to the
   old storefront. → In `WithBranch`, the hydrated `branch.LocationType` wins: SERVICE_AREA_ONLY clears `DistanceKm`
   and `IsLocationApproximate`. Test: a document saying STOREFRONT, a branch card saying SERVICE_AREA_ONLY, no
   distance. State the remaining window (stale ranking and radius by the old point) as accepted until the job runs
   (repeat of lesson: A privacy decision on a hydrated result reads the hydrated source, not the index copy).
4. **[MAJOR] §3, §8, §16, Q10: the 180-day purge can't delete append-only histories (DB-00.14, CS-47).** The design
   makes `offer_price_history` and both confirmation tables append-only with `platform.forbid_mutation`. Every
   append-only trigger in the repo is `BEFORE UPDATE OR DELETE` (0010, 0032, 0033, 0046, 0051, 0052), so the purge
   Q10 recommends ("deleted with their histories by a daily job") fails on its first row. → Decide the mechanism in
   the design. Either a trigger that refuses UPDATE always and DELETE unless the offer is REMOVED past
   `Catalog:RemovedRetentionDays` (checked in the trigger), or keep the histories (an owner answer to Q10) and say for
   how long. Name the purge job's locks: offers `FOR NO KEY UPDATE SKIP LOCKED`, then their histories, in batches,
   one transaction each. Tests: a live offer's history can't be deleted, and a purged offer leaves no row in any
   catalog or search table.
5. **[MINOR] §13.2: queue the offer reindex only for branch changes that reach an offer document (CS-42).**
   `BranchUpdated.changedFields` (`BranchChangedFields`) includes `contacts`, `name` and `nameKn`, which no OFFER
   document carries. As designed, each contact edit of a 1,000-offer shop rewrites 1,000 documents. → Queue
   `search.reindex-branch-offers` for `status`, `location`, `serviceAreas` (and `locality` if the document ever holds
   it), and for every `ProviderVerified`. Test: a contacts change queues no job. Name in the source's doc comment
   the events it will need later: `BusinessManagementChanged` (03 §1.3; offer documents carry `management_status`,
   which the in-stock filter reads) and ST-081's business suspension or archive.
6. **[MINOR] §7, §10: where the shared rules live (ARC-02.1).** `OfferFreshness` in `Catalog.Contracts` taking
   Taxonomy's `CategoryFreshness` would make one Contracts assembly reference another, which none does today, and
   the windows are Taxonomy's (`freshness_policies`). → Put the pure rule in `Taxonomy.Contracts` beside
   `CategoryFreshness`, or have it take `TimeSpan` windows and a managed flag. Note that `SearchSql`'s in-stock filter
   is a second copy of FRESH (`stock_confirmed_at >= now - window`), with a test at the exact window boundary that
   both agree. Move `ProviderPermissions` (and the two catalog permission names) to `Provider.Contracts`, since
   Catalog passes them to `ICatalogBranchAccess` (repeat of lesson: A code two modules match on lives once, in a
   contract).
7. **[MINOR] §2, §4, Q3: HOURLY's unit against approved sources (names vs 03/08).** 08 G-1 (approved 2026-11-27)
   says "On FIXED, STARTING_AT and HOURLY offers the provider may type a unit (… 'session')", and API-50.4 says
   "HOURLY defaults to 'hour'". §2 doesn't list the conflict, and `ck_unit_needs_amount` forbids a unit on HOURLY in
   the table. → Add the row to §2, and put Q3 to the owner as a change to an approved decision (for ST-086). If the
   owner keeps 08, the CHECK allows HOURLY units and the API defaults the unit to "hour".
8. **[MINOR] §13.5: a prefix of `brand|model` matches longer models.** `LIKE 'havells|hs1200%'` also finds
   `havells|hs12000|…`. → Match `identity_key = @key OR identity_key LIKE @key || '|%'`, with `%` and `_` escaped
   (attribute keys hold `_`, as in `sweep_mm`). Bound the arm with a `LIMIT` in distance order. Test a near-miss model.
   search-relevance to confirm.
9. **[MINOR] §6, §16: `Catalog:MaxBatchesPerOffer` versus the table's CHECK.** `ck_batches_array` caps batches at 10.
   A configured 12 would pass the API and fail at the CHECK with a 500. → Validate the setting ≤ 10 at host start,
   with a test of 11, or make it a constant (08 G-3 sets no number) (lesson: Every configured limit has a test that
   reaches it).
10. **[MINOR] §17: the perf shape and the per-candidate cost (architect lesson "costed per candidate row").** About
    100 offers a shop on 5 lakh documents is about 5,000 branches. DEC-024's costly paths were branch-heavy (12,900
    service areas in Whitefield's cell; 0026's "3.6 lakh branches with 2,000 offers, as at launch"), so the only
    baseline would stop measuring the launch shape. Each offer of a service-area shop now also carries the shop's
    coverage, so the planar `ST_Covers` per candidate in a cell grows about 100-fold for those shops. Large areas
    (over about 70 cells) store a compressed `location_cells`, so their confirmations are not HOT (developer notes,
    0025). → In §17, state the candidates a broad query reads in one ring at 5 lakh on v5, and keep a branch-heavy
    mix measured in the gate (v4's shape as a second profile, or a v5 that keeps it). Put large-area SAO offers in
    the 20,000-confirmation HOT measurement.
11. **[MINOR] §11, §12: published offers after their category or item changes.** The category rules (hidden,
    directory-only, restricted, allowed price types) run only at write and publish. `v_public_offers` doesn't read
    category visibility, and nothing announces an item deactivated. So an offer stays public and searchable in a
    category an admin has hidden. → Decide and state it. Recommended: `v_public_offers` joins Taxonomy's public
    category view (ARC-02.3 allows it), so `TaxonomyChanged`'s category reindex removes those documents, with a
    test. **Owner question (added by the architect review):** when a category is hidden, made directory-only or
    restricted, should its already-published offers leave the public answers and search at once, or stay until the
    provider edits them?
12. **[MINOR] §20: slice 2's events don't wait in the outbox.** The dispatcher fans an event out to the consumers
    that exist when it dispatches it (developer notes, "Rolling deploys"). Slice 2's `OfferingChanged` events are
    marked published and never reach slice 3's indexer. The rebuild the design names is what covers them. → Correct
    the sentence. Put the OFFER rebuild in slice 3's deploy steps (developer notes). Say that slices 3 and 4 deploy
    together, or that search may show an offer whose profile's preview and detail are empty until slice 4.
13. **[MINOR] §8: the expiry job locks `FOR UPDATE`.** Nothing needs it to stop child rows, and ST-061's
    `catalog.promotions` references `offers` by foreign key, so a promotion insert would wait on it. → `FOR NO KEY
    UPDATE SKIP LOCKED` (repeat of lesson: A lock on a parent row to make callers take turns is `FOR NO KEY UPDATE`).

**Follow-ups (non-blocking)**

- **ST-201 (imports):** CAT-05.2's ALL_OR_NOTHING commit is "a single transaction up to the row limit" (5,000 rows,
  several branches). Under §14 that holds branch `FOR NO KEY UPDATE` for the whole commit and blocks the branches'
  profile edits and publishing. Batch it, or take the branches in id order and say how long they can be held. Two
  imports into sibling branches that create the same new items must insert them sorted by `identity_key`, or their
  unique-index waits can cross.
- **0057's one-off `DELETE`** of orphan state rows: `SET LOCAL lock_timeout` as 0034 does. A row deleted while a
  writer was about to write its document is harmless (the document's own version guard stays); say so in the file.
- **On a resource id, check permission before anything else answers:** a stranger's PATCH, publish or DELETE without
  `If-Match`, and a stranger's create without `Idempotency-Key` on another business's branch, get 404, not 428 or 400
  for the branch (test, as ST-051 slice 1 did).
- **Registrations (lesson: for a new entry point, trace its services to the host's registrations):** the API host
  registers `ICatalogBranchAccess`, `ICategoryRuleSource`, `IOfferCardSource`. The worker registers
  `OfferDocumentSource`, `BranchOffersReindexJob`, the expiry job and the purge, with the `default` queue's
  concurrency (1 today) in mind. A test starts each real host.
- **`are_batches_allowed`** reaches the Taxonomy snapshot load, the effective profile of `GET /v1/categories/{id}`
  (ST-053 shapes the form from it) and the admin profile edit (DEC-010).
- **`IOfferCardSource`** takes the profile read's connection, so a profile request holds one pooled connection, not
  two.
- **The `provider-offer-update` k6 scenario** needs real owner sessions and offers, and 03 §4.3's 120 writes a
  minute per user caps one session: spread the load across users or say what is measured.
- **The daily availability refresh** now updates up to 200 branches × 1,000 offers in one job when values change.
  Bound its batch by documents, or measure it on v5.
- **`catalog.v_public_offers` depends on `provider.v_public_branches`:** a Provider migration that must drop and
  recreate its view (`CREATE OR REPLACE` only appends columns) now has to recreate Catalog's view too. Note it in the
  developer notes.
- **security-privacy:** deleting a SUSPENDED offer and creating it again gets around the moderation the PATCH
  refusal protects (§9.3). Offers on archived drafts and branches have no retention owner.
- **ST-086:** the new error codes (`price_type_not_allowed`, `category_directory_only`, `category_restricted`,
  `offer_limit_reached`, `stock_missing`, `stock_not_applicable`, `batches_not_allowed`, `unit_not_allowed`,
  `business_unmanaged`, `price_not_recently_confirmed`) join §3's list for 03.

## 23. Changes after the reviews

This section applies every finding of the two architect reviews (§22, labelled **A-n**; §22b, **B-n**) and of the
security review (`Docs/security/reviews/ST-060.md`, **S-n**). Factual errors were corrected in place (where marked
below); everything else is stated here and **overrides** §1–§21 where they differ. §20 and §21 are already updated.

### 23.1 Architect review (§22)

| # | Finding | What changed | Where |
|---|---|---|---|
| A-1 | `ix_sd_branch` already exists (0034) | Removed from the search migration; §1, §3, §17 corrected in place | §1, §3, §17 |
| A-2 | `identity_key` merges different products | The `brand\|model\|…` form only when **both** brand and model are given; else the `name:` form with the brand included. The category and kind follow the model segment (`brand\|model\|categoryId\|kind\|attrs`), so SR-4's `brand\|model\|` prefix still works and an item of another category or kind is another item. The model segment always ends with `\|` (`hs1200` never prefixes `hs12000`). Search documents carry `identity_key` only when brand and model exist. Normalisation tests: digits of other scripts, full-width characters, surrounding whitespace | §9.1 (in place), §13.2 |
| A-3 | The purge can't delete append-only rows | Designed, and kept in slice 2: §23.4.1 | §3, §8, §16, Q10 |
| A-4 | Slice 2 has no migration; its events don't wait | Migrations renumbered: 0056 (slice 1), **0057 (slice 2: `v_public_offers`)**, 0058 (slice 3: search). The OFFER rebuild after slice 3's deploy is a runbook step with a check that `v_public_offers` rows = OFFER documents | §3, §13.4, §20 (in place) |
| A-5 | Published offers outlive a category-rule change | Owner Q18; recommended design §23.4.3 (slice 2) | §8, §11, Q18 |
| A-6 | Too many branch updates reindex every offer | `OfferDocumentSource` queues the branch reindex only when `changedFields` holds `status`, `location` or `serviceAreas`, or for `ProviderVerified`. The delivery also marks the branch's offer documents unsearchable when it does (§23.4.4). Slice 3's perf measures one `BranchUpdated` of a 1,000-offer branch through the availability writer and through the reindex | §13.2, §17 |
| A-7 | `ck_unit_needs_amount` narrows approved 08 G-1 | The CHECK allows a unit on FIXED, STARTING_AT and HOURLY; the API enforces Q3's answer; Q3 reworded as a change to G-1; a §2 row added | §2, §3 (in place), Q3 |
| A-8 | Expiry job fixes | `FOR NO KEY UPDATE SKIP LOCKED`; `ORDER BY valid_until, id` (matches `ix_offers_expiry`); the continuation batch queued with `JobScheduler.EnqueueAsync` and no dedup key (as `BranchAvailabilityRefreshJob`); the `RecurringJob` built from `Catalog:Expiry:IntervalMinutes` so `EnsureValid` checks it at worker start; race tests job × confirm and job × publish | §8 (lock in place), §14 |
| A-9 | A replayed create loses Location and ETag | The create answer carries neither (the DTO has `version`; the client reads the offer's ETag from `GET`); a test replays a create and gets the same status and body | §9.1 |
| A-10 | Error codes not in 03 | Listed with status and placement in §23.5; `stock_not_applicable` replaced (§23.5) | §4, §5, §8, §10 |
| A-11 | "Recently confirmed" undefined | `offers.expired_at` (set by the expiry job). Publishing from EXPIRED needs `price_confirmed_at > expired_at`; tests at both sides of the instant | §8 |
| A-12 | Minimum hours missing from search cards | `search_documents.price_min_hours` in 0059 and `CardPrice.minHours`; Q17's "minimum hours on both" holds | §3, §13.6 |
| A-13 | Perf method | A control run of current `main` on dataset v5 before slice 3's code (data and code measured apart); v5 seeds matching `catalog_items` and PUBLISHED `catalog.offers` (B-2), so reindexes rewrite rather than delete and slice 4's reads can be measured; the new card columns are read for the page's cards only, not in `SearchSql.CandidateColumns` | §17 |
| A-14 | Freshness windows from two caches | Accepted and stated: after a policy edit a search card and a profile may differ for up to `Taxonomy:CacheSeconds`. One test pins that `SearchSql.PassesFilters`' FRESH rule and `OfferFreshness` agree at the exact window boundary | §7 |
| A-15 | `category_profiles` change in 0056 | 0056 sets the default row's `are_batches_allowed`, drops `ck_category_profiles_default_complete` and adds it again with the column; Taxonomy's snapshot load, `GET /v1/categories/{id}`, the admin profile editor (DEC-010) and `TaxonomyChanged` carry the field: slice 1's Taxonomy changes | §3, §20 |
| A-16 | Slice 6 prefix lookup | Check `datcollate` first (under `C` the current index serves the prefix); if a rebuild is needed, create the new index under a new name, then drop the old, with `lock_timeout` as 0034; prefix ends in `\|` (A-2, B-8) | §13.5 |
| A-17 | NIT: `q` in ILIKE | `%`, `_` and `\` escaped (also S-11) | §9.2 |
| A-18 | NIT: copy's `FOR SHARE` | Stated: it only holds off the expiry job; the branch lock already orders edits | §14 |
| A-19 | NIT: creator's "branch not PUBLISHED" clause unreachable | Kept as defence in depth; `ScopeCheck` carries the branch's status; tested | §10 |
| A-20 | NIT: publish without `Idempotency-Key` | Deliberate: offer publish follows 03 ("—"); `If-Match` makes a replay a 412 or a 200 that writes nothing, whereas branch publish predates If-Match on transitions | §9 |
| A-21 | NIT: title order language | API-21.2 orders by the title shown in the request's language (Kannada title when `kn` and present, else English), compared `COLLATE "C"` (stable across replicas, matches the cursor), then id | §12 |
| A follow-ups | | Each request moves the offer's `version` once (one UPDATE for item, fields and confirmations). Race tests added to §14: an offer write × a branch publish; an early return after the lock (404 or 412) followed by the next write to the same branch | §14 |

### 23.2 Second architect review (§22b)

| # | Finding | What changed |
|---|---|---|
| B-1 | `ix_sd_branch` exists | As A-1; §3 now says the reindex reads a branch's ≤ 1,001 indexed ids through it and sorts them |
| B-2 | An OFFER source makes a rebuild delete seeded perf and relevance documents, and §13.4 hides it from `refuse_reindexed_seed` | Dataset v5 **and** the relevance seed (`9100-*`) write `catalog.catalog_items` and PUBLISHED `catalog.offers` rows whose ids equal the documents', on `provider-branches.sql`'s branches. `refuse_reindexed_seed` also compares the seed's document count before and after the run. A perf test makes a reindex delete one seeded document and expects the run to refuse to record. Slice 3 |
| B-3 | Distance shown for a service-area-only branch before the reindex | As S-16: §23.4.4 |
| B-4 | The purge can't delete append-only histories | As A-3: §23.4.1 (locks named there) |
| B-5 | Reindex only for changes that reach an offer document | As A-6; a test shows a contacts change queues no job. The source's doc comment names the events it will need later: `BusinessManagementChanged` (03 §1.3) and ST-081's business suspension or archive |
| B-6 | Where the shared rules live | `OfferFreshness` goes in **`Taxonomy.Contracts`** beside `CategoryFreshness` (no Contracts assembly references another), taking windows and a managed-since instant (S-9). This overrides §7's "in `Catalog.Contracts`". A boundary test against `SearchSql`'s in-stock filter (A-14). `ProviderPermissions` and the two catalog permission names move to `Provider.Contracts` |
| B-7 | HOURLY's unit | As A-7 |
| B-8 | Exact-model prefix matches longer models | The arm matches `identity_key LIKE @brandModel \|\| '\|%' ESCAPE '\'` with `%`, `_` and `\` escaped in the key, so only the exact model followed by `\|` matches (the category always follows, A-2); bounded by `Search:Query:MaxModelCandidates` (50) in distance order; a near-miss model test (`hs1200` vs `hs12000`); search-relevance confirms. Slice 6 |
| B-9 | `MaxBatchesPerOffer` vs the CHECK | Host start refuses a value above 10 (the table's CHECK); a test with 11 |
| B-10 | Perf shape and per-candidate cost | §17 states the candidates a broad query reads in one ring at 5 lakh on v5; the gate keeps a branch-heavy profile (v4's shape as a second profile alongside v5); large-area SERVICE_AREA_ONLY offers (compressed `location_cells`, not HOT) are in the 20,000-confirmation HOT measurement |
| B-11 | Published offers after a category or item change | Q18, as A-5 (§23.4.3); the view-join alternative B-11 recommends is recorded there |
| B-12 | Slice 2's events don't wait; slices 3 and 4 deploy together | §20 corrected in place; rebuild and count check in slice 3's runbook |
| B-13 | Expiry job `FOR UPDATE` | As A-8 |
| B follow-ups | | **ST-201:** recorded for ST-201: batch the ALL_OR_NOTHING import or take branches in id order and bound how long they are held; insert new items sorted by `identity_key`. **0058's one-off `DELETE`:** `SET LOCAL lock_timeout`, and the file says a row deleted while a writer was about to write is harmless (the document's version guard stays). **Strangers first:** a stranger's PATCH, publish or DELETE without `If-Match`, or create without `Idempotency-Key`, on another business's offer or branch → 404, not 428 or 400 (test). **Registrations:** the API host registers `ICatalogBranchAccess`, `ICategoryRuleSource`, `IOfferCardSource`; the worker `OfferDocumentSource`, `BranchOffersReindexJob`, the expiry, purge and category-pause jobs, mindful of the `default` queue's concurrency of 1; a test starts each real host. **`IOfferCardSource`** takes the profile read's connection. **k6 `provider-offer-update`:** real owner sessions spread across enough users that the 120-a-minute per-user limit isn't what is measured. **Daily availability refresh:** bounded by documents, or measured on v5. **View dependency:** `v_public_offers` depends on `v_public_branches`, so a Provider migration that recreates its view must recreate Catalog's; slice 2 adds this to the developer notes. **ST-086 error codes:** §23.5 |

### 23.3 Security review

| # | Finding | What changed |
|---|---|---|
| S-1 | Every id resolved inside its business | By `offerId`: read the offer's `branch_id` and `business_id` from its row, then `CheckAsync` on that branch; missing, REMOVED, archived-branch and no-role offers all answer the same 404 before validation. `ICatalogBranchAccess` filters roles by the branch row's own `business_id` **and** `branch_id`. Writes use the branch row's `business_id`; PATCH can't change `branchId`. `catalogItemId` ownership is checked before the one-offer-per-item 409. The find-or-create read selects by `coalesce(owner_business_id, zero) = @business AND identity_key = @key`. Copy: both branches, one business, every `offerIds[]` of `fromBranchId`, else the whole call 404. Slices 1, 2, 5 |
| S-2 | The permission table exactly | `Grants` gains only `catalog.offer.edit` and `catalog.stock.confirm` (not `catalog.import`); CATALOG_EDITOR gains no `branch.*` or `business.*`; `permissions[]` ignored until ST-102. **A draft creator may create and edit offers but not publish them:** publish → 422 `invalid_state_transition` with `owner_required` in `errors[]`, and 404 once an OWNER exists. Overrides §10's table row. Slices 1–2 |
| S-3 | Contact text in every public field | `ContactText` also on `brand`, `model` and every string attribute value (item and offer, EN and KN); attribute keys must be the category's defined keys (unknown → 400), enum values its codes, free-text values ≤ 100 characters. URL-shaped text (`://`, `www.`, a dotted domain) refused in titles, names, brand, model, attribute values, units and batch notes; in descriptions at least `wa.me`, `whatsapp.com`, `t.me`, `telegram.me`, `tel:`, `mailto:` refused, plain website domains left to moderation (ST-064/ST-071). `newItem.name` is checked before any insert into `catalog_items`. Tests per field: the ST-050 S-4 list, a line break in the number, full-width digits and plus, Kannada digits, the split-across-fields case (accepted, noted). Slice 1 |
| S-4 | SUSPENDED can't be removed, re-offered or copied | DELETE of a SUSPENDED offer → 422 `invalid_state_transition`; copy refuses SUSPENDED and REMOVED sources (422, named in `errors[]`); SUSPENDED stays inside `ux_offer_branch_item_active`. `offers.suspended_at` (set by ST-071) marks an offer that has ever been suspended; the purge never deletes it. Overrides §8's "any status → REMOVED". Noted for ST-071. Slices 2, 5 |
| S-5 | Write rates and amplification | (a) The 03 §4.3 per-user write bucket, 120 a minute (`RateLimits:WritesPerUserPerMinute`), partitioned by user id, on every `/v1/provider/*` write (existing ones too), 429 with `Retry-After`; in process per replica, as the per-IP bucket is, stated. (b) `Catalog:MaxItemsPerBusiness` (5,000) provider-origin items per business → 422 `item_limit_reached`, counted under the business `FOR SHARE` lock, so concurrent sibling-branch creates can pass it by at most their number: a bound against floods, not an exact quota, stated; and the purge deletes provider items no offer references. (c) Coalesced branch reindex jobs: §23.4.2. Slices 1, 3 |
| S-6 | Attribution without audit rows | `offers.created_by`, `updated_by` (last writer), `removed_by`: provider-only, never in a view, DTO, event or document; listed for ST-086. Slices 1–2 |
| S-7 | Retention of offers, items and histories | Archived branches' and businesses' offers purged on the same clock from the archive date; confirmation rows older than `Catalog:HistoryRetentionDays` (365, Q20) deleted; price history kept with `actor_user_id` nulled after that period; unreferenced provider items deleted; batches with `SKIP LOCKED`; nothing left in Search. §23.4.1. Slice 2; periods to OD-11 and 05 §4 via ST-086 |
| S-8 | Offer detail's branch block | `branch.localityName` from `v_public_branches` (the profile's locality), never from a private address; API-21.2/21.3 take no `lat`/`lon` and return no distance or `coversYourArea`. Test: scanner over a SERVICE_AREA_ONLY branch whose private address is in another locality. Slice 4 |
| S-9 | Ownerless and reclaimed businesses | Search's offer card drops `stock` for a non-MANAGED business (as §12's card does). A confirmation counts only if later than the business's `management_changed_at` (exists, 0032; 0057 appends it to `v_public_branches` and `v_public_offers`), else UNKNOWN (public STALE). The offer source writes such confirmations into documents as null; slice 3 finds the event that moves `management_status` into branch documents and queues the offer reindex on it, or records the gap for the story that builds reclaim (B-5's `BusinessManagementChanged`). Slices 3–4 |
| S-10 | Scraping of prices | §12 corrected in place: the control is the host-wide per-IP bucket (60 a minute), not a 120/min anti-scrape bucket. `limit` ≤ 50 on API-21.2; no `updatedSince`, bulk or export parameter; price history never public. Real client address behind Cloudflare is DevOps' ST-084 item. Slice 4 |
| S-11 | Input bounds and logging | 64 KiB body limit on offer endpoints (413); attributes ≤ 30 keys; `q` 1–60 with `%`, `_`, `\` escaped; `validUntil` in the future and ≤ `Catalog:MaxValidityDays` (365) ahead; validation failures name field and code only, never the value, in the body or the log; the access log drops the query string for `/v1/provider/*`. Slice 1 |
| S-12 | Security reviews per slice | Slices 2 and 5 now have a security review (§20) |
| S-13 (HIGH) | The draft-creator rule must end for good once a business has been public | **One rule for every permission, branch and catalog alike:** the creator holds permissions only while the business's `publication_status = 'DRAFT'`, its `verification_status` is neither VERIFIED nor REVOKED, and no ACTIVE OWNER exists, read from the business row (locked in the transaction for writes). `ScopedBusiness` gains `PublicationStatus`. The branch permissions are corrected in the same slice-1 change. A draft linked by a claim (`ClaimLinking`) is archived; its offers are never copied or moved and are purged on the archive clock. Overrides §10's creator row. Tests: VERIFIED → REVOKED with the OWNER role revoked → creator 404 everywhere; a draft with a PENDING claim → allowed, nothing public; a linked draft's offers never public |
| S-14 | Role holders write only to a VERIFIED, MANAGED business | Create, patch, publish, confirm and copy by a role holder → 422 `business_unmanaged` unless the business is VERIFIED and MANAGED, checked on the business row locked `FOR SHARE`; pause, DELETE (S-4 aside) and reads stay allowed. The creator path is S-13's. Extends §7's confirm-only rule. Owner Q19. Test: UNMANAGED business with an ACTIVE CATALOG_EDITOR → create, patch, publish 422, nothing written, no outbox row; pause 200. Slices 1–2 |
| S-15 | The purge must be able to delete append-only history | §23.4.1: a guarded DELETE in the trigger, which checks the offer row itself (the architect's mechanism, A-3, which S-15 allows in place of a `SET LOCAL` flag) |
| S-16 | An offer document must not keep a point its branch no longer shows | §23.4.4. Plus a hint in ST-053's editor under a service-area branch's description ("Don't type your home address: customers see this"), for ux-localization; no server check |

### 23.4 Designs the reviews asked for

#### 23.4.1 Purge and history retention (A-3, B-4, S-4, S-7, S-15): designed, stays in slice 2

- **Triggers (0056, so no window where the rule differs).** On the three histories, `BEFORE TRUNCATE` uses
  `platform.forbid_mutation`; `BEFORE UPDATE OR DELETE` calls `catalog.guard_history_mutation()`:
  - UPDATE is refused, except on `offer_price_history` an update whose only change is `actor_user_id` to NULL on a
    row older than the history floor (S-7's anonymisation);
  - DELETE is allowed only when the row's offer is REMOVED with `removed_at < now() - 30 days` and `suspended_at IS
    NULL`, or, on the two confirmation tables only, when `confirmed_at < now() - 90 days`.
  The floors (30 and 90 days) are constants in the trigger; host start refuses `Catalog:RemovedRetentionDays < 30` or
  `Catalog:HistoryRetentionDays < 90`, so the configured periods (180, 365) always sit above them. The trigger
  checks the data, never a session flag, so no ordinary code path can delete history by mistake. `catalog.offers`
  gets the same guard for DELETE (only a REMOVED, never-suspended offer past the floor). History foreign keys to
  `offers` are `ON DELETE RESTRICT`, so the purge must delete histories first.
- **Job `catalog.purge-offers`** (worker, `default` queue, daily `RecurringJob` built from config, single-run by
  window dedup; batches of `Catalog:Purge:BatchSize` = 500, one transaction each, continuation queued without a
  dedup key):
  1. Archived branches: `Provider.Contracts` gains `IArchivedBranchSource.ListAsync(archivedBefore, afterId, limit)`
     (branches whose own or whose business's `archived_at` is older than the retention); their offers that aren't
     SUSPENDED or REMOVED become REMOVED with `removed_at` = the archive date and `removed_by` null (offers only,
     `FOR NO KEY UPDATE SKIP LOCKED`; they are not public, so no event).
  2. Removed offers: `WHERE status = 'REMOVED' AND removed_at < now() - @retention AND suspended_at IS NULL AND
     id > @after ORDER BY id LIMIT @batch FOR UPDATE SKIP LOCKED` (`FOR UPDATE`, since the rows are deleted; promotions
     are deleted first once ST-061 exists); then their price history, stock and service confirmations; then the
     offers; then the batch's businesses' provider-origin items that no offer references (`FOR UPDATE SKIP LOCKED`;
     find-or-create reads an item `FOR KEY SHARE`, so an item about to be used is skipped, not deleted under it).
  3. Live histories: confirmation rows older than `Catalog:HistoryRetentionDays`, in id order; price-history
     `actor_user_id` nulled after the same period.
  Locks follow §14's order (offer rows → items → histories), take nothing in Provider (the contract read is a plain
  read) and never wait. Search needs nothing: an offer's document left when it stopped being public, and §13.4
  deletes its state row with it. Tests: the job moves past rows it keeps (a SUSPENDED-ever offer, a 179-day one); an
  offer removed 181 days ago, an archived branch's offer and a 366-day-old confirmation are gone with nothing in any
  Catalog or Search table; an UPDATE, and a DELETE of a live offer's history, still raise.

#### 23.4.2 Coalesced branch offer reindex (S-5, A-6, B-5)

`search.branch_offer_reindex (branch_id uuid PRIMARY KEY, requested_generation bigint NOT NULL,
running_generation bigint)` (0059). The delivery of a qualifying `BranchUpdated` or `ProviderVerified` locks the
branch's row (`INSERT … ON CONFLICT DO UPDATE`), increments `requested_generation`, and queues a first job only when
`running_generation` is null (setting it). Each job batch takes the same row first; on its last batch, if
`requested_generation` > the generation it ran, it starts one new pass from the start, else clears
`running_generation`. So 50 branch edits make at most one running chain and one pending pass per branch. The row is
the leftmost search lock: generation row → index state → availability → documents. The architect confirms the shape
in slice 3's review (S-5 asks for it). Test: 50 `BranchUpdated` in a row → at most two reindex jobs for the branch.

#### 23.4.3 Category-rule change pauses published offers (A-5, B-11; owner Q18)

**Not built yet:** it comes with the screen that edits category rules, ST-081's taxonomy edit (DEC-116).

A Catalog consumer of `TaxonomyChanged` (its own delivery job, ARC-04.5) queues `catalog.pause-offers-for-category
{categoryId, afterId}` for the changed category and its descendants (rules inherit). Each batch takes PUBLISHED offers
whose items are in those categories and whose effective rule now refuses them (hidden, directory-only, restricted,
price type no longer allowed, batches present but no longer allowed), `FOR NO KEY UPDATE SKIP LOCKED`, moves them to
PAUSED with `offers.pause_reason = 'CATEGORY_RULES'` (provider pauses write `PROVIDER`), bumps `version`, writes
`OfferingChanged`; skipped rows re-queue the batch. Because the worker's and the API's Taxonomy snapshots can be up to
`Taxonomy:CacheSeconds` old, a second pass runs that long after the event, catching a publish that passed the old
rule. The provider's list and editor show the reason; republishing runs the publish checks. Offer locks only, as
the expiry job. Tests: a category made directory-only → its published offers PAUSED and gone from search; a publish
in the snapshot's lag → paused by the second pass.

#### 23.4.4 The location-change window (S-16, B-3, A-6 option)

- **Cards:** in `SearchCards.WithBranch` the hydrated `branch.LocationType` wins: SERVICE_AREA_ONLY clears
  `DistanceKm` and `IsLocationApproximate`, whatever the document says (lesson: a privacy decision reads the hydrated
  source). Test: a document saying STOREFRONT, a branch card saying SERVICE_AREA_ONLY → no distance.
- **Matching and sort:** the delivery that queues the reindex (changes to `status`, `location` or `serviceAreas`)
  sets `is_searchable = false` on the branch's OFFER documents in its own transaction (one `UPDATE … WHERE branch_id
  = … AND doc_kind = 'OFFER'` through `ix_sd_branch`, at most 1,000 rows), after taking the generation row and the
  documents' state rows in key order (the indexer's order). The reindex job rewrites them from the source, which every
  writer reads after taking its state locks, so nothing written later carries the old point. Offers are briefly
  absent from search rather than shown at an old point; accepted. Test: switch a public branch with offers to
  SERVICE_AREA_ONLY and search before the job runs → no offer card with a distance, none found outside the
  coverage; the LOC-05.3 scanner covers the window.

### 23.5 Error codes (A-10, B follow-up; for ST-086)

| Code | Status | Placement |
|---|---|---|
| `business_unmanaged` | 422 | top-level (S-14, API-50.6) |
| `offer_limit_reached`, `item_limit_reached` | 422 | top-level |
| `category_directory_only`, `category_restricted` | 422 | top-level on create and patch |
| `price_type_not_allowed` | 422 | top-level on create and patch; a field code in `errors[]` on publish |
| `stock_missing`, `category_not_available`, `valid_until_passed`, `price_not_recently_confirmed`, `owner_required` | 422 `invalid_state_transition` | field codes in `errors[]` on publish |
| `batches_not_allowed`, `unit_not_allowed`, `required_for_price_type`, `price_forbidden_for_quote`, `range_requires_starting_at`, `range_not_above_amount`, `mrp_below_amount`, `mrp_products_only`, `min_hours_hourly_only`, `not_available` | 400 `validation_failed` | field codes |
| `stock_not_applicable_to_service` (03's existing code) | 400 `validation_failed` | field code, a SERVICE offer |
| `stock_not_tracked` (replaces `stock_not_applicable`) | 400 `validation_failed` | field code, a PRODUCT in a category that doesn't track stock; kept apart from 03's code because the provider's fix differs (category, not kind) |

### 23.6 Configuration added (§16)

`Catalog:MaxItemsPerBusiness` 5,000; `Catalog:HistoryRetentionDays` 365 (≥ 90); `Catalog:RemovedRetentionDays` 180
(≥ 30); `Catalog:MaxValidityDays` 365; `Catalog:Purge:BatchSize` 500; `Catalog:MaxBatchesPerOffer` ≤ 10 (B-9);
`RateLimits:WritesPerUserPerMinute` 120; `Search:Query:MaxModelCandidates` 50. All provisional, all checked at
host start, each with a test that reaches it.

### 23.7 Slice 1 as built (branch `st-060-slice1`, 2026-12-18)

What the build settled that the sections above left open; listed for ST-086 where it touches 03.

- **Q6, search-relevance's answer (AGREE WITH CONDITIONS, 2026-12-18).** Any visible category that takes offers is
  right: a priced, fresh offer is stronger proof than the shop's category (01 §3.3), and a BRANCH document's
  `category_ids` stay the business's own (0054), so an out-of-category offer never makes its branch a
  POTENTIAL_SELLER card (SRCH-05.1 unchanged); the relevance corpus already has 4 such offers. One risk: an offer that
  matches a query only by its category is still an EXACT_OFFER and ranks above providers, so a stuffed SERVICE offer
  ("plumbing" at a FIXED price from a kirana) would come before real plumbers. **Conditions, slice 3:** (1) a BRANCH
  document's `category_ids` are never merged with its offers' categories (test: an offer in Personal care for a
  Groceries kirana leaves the branch document unchanged, and "toothbrush" returns the kirana as EXACT_OFFER); (2) corpus
  queries before slice 3 closes: "plumber" and "ಪ್ಲಂಬರ್" with an out-of-category SERVICE offer from a non-plumber
  against local plumbers graded 3; a branch with many offers in one category against single-offer shops ("personal
  care" browse); "toothbrush" and "tooth brush" with the kirana's offer in the top 3. If either of the first two drops
  the score or puts a grade-0/1 offer first, search-relevance proposes the fix in slice 3 (an offer that matches only
  by category stops being EXACT_OFFER, or a per-branch cap on a page). Later, no requirement yet: a moderation report
  of distinct categories per branch, and an admin limit if stuffing shows in the pilot.
- **Slice 1 writes drafts only.** `publish: true` on create → 400 `not_available` (field `publish`), and PATCH edits a
  DRAFT only (any other status → 422 `invalid_state_transition`), until slice 2 brings publishing and EVT-15: a change
  to a published offer must send `OfferingChanged`.
- **Histories from slice 1.** A create or PATCH that states a price, stock or service details writes the price history
  (SET, CHANGED, RECONFIRMED), the stock confirmation or the service confirmation in its transaction, so slice 2's
  confirm finds every offer's history from its first write.
- **Identity key (§9.1 as built).** The `name:` form carries the identity attributes too (`name:brand|name|categoryId|
  kind|key=value…`): without them a change of an identity attribute on an item with no brand and model would find the
  same item and be lost.
- **Where attributes live (§9.4 as built).** `newItem.attributes` takes the category's identity attributes only
  (`not_identity_attribute`), `attributes` the others only (`identity_attribute`); a required attribute must be in one
  of the two. TEXT values are 1–100 characters with the contact and link checks (S-3); NUMBER and UNIT_NUMBER values
  are at most the amount ceiling with two decimals (security code review C-2); an unknown key is named only as
  `attributes` (C-3).
- **Titles.** When the item found by its key has another name (or Kannada name) than `newItem.name` (`nameKn`), the
  offer keeps the sent one as `titleOverride` (`titleOverrideKn`), unless the body sets the override itself.
- **MRP** is taken on a product's FIXED or STARTING_AT price (any type with an amount; QUOTE refuses it).
- **The `freshness` list filter reads every offer of the branch** (at most `Catalog:MaxOffersPerBranch`, each row's
  JSON parsed) on every page, since the windows are per category and the rule is C#'s; the plain list reads a page.
  Bounded, but its cost grows with the branch (architect review, CS-42; security code review C-7). Slice 2 or ST-062
  adds a SQL first pass on the `*_confirmed_at` columns against each category's window, then reads the page's rows.
- **Contact text (DEC-032, security code review C-1).** Any run of non-letters between digits joins them, so ten or
  more digits joined only by punctuation read as a phone: "1,500, 2,000, 3,500" and "10:00-13:00, 16:00-20:00" are
  refused in public text, while "1,500 to 2,000" passes. Accepted: an allowlist of separators that let lists through
  also let "98450, 12345" and "98450–12345" through (architect review of the fix). ST-053's editor explains the
  refusal; the owner may revisit it with real provider text.
- **A hidden or unknown category** is 422 `category_not_available` (top-level) on create and PATCH, before any field
  rule, as directory-only and restricted are.
- **Provider freshness and management.** Provider answers treat only an UNMANAGED business as "not managed" (all its
  facts STALE); a draft's NEVER_MANAGED business reads its own confirmations, so the creator's editor shows FRESH,
  AGING and UNKNOWN as they are. Public answers (slice 4) keep search's rule (MANAGED only).
- **Field codes added (for ST-086, beside §23.5):** `required`, `invalid`, `too_short`, `too_long`, `too_many`,
  `out_of_range`, `contact_details_not_allowed`, `link_not_allowed`, `read_only`, `only_one`, `unknown_attribute`,
  `identity_attribute`, `not_identity_attribute`, `kind_not_allowed`; all inside `errors[]` of 400 `validation_failed`.
  A body whose fields don't read (wrong JSON type, a later story's field) is answered with those errors first; the
  shape and value rules run once it reads.
- **The body (S-11).** Offer endpoints read their body themselves, at most 64 KiB counted as it arrives (413
  `payload_too_large`); a create reads it, checks `branchId` (404 to a stranger, before the Idempotency-Key), then the
  key; a PATCH checks the offer, then If-Match, then reads it. A stranger's body over 64 KiB gets 413: its branch can't
  be read, and the answer names nothing.
- **S-11's access log.** No request is logged with its query string: the ASP.NET Core request logs stay at Warning in
  both hosts (`ShippedLogLevelTests`), and spans drop `url.query` (ST-082 S-4); nothing to add.
- **The per-user write limit (S-5)** runs after authorization (the user is known only then) and before idempotency, on
  every POST, PUT, PATCH and DELETE under `/v1/provider/`; a guest's write is left to the endpoint.
- **A-15.** `are_batches_allowed` reaches the snapshot, `GET /v1/categories/{id}`'s profile and `ICategoryRuleSource`.
  There is no admin profile editor and no producer of `TaxonomyChanged` yet, so nothing else carries it.
- **The draft creator (S-13)** is one rule in `ProviderScope` for branch and catalog permissions; `BusinessDraftService`'s
  own-draft condition also ends at REVOKED.
- **NFKC turns `²` into `2`**, so a unit "m²" is stored "m2" (08 G-1's list keeps `²` for clients that send it raw).


### 23.8 Slice 2 as built (branch `st-060-slice2`, 2026-12-18)

What the build settled that the sections above left open; listed for ST-086 where it touches 03.

- **Migration 0059** (0057 until ST-053 slice a2 took that number, then 0058 until slice b0a did). `catalog.v_public_offers` names the offer's id `offer_id` (as `v_public_branches` names
  `branch_id`) and joins `v_public_branches` on the branch **and** the offer's own business (S-1); its columns are
  §3's list plus `currency` and S-9's `management_changed_at`. `v_public_branches` gains `management_changed_at` as its
  last column (`CREATE OR REPLACE`, so its readers don't change). Three BRIN indexes on the histories' times serve the
  retention steps, and `ix_offers_removed (id) WHERE status = 'REMOVED' AND suspended_at IS NULL` the purge's cursor.
- **Publish (API-50.8).** `422 invalid_state_transition` names each failed check in `errors[]`: `status`
  `owner_required` (a draft's creator, S-2), `categoryId` `category_not_available` (hidden, directory-only or
  restricted), else `priceType` `price_type_not_allowed`, `stockStatus` `stock_missing`, `validUntil`
  `valid_until_passed`, and `price` `price_not_recently_confirmed`, which applies only while the offer is EXPIRED
  (A-11: its price confirmed strictly after `expired_at`); once republished, an old expiry never counts again.
  `published_at` is the latest publish. `publish: true` on create runs the same checks and creates nothing on a failure.
- **Pause and DELETE** are allowed to a role holder of a business that isn't VERIFIED and MANAGED (S-14); publish,
  PATCH and confirm are not. SUSPENDED answers 422 to every transition, PATCH and confirm (S-4). A removed offer's
  event is `status` with status REMOVED and the version the removal moved to.
- **PATCH** edits DRAFT, PUBLISHED, PAUSED and EXPIRED offers. A published offer stays publishable: a PATCH that would
  leave a stock-tracked product without a stock status is `400` `stockStatus` `required`.
- **Confirm (API-50.6).** The endpoint checks the offer with `catalog.stock.confirm` before the body (64 KiB) and the
  Idempotency-Key; the service then locks the branch that check found and reads the offer again under it (a removal
  in between is the same 404). Body: `fields` a non-empty list of `PRICE`, `STOCK`, `SERVICE_DETAILS` (a repeat counts
  once); `stockStatus` and `stockQuantity` only with `STOCK` (else `invalid`); a null `stockStatus` keeps the stored
  one, a null `stockQuantity` clears it. Field codes on `fields`: `stock_not_applicable_to_service`,
  `stock_not_tracked`, `kind_not_allowed` (SERVICE_DETAILS on a product); `stockStatus` `required` when STOCK has no
  status sent or stored. `If-Match` is optional; when sent, any value but the current version (an unreadable one
  included) is 412. **A draft's creator may confirm** its draft's offers, as its create and PATCH already confirm what
  they state: S-14 limits role holders to a VERIFIED, MANAGED business, and the creator's path is S-13's (§23.3).
- **OfferingChanged (EVT-15).** `changedFields` is computed from the offer read before and after the write in its
  transaction: `status`, `title` (title, Kannada title, the item's brand or model), `category`, `price`, `stock`,
  `serviceDetails` (each when stated, since a confirmation changes freshness, not a value), `validity`,
  `description`, `attributes` (the offer's or the item's, compared as JSON), `batches`. A create that publishes names
  `status`. A write that changes only the SKU or the quantity sends nothing. The envelope's actor is the writer, its
  correlation id the request's.
- **The expiry job** is built as §8 and A-8 say, dated by the worker's clock; its schedule comes from
  `Catalog:Expiry:IntervalMinutes`, checked at the worker's start with the other `CatalogJobOptions`.
- **The purge** runs one batch of one step per job, in §23.4.1's order (archived branches' offers → removed offers and
  their histories → unreferenced provider items → old confirmations → old price-history actors), and queues the next
  batch or step without a dedup key; each step keeps a keyset cursor where it can keep rows, so a page of kept rows
  never stalls it. Provider's archived branches come through `IArchivedBranchSource` (Provider.Contracts, a plain read
  on the job's connection). The item sweep covers every business's provider items with no offer (security code review
  C-5), with no grace period: an offer write reads the item it will point at `FOR KEY SHARE`, so an item about to be
  used is skipped, never deleted under it. Host start refuses a retention less than a day above its trigger's floor
  (30, 90 days; security code review C-10: the job's clock and the database's may differ).
- **Security code review leftovers.** C-4: `ClaimantDeletion` archives drafts by the creator rule's condition
  (never VERIFIED or REVOKED). C-5: the item sweep above. C-7: the `freshness` filter runs in SQL on a page, with the
  windows and stock rule of the branch's categories passed as arrays (a first pass reads only the categories);
  `OfferListTests` pins it against `OfferFreshness` at the window's exact end.
- **The k6 `provider-offer-update` scenario** gives each virtual user its own draft business, branch and offer. They
  stay drafts: a creator can't publish (S-2) and no owner can be made through the API, so the measure leaves out the
  `OfferingChanged` row a published offer's write adds (perf README, "Still to come"). Not yet run: the perf stack
  replaces the shared compose stack's containers (developer notes).
- **Not built in slice 2: the category-rule pause (§23.4.3, Q18).** Its trigger, `TaxonomyChanged`, has no producer
  yet (no admin profile editor, §23.7 A-15), so a consumer here could only be run by tests. It is left for the story
  that builds the profile editor or the first producer of `TaxonomyChanged`; until then a category's rules change only
  by migration, and such a migration must say what happens to the published offers it makes refusable. The owner
  agreed (DEC-116): it is built with ST-081's taxonomy edit.

### 23.9 Slice 3 as built (branch `st-060-slice3`, 2026-12-19)

What the build settled that the sections above left open; listed for ST-086 where it touches 03.

- **Migration 0060** (0059 until ST-053 slice b0a's 0058 moved slice 2's view to 0059). The four card columns on `search_documents` (no index), `search.branch_offer_reindex` with a
  `running_since` column §23.4.2 didn't have, and the one-off `DELETE` of orphaned `search_index_state` rows under
  `SET LOCAL lock_timeout`, and `ix_sd_business` on `search_documents (business_id)` (see the events below). The
  reindex row's CHECKs: `requested_generation > 0`, and a running generation between 1
  and the requested one exactly when `running_since` is set (`SearchOfferSchemaTests`).
- **A chain that died doesn't block its branch.** §23.4.2 left a dead chain's `running_generation` set for ever, so no
  later request would start one. A request now also starts a chain when the running one hasn't run a batch for
  `Search:Indexing:BranchReindexStaleMinutes` (30; each batch refreshes `running_since`). The replaced chain's next
  batch reads another generation under the row lock and stops, so two chains never both rewrite a branch.
  `BranchOfferReindexTests.A_request_restarts_a_chain_gone_silent_and_the_old_chains_batch_then_stops`.
- **The events.** `OfferingChanged` rewrites its offer in the delivery. `BranchUpdated` queues the branch's reindex
  and hides its offer documents only when `changedFields` holds `status`, `location` or `serviceAreas` (A-6, B-5);
  a payload with no `changedFields` fails the delivery (retried, never "no change"). `ProviderVerified` **and
  `BusinessOperationalStatusChanged`** (EVT-13, which ST-053 slice a2 added after this design: offer documents carry
  the operational status) queue a reindex for each branch of the business, without hiding. "Each branch" is the
  view's public branches **and** the branches the business's documents are on: `v_public_branches` leaves a
  SUSPENDED business out, so the view alone would find none and leave its documents searchable (security review
  C-13). Both sources do this, so a suspension deletes the branch and offer documents
  (`OfferDocumentSourceTests.A_suspended_business_loses_its_branch_and_offer_documents`); the index makes the lookup
  a key read. The archive of a public branch sends `BranchUpdated` with `status`, so its offers'
  documents are hidden in that delivery and deleted by the reindex (security C-12, test). A public business can't be
  archived yet (only drafts are, which were never public); ST-081 brings that and its event.
- **Lock order** (`IndexLocks`): generation row → index state rows in key order → availability rows in branch order →
  documents. The hiding takes the state rows of the branch's own document **and** its offers' documents in one
  sorted statement, so the delivery's later write of the BRANCH document re-takes a lock it already holds; taking the
  offers' rows first and the branch's after would invert the key order against a category reindex, which locks both
  kinds in one statement. The availability row is taken before the documents, as every writer does, so the
  availability consumer (row → documents) can't wait on it in a cycle.
- **The offer source** (`OfferDocumentSource`) reads `v_public_offers`, then the batch's distinct branches through
  `BranchPlaces`, the reader the branch source now uses too (one generalisation a branch). An offer whose branch
  left the view between the two reads is left out, so it is deleted. Facts as §13.2, with the description and its
  Kannada together as C text, the attribute values in key order, and S-9's rule applied here: a price, stock or
  service confirmation at or before the business's `management_changed_at` is written as null, so the card shows it
  STALE. `identity_key` only with both brand and model (security C-9's second half).
- **`management_changed_at` is never written today** (0032 created it; no Provider write sets it), so S-9's cut-off
  is empty until the story that makes a business UNMANAGED or reclaims one sets it and sends an event the offer
  source follows (B-5's `BusinessManagementChanged`). Setting it on a claim approval was considered and not done: a
  first approval would discard the confirmations of the draft's own creator, who is normally the claimant.
- **Index state retention (§13.4)** is in the writer: a deleted document's state row goes in the same command, and a
  writer waiting on that row inserts it again once the deletion commits
  (`SearchIndexRaceTests.A_writer_waiting_on_a_state_row_that_a_deletion_removes_inserts_it_again_and_writes`).
- **Cards.** `CardPrice` gains `maxAmount`, `unit` (Kannada for a `kn` request when given, else English) and
  `minHours`, never on a QUOTE. They come from `IOfferCardPrices`, one primary-key read of the page's offers after
  the branch cards' read (one after the other, so a search holds one pooled connection at a time and DEC-025's
  admission limit stays the bound on connections; security review C-16), so `SearchSql.CandidateColumns` is unchanged (A-13). In `WithBranch` a profile saying
  SERVICE_AREA_ONLY clears the distance and the approximate flag and sets the card's location type (§23.4.4), and an
  offer card of a business the profile says isn't MANAGED has no stock and `availabilityConfirmed` false (S-9).
  C-9's first half is therefore met in each reader (search here, slice 4's public reads with their contract tests),
  not in the view.
- **Q6 condition (1)** (§23.7): an offer outside its business's categories leaves the branch document's categories
  as they were, and the offer document alone carries its own
  (`OfferDocumentSourceTests.An_offer_outside_its_businesss_categories_leaves_the_branch_document_as_it_was`).
- **Not in this slice:** perf dataset v5, the control run, the HOT measurement and the k6 runs (A-13, B-2, B-10;
  §17), and search-relevance's corpus queries (§23.7, Q6: an out-of-category offer, many offers from one branch, "toothbrush",
  and a match in an offer's description alone; drafted in §23.10). `perf/run.sh` and `perf/relevance/run.sh` run
  under the fixed compose project `itsnearby` on the shared stack's ports, so they would replace the containers
  another session uses; they wait until the perf stack can run apart (developer notes) or the owner gives a window.
  The deploy runbook (`Docs/ops/runbooks/st-060-offer-search-deploy.md`) holds the OFFER rebuild and the count check
  (A-4, B-12).

### 23.10 Search-relevance review of slice 3 (2026-12-19)

Code and corpus read only (the harness waits for a perf stack apart from the shared one). **APPROVE WITH CHANGES.**
Held: an offer document carries only its own category and the branch document the business's; title, Kannada
title, transliteration, brand and model are A text, categories B, description and attributes C, as for branches;
`identity_key` stays out of the tsv; no ranking input changed (D010), and the price read comes after ranking.

| # | Severity | Finding | Done |
|---|---|---|---|
| R-1 | MAJOR | No test held Q6 condition (1). | Added (§23.9). |
| R-2 | MAJOR | The Q6 corpus queries are neither added nor run. | Done 2026-12-31 (§23.18): seven queries, run before and after the new order. |
| R-3 | MAJOR (measure first) | A match in an offer's description or attributes alone makes it EXACT_OFFER, ranked above every branch (`SearchSql`), a wider stuffing route than categories ("tap repair" in an atta offer's description). | Done 2026-12-31 (§23.18): `tap repair` failed for it (a grocer's rice third), so such a match is now only related, after the businesses. |
| R-4 | MINOR | `perf/relevance/seed.sql` builds an offer's detail text from the description alone, so NFR-05 can't see a regression in how the writer joins description, Kannada description and attributes. | Done 2026-12-31 (§23.18): the seed writes what the writer does, and `RelevanceSeedTests` compares the two column by column. |
| R-5 | NIT | The Kannada description isn't transliterated, so a `kn-Latn` query can't match it. | Accepted (Kannada work deferred). |
| R-6 | NIT | Every attribute value enters the text, booleans and numbers too. | Accepted: C weight, little noise. |

The drafted corpus additions (corpus version bump; a clean reference run is committed with them):

- **Out-of-category SERVICE offer.** A "Tap and pipe fitting" offer (plumbing, FIXED ₹99) on the Jayanagar Lakshmi
  kirana; query `plumber` from beside it: Manjunatha's plumbing branch 3, its tap-repair offer 2, the city-wide
  providers 2 and 1, the kirana offer 1. The run fails if the kirana offer is first (the pass metric alone can't
  see it; read the top 3). The kirana offer gets grade 1 on the other `plumber` queries too.
- **Many offers from one branch.** Eight personal-care offers on the Koramangala Annapoorna supermarket and a
  single-category Sri Ganesh Fancy store with one offer; query `personal care products`: the fancy store and its soap
  on page 1, not ranks 1–10 all Annapoorna (a low nDCG@10 is the signal for a per-branch cap).
- **"toothbrush" from a pure kirana.** A Colgate toothbrush offer (personal care) on the Lakshmi kirana; `toothbrush`
  and `tooth brush` from beside it: the kirana's offer first as EXACT_OFFER, the kirana branch never as a Personal
  care provider or potential seller (condition 1 end to end).

### 23.11 Slice 4 as built (branch `st-060-slice4`, 2026-12-19)

What the build settled that §12 left open; listed for ST-086 where it touches 03.

- **No migration.** Every read goes through `catalog.v_public_offers` and `provider.v_public_branches` (ARC-02.3);
  `PublicOfferStore` holds the reads, each on one pooled connection; the detail reads its offer and branch in one
  repeatable-read snapshot, so a branch leaving the view between the two can't answer half.
- **`IOfferCardSource`** (Catalog.Contracts, the name §12 gives) has the preview only; Provider references
  Catalog.Contracts, not Catalog (no cycle: Catalog references other modules' Contracts only, and Catalog.Contracts
  only `ItsNearby.Contracts`). The profile reads its preview **after** its own read, and the provider's
  public-preview after its snapshot closes, so a request holds one pooled connection at a time (as search's card
  details, C-16). The public-preview shows the
  offers customers see, so a draft branch's is `[]` until it is public (`v_public_offers` lists none before).
- **API-21.2's order** is the title shown in the request's language (`coalesce(title_kn, title)` for `kn`), then the
  id, both `COLLATE "C"` so every replica and the cursor agree whatever the database's locale (A-21). The page orders
  by the title's **first 200 characters** (`PublicOfferStore.MaxSortTitleChars`, `left()`): 0056 bounds every title
  to 200 except a platform item's Kannada name, which nothing bounds, and the cursor must stay bounded. The cursor is
  base64url JSON `{title, id}`, unsigned (both are in the answer already); one longer than
  `200 × 12 + 64` bytes decoded (a non-BMP character is two `\uXXXX` in the web JSON) is refused unread, and so is
  anything that isn't JSON of a title and a non-empty id, or whose title has a NUL (Postgres refuses it in `text`)
  or more than 200 code points (`invalid_cursor`; security code review C-17). `limit` 1 to 50, default 20, else
  `validation_failed`. A malformed, unknown or non-public branch id is `404 not_found`, as API-21.1.
- **API-21.3:** an offer not in `v_public_offers`, or a malformed id, is `404 not_found`. `price.mrp` on a product's
  detail only (owner Q17), `serviceDetails` on a service's only, stock on a product's only (V2-LIF-03.1), each
  whatever the row holds. The branch block's `name` is `BranchNames.Combine(business, branch, " – ")` (the card's
  joiner; Kannada names when both are given for `kn`), `localityName` the branch's public locality from the search
  vocabulary in the request's language, never the private address's.
- **The preview's order** is the newest **counted** confirmation (price, stock or service details after
  `management_changed_at`), never-confirmed last, then id (security code review C-19).
- **Freshness** is `OfferFreshness.PublicStateOf` at read time with S-9's cut-off: a confirmation at or before
  `management_changed_at` is passed as none, so it reads STALE with `confirmedAt` null, the same rule as slice 3's
  documents. A business that isn't MANAGED shows no stock and STALE prices.
- **QUOTE** cards copy the row: 0056's `ck_price_semantics`, `ck_unit_needs_amount` and `ck_min_hours_hourly`
  already hold that a QUOTE has no amount, range, unit or minimum hours (AC-CAT-02), so the reader doesn't repeat it.
- **`images` is `[]`** until the media story; **no price history** (P1).
- **Answers are `no-store`** (freshness is computed per read) and under the global guest limiter (S-10).
- **Tests:** `PublicOfferApiTests` (paging, the Kannada order across pages, every refusal, the cursor cap at its
  boundary, 404s, the detail of a product and of a class, QUOTE, S-9 after a reclaim, an unmanaged business),
  `PublicOfferPreviewTests` (ten newest confirmations, none, the provider's preview, the LOC-05.3 scanner over a
  service-area provider whose private address is in another locality, the card and detail allowlists) and
  `OfferContractTests` (the DTOs' fields by reflection, ARC-02.5) and `PublicOfferReadingTests` (a category no
  longer visible, the stock matrix, minimum hours, a locality's name in each language).

### 23.12 Slice 5 design: copy to branches (API-50.11), before code (2026-12-19)

What §9, §14, §16 and the security review (S-1, S-4, S-14) fix already: `POST /v1/provider/offers/copy`
`{fromBranchId, toBranchId, offerIds[]}`, `catalog.offer.edit` on both branches, both of one business (else 404),
every id an offer of `fromBranchId` (else the whole call 404), `Idempotency-Key`, copies as DRAFT with confirmations
null (03 API-50.11, CAT-01), SUSPENDED and REMOVED sources refused (422, named in `errors[]`, S-4), role holders
only on a VERIFIED, MANAGED business (S-14). Architect review of this note: APPROVE WITH CHANGES, 12 findings, all
taken below. What this slice settles:

1. **Setting.** `Catalog:MaxOffersPerCopy` is new (default 50, or the branch limit when that is smaller and the
   setting is unset) in `CatalogOptions`, not in appsettings, so lowering the branch limit lowers it;
   `EnsureValid` refuses to start unless `1 ≤ MaxOffersPerCopy ≤ MaxOffersPerBranch` (B-9).
2. **Order of checks** (API-04.2, S-1, architect lesson "permission before anything else answers"), as create's
   `CheckBranchFirstAsync`:
   1. the body is read (64 KiB, `OfferBodies`);
   2. `fromBranchId` and `toBranchId`, when each parses as a uuid, are checked unlocked on **one** connection through
      `ICatalogBranchAccess.CheckAsync` (C-16: one connection at a time). Either refused, or the two of different
      businesses → 404, with or without a key or a valid body;
   3. the Idempotency-Key filter (so a replay to a caller who has since lost access is 404);
   4. the shape: both ids; `offerIds` 1 to `MaxOffersPerCopy` uuids, distinct as **parsed** values (two spellings of
      one id → 400 `validation_failed`, `offerIds[j]` `duplicate`); `from == to` → 400 `same_branch` on
      `toBranchId`.
3. **Locks** (§14's copy row is extended to this): business `FOR SHARE` → both branches `FOR NO KEY UPDATE` in id
   order → source offers `FOR SHARE` in id order → items `FOR KEY SHARE` in id order → inserts. The two `LockAsync`
   calls run in branch id order; the second runs only after the first's `BusinessId` matches the one the first
   check read, and its own is compared too (a mismatch → 404, nothing written), so no business row is ever locked
   after a branch row. Its business `FOR SHARE` is one this transaction already holds, and Postgres grants that at
   once even with a `FOR UPDATE` waiting. The taxonomy rules are read before the transaction opens, as create does;
   the transaction makes no external call.
4. **Refusals, in this order**; the first class that fails answers, naming all its ids; nothing is written:
   1. an id that is not an offer with `branch_id = from` and `business_id = business` (another branch, another
      business, none) → 404 for the call, the same body as a missing branch;
   2. SUSPENDED or REMOVED → 422 `invalid_state_transition`, `offerIds[i]` `source_suspended` / `source_removed`.
      This follows S-4 and departs from §10 (REMOVED is 404 elsewhere); it reveals nothing, since it comes only after
      every id is known to be in the caller's own branch;
   3. the rules a create applies today (below) → 422 `validation_failed`, `offerIds[i]` with the planner's code;
   4. an item the target already offers (not REMOVED, the predicate of `ux_offer_branch_item_active`) → 409
      `conflict`, `offerIds[i]` `already_offered`;
   5. `count + n > MaxOffersPerBranch` on the target → 422 `offer_limit_reached`.
5. **A copy obeys create's rules.** Each copy is built as an `OfferRequest` (the source's item, the copied fields,
   no SKU, no stock, `publish: false`) and goes through `OfferFieldRules` and `OfferPlanner` on the locked rows: an
   active item of this business or the platform (`item_not_available`), a category still available, attributes
   against today's definitions, batches allowed and at most `MaxBatchesPerOffer`, the price type and unit allowed,
   `valid_until` within `MaxValidityDays`, and no contact details (DEC-032). The planner's confirmations are then
   dropped. Without this, a source written before a rule changed would make a draft that create refuses, and
   publish would never check its attributes, batches, unit or text again.
6. **Columns.** Copied (as checked by item 5): `catalog_item_id`, `title_override`, `title_override_kn`,
   descriptions, `price_type`, `price_amount`, `price_min`, `price_max`, `price_unit`, `price_min_hours`,
   `mrp_amount`, `currency`, attributes, batches, and `valid_until` when still in the future (else null).
   Null: SKU (a branch's own code), stock status and quantity (a branch's own facts; a stock-tracked product needs
   them before publish, which says so), `valid_from`, every `*_confirmed_at`, `published_at`, `expired_at`,
   `suspended_at`, `removed_at`/`removed_by`, `import_job_id`. Status DRAFT. `created_by` = `updated_by` = the caller
   (S-6, not in the DTO). DRAFT, PUBLISHED, PAUSED and EXPIRED sources may be copied; an EXPIRED one loses its past
   `valid_until`. "Stock not copied" is this design's choice (03 says only "confirmations null"), recorded for ST-086
   and the product owner.
7. **History and freshness.** No history row is written: a copy's price history starts at its first confirmation
   or price change, with no `SET` row; nothing reads `SET` as "first" (only `OfferWrites` names it). Until its
   first confirmation a published copy's price is UNKNOWN to the provider and listed by `freshness=STALE_PRICE`,
   and STALE with `confirmedAt` null to the public (S-9's reading); recorded for the product owner.
8. **Events and audit.** Drafts send no `OfferingChanged` (§13.1) and catalog edits write no audit row (Q15).
9. **Answer.** `201 Created` with `{items: ProviderOfferDto[]}` in `offerIds` order, no `Location` or `ETag` (as
   create, A-9); new ids are made in that order, so the target's newest-first list shows them reversed. A replay
   with the same key answers the stored body (API-03). A retry with a new key after a lost answer gets 409
   `already_offered` for every id, never duplicates.
10. **The race and the index.** The target branch's `FOR NO KEY UPDATE` decides two copies (or a copy and a create)
    of one item: the waiter re-reads after the winner commits and answers 409. `ux_offer_branch_item_active` is only
    the backstop; a 23505 there would mean a path wrote without the branch lock, a defect left as a 500.
11. **Cost.** No N+1 inside the locks: one source read (`id = ANY(@ids) AND branch_id = @from AND business_id =
    @business ORDER BY id FOR SHARE`, a new query since `OfferRows.ReadAsync` leaves out REMOVED), one item read
    (`ORDER BY id FOR KEY SHARE`), one conflict read (`catalog_item_id = ANY(@items)` on the target), the inserts,
    one read back for the DTOs. The per-user provider write limit counts the call once (S-5). Target: 50 copies
    p95 ≤ 300 ms (NFR-02).
12. **Tests:**
    - BOLA: both branch ids and the offer ids (another business; a sibling branch as a BRANCH_MANAGER of one; a
      third branch's offer; an offer filed under another business); a caller with roles in two businesses copying
      across them → 404, with and without a key;
    - the order: unknown branch → 404 before the body; each refusal class, and the first class answering when two
      fail; all or nothing on each;
    - create's rules: a source in a category hidden by SQL; batches on a category that no longer allows them; an
      inactive platform item; each refused with nothing written;
    - the columns copied and not copied; a past `valid_until`; an EXPIRED source; a duplicate in two spellings;
    - the setting: the host refuses 0 and a value above the branch cap; the target limit;
    - a published, never-confirmed copy's public freshness; its first confirmation's history row;
    - races, each proving both sides waited: two copies of one item (one 201, one 409, the loser waiting on the
      branch row); a copy and a create of one item in the target; A→B and B→A at once (both finish, no `40P01`);
      a verification decision waiting for `FOR UPDATE` while the copy takes its second `LockAsync` (the copy
      finishes, the decision after); the expiry job skipping a locked source; the archive of the target branch;
    - a replay, and a new key after the first answer.

### 23.13 Slice 5 as built (branch `st-060-slice5`, 2026-12-19)

§23.12 as written, with these specifics:

- **Code:** `OfferCopier` (the first check and the transaction), `OfferCopyReader` (the body), the filter
  `CheckCopyFirstAsync` and handler in `OfferEndpoints`, the queries `OfferRows.SourcesAsync`, `UsableItemsAsync`
  and `WrittenAsync` and `OfferWrites.OfferedItemsAsync`, `Catalog:MaxOffersPerCopy` in `CatalogOptions` (unset: 50 or the branch limit, whichever is smaller). No
  migration.
- **Create's rules, shared:** `OfferService.Checked` is now a static used by both, and `OfferRequest.LockedItem`
  hands the planner an item the copy already read and locked, so the planner reads no item per copy.
- **`errors[]` of a rule refusal** name a field under the offer (`offerIds[1].batches` `batches_not_allowed`) or the
  offer itself for a refusal without a field (`offerIds[2]` `category_directory_only`, `item_not_available`).
- **Lock order among copies** is .NET's `Guid` order; copy is the only path that locks two branches, so one order
  among copies is all §14 needs.
- **A moved branch:** `ICatalogBranchAccess.LockAsync` reports the business it found through the branch before the
  branch lock. The in-transaction check catches a branch moved before the copy's transaction reads it (test with a
  move that commits while the copy waits on the business); one moved while the copy waits on the branch row itself
  is not seen, which is safe only while `branches.business_id` is never updated (developer notes).
- **Tests:** `OfferCopyTests` (fields copied and not, an EXPIRED source, the BOLA matrix with and without a key, two
  businesses, branch roles, the shape, each refusal class and its order, create's rules after a change, the target
  limit, replay and a new key, S-14, a published copy's freshness and first history row), `OfferCopyRaceTests` (two
  copies, a copy and a create, copies each way, a queued verification decision, an archived target, a moved
  target), `OfferJobTests` (the expiry job skips a source a copy holds), `OfferStatusRulesTests` (the handler without
  its filter) and `UnitTests/CatalogOptionsTests`.

### 23.14 Slice 6 design: the exact-model path (§13.5, A-16, B-8), before code (2026-12-20)

§13.5 as corrected by A-16 and B-8. First draft reviewed by the architect (APPROVE WITH CHANGES, 11 findings, AR-1
to AR-11) and search-relevance (APPROVE WITH CHANGES, 12 findings, SR-1 to SR-12); the second draft by both again
(APPROVE WITH CHANGES: the architect's R2-1 to R2-5, search-relevance's R2-1 to R2-4, none blocking). Every
finding is taken below; SR-6's catalog side is a known limit (item 11), which search-relevance accepted. What this slice settles:

1. **The collation and the index (A-16, AR-1).** `postgis/postgis:16-3.4`, the image Testcontainers, compose and CI
   run, creates its databases with `datcollate` `en_US.utf8`, so `ix_sd_identity` can't serve a `LIKE` prefix.
   - 0062 only creates `ix_sd_identity_prefix ON search.search_documents (identity_key text_pattern_ops) WHERE
     is_searchable AND identity_key IS NOT NULL`. 0063 only drops `ix_sd_identity`, each file with
     `SET LOCAL lock_timeout = '5s'` as 0034, so a drop that times out under load loses no finished build.
   - Each file is one transaction (`SqlMigrator`), so not `CONCURRENTLY`: the build holds SHARE on
     `search_documents`. Searches read on; the worker's writers (`SearchDocumentWriter`, `BranchAvailability`,
     `BranchOfferReindex`) wait for the build, and one cut off by `Database:CommandTimeoutSeconds` fails its job,
     which is retried. The build reads only rows with an identity key (offers with a brand and a model). Its time
     is measured on dataset v6 and recorded here; past 30 s of write stall the migrator first gains a per-file
     "no transaction" marker and 0062 becomes `CONCURRENTLY`.
   - No code reads `ix_sd_identity` today. The runbook gains the production check before the first deploy:
     `SELECT datcollate FROM pg_database WHERE datname = current_database()` (a `C` database uses the new index too).
2. **The key's form, shared (AR-7).** `ItemIdentity` and `ItemIdentityParts` move to `Catalog.Contracts`, which gains
   a `ProjectReference` to `SharedKernel` (no dependencies; `ContactText`). New `ItemIdentity.ModelPrefixOf(brand,
   model)`: `compact(brand)|compact(model)|`, null when either compacts to empty. Tests: a golden test pins `KeyOf`
   byte for byte on existing keys (the move changes no stored key), and `KeyOf(parts)` starts with
   `ModelPrefixOf(parts.Brand, parts.Model)`.
3. **A brand vocabulary (SR-1).** No BRAND synonym exists in any migration or seed, so `Interpretation.Brand` is
   always null. Migration 0064 seeds curated BRAND rows (`expands_to` = the display name): every brand in the
   relevance documents (Havells, Crompton, Philips, Usha, Anchor, Wipro, Nandini, Bosch, Luminous, …) and the common
   brands of the four priority clusters, each with its common misspellings as their own rows ("havels",
   "philps"). English and Latin only (Kannada deferred, owner 2026-12-13). This changes more than the arm: a query of
   a brand with no category becomes PRODUCT (`IntentRules`) and ST-037 starts counting searched brands, and the suggestions start offering brands (`SuggestionIndex` builds
   BRAND targets from these rows, SRCH-01.2: ux-localization and search-relevance review them), so the corpus runs
   before and after (item 9). Typeahead completes a misspelling to its brand ("havel" → Havells), tested. A seed test
   checks that no brand term or misspelling matches a category, locality or filler term exactly or by sound, and
   lists the collisions for the owner (Nandini and the locality Nandini Layout, 0016; Anchor; Usha); "nandini milk"
   gives the brand with no place and no place suggestion, "nandini layout milk" applies the place. **Gate:** the owner approves the list
   before 0064 reaches any shared database; migrations are forward-only, so a later change needs a new file or the
   admin editor.
4. **Detection** (in `QueryInterpreter`, pure; SR-3, SR-4, SR-8, SR-9, SR-12):
   - **brand:** a BRAND synonym matched exactly or by sound (a similar match never names a brand); the first one
     when there are two. Its forms are the synonym's canonical name and, when it compacts differently, the text
     typed, which is the matched BRAND synonym's own term ("havels" → `havells`, `havels`; AR-8, SR-6);
   - **model words:** free words (not taken by the place or a filler), not in the brand's phrase, not in an offered
     place (`LocationSuggestion`), and not in any free run of up to `QueryScan.MaxPhraseWords` words that matches a
     synonym, brand, category or locality term exactly or by sound ("sector 2" is a locality term though neither
     word is, R2-1); of script Latin, Number or Alphanumeric. A measure is not a model word: a token that is a
     number followed by a unit of `QueryText.Units` (typed joined, "9w", "1200mm", or joined by `JoinUnits`,
     "1200 mm", "1.5 ton"; so "5g" and "32gb" are measures too, R2-2) or a UNIT synonym. A bare Number of 1–2 digits is one only right
     after a Latin model word ("note 13"; "nokia 105" stays). Anything else (Kannada, Mixed, a taken word) ends a run;
   - **windows** of 1–3 adjacent model words with a digit-bearing word, in this order, leftmost first within each:
     (a) an Alphanumeric word alone, or a Latin word directly followed by a digit-bearing word; (b) 3-word windows;
     (c) a digit-bearing word followed by a Latin word; (d) a bare Number alone, only when its run has no (a)
     window (a bare number scores Identity too, so it is a key only when nothing better is, R2-3). Distinct by
     compacted form;
   - **keys:** brand forms × windows, brand-major (every window of the canonical form, then of the typed form), at most `Search:Query:MaxModelKeys` (3, `[1, 10]`);
   - the interpretation gains `ModelNumbers` (the compacted windows). It goes to the interpretation sample with
     the brand (SR-11), not to the response.

   | Query | Keys |
   |---|---|
   | "havells hs 1200 fan" | `havells\|hs1200\|` |
   | "havells 3 blade hs 1200" | `havells\|hs1200\|`, `havells\|bladehs1200\|` |
   | "hs1200 havells", "havells ceiling fan hs1200" | `havells\|hs1200\|` |
   | "havels hs1200" | `havells\|hs1200\|`, `havels\|hs1200\|` |
   | "havells hs ೧೨೦೦" (Kannada digits fold) | `havells\|hs1200\|` |
   | "havells 2 fans", "philips 9w bulb", "havells 1200mm fan", "havells 1200 mm fan", "lg 1.5 ton ac", "havells fan hsr sector 2", "havells fan sector 2" (place below the suggestion threshold), "hs1200" | none |
   | "nokia 105" (test vocabulary), "exide 150ah" | `nokia\|105\|`, `exide\|150ah\|` |

5. **Retrieval, once a search (AR-2, AR-5, AR-9, SR-10).** `SearchPlan.ModelPrefixes` holds the escaped prefixes
   (`\` → `\\`, `%` → `\%`, `_` → `\_`, then `%`; B-8; compaction leaves none of the three, so this is defence in
   depth). When it isn't empty, `CandidateFinder` runs `SearchSql.ExactModelSql` once, before the ladder, on the
   same connection and inside the read time limit, at the fixed radius or the ladder's widest:
   ```sql
   SELECT {CandidateColumns}, ..., reach_meters, storefrontMeters, coversOrigin
   FROM search.search_documents d {Reach}
   WHERE d.is_searchable AND d.identity_key IS NOT NULL
     AND (d.identity_key LIKE @modelPrefix0 ESCAPE '\' OR d.identity_key LIKE @modelPrefix1 ESCAPE '\' ...)
     AND <the visitor's category filter only> AND {PassesFilters} AND {WithinRadius}
   ORDER BY reach_meters, d.id LIMIT @maxModelCandidates
   ```
   - No `doc_kind` condition (only offers carry a key; `=` on `doc_kind` pulls in `gx_sd_offer_point`, DEC-024). The
     arm is skipped when the filters leave no offers. The interpreted categories never narrow it: an HS-1200 filed
     under another category is still found.
   - One `LIKE` per key, written out as `WithSimilarTitle` does: Npgsql prepares nothing (no `Max Auto Prepare`), the
     unnamed statement is planned with its values, `like_escape(@p, '\')` folds to a constant, and each key is a
     `~>=~`/`~<~` range on the index, OR-ed in a BitmapOr. `LIKE ANY(@array)` can't use the index. A generic plan
     (auto-prepare) would lose the range silently, so a test fails if the data source enables it.
   - Its cost is the rows of the keys city-wide (B-tree) plus `Reach` for each, once a search, not once a ring.
     Dataset v6 holds a popular model sold by many shops; the perf run states the rows and the time (item 10).
   - `Search:MaxModelCandidates` (50) sits in `SearchOptions`, validated `[1, RankCandidateLimit]` at host start;
     `MaxModelKeys` in `SearchQueryOptions`. A test for each bound.
6. **The ladder (AR-3, AR-4, SR-7; second round R2-1, R2-4).** Each ring's exact-model rows are the arm's rows
   within its radius, filtered in memory (the arm reads nearest first, so they are a leading run of its list), each
   given `distanceKm` by `CandidatesSql`'s rule for that ring: the storefront's distance when it is within the ring,
   else null (a HYBRID offer whose area covers the origin and whose storefront is 30 km away has none in a 5 km
   ring). The arm counts against `ReadTimeoutMs`, not `ProbeTimeoutMs`, whose doc says so. A ring read at once has the arm's rows merged into its candidates; a ring counted by the probe has
   `exactCount` and `firstPartyCount` raised to at least its arm rows (a lower bound of the union: never an
   overcount), so a model only the arm finds 3 km away stops the climb at 5 km (07 SR-2 `exact_r`). `SearchRing`
   carries `IsTextCut` from the text read's row count, which `IsEnoughAsync` uses in place of
   `Candidates.Count < RankCandidateLimit`; its doc comment says a ring holds up to `RankCandidateLimit +
   MaxModelCandidates`. A unit test: 980 text rows and 30 exact-only rows are not cut.
7. **Merge and rank (SR-5).** A ring's candidates are its arm rows, then the text rows whose id isn't among them.
   An arm row's match score is the new `Search:Match:Identity` (1.0), and `Match.Title` falls to 0.95, with
   `EnsureValid` requiring `Identity > Title`: 01 §3.6 "exact identifier/brand/model > name/attribute", so
   "Regulator for Havells HS1200" no longer ties the HS-1200. Every title match moves, so the corpus runs before
   and after (item 9). Chosen over a position key after the tier because `ResultPosition` is in the page cursor
   (`SearchTokens`) and a score keeps the corpus in charge. A cursor holds its page's last score, so
   `CursorPurpose` moves to `itsnearby.search.cursor.v2`: a cursor from before the deploy, or from a replica still
   on the old scores, answers `400 invalid_cursor` and the client starts at page 1, rather than repeating or skipping
   results (R2-3). 01 §3.3's "EXACT_OFFER with match score ≥ exact
   threshold" isn't built yet; it stays a follow-up, not this slice.
8. **Metrics and logs (AR-11, SR-11).** `search_exact_model_total{outcome=hit|miss, keys=1|2|3_or_more}`, once a search that
   ran the arm: hit when the final ring holds an arm row; nothing for a refused search. Named constants in
   `SearchMetrics`, both outcomes in `RecordZeros`.
9. **Tests and corpus (SR-2).**
   - Unit: every row of item 4's table, a similar brand match (no brand), a run of 4 words, more windows than
     `MaxModelKeys`, a Kannada word inside a Latin run, the escape, the options' bounds, `ModelPrefixOf` and the
     golden keys, the ladder's lower bound and `IsTextCut`.
   - Integration (Testcontainers): `hs1200` finds `HS-1200` and not `HS-12000` (B-8, both ways); an offer the text
     misses is found and ranked first; an accessory ranks below the item; outside the radius, filtered out,
     expired, unsearchable or of another brand: not found; past `MaxModelCandidates`: the nearest; a document
     matched both ways once; a provider's brand typed "havels"; a model only the arm finds at 4 km is answered at
     5 km. EXPLAIN through Npgsql with bound parameters (as the reader runs it) shows an `Index Cond` with `~>=~` on
     `ix_sd_identity_prefix`, and `BitmapOr` for two keys. 0062 and 0063 leave one identity index. The seed's
     brands load into the vocabulary (`QueryInterpreterSeedTests`: "havells hs1200", "havels hs1200").
   - Corpus: `documents.json` offers with a brand and model carry their catalog parts and `seed.sql` writes their
     `identity_key`; a unit test checks each against `ItemIdentity.KeyOf`. New documents: an HS-1200, a near-miss
     HS-12000, an accessory "for HS1200", a lone HS-1200 4 km from anything, and models with a series name or
     suffix (IMTT1500, GSB 500 RE, Zelio+ 1100). New queries tagged `model`: SR's list (basic, order and
     separation, brand typo, kn-Latn, no brand, series and suffix misses, the false-positive guards, the sparse
     area), and brand-only queries ("havells", "bosch") to watch PRODUCT intent make branches POTENTIAL_SELLER.
     Runs in steps, each with `--note`: main; + 0064; + Identity/Title; + the arm, so a drop is pinned to one
     change. Report the `model` tag, the existing brand queries as a group ("havells fan", "crompton ceiling fan",
     "philips led bulb", "asian paints", "godrej lock", "kent ro service", "nandini milk" and their mixed forms),
     and the en, kn-Latn and typo segments.
10. **Performance.** `perf/run.sh --rates` on the 5-lakh baseline with a `brand-model` entry in the query mix;
    dataset v6 gives offers identity keys, a popular model and the corpus's models. It and the corpus runs need a
    stack apart from the shared one (owner).
11. **Known limits.**
    - A provider's own spelling of a brand ("Havells India") is keyed as typed, so the canonical query form misses
      it; the text arm still finds it. The fix is in the catalog (key the BRAND synonym's canonical form when the
      provider's brand is one), which changes stored keys and dedup: ST-065, by the owner's decision (DEC-058).
    - A model typed with an accent keeps its mark in the key (`Compact`) and loses it in the query
      (`QueryText.FoldCharacters`): it misses the arm, not the text.
12. **For ST-086 (AR-10).** 07 §3.5 and SR-4 gain `ix_sd_identity_prefix` (`text_pattern_ops`) and `Reach` in place of
    `ST_DWithin` (DEC-024), the `Search:MaxModelCandidates`, `Search:Query:MaxModelKeys` and `Search:Match:Identity`
    keys, and the ladder's use of the arm's rows (item 6).

### 23.15 Slice 6 as built (branch `st-060-slice6`, 2026-12-20)

§23.14 as written, with these specifics:

- **Code:** `ModelFinder` (item 4, called by `QueryInterpreter`), `QueryText.IsMeasure`, `ItemIdentity` in
  `Catalog.Contracts` with `ModelPrefixOf`, `SearchPlanner.PrefixPatternOf`, `SearchSql.ExactModelSql` and
  `WithModelPrefixes`, `ISearchDocumentReader.FindExactModelsAsync`, `ExactModels` (a ring's rows, the merge and the
  probe's lower bound), `SearchRing.IsTextCut`, `SearchMatchScores.Identity`, `SearchMetrics.RecordExactModel` and
  cursor v2 in `SearchTokens`. Migrations 0062 (the prefix index), 0063 (the old index dropped) and 0064 (61 BRAND
  rows, the corpus brands and the four clusters' common brands with their misspellings).
- **Names:** the interpretation carries `ModelKeys`, the prefixes themselves (`havells|hs1200|`), not the windows
  item 4 called `ModelNumbers`: the keys are what the planner, the log sample and the metric's `keys` label use. The
  brand's typed form is the matched synonym's `MatchedText`, compacted.
- **`Search:MaxModelCandidates` is unset in appsettings:** unset, it is 50 or `RankCandidateLimit`, whichever is
  smaller (`SearchOptions.ModelCandidateLimit`), so a lower `RankCandidateLimit` alone still starts the host (it
  didn't, in three integration tests, until this changed;
  `SearchOptionsTests.The_exact_model_limit_unset_follows_the_rank_limit`).
  Set, it must be from 1 to `RankCandidateLimit`.
- **The metric's third `keys` value is `3_or_more`:** the metric tags accept `[a-z0-9_.-]` only, and "3+" was
  recorded as refused.
- **Seed tests:** `BrandVocabularySeedTests` (0064's rows load, the collision list, "nandini milk" and "nandini
  layout milk", "havel" completes to Havells) in place of item 9's `QueryInterpreterSeedTests` additions, and
  `RelevanceSeedTests` (each corpus `identityKey` equals `ItemIdentity.KeyOf` of its parts; `seed.sql` loads them, and
  the exact-model read from Jayanagar finds the corpus's two HS-1200s nearest first and not the HS-12000). The
  ranking through the API is left to the corpus run: search cards need provider rows the corpus seed doesn't write.
- **EXPLAIN:** with one keyed row the planner sometimes walked the whole partial index and filtered by the `LIKE`s
  (seen once on a full run), so the test first adds 5,000 offers of other models and analyzes, as a city's index
  would hold, and deletes them after.
- **Model words and the brand:** item 4's "not in the brand's phrase" is not a check of its own; the brand's words
  are a vocabulary term, which that rule already leaves out (the separate check was dead code, removed). A brand of
  two words is found only as typed apart ("asian paints ap1200"): ST-031's brand match doesn't join "asianpaints" or
  match "asain paints" by sound, so those queries make no key (a limit of the brand match, for search-relevance).
- **Escape:** `WithModelPrefixes` writes `ESCAPE '\'`; `ExactModelSearchTests.A_wildcard_in_a_key_matches_only_itself`
  fails without it. The one collision is "anchor" with the category
  "Magicians & anchors" (the owner kept it a brand, DEC-057).
- **Corpus:** 16 identity keys (13 existing model offers and three new ones), 5 new documents (an HS-1200 in
  Jayanagar, the near-miss HS-12000, the accessory, and a Devanahalli shop far from the others with its HS-1200),
  queries eh-055 to eh-075 tagged
  `model` with the guards and brand-only queries, and judgments for the new documents on 16 fan queries; version
  `a3d2c7728e5f`.
- **Not yet run (they need a stack apart from the shared one, owner):** item 1's index build time on dataset v6, the
  corpus in item 9's four steps and item 10's perf run with a `brand-model` entry. Until they are recorded the slice
  stays open in the backlog.

### 23.16 Slice 7: the runs still owed (design, 2026-12-30)

Slices 2, 3, 4 and 6 left runs undone because the perf stack replaced the shared one. `COMPOSE_PROJECT_NAME` has since
given a run its own database (5322716d). This slice adds what is missing to the harness, makes the runs and records
them. No product code changes unless a run finds a fault; that is then a bug of its own. The corpus has had its
reference and later runs (22224bee and after), so §23.14 item 9's four steps are superseded; Q6's queries (§23.10 R-2,
R-3) stay open and come after this slice, as judged queries of their own. ST-060 stays open until both are recorded.

Reviewed by the architect before any code (2026-12-30): APPROVE WITH CHANGES, 13 findings (V-1 to V-13), all taken and
named below where they changed the plan.

1. **Ports of its own.** `infra/docker-compose.yml` publishes each host port of the services a run starts through a
   variable whose default is today's port (`API_HOST_PORT`, which the scripts already read, `POSTGRES_HOST_PORT`,
   `VALKEY_HOST_PORT`, `OBJECT_STORAGE_HOST_PORT`, `MAILPIT_WEB_HOST_PORT`, `MAILPIT_SMTP_HOST_PORT`), always on
   127.0.0.1; the storage address the API signs links for follows its variable. 0 takes any free port, except for the
   API, whose address the scripts must know: they refuse it. `RepositorySafetyTests` reads the new form and still
   refuses a port that isn't on loopback. `--control` with a commit whose compose file has no such variable is refused
   unless the API's port is 5080 (V-8).
2. **The stocked shape: a second shape beside the present one, not a new version of it** (departs from §17). The
   present shape is branch-heavy, as at launch and as B-10 asks to keep in the gate; replacing it would end every
   scenario's history. `PERF_STOCKED_SHOPS=1` loads `perf/data/stocked-shops.sql` instead, with a shape version of its
   own (V-11): the dataset's version is `stocked-<n>`. In each 10,000 documents: 300 shops, so branches are 3 %; 200
   list nothing, 20 list 5 offers, 30 list 19, 30 list 67, 16 list 189 and 4 list 999, those four within 200 m of each
   other. An offer stands where its shop does: at the point (STOREFRONT, HYBRID), or with the shop's generalised
   coverage and no point (SERVICE_AREA_ONLY); one service area in ten has a radius of 30 km (B-10). A shop's offers are
   in up to five neighbouring categories, with every price type, maximum prices, units and stock never confirmed
   (V-9). Of the product offers, 6 in 10 have a brand of 0064 and a model; one model of the fans is popular. An
   integration test checks the SQL's keys against `ItemIdentity.KeyOf` (V-12).
3. **Catalog rows behind the stocked shape's offers** (B-2, A-13), whose ids equal the documents': the offer pages then
   read a full catalog, and a rebuild would rewrite the documents instead of deleting them. They can be removed again:
   the guards of 0056 let an offer go that was REMOVED over 30 days ago, and the clean-up dates it so (V-1). Before a
   phase is recorded the seed's documents are counted, beside the present check for index-state rows: a rewrite leaves
   such a row, a delete takes it away, so it needs both. The relevance runs count theirs too (V-9).
4. **`search-models`**, a scenario of its own so that `search`'s mix stays as it is: the popular model, a rarer one, a
   misspelt brand, a brand alone, and a model nobody sells (the whole ladder). Its setup stops the run when the
   popular model isn't the first card, as over the other shape. Limits as `search`: 500 ms, fallbacks and skipped work
   counted.
5. **`provider-offer-update` on published offers**, over the stocked shape. `perf/data/provider-owners.sql` gives 100
   users of fixed test phones, found by their phone where one exists already (V-5), each the OWNER of a verified,
   public shop with one published offer; the scenario signs in as them. Each write then also adds its
   `OfferingChanged` and the worker indexes it meanwhile, as in production. The shops have an id range (`…-9002-…`) and
   a slug prefix (`perf-owner-`) of their own, and `run.sh` and `relevance/run.sh` remove what a killed run left before
   they load (V-6). The clean-up stops the worker, removes everything but the users in one transaction (their consents
   are append-only), and starts the worker again; an event still waiting then finds nothing to index (V-4). Before
   each measured scenario the run waits, with a limit, until the outbox and the index jobs are empty (V-4). The
   record keeps no CPU time a request, as its sign-ins would count (V-13).
6. **`offer-pages`:** API-21.2's first page and API-21.3 over the stocked shape, as the kinds `full_list` (a shop with
   999 offers), `small_list` and `detail`, each held to the limit of 300 ms by itself (V-3).
7. **Measured once, by hand, on the stocked shape at 5 lakh after the k6 runs, and recorded here** (V-7, V-9):
   - 0062's build time (§23.14 item 1 and its limit of 30 s);
   - 20,000 confirmations through all of `SearchDocumentWriter`'s statements, one document a transaction, after a first
     rewrite of the same documents, large service areas among them (HOT share, WAL, time);
   - one `BranchUpdated` of a shop with 999 offers, through the worker, and one daily availability refresh;
   - the candidates a broad query reads in one ring, and the popular model's rows and time (§23.14 item 5).
8. **The runs:** both shapes the same day at 5 lakh, `search`, `search-signed-in`, `discovery-home` and, stocked only,
   `search-models`, `offer-pages` and, in a run of its own, `provider-offer-update`, at `--rates 10,20,40`. The plans
   come from a smoke run with `PERF_SEARCH_DOCUMENTS=500000` (V-10). The notes say what else ran on the machine. A
   miss of a target is reported and becomes a bug; nothing is accepted without a decision (DEC-022).
9. **CI is unchanged** apart from its tests: the new shape and scenarios run by hand, as `search-second-look` does.

### 23.17 Slice 7: what the runs show (2026-12-31)

All at 8db06145, 5 lakh documents, on a stack of its own on a quiet laptop (no Defender scan fell into them; k6 shares
the processor). The records are in `perf/history`, dated 2026-12-30T20:19Z to 22:04Z. p95 in ms; a search and the home
may take 500, an offer page or change 300.

| Scenario | Shape | 10 req/s | 20 req/s | 40 req/s |
|---|---|---|---|---|
| `search` | launch-like | 97 | 169 | 180 |
| `search` | stocked | 298 | 362 | **870** |
| `search-signed-in` | launch-like | 100 | 144 | 168 |
| `search-signed-in` | stocked | 322 | 370 | **1,599** |
| `discovery-home` | launch-like | 220 | 294 | **3,315**, 11 % failed |
| `discovery-home` | stocked | 79 | 95 | 121 |
| `search-models` | stocked | 85 | 88 | 103 |
| `offer-pages` | stocked | 19 | 20 | 19 |
| `provider-offer-update` | stocked | 39 | 44 | 56 |

1. **Up to 20 req/s everything holds its limit, on both shapes.** The nearest to it is a search of only a place over the
   stocked shape: 499 ms at 20 req/s, and 510 ms in the smoke run, which failed for it.
2. **Missed at 40 req/s, and filed:** `discovery-home` over the launch-like shape (BUG-089), and `search` and
   `search-signed-in` over the stocked one, with the place searches (BUG-090). Nothing is accepted here.
3. **The exact-model path costs little** (§23.14): the popular model 104 ms, a misspelt brand 131 ms and a model nobody
   sells, which climbs the whole ladder, 126 ms, each at its highest of the three rates. The popular model has 1,224
   offers, 959 of them within 50 km of the centre: 31 ms to read, by hand.
4. **0062's index builds in 1.2 s** on 5 lakh documents (its limit: 30 s), and takes 16 MB. An upper bound: see item 8.
5. **20,000 confirmations**, one document a transaction, through the worker: 255 s, 8.5 ms and 8.6 kB of WAL for each
   write of the document, 84 % of them HOT. The first rewrite of the seeded documents took 276 s and 26 kB each, none HOT.
6. **A `BranchUpdated` of a shop with 999 offers** is through in 2.3 s, from the event to the last of its 5 reindex jobs;
   the writes of the documents took 11 MB of WAL. Until their job has written them its offers are hidden (§23.4.4), here for
   under 2 s.
7. **The daily availability refresh** of 15,000 branches a day later: 76 batches in 10 s, no document written, 13 MB of
   WAL. When 34,871 documents' live status had run out as well, 27 s and 333 MB.
8. **The stocked seed was wrong in one column**, seen while these ran: it gave the 241,968 offers without a brand and a
   model an `identity_key` too, which the indexer leaves empty (§13.2, A-2), and `PerfSeedTests` asked for just that. No
   scenario looks for such a key (a model query reads the range of its brand and model), so the table above stands; the
   index of item 4 was about twice as full as it would be, and item 5's first rewrite had to empty those keys. The seed
   is now shape version 2 (`stocked-2`), which no run has measured yet, so the next run starts its series.
9. **Seen beside it:** with 40,000 events published in ten minutes, the dispatcher's look for new ones took 64 to 69 ms
   on average. Not looked into.

### 23.18 An offer ranks first when it names what was asked (2026-12-31)

Second draft. The first was reviewed the same day as the architect and search-relevance (APPROVE WITH CHANGES, two
blockers, five majors); what it changed is at the end. The owner approved the order and the new heading before any code
(DEC-117), as it departs from D002. What the build settled is under "As built".

**Why.** Q6's judged queries ran for the first time at 1b3868f1 (98.6 %, nDCG@10 0.776), and both conditions of §23.7 and
R-3's fail. Every offer that matches in any way stands above every business:

| Query | What stands where |
|---|---|
| `plumber` | A grocer's "Tap and pipe fitting" first, the plumber next door fourth |
| `tap repair` | A grocer's *rice* third, for a line in its description; the plumber fifth |
| `toothbrush` | One supermarket's soap, shampoo and razors take 8 of the first 10 places; the other shop's toothbrush isn't among them |

01 §3.3 gives the first place to an `EXACT_OFFER` "matching requested item attributes", with a match "≥ exact threshold",
and the build has no such threshold. §23.7 and R-3 agreed on this class of fix beforehand.

**The rule.** Each result has one place, and scores are compared only inside a place:

| Place | Who | Heading |
|---|---|---|
| 1 | An offer that **names** it: every word in its title, brand or model, or beside another word the word that named a category it is in; the exact-model rows; in a browse, every offer | Confirmed by providers |
| 2 | A `PROVIDER` in a category the query names, or searched for by its name; every `PROVIDER` when it names none | Businesses and services |
| 3 | An offer in a category the query names; when it names none, an offer with the words anywhere in its text | **Related results** (new) |
| 4 | What is left and is no `POTENTIAL_SELLER`: an offer or a `PROVIDER` in none of the named categories, an offer found only by a similar title | **Related results** |
| 5 | `POTENTIAL_SELLER` | Businesses that may sell this |

- A card's kind, label and content stay as they are. `POTENTIAL_SELLER` stays last, so SRCH-01.1 holds as it stands.
- A search that asks for shops (DEC-110) keeps its shops and visiting businesses before all of these.
- **Why a place of its own and no common score:** a business confirms nothing, so its freshness is 0.5
  (`UnconfirmedFreshness`), and a fresh offer's is 1. Scored together, the grocer's offer stays above the plumber.
- Sorted by the lowest price, every offer keeps one place, as today, so a quote never stands before a price (01 §3.5).
- No input is new: the rule reads the text, the categories and the kind (D010, SRCH-04.1).

**First, the seed must say what the indexer writes.** `perf/relevance/seed.sql` gives every branch a fresh confirmation, a
service offer a stock, and no offer its shop's verified badge. `BranchDocumentSource` and `OfferDocumentSource` write none of
that so. With the seed as it is, the corpus would have passed the first draft while production kept the fault. It is
corrected, with a test for each column against the writer, and a clean "before" run is recorded on the new corpus version.

**Where.**

1. `Relevance` returns `matches_text` (`d.tsv @@ keywords`: title, categories' names and descriptions alike; false in a
   browse) beside `matches_title`. `SearchCandidate` carries it.
2. `SearchPlan` carries whether a product is searched, set when the plan is made, so that each second look has its own.
   `SearchRanker` and the SQL read that one value; `SearchService` no longer works it out afterwards.
3. `SearchRanker` gives the place in one pure function, with a named value for each.
4. `CandidatesSql`'s `ORDER BY` starts with the same places, so that the cut at 1,000 never drops a better place for a worse
   one. Inside a place it stays as it is, by match and distance. One test puts the same documents through both and compares
   the places; another has over 1,000 offers of place 3 and sees the businesses kept. `PlaceSearchSql` is a browse: unchanged.
5. The card gains `group` (`NAMED`, `BUSINESS`, `RELATED`, `MAY_SELL`). The web makes one section per kind today, which
   would put the rice back above the plumbers, and Android repeats a heading at each change of kind. Both draw one heading
   per group, in the order the groups come.
6. The cursor goes to v5: an older one is refused, as with v4.

**As built.**

1. **A word that named a category the offer is in counts as being in its title, when another word is there** (left open by the
   design): `havells fan` names a "Havells Festiva" filed under fans, which would otherwise stand below every fan shop.
   `SearchPlan.OtherKeywords` are the words that named no category, and `Relevance` returns `matches_other_words` for them.
   A category's word alone never counts, so `plumber` still doesn't name a tap fitting.
2. **A business searched for by its name is in place 2 in whatever category**, when a word of the name isn't just a
   category's: `ravi electricals`, but not every shop called "… pipes" for `pipe`.
3. **The rule is written twice**, in `ResultPlaces` for the ranker and as `SearchSql.Place` for the cut.
   `ResultPlaceSearchTests` puts the same documents through both and compares the places.
4. `ResultPlaces` is a type of its own beside the ranker, made from the plan, so each second look has its own.
5. **The words are worked out once a statement** (`OFFSET 0` in `Relevance`; `ResultPlaceSearchTests` counts them). Postgres
   copied their sub-query to every mention and planned each copy: 7 in the read of candidates before this, 12 with the places,
   3 now. The first speed comparison showed it: `search-models`, whose reads find few rows, got 11 % slower on 5 lakh
   documents (p95 114 to 127 ms), and no other scenario did.

**What the runs show** (`perf/relevance/history`, corpus version bd9750704cec, 279 queries, grades drafted by the developer):

| | Before, 2f96a3b6 | After, 09e59c90 |
|---|---|---|
| Queries that pass | 98.9 % | 98.9 % |
| nDCG@10 | 0.771 | 0.816 |
| Home services | 0.796 | 0.886 |
| Appliance repair | 0.813 | 0.880 |
| Rentals | 0.878 | 0.937 |
| Everyday retail | 0.763 | 0.802 |
| Electrical and hardware | 0.715 | 0.719 |

- `plumber` lists the plumbers, then their offers, then the grocer's fitting. `tap repair` has the grocer's rice last.
  `toothbrush` starts with both toothbrushes; the rest of its page is still one supermarket's soap and razors.
- No language, cluster or tag loses anything. 103 queries get better and 7 worse, each still passing:

| Query | nDCG@10 | Why |
|---|---|---|
| `double sharing pg` | 1.000 → 0.834 | The PG comes before its room, which says "double sharing" only among its details |
| `ಸಿಮೆಂಟ್` | 0.972 → 0.843 | The word is Kannada and the cement's title English, so the cement shop comes before its cement. `cement` and `simentu` lead with the cement |
| `koli` | 0.458 → 0.392 | "Nati koli", further away, has the word in its title; the chicken nearby doesn't |
| `kent ro service` | 1.000 → 0.944 | The shop's plain "RO service visit" doesn't say Kent, and goes below the two RO businesses |
| `current kelasa` (Hoskote) | 0.926 → 0.881 | The electricians come before the fan installation of one of them |
| `ಬೀಗ`, `beega` | 0.744 → 0.738 | As with cement: the key maker comes before the padlock |

- Three queries failed before and still do: `ಹಣ್ಣಿನ ಅಂಗಡಿ`, `hs1200` and `personal care products` (BUG-091).

**Speed** (`perf/history`, 2026-12-31, commit e85b6c8c between two runs of `main`'s 935311bd, 5 lakh documents, 5 users at once;
p95 in ms, `main`'s the median of its two runs):

| Shape | Scenario | `main` | This | |
|---|---|---|---|---|
| `stocked-2`, full catalogs | `search` | 428.0 | 416.8 | -2.6 %, **gate failed**: a search of only a place took 519 ms |
| `stocked-2` | `search-signed-in` | 437.0 | 436.0 | -0.2 % |
| `stocked-2` | `search-models` | 120.1 | 112.9 | -6.0 % |
| version 5, the launch-like shape | `search` | 171.4 | 151.4 | -11.7 % |
| version 5 | `search-signed-in` | 165.5 | 156.0 | -5.7 % |

- **Nothing got slower than the 10 % allowed. One absolute limit is missed, by `main` as well:** a search of only a place took 506 and
  516 ms on `main` in that session. Its slowest statement is `PlaceSearchSql`'s read of candidates, which this change leaves as it
  was (BUG-090). The same statement read 17,652 pages in the afternoon's load of the documents (354 to 384 ms, both versions) and
  22,814 in the evening's; why the loads differ isn't looked into.
- The afternoon's comparison, before item 5 above, is the one whose `search-models` failed at +11.0 %. An earlier one over 40,000
  documents passed.

**Not changed.** The ladder counts every offer as exact (01 §3.4), so three that only mention the words still end the climb
at 5 km: a follow-up with judged queries of its own. A cap on one business's offers is §23.7's other option, and comes only
if `toothbrush` and `personal care` still need it after this.

**How it is judged.** The same corpus version before and after, then the speed runs before and after from one base commit, on
`stocked-2` (`search`, `search-signed-in`, `search-models`): each candidate costs one more text match and category test, and
`search` misses its limit at 40 req/s already (BUG-090). It stays when:

- `plumber` and `tap repair` list the plumbers before the grocer's offers, and `toothbrush` starts with both toothbrushes;
- the pass rate doesn't drop, no language, cluster or tag loses more than 2 points of nDCG@10, and every query that gets
  worse is named and explained;
- the speed gate passes.

**Documents.** A decision that names D002's second exception, and with it 01 §3.3, 02 SCR-MC-05, 03 §4.7 and its SRCH-01.1
text, 07 §4.4 and §4.5, DEC-110's "the one exception", the README's rule 3, the search-relevance guide, and the workflow
pages with results.

**Order of work.** The owner's answer; BUG-085 on main (it changes `Relevance` too); the seed and the "before" runs; the
code; the "after" runs; the two lists side by side for the owner, before the merge.

**What the review changed.** The first draft scored offers of the trade together with the businesses (blocker: right on the
seed's facts, wrong on production's) and didn't mention the two clients (blocker). It also left one kind of candidate without
a place, let a business that only mentions the word lead its group (`ಪೈಪ್`: a motor repairer before the pipe), read a fact
in SQL that wasn't there yet, and accepted a repeated card where the cursor's version answers it.
