-- Synthetic search documents for the perf harness (ST-032, ST-034): :document_count documents over the launch
-- catalog's leaf categories, spread across Bengaluru, so GET /v1/search is measured over a filled read model instead
-- of an empty one. run.sh sets the count from the profile (DEC-022): 40 000 for smoke, 5 lakh for baseline. No
-- module writes branch or offer documents yet (ST-051, ST-060), so they are written here directly, the way
-- SearchDocumentWriter writes them (07 SD-2..6): weighted tsvector, normalised trigram text, storefront point and/or
-- generalised coverage, geohash cells, freshness timestamps.
--
-- Shape (05 §9; run.sh reads its version from the shape-version line below and puts it in the dataset, so runs over
-- another shape aren't compared; change the version with the shape, or with the search mix over it: version 3 is
-- version 2's shape with two more queries in perf/k6/lib/search-mix.js; version 4 is version 3's with each
-- document carrying its branch's hours pattern and live expiry, written by perf/data/provider-branches.sql, which
-- then rewrites the table with VACUUM FULL, ST-040 slice 2 design §11; version 5 is version 4's with prices and
-- stock confirmed within the windows of DEC-072):
-- providers 60 % storefront, 25 % service area, 15 % hybrid; offers in all four price types, 15 % from hybrid
-- shops, confirmations from fresh to stale, 10 % already expired (valid_until passed: indexed while valid, then
-- filtered at query time) and 30 % expiring later.
--
-- run.sh loads this before counting the dataset and removes the rows again when it exits (see the DELETE below),
-- so the local database is left as it was. Every value comes from a hash of the document number: the same file
-- always writes the same rows.
--
-- Ids: documents use 00000000-0000-7000-9000-<n>; the branches their offers belong to use ...-9001-<n>.
--
-- shape-version: 5

-- READ COMMITTED whatever the database or role default: under REPEATABLE READ the document check below would see a
-- snapshot taken before the lock.
BEGIN ISOLATION LEVEL READ COMMITTED;

-- The relevance seed (perf/relevance/seed.sql) would sit among the measured documents, and is never removed here: a
-- relevance run from another shell may be using it (perf/lib/stack.sh). The check runs under the lock seed.sql also
-- takes, held until COMMIT: of two loads at once, the second is refused here or, once the first committed, sees its
-- documents (CS-46). The check is its own statement after the lock, so under READ COMMITTED its snapshot is taken
-- once the lock is held; folded into one IF, the snapshot could predate the lock. run.sh checks first too, for a
-- clearer message. perf/test/load-lock.test.mjs checks both files take the same lock first; perf/load-lock-check.sh
-- runs two loads against Postgres.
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

DELETE FROM search.search_documents
WHERE id BETWEEN '00000000-0000-7000-9000-000000000000' AND '00000000-0000-7000-9000-ffffffffffff';

-- A number in [0, 1) from a hash of the seed: deterministic, unlike random(), whatever plan Postgres picks.
CREATE FUNCTION pg_temp.unit_hash(seed text) RETURNS float8 LANGUAGE sql IMMUTABLE AS $$
  SELECT ('x' || substr(md5(seed), 1, 8))::bit(32)::bigint / 4294967296.0
$$;

