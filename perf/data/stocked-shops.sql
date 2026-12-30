-- The perf harness's second shape (ST-060 design §23.16 item 2): shops that list many offers, as after launch, where
-- search-documents.sql's shape has about as many branches as offers, as at launch. run.sh loads it in that file's
-- place with PERF_STOCKED_SHOPS=1, in the same id ranges, so the same clean-up removes either; the runs carry the
-- dataset version stocked-<shape version> and are never compared with the other shape's.
--
-- Shape: of each 10 000 documents (:document_count must be a multiple), 300 are shops' own (BRANCH) and the rest their
-- offers: 4 shops list 999 each, within 200 m of each other; 16 list 189, 30 list 67, 30 list 19, 20 list 5 and 200
-- list nothing. 60 % of the shops are storefronts, 25 % serve an area only and 15 % do both; one area in ten has a
-- radius of 30 km, whose cells Postgres stores compressed (design B-10), the others 2 to 6 km.
-- An offer stands where its shop does: at its point, or with its generalised coverage and no point (LOC-05).
-- 4 of 5 shops with offers sell products, the others services, each in up to five neighbouring leaf categories. Of
-- the product offers 6 in 10 have a brand (0064's) and a model: the same number in every shop that lists that many, so
-- MX-101 is common and MX-704 rare. 3 in 10 shops with products also have the popular model, a Havells HS-1200 fan.
-- Prices of every type, some with a maximum, a unit or minimum hours; confirmations from fresh to stale, a tenth of the
-- stock never confirmed; 3 offers in 10 with an end date, none within a day, so the expiry job takes none mid-run.
--
-- Behind each offer document stand its catalog item and offer, with the document's id, so the offer pages read a
-- full catalog (A-13) and the index's own source agrees with the document (B-2). lib/stack.sh's
-- remove_catalog_rows takes them away again.
--
-- Every value comes from a hash of the shop's or the document's number: the same file always writes the same rows.
-- PerfSeedTests loads it and checks the identity keys against ItemIdentity.KeyOf.
--
-- shape-version: 2

-- As search-documents.sql: the check below must see what a load that held the lock before it has committed.
BEGIN ISOLATION LEVEL READ COMMITTED;

DO $$
BEGIN
  IF NOT pg_try_advisory_xact_lock(hashtextextended('perf:search-documents-load', 0)) THEN
    RAISE EXCEPTION 'another search-document load holds the lock (perf/run.sh or perf/relevance/run.sh from '
      'another shell); run again once that run has finished';
  END IF;
  IF EXISTS (
    SELECT 1 FROM search.search_documents
    WHERE id BETWEEN '00000000-0000-7000-9100-000000000000' AND '00000000-0000-7000-9100-ffffffffffff'
  ) THEN
    RAISE EXCEPTION 'search.search_documents holds the relevance seed (perf/relevance/run.sh); when no relevance '
      'run is going, delete ids 00000000-0000-7000-9100-* and run again';
  END IF;
END $$;

-- A number in [0, 1) from a hash of the seed, as in search-documents.sql.
CREATE FUNCTION pg_temp.unit_hash(seed text) RETURNS float8 LANGUAGE sql IMMUTABLE AS $$
  SELECT ('x' || substr(md5(seed), 1, 8))::bit(32)::bigint / 4294967296.0
$$;

CREATE FUNCTION pg_temp.document_id(document_number bigint) RETURNS uuid LANGUAGE sql IMMUTABLE AS $$
  SELECT ('00000000-0000-7000-9000-' || lpad(to_hex(document_number), 12, '0'))::uuid
$$;

-- The leaf categories, products (and mixed ones) apart from services, each list in the catalog's order, so
-- neighbours in it are related.
CREATE TEMPORARY TABLE perf_leaf ON COMMIT DROP AS
SELECT category.id AS category_id, english.name AS name_en, kannada.name AS name_kn, category.path,
  category.kind = 'SERVICE' AS is_service,
  row_number() OVER (PARTITION BY category.kind = 'SERVICE' ORDER BY category.path) - 1 AS position,
  count(*) OVER (PARTITION BY category.kind = 'SERVICE') AS leaf_count,
  coalesce(search.normalize_search_text((
    SELECT string_agg(term.term, ' ' ORDER BY term.term)
    FROM taxonomy.v_public_category_terms term
    WHERE term.category_id = category.id)), '') AS category_text
FROM taxonomy.categories category
JOIN taxonomy.category_translations english ON english.category_id = category.id AND english.locale = 'en'
LEFT JOIN taxonomy.category_translations kannada ON kannada.category_id = category.id AND kannada.locale = 'kn'
WHERE category.is_active
  AND NOT EXISTS (
    SELECT 1 FROM taxonomy.categories child WHERE child.parent_id = category.id AND child.is_active);

-- One row a shop: where it is, what it sells, and the numbers of its documents (its own first, then its offers).
CREATE TEMPORARY TABLE perf_shop ON COMMIT DROP AS
WITH sized AS (
  SELECT block, place_in_block, block * 300 + place_in_block AS shop_number,
    CASE WHEN place_in_block <= 4 THEN 999 WHEN place_in_block <= 20 THEN 189 WHEN place_in_block <= 50 THEN 67
      WHEN place_in_block <= 80 THEN 19 WHEN place_in_block <= 100 THEN 5 ELSE 0 END AS offer_count
  FROM generate_series(0, :document_count / 10000 - 1) AS block
  CROSS JOIN generate_series(1, 300) AS place_in_block
),
numbered AS (
  SELECT sized.*,
    -- The four largest of a block share its place, up to 70 m north or south and east or west of it.
    CASE WHEN offer_count = 999 THEN 'block' || block ELSE 'shop' || shop_number END AS place_seed,
    CASE WHEN offer_count = 999 THEN 1 ELSE 0 END AS is_beside_others,
    1 + sum(offer_count + 1) OVER (ORDER BY shop_number) - (offer_count + 1) AS first_document_number,
    floor(20 * pg_temp.unit_hash(shop_number || 'location'))::int AS location_bucket,
    offer_count = 0 AND shop_number % 3 <> 0
      OR offer_count > 0 AND pg_temp.unit_hash(shop_number || 'trade') < 0.2 AS sells_services
  FROM sized
),
placed AS (
  SELECT numbered.*,
    CASE WHEN location_bucket < 12 THEN 'STOREFRONT' WHEN location_bucket < 17 THEN 'SERVICE_AREA_ONLY'
      ELSE 'HYBRID' END AS location_type,
    ST_SetSRID(ST_MakePoint(
      77.46 + 0.32 * pg_temp.unit_hash(place_seed || 'lon')
        + is_beside_others * 0.00128 * (pg_temp.unit_hash(shop_number || 'east') - 0.5),
      12.84 + 0.30 * pg_temp.unit_hash(place_seed || 'lat')
        + is_beside_others * 0.00126 * (pg_temp.unit_hash(shop_number || 'north') - 0.5)), 4326) AS point,
    CASE WHEN pg_temp.unit_hash(shop_number || 'wide') < 0.1 THEN 30000
      ELSE 2000 + 4000 * pg_temp.unit_hash(shop_number || 'radius') END AS radius_meters
  FROM numbered
)
SELECT shop_number, offer_count, first_document_number, sells_services, location_type,
  pg_temp.document_id(first_document_number::bigint) AS branch_id,
  ('00000000-0000-7000-9001-' || lpad(to_hex(shop_number), 12, '0'))::uuid AS business_id,
  CASE WHEN location_type <> 'SERVICE_AREA_ONLY' THEN point::geography END AS public_point,
  CASE WHEN location_type <> 'STOREFRONT'
    THEN ST_Multi(ST_Buffer(point::geography, radius_meters)::geometry)::geography END AS coverage,
  ST_GeoHash(point, 7) AS geohash7,
  offer_count > 0 AND NOT sells_services AND pg_temp.unit_hash(shop_number || 'popular') < 0.3 AS has_popular_model,
  floor(1000000 * pg_temp.unit_hash(shop_number || 'leaf'))::int AS leaf_seed,
  pg_temp.unit_hash(shop_number || 'verified') < 0.3 AS is_verified,
  CASE WHEN shop_number % 4 <> 0
    THEN round((3 + 2 * pg_temp.unit_hash(shop_number || 'rating'))::numeric, 2) END AS rating_avg,
  shop_number % 50 AS review_count,
  CASE WHEN shop_number % 5 = 0 THEN 'UNMANAGED' ELSE 'MANAGED' END AS management_status,
  pg_temp.unit_hash(shop_number || 'quality') AS quality_score
FROM placed;

-- One row an offer. Its number in its shop decides its category, brand and model, so shops share models.
CREATE TEMPORARY TABLE perf_offer ON COMMIT DROP AS
WITH listed AS (
  SELECT shop.*, offer_index, (shop.first_document_number + offer_index)::bigint AS document_number,
    shop.has_popular_model AND offer_index = 1 AS is_popular
  FROM perf_shop shop
  CROSS JOIN LATERAL generate_series(1, shop.offer_count) AS offer_index
),
categorised AS (
  SELECT listed.*, leaf.category_id, leaf.name_en, leaf.name_kn, leaf.category_text,
    CASE WHEN listed.sells_services THEN 'SERVICE' ELSE 'PRODUCT' END AS kind,
    CASE
      WHEN is_popular THEN 'Havells'
      WHEN NOT listed.sells_services AND offer_index % 10 < 6 THEN (ARRAY[
        'Anchor', 'Asian Paints', 'Bosch', 'Colgate', 'Crompton', 'Dorset', 'Exide', 'Finolex', 'Godrej', 'Havells',
        'Hindware', 'JSW', 'Jaquar', 'Kent', 'Legrand', 'Luminous', 'Oral-B', 'Philips', 'Sintex', 'Supreme',
        'UltraTech', 'Usha', 'Wipro', 'LG', 'Samsung', 'Voltas', 'Blue Star', 'V-Guard', 'Pigeon', 'Tata'
        ])[offer_index % 30 + 1]
    END AS brand,
    CASE
      WHEN is_popular THEN 'HS-1200'
      WHEN NOT listed.sells_services AND offer_index % 10 < 6 THEN 'MX-' || (100 + offer_index)
    END AS model
  FROM listed
  JOIN perf_leaf leaf ON leaf.is_service = listed.sells_services
    AND CASE WHEN is_popular THEN leaf.path = '/fans/'
      ELSE leaf.position = (listed.leaf_seed + offer_index % 5) % leaf.leaf_count END
)
SELECT categorised.*, pg_temp.document_id(document_number) AS offer_id,
  CASE WHEN brand IS NOT NULL THEN brand || ' ' || model || ' ' || name_en
    ELSE name_en || ' ' || (ARRAY['Classic', 'Pro', 'Deluxe', 'Basic', 'Premium', 'Value'])[offer_index % 6 + 1]
      || ' ' || offer_index END AS title,
  -- Of 10 offers, 6 FIXED, 2 STARTING_AT, 1 HOURLY (a service; a product is FIXED), 1 QUOTE.
  CASE floor(10 * pg_temp.unit_hash(document_number || 'price-type'))::int
    WHEN 6 THEN 'STARTING_AT' WHEN 7 THEN 'STARTING_AT' WHEN 9 THEN 'QUOTE'
    WHEN 8 THEN CASE WHEN sells_services THEN 'HOURLY' ELSE 'FIXED' END ELSE 'FIXED' END AS price_type,
  round((50 + 4950 * pg_temp.unit_hash(document_number || 'price'))::numeric, 2) AS amount,
  now() - interval '14 days' * pg_temp.unit_hash(document_number || 'price-age') AS price_confirmed_at,
  now() - interval '24 hours' * pg_temp.unit_hash(document_number || 'stock-age') AS stock_confirmed_at,
  now() - interval '90 days' * pg_temp.unit_hash(document_number || 'service-age') AS service_confirmed_at,
  CASE WHEN document_number % 10 < 3
    THEN now() + interval '1 day' + interval '30 days' * pg_temp.unit_hash(document_number || 'expires')
  END AS valid_until
FROM categorised;

INSERT INTO catalog.catalog_items (id, category_id, kind, canonical_name, canonical_name_kn, brand, model,
  identity_key, origin, owner_business_id)
SELECT offer_id, category_id, kind, title, name_kn, brand, model,
  -- As ItemIdentity.KeyOf writes it.
  CASE WHEN brand IS NOT NULL
    THEN lower(regexp_replace(brand, '[^A-Za-z0-9]', '', 'g') || '|' || regexp_replace(model, '[^A-Za-z0-9]', '', 'g'))
    ELSE 'name:|' || lower(title) END || '|' || category_id || '|' || lower(kind),
  'PROVIDER', business_id
FROM perf_offer;

INSERT INTO catalog.offers (id, business_id, branch_id, catalog_item_id, status, price_type, price_amount,
  price_max_amount, price_unit, price_min_hours, price_confirmed_at, stock_status, stock_confirmed_at,
  service_details_confirmed_at, valid_until, published_at)
SELECT offer_id, business_id, branch_id, offer_id, 'PUBLISHED', price_type,
  CASE WHEN price_type <> 'QUOTE' THEN amount END,
  CASE WHEN price_type = 'STARTING_AT' AND document_number % 2 = 0 AND amount < 4000 THEN amount + 500 END,
  CASE WHEN price_type = 'FIXED' AND document_number % 10 < 3
    THEN (ARRAY['piece', 'kg', 'metre'])[document_number % 3 + 1] END,
  CASE WHEN price_type = 'HOURLY' AND document_number % 2 = 0 THEN 2 END,
  price_confirmed_at,
  CASE WHEN kind = 'PRODUCT' THEN CASE WHEN document_number % 10 = 9 THEN 'UNKNOWN'
    ELSE (ARRAY['IN_STOCK', 'IN_STOCK', 'LOW_STOCK', 'OUT_OF_STOCK'])[document_number % 4 + 1] END END,
  CASE WHEN kind = 'PRODUCT' AND document_number % 10 <> 9 THEN stock_confirmed_at END,
  CASE WHEN kind = 'SERVICE' THEN service_confirmed_at END,
  valid_until, now()
FROM perf_offer;

INSERT INTO search.search_documents (
  id, doc_kind, branch_id, business_id, category_ids, region_code, location_type, public_point, coverage,
  coverage_area_km2, geohash6, geohash7, title, title_kn, tsv, trigram_text, service_confirmed_at,
  is_verified_provider, rating_avg, review_count, management_status, operational_status, quality_score, is_searchable,
  source_version)
SELECT shop.branch_id, 'BRANCH', shop.branch_id, shop.business_id, ARRAY[leaf.category_id], 'BLR', shop.location_type,
  shop.public_point, shop.coverage, ST_Area(shop.coverage) / 1e6, left(shop.geohash7, 6), shop.geohash7, named.title,
  leaf.name_kn,
  setweight(to_tsvector('public.itsnearby_simple', searchable.title_text), 'A')
    || setweight(to_tsvector('public.itsnearby_simple', leaf.category_text), 'B'),
  searchable.title_text, now() - interval '90 days' * pg_temp.unit_hash(shop.shop_number || 'service-age'),
  shop.is_verified, shop.rating_avg, shop.review_count, shop.management_status, 'ACTIVE', shop.quality_score, true, 1
FROM perf_shop shop
JOIN perf_leaf leaf ON leaf.is_service = shop.sells_services AND leaf.position = shop.leaf_seed % leaf.leaf_count
CROSS JOIN LATERAL (SELECT
  (ARRAY['Sri Ganesha', 'Lakshmi', 'Annapoorna', 'Sai', 'Balaji', 'Manjunatha'])[shop.shop_number % 6 + 1]
    || ' ' || leaf.name_en AS title) AS named
CROSS JOIN LATERAL (SELECT
  search.normalize_search_text(concat_ws(' ', named.title, leaf.name_kn)) AS title_text) AS searchable;

-- From the catalog's own rows, as SearchDocumentWriter fills them (07 SD-2 to SD-6).
INSERT INTO search.search_documents (
  id, doc_kind, branch_id, business_id, catalog_item_id, category_ids, region_code, location_type, public_point,
  coverage, coverage_area_km2, geohash6, geohash7, title, title_kn, brand, model, identity_key, tsv, trigram_text,
  price_type, price_amount, price_max_amount, price_unit, price_min_hours, price_confirmed_at, stock_status,
  stock_confirmed_at, service_confirmed_at, valid_until, is_verified_provider, rating_avg, review_count,
  management_status, operational_status, quality_score, is_searchable, source_version)
SELECT offer.id, 'OFFER', offer.branch_id, offer.business_id, item.id, ARRAY[item.category_id], 'BLR',
  listed.location_type, listed.public_point, listed.coverage, ST_Area(listed.coverage) / 1e6, left(listed.geohash7, 6),
  listed.geohash7, item.canonical_name, item.canonical_name_kn, item.brand, item.model,
  CASE WHEN item.brand IS NOT NULL AND item.model IS NOT NULL THEN item.identity_key END,
  setweight(to_tsvector('public.itsnearby_simple', searchable.title_text), 'A')
    || setweight(to_tsvector('public.itsnearby_simple', listed.category_text), 'B'),
  searchable.title_text, offer.price_type, offer.price_amount, offer.price_max_amount, offer.price_unit,
  offer.price_min_hours, offer.price_confirmed_at, offer.stock_status, offer.stock_confirmed_at,
  offer.service_details_confirmed_at, offer.valid_until, listed.is_verified, listed.rating_avg, listed.review_count,
  listed.management_status, 'ACTIVE', listed.quality_score, true, 1
FROM perf_offer listed
JOIN catalog.offers offer ON offer.id = listed.offer_id
JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
CROSS JOIN LATERAL (SELECT search.normalize_search_text(
  concat_ws(' ', item.canonical_name, item.canonical_name_kn, item.brand, item.model)) AS title_text) AS searchable;

COMMIT;

-- As search-documents.sql: fresh statistics, and the visibility map a settled table has.
VACUUM (ANALYZE) search.search_documents;
VACUUM (ANALYZE) catalog.catalog_items, catalog.offers;
