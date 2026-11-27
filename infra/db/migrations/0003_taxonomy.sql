-- 03 §3.3 Taxonomy (D006, D013, D025, PROV-07, OD-03).
CREATE TABLE taxonomy.categories (
  id uuid PRIMARY KEY, parent_id uuid REFERENCES taxonomy.categories(id),
  slug citext NOT NULL UNIQUE CHECK (slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'),
  kind text NOT NULL CHECK (kind IN ('PRODUCT','SERVICE','MIXED')),
  cluster text CHECK (cluster IN ('HOME_SERVICES','ELECTRICAL_HARDWARE','APPLIANCE_REPAIR','EVERYDAY_RETAIL','OTHER')),
  depth smallint NOT NULL CHECK (depth BETWEEN 0 AND 4), path text NOT NULL,
  is_active boolean NOT NULL DEFAULT true, sort_order int NOT NULL DEFAULT 0, icon_key text,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), version integer NOT NULL DEFAULT 1);
CREATE INDEX ix_categories_parent ON taxonomy.categories(parent_id);
CREATE TRIGGER trg_categories_touch BEFORE UPDATE ON taxonomy.categories FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE taxonomy.category_translations (
  category_id uuid NOT NULL REFERENCES taxonomy.categories(id), locale text NOT NULL CHECK (locale IN ('en','kn')),
  name text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 80), description text,
  PRIMARY KEY (category_id, locale));

CREATE TABLE taxonomy.category_aliases (
  id uuid PRIMARY KEY, category_id uuid NOT NULL REFERENCES taxonomy.categories(id),
  locale text NOT NULL CHECK (locale IN ('en','kn','kn-Latn','mixed')),
  alias text NOT NULL, normalized_alias text NOT NULL,
  weight real NOT NULL DEFAULT 1.0 CHECK (weight > 0 AND weight <= 2),
  source text NOT NULL CHECK (source IN ('CURATED','ADMIN','ACCEPTED_PROPOSAL')),
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), version integer NOT NULL DEFAULT 1);
CREATE UNIQUE INDEX ux_alias ON taxonomy.category_aliases(locale, normalized_alias, category_id);
CREATE INDEX ix_alias_trgm ON taxonomy.category_aliases USING gin(normalized_alias gin_trgm_ops);
CREATE TRIGGER trg_aliases_touch BEFORE UPDATE ON taxonomy.category_aliases FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE taxonomy.attribute_definitions (
  id uuid PRIMARY KEY, category_id uuid NOT NULL REFERENCES taxonomy.categories(id),
  key text NOT NULL CHECK (key ~ '^[a-z][a-z0-9_]{1,40}$'),
  data_type text NOT NULL CHECK (data_type IN ('TEXT','NUMBER','BOOLEAN','ENUM','UNIT_NUMBER')),
  unit text, enum_values text[], is_required boolean NOT NULL DEFAULT false, is_identity boolean NOT NULL DEFAULT false,
  label_en text NOT NULL, label_kn text,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), version integer NOT NULL DEFAULT 1,
  UNIQUE (category_id, key));

CREATE TABLE taxonomy.search_synonyms (
  id uuid PRIMARY KEY, locale text NOT NULL, term_normalized text NOT NULL, expands_to text[] NOT NULL,
  kind text NOT NULL CHECK (kind IN ('SYNONYM','TRANSLITERATION','SPELLING','BRAND','UNIT')), is_active boolean NOT NULL DEFAULT true,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), version integer NOT NULL DEFAULT 1);
CREATE UNIQUE INDEX ux_synonym ON taxonomy.search_synonyms(locale, term_normalized, kind);

CREATE TABLE taxonomy.freshness_policies (
  id uuid PRIMARY KEY, category_id uuid REFERENCES taxonomy.categories(id),
  field text NOT NULL CHECK (field IN ('PRICE','STOCK','SERVICE_DETAILS')),
  fresh_for interval NOT NULL, reminder_after interval NOT NULL, hide_claim_after interval NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), version integer NOT NULL DEFAULT 1);
CREATE UNIQUE INDEX ux_freshness ON taxonomy.freshness_policies(coalesce(category_id,'00000000-0000-0000-0000-000000000000'), field);

CREATE TABLE taxonomy.localities (
  id uuid PRIMARY KEY, name_en text NOT NULL, name_kn text, aliases text[] NOT NULL DEFAULT '{}',
  centroid geography(Point,4326) NOT NULL, boundary geography(MultiPolygon,4326),
  pincodes text[], is_priority_neighborhood boolean NOT NULL DEFAULT false,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), version integer NOT NULL DEFAULT 1);
CREATE INDEX gx_localities_boundary ON taxonomy.localities USING gist(boundary);
CREATE INDEX ix_localities_name_trgm ON taxonomy.localities USING gin(name_en gin_trgm_ops);

CREATE TABLE taxonomy.service_regions (code text PRIMARY KEY, name text NOT NULL, boundary geography(MultiPolygon,4326) NOT NULL);
