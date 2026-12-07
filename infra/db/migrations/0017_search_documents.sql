-- ST-030, DEC-018: the search read model (03 §3.13 with the 07 §3.8 delta, 07 SD-1..7), kept current by the search
-- indexer in the worker from outbox events. One CREATE TABLE, since the table doesn't exist yet. `region_code` is
-- kept for list partitioning by search region, which waits until a second region launches (DEC-017, ADR-14).
-- search.query_interpretations (03 §3.13, sampled query logs) comes with query understanding (ST-031/ST-032).

CREATE TABLE search.search_documents (               -- denormalised read model; rebuilt from events (07 SD-1)
  id uuid PRIMARY KEY,                               -- = offer_id for OFFER docs, branch_id for BRANCH docs
  doc_kind text NOT NULL CONSTRAINT ck_sd_doc_kind CHECK (doc_kind IN ('OFFER', 'BRANCH')),
  branch_id uuid NOT NULL,
  business_id uuid NOT NULL,
  catalog_item_id uuid,
  category_ids uuid[] NOT NULL,
  region_code text NOT NULL DEFAULT 'BLR',           -- 07 SD-7, DEC-017
  location_type text NOT NULL CONSTRAINT ck_sd_location_type
    CHECK (location_type IN ('STOREFRONT', 'SERVICE_AREA_ONLY', 'HYBRID')),
  public_point geography(Point, 4326),               -- 07 SD-2: storefront point; STOREFRONT and HYBRID only
  coverage geography(MultiPolygon, 4326),            -- 07 SD-3: generalised service-area polygon
  coverage_area_km2 real,                            -- 07 SD-3/SQ-9: specificity bonus
  geohash6 text,                                     -- 07 SD-4: never from a private base point
  geohash7 text,
  title text NOT NULL,
  title_kn text,
  brand text,
  model text,
  identity_key text,                                 -- 07 SD-5: brand|model|key-attributes, exact-model fast path
  tsv tsvector NOT NULL,                             -- 07 SD-5: A title/brand/model, B categories, C description
  trigram_text text NOT NULL,
  search_text_translit text,                         -- 07 SD-5: Kannada <-> Latin, from query understanding (ST-031)
  price_type text CONSTRAINT ck_sd_price_type CHECK (price_type IN ('FIXED', 'STARTING_AT', 'HOURLY', 'QUOTE')),
  price_amount numeric(12, 2),
  price_confirmed_at timestamptz,                    -- 07 SD-6: freshness kept as timestamps
  stock_status text CONSTRAINT ck_sd_stock_status
    CHECK (stock_status IN ('IN_STOCK', 'LOW_STOCK', 'OUT_OF_STOCK', 'ON_ORDER', 'UNKNOWN')),
  stock_confirmed_at timestamptz,
  service_confirmed_at timestamptz,
  valid_until timestamptz,
  is_verified_provider boolean NOT NULL,
  rating_avg numeric(3, 2),
  review_count int NOT NULL DEFAULT 0,
  management_status text NOT NULL CONSTRAINT ck_sd_management_status
    CHECK (management_status IN ('MANAGED', 'UNMANAGED', 'NEVER_MANAGED')),
  operational_status text NOT NULL CONSTRAINT ck_sd_operational_status
    CHECK (operational_status IN ('ACTIVE', 'TEMPORARILY_CLOSED', 'PERMANENTLY_CLOSED', 'SUSPENDED')),
  quality_score real NOT NULL DEFAULT 0,
  is_searchable boolean NOT NULL,
  indexed_at timestamptz NOT NULL DEFAULT now(),
  source_version bigint NOT NULL,                    -- 07 SD-7: an older version never overwrites a newer one
  doc_version bigint NOT NULL DEFAULT 1,             -- times this document was written
  -- LOC-05.1, 07 SD-2: a service-area-only provider's location is private, so its document never has a point.
  CONSTRAINT ck_sd_service_area_has_no_point CHECK (location_type <> 'SERVICE_AREA_ONLY' OR public_point IS NULL)
) WITH (fillfactor = 90);                            -- 07 SD-7: room for HOT updates on freshness changes

CREATE INDEX gix_sd_tsv ON search.search_documents USING gin(tsv) WHERE is_searchable;
CREATE INDEX ix_sd_trgm ON search.search_documents USING gin(trigram_text gin_trgm_ops) WHERE is_searchable;
CREATE INDEX gx_sd_point ON search.search_documents USING gist(public_point) WHERE is_searchable;
CREATE INDEX gx_sd_coverage ON search.search_documents USING gist(coverage) WHERE is_searchable;
-- Not partial: the indexer also finds unsearchable documents of a changed category (TaxonomyChanged).
CREATE INDEX ix_sd_categories ON search.search_documents USING gin(category_ids);
CREATE INDEX ix_sd_identity ON search.search_documents (identity_key) WHERE is_searchable AND identity_key IS NOT NULL;
CREATE INDEX ix_sd_geohash6 ON search.search_documents (region_code, geohash6) WHERE is_searchable;

-- 03 §3.13: what the indexer last wrote for each document's aggregate. aggregate_type is the document kind
-- (OFFER, BRANCH). The indexer locks a document's row here before reading its source, so two deliveries for one
-- document take turns and the later one reads the later state (07 SD-7).
CREATE TABLE search.search_index_state (
  aggregate_type text NOT NULL,
  aggregate_id uuid NOT NULL,
  last_event_id uuid,                                -- null when written by a rebuild or a category reindex
  source_version bigint NOT NULL,
  indexed_at timestamptz NOT NULL,
  PRIMARY KEY (aggregate_type, aggregate_id));

-- 07 SD-5: the text the search columns are built from. NFKC, no zero-width (non-)joiners (Kannada keyboards type
-- them inconsistently), lower case, single spaces; itsnearby_simple then applies unaccent. Query understanding
-- (ST-031) must prepare query text the same way.
CREATE FUNCTION search.normalize_search_text(input text) RETURNS text
  LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
  RETURN btrim(regexp_replace(lower(translate(normalize(input, NFKC), U&'\200C\200D', '')), '\s+', ' ', 'g'));

-- ARC-02.3: owned by Taxonomy, read by the search indexer for the B weight of a document's text (07 SD-5). The
-- English and Kannada names and every alias of each active category.
CREATE VIEW taxonomy.v_public_category_terms AS
  SELECT translation.category_id, translation.locale, translation.name AS term
  FROM taxonomy.category_translations translation
  JOIN taxonomy.categories category ON category.id = translation.category_id
  WHERE category.is_active
  UNION ALL
  SELECT alias.category_id, alias.locale, alias.alias AS term
  FROM taxonomy.category_aliases alias
  JOIN taxonomy.categories category ON category.id = alias.category_id
  WHERE category.is_active;
