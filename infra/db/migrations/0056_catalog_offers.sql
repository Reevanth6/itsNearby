-- ST-060 slice 1 (design Docs/design/ST-060-offers.md §3, §23; DEC-052): the Catalog tables of 03 §3.4 that offers
-- need, with the changes the design lists for ST-086 to copy into 03:
--   offers: a free-text price unit (08 G-1) and its Kannada, the Kannada title override, the MRP (products), the
--     HOURLY minimum hours, the offer's own attributes and class batches (08 G-3), expired_at and suspended_at
--     (A-11, S-4), and who created, last changed and removed it (S-6: provider-only, never in a view or a DTO);
--   offer_service_confirmations: named in 03 §1.3 with no DDL, shaped as offer_stock_confirmations;
--   the three histories are append-only, but the purge of removed offers (slice 2, Q10) must be able to delete them,
--     so their trigger checks the row's offer itself, never a session flag (§23.4.1). Offers themselves may be
--     deleted only by that purge, on the same rule;
--   category_profiles.are_batches_allowed (owner Q9): on for the Classes & learning cluster's root categories.
-- Not ix_offers_stock_fresh: ST-062 adds it with the reminder sweep that reads it (design §3).

CREATE TABLE catalog.catalog_items (
  id uuid PRIMARY KEY,
  category_id uuid NOT NULL,
  kind text NOT NULL CONSTRAINT ck_items_kind CHECK (kind IN ('PRODUCT','SERVICE')),
  canonical_name text NOT NULL CONSTRAINT ck_items_canonical_name CHECK (char_length(canonical_name) BETWEEN 2 AND 200),
  canonical_name_kn text,
  brand text CONSTRAINT ck_items_brand CHECK (char_length(brand) <= 80),
  model text CONSTRAINT ck_items_model CHECK (char_length(model) <= 120),
  gtin text CONSTRAINT ck_items_gtin CHECK (gtin ~ '^[0-9]{8,14}$'),
  attributes jsonb NOT NULL DEFAULT '{}'::jsonb
    CONSTRAINT ck_items_attributes_object CHECK (jsonb_typeof(attributes) = 'object'),
  identity_key text NOT NULL,
  origin text NOT NULL CONSTRAINT ck_items_origin CHECK (origin IN ('TEMPLATE','PROVIDER','IMPORT','ADMIN')),
  owner_business_id uuid,
  search_text_translit text,
  search_vector tsvector GENERATED ALWAYS AS (
     setweight(to_tsvector('itsnearby_simple', coalesce(brand,'')||' '||coalesce(model,'')), 'A') ||
     setweight(to_tsvector('itsnearby_simple', canonical_name), 'A') ||
     setweight(to_tsvector('itsnearby_simple', coalesce(canonical_name_kn,'')||' '||coalesce(search_text_translit,'')),
       'B')) STORED,
  is_active boolean NOT NULL DEFAULT true,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(),
  version integer NOT NULL DEFAULT 1);
CREATE INDEX gix_items_search ON catalog.catalog_items USING gin(search_vector);
CREATE INDEX ix_items_name_trgm ON catalog.catalog_items USING gin(canonical_name gin_trgm_ops);
CREATE INDEX ix_items_model_trgm ON catalog.catalog_items USING gin(model gin_trgm_ops);
CREATE INDEX ix_items_category ON catalog.catalog_items(category_id);
-- Also what counts a business's own items against Catalog:MaxItemsPerBusiness (S-5): the count reads the same
-- coalesce, so it walks this index.
CREATE UNIQUE INDEX ux_items_identity
  ON catalog.catalog_items(coalesce(owner_business_id,'00000000-0000-0000-0000-000000000000'), identity_key);
