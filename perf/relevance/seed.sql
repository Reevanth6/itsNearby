-- The NFR-05 relevance seed (ST-034, DEC-022): the documents of perf/relevance/documents.json, written the way
-- SearchDocumentWriter writes them (07 SD-2..6), so the corpus judges search over documents it knows. No module
-- writes branch or offer documents yet (ST-051, ST-060), so they are written here directly. perf/relevance/run.sh
-- puts the file's JSON array in the temporary table relevance_input (one row, column documents) before this runs,
-- and removes the documents again when it exits.
--
-- Ids: the document at position n (from 1) is 00000000-0000-7000-9100-<n in hex>, apart from the perf harness's
-- synthetic documents (9000, 9001); lib/relevance.mjs's relevanceDocumentIdOf gives the same id. A branch's own
-- document id is its branch id, and an offer's branch is its branchKey's document. Each branch is its own business.
--
-- Defaults for what a document leaves out: managed, active, unverified, unrated, quality 0.5, confirmed 2 days
-- ago, a service area 3 km around its point, an offer in stock at a fixed price when it has an amount (else on
-- quote), no end date. Coverage is a circle, where a real provider's is built from locality boundaries (07 SQ-8).

-- READ COMMITTED whatever the database or role default: under REPEATABLE READ the document check below would see a
-- snapshot taken before the lock.
BEGIN ISOLATION LEVEL READ COMMITTED;

