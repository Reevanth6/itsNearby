-- ST-020, DEC-010: a behaviour profile per category (ReqSec/08 §2, §5). It drives forms, filters, price display
-- and display policy. One platform-default row (category_id NULL) sets every field. A category row sets only what
-- differs: NULL fields inherit from the parent, then the cluster (restricted only), then the default (08 §1.6).
CREATE TABLE taxonomy.category_profiles (
  id uuid PRIMARY KEY,
  category_id uuid REFERENCES taxonomy.categories(id),
  typical_location_type text CONSTRAINT ck_category_profiles_typical_location_type
    CHECK (typical_location_type IN ('STOREFRONT','SERVICE_AREA_ONLY','HYBRID')),
  -- Every array is one-dimensional: the API reads them as string[], and one 2-D value would fail the whole taxonomy
  -- load (a 500 on a cold start). array_ndims of an empty array is NULL.
  allowed_location_types text[] CONSTRAINT ck_category_profiles_allowed_location_types
    CHECK (cardinality(allowed_location_types) > 0 AND array_ndims(allowed_location_types) = 1
      AND allowed_location_types <@ ARRAY['STOREFRONT','SERVICE_AREA_ONLY','HYBRID']),
  -- An empty list means no prices are shown (08 §5 Q4 lawyers, Q11 banks).
  allowed_price_types text[] CONSTRAINT ck_category_profiles_allowed_price_types
    CHECK (coalesce(array_ndims(allowed_price_types), 1) = 1
      AND allowed_price_types <@ ARRAY['FIXED','STARTING_AT','HOURLY','QUOTE']),
  required_credential text CONSTRAINT ck_category_profiles_required_credential
    CHECK (required_credential ~ '^[A-Z][A-Z0-9_]{2,40}$'),                           -- 'NONE' = no credential needed
  is_stock_tracked boolean,
  is_restricted boolean,
  is_directory_only boolean,                                                          -- 08 §5 Q4 lawyers, Q11 banks
  are_reviews_enabled boolean,
  -- Keys like price_fairness. '*' stands in for a NULL element so it fails the pattern, '{""}' fails it too, and
  -- counting the pieces catches one element holding a comma ('{"ab,cd"}' would otherwise read as two keys).
  review_dimensions text[] CONSTRAINT ck_category_profiles_review_dimensions CHECK (cardinality(review_dimensions) = 0
    OR (array_ndims(review_dimensions) = 1
      AND array_to_string(review_dimensions, ',', '*') ~ '^[a-z][a-z0-9_]{1,40}(,[a-z][a-z0-9_]{1,40})*$'
      AND cardinality(string_to_array(array_to_string(review_dimensions, ',', '*'), ','))
        = cardinality(review_dimensions))),
  are_promotions_allowed boolean,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(),
  version integer NOT NULL DEFAULT 1,
  CONSTRAINT ck_category_profiles_default_complete CHECK (category_id IS NOT NULL OR (
    typical_location_type IS NOT NULL AND allowed_location_types IS NOT NULL AND allowed_price_types IS NOT NULL
    AND required_credential IS NOT NULL AND is_stock_tracked IS NOT NULL AND is_restricted IS NOT NULL
    AND is_directory_only IS NOT NULL AND are_reviews_enabled IS NOT NULL AND review_dimensions IS NOT NULL
    AND are_promotions_allowed IS NOT NULL)),
  CONSTRAINT ck_category_profiles_typical_is_allowed CHECK (typical_location_type IS NULL
    OR allowed_location_types IS NULL OR typical_location_type = ANY (allowed_location_types)));
-- One profile per category and exactly one default (the same pattern as ux_freshness).
CREATE UNIQUE INDEX ux_category_profiles
  ON taxonomy.category_profiles(coalesce(category_id, '00000000-0000-0000-0000-000000000000'::uuid));
CREATE TRIGGER trg_category_profiles_touch BEFORE UPDATE ON taxonomy.category_profiles
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

-- Build defaults (provisional, DEC-010): the platform default, and the typical location type and stock tracking of
-- the seeded root categories from 08 §3 (home services SA, appliance repair SA/HY, electrical SF P, groceries SF P).
-- ST-023 replaces these with profiles for the whole 08 catalog.
INSERT INTO taxonomy.category_profiles (id, category_id, typical_location_type, allowed_location_types,
  allowed_price_types, required_credential, is_stock_tracked, is_restricted, is_directory_only, are_reviews_enabled,
  review_dimensions, are_promotions_allowed) VALUES
 ('0193e000-0000-7000-8000-000000000001', NULL, 'STOREFRONT', '{STOREFRONT,SERVICE_AREA_ONLY,HYBRID}',
  '{FIXED,STARTING_AT,HOURLY,QUOTE}', 'NONE', false, false, false, true, '{}', true);

INSERT INTO taxonomy.category_profiles (id, category_id, typical_location_type, is_stock_tracked, review_dimensions)
VALUES
 ('0193e000-0000-7000-8000-000000000011', '0193b000-0000-7000-8000-000000000001', 'SERVICE_AREA_ONLY', NULL,
  '{punctuality,price_fairness}'),
 ('0193e000-0000-7000-8000-000000000012', '0193b000-0000-7000-8000-000000000002', 'STOREFRONT', true, NULL),
 ('0193e000-0000-7000-8000-000000000013', '0193b000-0000-7000-8000-000000000003', 'SERVICE_AREA_ONLY', NULL,
  '{punctuality,price_fairness}'),
 ('0193e000-0000-7000-8000-000000000014', '0193b000-0000-7000-8000-000000000004', 'STOREFRONT', true, NULL);