CREATE TRIGGER trg_catalog_items_touch BEFORE UPDATE ON catalog.catalog_items
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE catalog.offers (
  id uuid PRIMARY KEY,
  business_id uuid NOT NULL, branch_id uuid NOT NULL,
  catalog_item_id uuid NOT NULL REFERENCES catalog.catalog_items(id),
  title_override text CONSTRAINT ck_offers_title_override CHECK (char_length(title_override) <= 200),
  title_override_kn text CONSTRAINT ck_offers_title_override_kn CHECK (char_length(title_override_kn) <= 200),
  description text CONSTRAINT ck_offers_description CHECK (char_length(description) <= 4000),
  description_kn text,
  sku text CONSTRAINT ck_offers_sku CHECK (char_length(sku) <= 64),
  status text NOT NULL DEFAULT 'DRAFT' CONSTRAINT ck_offers_status
    CHECK (status IN ('DRAFT','PUBLISHED','PAUSED','EXPIRED','REMOVED','SUSPENDED')),
  price_type text NOT NULL CONSTRAINT ck_offers_price_type
    CHECK (price_type IN ('FIXED','STARTING_AT','HOURLY','QUOTE')),
  price_amount numeric(12,2) CONSTRAINT ck_offers_price_amount
    CHECK (price_amount > 0 AND price_amount <= 9999999999.99),
  price_max_amount numeric(12,2),
  currency char(3) NOT NULL DEFAULT 'INR' CONSTRAINT ck_offers_currency CHECK (currency = 'INR'),
  -- 08 G-1 (approved 2026-11-27): free text in place of 03's enum. The API also refuses a unit on HOURLY (owner Q3).
  price_unit text CONSTRAINT ck_offers_price_unit CHECK (char_length(price_unit) BETWEEN 1 AND 20),
  price_unit_kn text CONSTRAINT ck_offers_price_unit_kn CHECK (char_length(price_unit_kn) BETWEEN 1 AND 20),
  price_min_hours smallint CONSTRAINT ck_offers_price_min_hours CHECK (price_min_hours BETWEEN 1 AND 24),
  mrp_amount numeric(12,2),
  price_confirmed_at timestamptz,
  stock_status text CONSTRAINT ck_offers_stock_status
    CHECK (stock_status IN ('IN_STOCK','LOW_STOCK','OUT_OF_STOCK','ON_ORDER','UNKNOWN')),
  stock_quantity integer CONSTRAINT ck_offers_stock_quantity CHECK (stock_quantity >= 0),
  stock_confirmed_at timestamptz,
  service_details_confirmed_at timestamptz,
  attributes jsonb NOT NULL DEFAULT '{}'::jsonb,
  batches jsonb NOT NULL DEFAULT '[]'::jsonb,
  valid_from timestamptz, valid_until timestamptz,
  primary_media_id uuid,
  published_at timestamptz, removed_at timestamptz,
  expired_at timestamptz,
  suspended_at timestamptz,
  import_job_id uuid,
  created_by uuid, updated_by uuid, removed_by uuid,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(),
  version integer NOT NULL DEFAULT 1,
  CONSTRAINT ck_price_semantics CHECK (
      (price_type = 'QUOTE' AND price_amount IS NULL AND price_max_amount IS NULL) OR
      (price_type IN ('FIXED','STARTING_AT','HOURLY') AND price_amount IS NOT NULL)),
  CONSTRAINT ck_unit_needs_amount CHECK (price_type IN ('FIXED','STARTING_AT','HOURLY')
      OR (price_unit IS NULL AND price_unit_kn IS NULL)),
  CONSTRAINT ck_unit_kn_needs_unit CHECK (price_unit_kn IS NULL OR price_unit IS NOT NULL),
  CONSTRAINT ck_range CHECK (price_max_amount IS NULL
      OR (price_type = 'STARTING_AT' AND price_max_amount > price_amount)),
  CONSTRAINT ck_mrp CHECK (mrp_amount IS NULL OR (price_amount IS NOT NULL AND mrp_amount >= price_amount)),
  CONSTRAINT ck_min_hours_hourly CHECK (price_min_hours IS NULL OR price_type = 'HOURLY'),
  CONSTRAINT ck_offer_attributes_object CHECK (jsonb_typeof(attributes) = 'object'),
  CONSTRAINT ck_batches_array CHECK (jsonb_typeof(batches) = 'array' AND jsonb_array_length(batches) <= 10),
  CONSTRAINT ck_validity CHECK (valid_until IS NULL OR valid_from IS NULL OR valid_until > valid_from));