-- The relevance run measures only the seed: other documents (a perf run's synthetic ones, say) would change every
-- ranking. They are never removed here: a perf run from another shell may be using them (perf/lib/stack.sh). The
-- check runs under the lock perf/data/search-documents.sql also takes, held until COMMIT: of two loads at once, the
-- second is refused here or, once the first committed, sees its documents (CS-46). The check is its own statement
-- after the lock, so under READ COMMITTED its snapshot is taken once the lock is held; folded into one IF, the
-- snapshot could predate the lock.
DO $$
DECLARE
  other_count bigint;
BEGIN
  IF NOT pg_try_advisory_xact_lock(hashtextextended('perf:search-documents-load', 0)) THEN
    RAISE EXCEPTION 'another search-document load holds the lock (perf/run.sh or perf/relevance/run.sh from '
      'another shell); run again once that run has finished';
  END IF;
  SELECT count(*) INTO other_count FROM search.search_documents
  WHERE id NOT BETWEEN '00000000-0000-7000-9100-000000000000' AND '00000000-0000-7000-9100-ffffffffffff';
  IF other_count > 0 THEN
    RAISE EXCEPTION 'search.search_documents holds % documents besides the relevance seed; remove them first '
      '(a perf run''s synthetic documents, from a run in another shell or a killed one: when none is running, '
      'delete ids 00000000-0000-7000-9000-*)',
      other_count;
  END IF;
END $$;

CREATE TEMPORARY TABLE relevance_document ON COMMIT DROP AS
SELECT document.position, document.body ->> 'key' AS key,
  ('00000000-0000-7000-9100-' || lpad(to_hex(document.position), 12, '0'))::uuid AS id,
  document.body
FROM relevance_input, jsonb_array_elements(relevance_input.documents) WITH ORDINALITY AS document(body, position);

DO $$
DECLARE
  unknown_slugs text;
BEGIN
  SELECT string_agg(DISTINCT slug.value, ', ') INTO unknown_slugs
  FROM relevance_document, jsonb_array_elements_text(relevance_document.body -> 'categories') AS slug(value)
  WHERE NOT EXISTS (
    SELECT 1 FROM taxonomy.categories category WHERE category.slug = slug.value AND category.is_active);
  IF unknown_slugs IS NOT NULL THEN
    RAISE EXCEPTION 'documents.json names categories that are not active slugs: %', unknown_slugs;
  END IF;
END $$;

-- ST-060 slice 6 (design §23.14 item 9): an offer with a brand and a model carries the identity key the catalog
-- would give it (ItemIdentity.KeyOf; RelevanceSeedTests checks each in C#), and its category is the offer's.
DO $$
DECLARE
  wrong_keys text;
BEGIN
  SELECT string_agg(document.key, ', ') INTO wrong_keys
  FROM relevance_document document
  WHERE document.body ? 'identityKey' AND NOT EXISTS (
    SELECT 1 FROM taxonomy.categories category
    WHERE category.id::text = split_part(document.body ->> 'identityKey', '|', 3)
      AND category.slug IN (SELECT jsonb_array_elements_text(document.body -> 'categories')));
  IF wrong_keys IS NOT NULL THEN
    RAISE EXCEPTION 'documents.json gives these an identity key of another category: %', wrong_keys;
  END IF;
END $$;

WITH facts AS (
  SELECT document.id, document.body ->> 'kind' AS doc_kind,
    coalesce(branch.id, document.id) AS branch_id,
    (SELECT array_agg(category.id ORDER BY category.slug)
      FROM taxonomy.categories category
      WHERE category.slug IN (SELECT jsonb_array_elements_text(document.body -> 'categories'))) AS category_ids,
    document.body ->> 'locationType' AS location_type,
    ST_SetSRID(ST_MakePoint((document.body ->> 'lon')::float8, (document.body ->> 'lat')::float8), 4326) AS point,
    coalesce((document.body ->> 'coverageKm')::float8, 3) AS coverage_km,
    document.body ->> 'title' AS title,
    document.body ->> 'titleKn' AS title_kn,
    document.body ->> 'titleTransliterated' AS title_transliterated,
    document.body ->> 'brand' AS brand,
    document.body ->> 'model' AS model,
    document.body ->> 'identityKey' AS identity_key,
    document.body ->> 'description' AS description,
    document.body ->> 'descriptionKn' AS description_kn,
    -- As OfferDocumentSource reads them (07 SD-5): the values in key order, without a rental's terms and, of a stay,
    -- only its sharing and who can stay.
    (SELECT string_agg(attribute.value, ' ' ORDER BY attribute.key)
      FROM jsonb_each_text(document.body -> 'attributes') AS attribute
      WHERE NOT starts_with(attribute.key, 'rental_')
        AND (NOT starts_with(attribute.key, 'stay_') OR attribute.key IN ('stay_for', 'stay_sharing'))
    ) AS attributes_text,
    (document.body ->> 'priceAmount')::numeric(12, 2) AS price_amount,
    document.body ->> 'priceType' AS price_type,
    document.body ->> 'stockStatus' AS stock_status,
    -- As the catalog's OfferRules: a product has a stock (every PRODUCT category but
    -- pharmacies tracks one, 0015), a service has details.
    first_category.kind = 'PRODUCT' AS has_stock,
    first_category.kind = 'SERVICE' AS has_service_details,
    now() - interval '1 day' * coalesce((document.body ->> 'confirmedDaysAgo')::float8, 2) AS confirmed_at,
    -- An offer carries its business's badge and management (OfferDocumentSource).
    coalesce((coalesce(branch.body, document.body) ->> 'isVerified')::boolean, false) AS is_verified_provider,
    -- Ahead of the writers: no review is indexed yet, so only the seed has ratings, for the rating filter's query.
    (document.body ->> 'rating')::numeric(3, 2) AS rating_avg,
    coalesce((document.body ->> 'reviewCount')::int, 0) AS review_count,
    coalesce(coalesce(branch.body, document.body) ->> 'managementStatus', 'MANAGED') AS management_status
  FROM relevance_document document
  LEFT JOIN relevance_document branch
    ON document.body ->> 'kind' = 'OFFER' AND branch.key = document.body ->> 'branchKey'
  -- LEFT, so that a document without a category fails on category_ids instead of leaving the corpus unseen.
  LEFT JOIN taxonomy.categories first_category ON first_category.slug = document.body -> 'categories' ->> 0
),
placed AS (
  SELECT facts.*,
    CASE WHEN doc_kind = 'OFFER'
      THEN coalesce(price_type, CASE WHEN price_amount IS NULL THEN 'QUOTE' ELSE 'FIXED' END)
    END AS offer_price_type,
    CASE WHEN location_type <> 'SERVICE_AREA_ONLY' THEN point::geography END AS public_point,
    CASE WHEN location_type <> 'STOREFRONT'
      THEN ST_Multi(ST_Buffer(point::geography, coverage_km * 1000)::geometry)::geography
    END AS coverage
  FROM facts
),
-- As SearchDocumentWriter: the title text holds the title, its Kannada form and that form in Latin letters, the
-- brand and the model; the category text the categories' names and aliases from Taxonomy's public view.
searchable AS (
  SELECT placed.*,
    search.normalize_search_text(concat_ws(' ', title, title_kn, title_transliterated, brand, model)) AS title_text,
    search.normalize_search_text(title_transliterated) AS translit_text,
    coalesce(search.normalize_search_text((
      SELECT string_agg(term.term, ' ' ORDER BY term.category_id, term.term)
      FROM taxonomy.v_public_category_terms term
      WHERE term.category_id = ANY(placed.category_ids))), '') AS category_text,
    -- concat_ws, as the writer's: a document with none of the three gets empty detail text, not a NULL tsv.
    search.normalize_search_text(concat_ws(' ', description, description_kn, attributes_text)) AS detail_text,
    -- As the writer's: the public point's cell, or the coverage centre's for a service-area-only document.
    ST_GeoHash(coalesce(public_point::geometry, ST_Centroid(coverage::geometry)), 7) AS geohash7
  FROM placed
)
-- Prices, confirmations and completeness as the two document sources write them (RelevanceSeedTests): a business
-- confirms nothing, and a quality score is the share of what may be left out that is filled in (ListingCompleteness).
-- A managed business is taken to have set its hours and its exact place, and an unmanaged one neither.
INSERT INTO search.search_documents (
  id, doc_kind, branch_id, business_id, category_ids, region_code, location_type, public_point, coverage,
  coverage_area_km2, geohash6, geohash7, title, title_kn, brand, model, identity_key, tsv, trigram_text,
  search_text_translit,
  price_type, price_amount, price_confirmed_at, stock_status, stock_confirmed_at, service_confirmed_at, valid_until,
  is_verified_provider, rating_avg, review_count, management_status, operational_status, quality_score,
  is_searchable, source_version)
SELECT id, doc_kind, branch_id, branch_id, category_ids, 'BLR', location_type, public_point, coverage,
  ST_Area(coverage) / 1e6, left(geohash7, 6), geohash7, title, title_kn, brand, model, identity_key,
  setweight(to_tsvector('public.itsnearby_simple', title_text), 'A')
    || setweight(to_tsvector('public.itsnearby_simple', category_text), 'B')
    || setweight(to_tsvector('public.itsnearby_simple', detail_text), 'C'),
  title_text, translit_text,
  offer_price_type,
  CASE WHEN doc_kind = 'OFFER' THEN price_amount END,
  CASE WHEN doc_kind = 'OFFER' THEN confirmed_at END,
  CASE WHEN doc_kind = 'OFFER' AND has_stock THEN coalesce(stock_status, 'IN_STOCK') END,
  CASE WHEN doc_kind = 'OFFER' AND has_stock THEN confirmed_at END,
  CASE WHEN doc_kind = 'OFFER' AND has_service_details THEN confirmed_at END,
  NULL,
  is_verified_provider, rating_avg, review_count, management_status, 'ACTIVE',
  CASE WHEN doc_kind = 'OFFER'
    THEN num_nonnulls(coalesce(description, description_kn), coalesce(brand, model, attributes_text),
      nullif(offer_price_type, 'QUOTE'))
    ELSE num_nonnulls(description) + CASE WHEN management_status = 'MANAGED' THEN 2 ELSE 0 END
  END / 3.0, true, 1
FROM searchable;

COMMIT;

VACUUM (ANALYZE) search.search_documents;
