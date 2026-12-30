-- 100 shop owners for provider-offer-update.js (ST-060 design §23.16 item 5): each a user with a phone of the test
-- range, the OWNER of a verified, public shop with one published offer, so a write also sends its OfferingChanged and
-- the worker indexes it, as in production. No API makes an owner without a claim that staff approve, so they are
-- written here. run.sh loads it for that scenario, beside the stocked shops (perf/data/stocked-shops.sql).
--
-- Ids: 00000000-0000-7000-9002-<n> for every row of owner <n>, 0 to 99 (run.sh's index check doesn't look at this
-- range, as these documents are meant to be rewritten). The phone is +9199999000<nn>, with which the scenario signs in.
-- lib/stack.sh's remove_provider_owners takes everything away again but the users, whose consents are append-only: a
-- user is therefore found by phone, also one that another scenario's sign-in made.

BEGIN;

CREATE TEMPORARY TABLE perf_owner ON COMMIT DROP AS
SELECT owner_number, '+9199999000' || lpad(owner_number::text, 2, '0') AS phone,
  ('00000000-0000-7000-9002-' || lpad(to_hex(owner_number), 12, '0'))::uuid AS row_id
FROM generate_series(0, 99) AS owner_number;

INSERT INTO identity.users (id, phone_e164, phone_verified_at)
SELECT row_id, phone, now() FROM perf_owner
ON CONFLICT DO NOTHING;

INSERT INTO provider.businesses (id, display_name, slug, source, verification_status, verified_at,
  publication_status, management_status, primary_category_id)
SELECT row_id, 'Perf Fans and Lights ' || owner_number, 'perf-owner-' || owner_number, 'FIRST_PARTY', 'VERIFIED', now(),
  'PUBLISHED', 'MANAGED', '0193b000-0000-7000-8000-000000000021'
FROM perf_owner;

-- Spread over the city on a grid of ten by ten.
INSERT INTO provider.branches (id, business_id, name, location_type, public_point, status, published_at)
SELECT row_id, row_id, 'Perf Fans ' || owner_number, 'STOREFRONT',
  ST_SetSRID(ST_MakePoint(77.48 + 0.03 * (owner_number % 10), 12.86 + 0.028 * (owner_number / 10)), 4326)::geography,
  'PUBLISHED', now()
FROM perf_owner;

INSERT INTO identity.role_assignments (id, user_id, role, business_id, granted_reason)
SELECT owner.row_id, person.id, 'OWNER', owner.row_id, 'perf run'
FROM perf_owner owner
JOIN identity.users person ON person.phone_e164 = owner.phone;

INSERT INTO catalog.catalog_items (id, category_id, kind, canonical_name, brand, model, identity_key, origin,
  owner_business_id)
SELECT row_id, '0193b000-0000-7000-8000-000000000021', 'PRODUCT', 'Ceiling fan', 'Perf', 'Breeze',
  'perf|breeze|0193b000-0000-7000-8000-000000000021|product', 'PROVIDER', row_id
FROM perf_owner;

INSERT INTO catalog.offers (id, business_id, branch_id, catalog_item_id, status, price_type, price_amount,
  price_confirmed_at, stock_status, stock_confirmed_at, published_at)
SELECT row_id, row_id, row_id, row_id, 'PUBLISHED', 'FIXED', 2499, now(), 'IN_STOCK', now(), now()
FROM perf_owner;

COMMIT;

VACUUM (ANALYZE) identity.role_assignments, provider.businesses, provider.branches;