-- SUSPENDED stays inside both: a suspended offer still holds its item and SKU in the branch (S-4).
CREATE UNIQUE INDEX ux_offer_branch_item_active ON catalog.offers(branch_id, catalog_item_id)
  WHERE status NOT IN ('REMOVED');
CREATE UNIQUE INDEX ux_offer_branch_sku ON catalog.offers(branch_id, sku) WHERE sku IS NOT NULL AND status <> 'REMOVED';
CREATE INDEX ix_offers_branch_status ON catalog.offers(branch_id, status);
CREATE INDEX ix_offers_item_status ON catalog.offers(catalog_item_id, status);
CREATE INDEX ix_offers_expiry ON catalog.offers(valid_until) WHERE status = 'PUBLISHED' AND valid_until IS NOT NULL;
CREATE TRIGGER trg_offers_touch BEFORE UPDATE ON catalog.offers
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

-- §23.4.1: an offer row is deleted only by the purge, once it has been REMOVED for longer than the floor and was
-- never suspended (S-4). The floor is a constant here; the host refuses a configured retention below it (slice 2).
CREATE FUNCTION catalog.guard_offer_delete() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF OLD.status = 'REMOVED' AND OLD.removed_at < now() - interval '30 days' AND OLD.suspended_at IS NULL THEN
    RETURN OLD;
  END IF;
  RAISE EXCEPTION 'catalog.offers: only an offer removed over 30 days ago, never suspended, may be deleted';
END $$;
CREATE TRIGGER trg_offers_guard_delete BEFORE DELETE ON catalog.offers
  FOR EACH ROW EXECUTE FUNCTION catalog.guard_offer_delete();

