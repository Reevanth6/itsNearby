-- A listing nobody owns yet, for journey W-11: the product can't make one before the first import (ST-083), so this
-- stands in for it. Only for the walkthrough's own database. Running it twice changes nothing.
--   docker compose -f Docs/testing/workflows/tools/stack/compose.yml exec -T postgres \
--     psql -U itsnearby -d itsnearby < Docs/testing/workflows/tools/stack/listing-without-owner.sql
BEGIN;

INSERT INTO provider.businesses (id, display_name, slug, description, source, verification_status,
  publication_status, operational_status, management_status, primary_category_id)
SELECT '01a2c000-0000-7000-8000-000000000001', 'Sagar Book Centre', 'sagar-book-centre-00000001',
       'Books and stationery.', 'ADMIN_SEEDED', 'UNVERIFIED', 'PUBLISHED', 'ACTIVE', 'UNMANAGED', category.id
FROM taxonomy.categories category
WHERE category.slug = 'bookstores'
ON CONFLICT (id) DO NOTHING;

INSERT INTO provider.business_categories (business_id, category_id, is_primary)
SELECT business.id, business.primary_category_id, true
FROM provider.businesses business
WHERE business.id = '01a2c000-0000-7000-8000-000000000001'
ON CONFLICT DO NOTHING;

INSERT INTO provider.branches (id, business_id, name, location_type, public_point, public_address_text, locality_id,
  pincode, status, published_at, is_unclaimed_listing)
SELECT '01a2c000-0000-7000-8000-000000000002', '01a2c000-0000-7000-8000-000000000001', 'Jayanagar', 'STOREFRONT',
       ST_GeogFromText('POINT(77.5841 12.9285)'), '27, 30th Cross, 4th Block', locality.id, '560011', 'PUBLISHED',
       now(), true
FROM taxonomy.localities locality
WHERE locality.slug = 'jayanagar-4th-block'
ON CONFLICT (id) DO NOTHING;

INSERT INTO provider.branch_contacts (id, branch_id, kind, value, is_primary, is_public, source)
VALUES ('01a2c000-0000-7000-8000-000000000003', '01a2c000-0000-7000-8000-000000000002', 'PHONE', '+919845072345',
        true, true, 'ADMIN')
ON CONFLICT (id) DO NOTHING;

INSERT INTO provider.branch_hours (id, branch_id, schedule_kind, day_of_week, opens_at, closes_at)
SELECT ('01a2c000-0000-7000-8000-00000000001' || day)::uuid, '01a2c000-0000-7000-8000-000000000002', 'OPENING', day,
       '10:00', '20:30'
FROM generate_series(1, 6) AS day
ON CONFLICT (id) DO NOTHING;

COMMIT;