WITH leaf AS (
  SELECT category.id AS category_id, category.kind, english.name AS name_en, kannada.name AS name_kn,
    (row_number() OVER (ORDER BY category.path) - 1)::int AS position,
    coalesce(search.normalize_search_text((
      SELECT string_agg(term.term, ' ' ORDER BY term.term)
      FROM taxonomy.v_public_category_terms term
      WHERE term.category_id = category.id)), '') AS category_text
  FROM taxonomy.categories category
  JOIN taxonomy.category_translations english ON english.category_id = category.id AND english.locale = 'en'
  LEFT JOIN taxonomy.category_translations kannada ON kannada.category_id = category.id AND kannada.locale = 'kn'
  WHERE category.is_active
    AND NOT EXISTS (
      SELECT 1 FROM taxonomy.categories child WHERE child.parent_id = category.id AND child.is_active)
),
numbered AS (
  SELECT document_number, leaf.*,
    -- Service leaves give provider (BRANCH) documents, product leaves offers, mixed leaves both.
    CASE WHEN leaf.kind = 'SERVICE' OR (leaf.kind = 'MIXED' AND document_number % 2 = 1)
      THEN 'BRANCH' ELSE 'OFFER' END AS doc_kind,
    ST_SetSRID(ST_MakePoint(
      77.46 + 0.32 * pg_temp.unit_hash(document_number || 'lon'),
      12.84 + 0.30 * pg_temp.unit_hash(document_number || 'lat')), 4326) AS point,
    -- Independent buckets from their own hashes, so location, price type and validity don't move together.
    floor(20 * pg_temp.unit_hash(document_number || 'location'))::int AS location_bucket,
    floor(10 * pg_temp.unit_hash(document_number || 'price-type'))::int AS price_bucket,
    floor(10 * pg_temp.unit_hash(document_number || 'validity'))::int AS validity_bucket
  FROM generate_series(1, :document_count) AS document_number
  JOIN leaf ON leaf.position = document_number % (SELECT count(*) FROM leaf)
),
shaped AS (
  SELECT numbered.*,
    ('00000000-0000-7000-9000-' || lpad(to_hex(document_number), 12, '0'))::uuid AS document_id,
    -- 05 §9: of 20 providers, 12 have a storefront, 5 serve an area only (LOC-05: coverage, never a point) and 3
    -- both; of 20 offers, 3 come from hybrid shops.
    CASE
      WHEN doc_kind = 'BRANCH' AND location_bucket BETWEEN 12 AND 16 THEN 'SERVICE_AREA_ONLY'
      WHEN location_bucket >= 17 THEN 'HYBRID'
      ELSE 'STOREFRONT'
    END AS location_type,
    -- 05 §9 "all price types": of 10 offers, 6 FIXED, 2 STARTING_AT, 1 HOURLY, 1 QUOTE (no amount).
    CASE WHEN doc_kind = 'OFFER'
      THEN (ARRAY['FIXED', 'FIXED', 'FIXED', 'FIXED', 'FIXED', 'FIXED', 'STARTING_AT', 'STARTING_AT', 'HOURLY',
        'QUOTE'])[price_bucket + 1]
    END AS price_type,
    CASE WHEN doc_kind = 'OFFER'
      THEN name_en || ' '
        || (ARRAY['Classic', 'Pro', 'Deluxe', 'Basic', 'Premium', 'Value'])[document_number % 6 + 1]
      ELSE (ARRAY['Sri Ganesha', 'Lakshmi', 'Annapoorna', 'Sai', 'Balaji', 'Manjunatha'])[document_number % 6 + 1]
        || ' ' || name_en
    END AS title
  FROM numbered
),
placed AS (
  SELECT shaped.*,
    CASE WHEN location_type = 'SERVICE_AREA_ONLY' THEN NULL ELSE point::geography END AS public_point,
    CASE WHEN location_type <> 'STOREFRONT'
      THEN ST_Multi(ST_Buffer(point::geography,
        2000 + 4000 * pg_temp.unit_hash(document_number || 'radius'))::geometry)::geography
    END AS coverage,
    search.normalize_search_text(concat_ws(' ', title, name_kn)) AS title_text
  FROM shaped
)
INSERT INTO search.search_documents (
  id, doc_kind, branch_id, business_id, category_ids, region_code, location_type, public_point, coverage,
  coverage_area_km2, geohash6, geohash7, title, title_kn, tsv, trigram_text, price_type, price_amount,
  price_confirmed_at, stock_status, stock_confirmed_at, service_confirmed_at, valid_until, is_verified_provider,
  rating_avg, review_count, management_status, operational_status, quality_score, is_searchable, source_version)
SELECT document_id, doc_kind,
  CASE WHEN doc_kind = 'BRANCH' THEN document_id
    ELSE ('00000000-0000-7000-9001-' || lpad(to_hex(document_number / 4), 12, '0'))::uuid END,
  ('00000000-0000-7000-9001-' || lpad(to_hex(document_number / 4), 12, '0'))::uuid,
  ARRAY[category_id], 'BLR', location_type,
  public_point, coverage, ST_Area(coverage) / 1e6,
  left(ST_GeoHash(point, 7), 6), ST_GeoHash(point, 7), title, name_kn,
  setweight(to_tsvector('public.itsnearby_simple', title_text), 'A')
    || setweight(to_tsvector('public.itsnearby_simple', category_text), 'B'),
  title_text,
  price_type,
  CASE WHEN price_type <> 'QUOTE'
    THEN round((50 + 4950 * pg_temp.unit_hash(document_number || 'price'))::numeric, 2) END,
  -- From just confirmed to two weeks old, twice the window (DEC-072), so fresh and stale prices both rank (01 §3.6).
  CASE WHEN doc_kind = 'OFFER'
    THEN now() - interval '14 days' * pg_temp.unit_hash(document_number || 'price-age') END,
  CASE WHEN doc_kind = 'OFFER' THEN (ARRAY['IN_STOCK', 'IN_STOCK', 'LOW_STOCK', 'OUT_OF_STOCK', 'UNKNOWN'])
    [document_number % 5 + 1] END,
  CASE WHEN doc_kind = 'OFFER'
    THEN now() - interval '24 hours' * pg_temp.unit_hash(document_number || 'stock-age') END,
  CASE WHEN doc_kind = 'BRANCH'
    THEN now() - interval '90 days' * pg_temp.unit_hash(document_number || 'service-age') END,
  -- Of 10 offers, 1 already expired and 3 expiring within a month; the rest carry no end date.
  CASE
    WHEN doc_kind <> 'OFFER' THEN NULL
    WHEN validity_bucket = 0 THEN now() - interval '10 days' * pg_temp.unit_hash(document_number || 'expired')
    WHEN validity_bucket <= 3 THEN now() + interval '30 days' * pg_temp.unit_hash(document_number || 'expires')
  END,
  pg_temp.unit_hash(document_number || 'verified') < 0.3,
  CASE WHEN document_number % 4 <> 0
    THEN round((3 + 2 * pg_temp.unit_hash(document_number || 'rating'))::numeric, 2) END,
  document_number % 50,
  CASE WHEN document_number % 5 = 0 THEN 'UNMANAGED' ELSE 'MANAGED' END,
  'ACTIVE', pg_temp.unit_hash(document_number || 'quality'), true, 1
FROM placed;

COMMIT;

-- Fresh statistics, so the planner sees the loaded table rather than an empty one, and a visibility map, so the
-- measured run gets the index-only scans and set hint bits a settled production table has.
VACUUM (ANALYZE) search.search_documents;