CREATE TABLE catalog.offer_price_history (
  id uuid PRIMARY KEY,
  offer_id uuid NOT NULL REFERENCES catalog.offers(id) ON DELETE RESTRICT,
  price_type text NOT NULL, price_amount numeric(12,2), price_max_amount numeric(12,2),
  price_unit text, price_unit_kn text,
  change_kind text NOT NULL CONSTRAINT ck_price_history_change_kind
    CHECK (change_kind IN ('SET','CHANGED','RECONFIRMED')),
  actor_user_id uuid,
  source text NOT NULL CONSTRAINT ck_price_history_source
    CHECK (source IN ('MANUAL','IMPORT','REPORT_CORRECTION','ADMIN')),
  occurred_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_price_hist_offer ON catalog.offer_price_history(offer_id, occurred_at DESC);

CREATE TABLE catalog.offer_stock_confirmations (
  id uuid PRIMARY KEY,
  offer_id uuid NOT NULL REFERENCES catalog.offers(id) ON DELETE RESTRICT,
  branch_id uuid NOT NULL, stock_status text NOT NULL, stock_quantity integer,
  actor_user_id uuid NOT NULL,
  source text NOT NULL CONSTRAINT ck_stock_confirmations_source CHECK (source IN ('MANUAL','ONE_TAP','IMPORT','ADMIN')),
  confirmed_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_stock_conf_offer ON catalog.offer_stock_confirmations(offer_id, confirmed_at DESC);

CREATE TABLE catalog.offer_service_confirmations (
  id uuid PRIMARY KEY,
  offer_id uuid NOT NULL REFERENCES catalog.offers(id) ON DELETE RESTRICT,
  branch_id uuid NOT NULL,
  actor_user_id uuid NOT NULL,
  source text NOT NULL CONSTRAINT ck_service_confirmations_source
    CHECK (source IN ('MANUAL','ONE_TAP','IMPORT','ADMIN')),
  confirmed_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_service_conf_offer ON catalog.offer_service_confirmations(offer_id, confirmed_at DESC);

-- §23.4.1 (A-3, S-7, S-15): the histories are append-only, with two exceptions the trigger checks on the data:
--   UPDATE: only S-7's anonymisation, on offer_price_history, of a row older than the 90-day floor, changing
--     actor_user_id to NULL and nothing else;
--   DELETE: a row whose offer was REMOVED over 30 days ago and never suspended (the purge), or, on the two
--     confirmation tables, a row confirmed over 90 days ago (history retention).
-- The configured retentions (180 and 365 days, slice 2) sit above these floors. TRUNCATE is always refused.
CREATE FUNCTION catalog.guard_history_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  offer_row record;
BEGIN
  IF TG_OP = 'UPDATE' THEN
    -- Nested: only the price history has occurred_at, and plpgsql reads every field an IF names.
    IF TG_TABLE_NAME = 'offer_price_history' THEN
      IF OLD.actor_user_id IS NOT NULL AND NEW.actor_user_id IS NULL
         AND OLD.occurred_at < now() - interval '90 days'
         AND to_jsonb(NEW) - 'actor_user_id' = to_jsonb(OLD) - 'actor_user_id' THEN
        RETURN NEW;
      END IF;
    END IF;
    RAISE EXCEPTION 'append-only table %', TG_TABLE_NAME;
  END IF;
  SELECT status, removed_at, suspended_at INTO offer_row FROM catalog.offers WHERE id = OLD.offer_id;
  IF offer_row.status = 'REMOVED' AND offer_row.removed_at < now() - interval '30 days'
     AND offer_row.suspended_at IS NULL THEN
    RETURN OLD;
  END IF;
  IF TG_TABLE_NAME <> 'offer_price_history' THEN
    -- Nested so the price history, which has no confirmed_at, never evaluates it.
    IF OLD.confirmed_at < now() - interval '90 days' THEN
      RETURN OLD;
    END IF;
  END IF;
  RAISE EXCEPTION 'append-only table %', TG_TABLE_NAME;
END $$;

CREATE TRIGGER trg_price_history_guard BEFORE UPDATE OR DELETE ON catalog.offer_price_history
  FOR EACH ROW EXECUTE FUNCTION catalog.guard_history_mutation();
CREATE TRIGGER trg_price_history_no_truncate BEFORE TRUNCATE ON catalog.offer_price_history
  FOR EACH STATEMENT EXECUTE FUNCTION platform.forbid_mutation();
CREATE TRIGGER trg_stock_confirmations_guard BEFORE UPDATE OR DELETE ON catalog.offer_stock_confirmations
  FOR EACH ROW EXECUTE FUNCTION catalog.guard_history_mutation();
CREATE TRIGGER trg_stock_confirmations_no_truncate BEFORE TRUNCATE ON catalog.offer_stock_confirmations
  FOR EACH STATEMENT EXECUTE FUNCTION platform.forbid_mutation();
CREATE TRIGGER trg_service_confirmations_guard BEFORE UPDATE OR DELETE ON catalog.offer_service_confirmations
  FOR EACH ROW EXECUTE FUNCTION catalog.guard_history_mutation();
CREATE TRIGGER trg_service_confirmations_no_truncate BEFORE TRUNCATE ON catalog.offer_service_confirmations
  FOR EACH STATEMENT EXECUTE FUNCTION platform.forbid_mutation();

-- Owner Q9, 08 G-3: whether a category's SERVICE offers may list class batches. NULL inherits (08 §1.6); the platform
-- default is false, so the default-complete check gains the column.
ALTER TABLE taxonomy.category_profiles ADD COLUMN are_batches_allowed boolean;
UPDATE taxonomy.category_profiles SET are_batches_allowed = false WHERE category_id IS NULL;
ALTER TABLE taxonomy.category_profiles DROP CONSTRAINT ck_category_profiles_default_complete;
ALTER TABLE taxonomy.category_profiles ADD CONSTRAINT ck_category_profiles_default_complete
  CHECK (category_id IS NOT NULL OR (
    typical_location_type IS NOT NULL AND allowed_location_types IS NOT NULL AND allowed_price_types IS NOT NULL
    AND required_credential IS NOT NULL AND is_stock_tracked IS NOT NULL AND is_restricted IS NOT NULL
    AND is_directory_only IS NOT NULL AND are_reviews_enabled IS NOT NULL AND review_dimensions IS NOT NULL
    AND are_promotions_allowed IS NOT NULL AND are_batches_allowed IS NOT NULL));
-- 0015 gives every Classes & learning root category a profile row (the CLASS template); sub-categories inherit.
UPDATE taxonomy.category_profiles profile SET are_batches_allowed = true
FROM taxonomy.categories category
WHERE category.id = profile.category_id AND category.cluster = 'CLASSES_LEARNING' AND category.parent_id IS NULL;
