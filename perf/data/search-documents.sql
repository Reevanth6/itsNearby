-- Synthetic search documents for the perf harness (ST-032): 40 000 documents over the launch catalog's leaf
-- categories, spread across Bengaluru, so GET /v1/search is measured over a filled read model instead of an empty
-- one. No module writes branch or offer documents yet (ST-051, ST-060), so they are written here directly, the way
-- SearchDocumentWriter writes them (07 SD-2..6): weighted tsvector, normalised trigram text, storefront point or
-- generalised coverage, geohash cells, freshness timestamps.
--
-- run.sh loads this before counting the dataset and removes the rows again when it exits (see the DELETE below),
-- so the local database is left as it was. Every value comes from a hash of the document number: the same file
-- always writes the same rows. The 5-lakh-offer dataset with the peak and soak profiles is ST-034.
--
-- Ids: documents use 00000000-0000-7000-9000-<n>; the branches their offers belong to use ...-9001-<n>.
BEGIN;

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
      12.84 + 0.30 * pg_temp.unit_hash(document_number || 'lat')), 4326) AS point
  FROM generate_series(1, 40000) AS document_number
  JOIN leaf ON leaf.position = document_number % (SELECT count(*) FROM leaf)
),
shaped AS (
  SELECT numbered.*,
    ('00000000-0000-7000-9000-' || lpad(to_hex(document_number), 12, '0'))::uuid AS document_id,
    -- Every third provider serves an area instead of a storefront (LOC-05): coverage, never a point.
    doc_kind = 'BRANCH' AND document_number % 3 = 0 AS is_service_area,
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
    CASE WHEN is_service_area THEN NULL ELSE point::geography END AS public_point,
    CASE WHEN is_service_area
      THEN ST_Multi(ST_Buffer(point::geography,
        2000 + 4000 * pg_temp.unit_hash(document_number || 'radius'))::geometry)::geography
    END AS coverage,
    search.normalize_search_text(concat_ws(' ', title, name_kn)) AS title_text
  FROM shaped
)
INSERT INTO search.search_documents (
  id, doc_kind, branch_id, business_id, category_ids, region_code, location_type, public_point, coverage,
  coverage_area_km2, geohash6, geohash7, title, title_kn, tsv, trigram_text, price_type, price_amount,
  price_confirmed_at, stock_status, stock_confirmed_at, service_confirmed_at, is_verified_provider, rating_avg,
  review_count, management_status, operational_status, quality_score, is_searchable, source_version)
SELECT document_id, doc_kind,
  CASE WHEN doc_kind = 'BRANCH' THEN document_id
    ELSE ('00000000-0000-7000-9001-' || lpad(to_hex(document_number / 4), 12, '0'))::uuid END,
  ('00000000-0000-7000-9001-' || lpad(to_hex(document_number / 4), 12, '0'))::uuid,
  ARRAY[category_id], 'BLR', CASE WHEN is_service_area THEN 'SERVICE_AREA_ONLY' ELSE 'STOREFRONT' END,
  public_point, coverage, ST_Area(coverage) / 1e6,
  left(ST_GeoHash(point, 7), 6), ST_GeoHash(point, 7), title, name_kn,
  setweight(to_tsvector('public.itsnearby_simple', title_text), 'A')
    || setweight(to_tsvector('public.itsnearby_simple', category_text), 'B'),
  title_text,
  CASE WHEN doc_kind = 'OFFER' THEN 'FIXED' END,
  CASE WHEN doc_kind = 'OFFER'
    THEN round((50 + 4950 * pg_temp.unit_hash(document_number || 'price'))::numeric, 2) END,
  CASE WHEN doc_kind = 'OFFER'
    THEN now() - interval '20 days' * pg_temp.unit_hash(document_number || 'price-age') END,
  CASE WHEN doc_kind = 'OFFER' THEN (ARRAY['IN_STOCK', 'IN_STOCK', 'LOW_STOCK', 'OUT_OF_STOCK', 'UNKNOWN'])
    [document_number % 5 + 1] END,
  CASE WHEN doc_kind = 'OFFER'
    THEN now() - interval '72 hours' * pg_temp.unit_hash(document_number || 'stock-age') END,
  CASE WHEN doc_kind = 'BRANCH'
    THEN now() - interval '30 days' * pg_temp.unit_hash(document_number || 'service-age') END,
  pg_temp.unit_hash(document_number || 'verified') < 0.3,
  CASE WHEN document_number % 4 <> 0
    THEN round((3 + 2 * pg_temp.unit_hash(document_number || 'rating'))::numeric, 2) END,
  document_number % 50,
  CASE WHEN document_number % 5 = 0 THEN 'UNMANAGED' ELSE 'MANAGED' END,
  'ACTIVE', pg_temp.unit_hash(document_number || 'quality'), true, 1
FROM placed;

COMMIT;

-- Fresh statistics, so the planner sees the loaded table rather than an empty one.
ANALYZE search.search_documents;
