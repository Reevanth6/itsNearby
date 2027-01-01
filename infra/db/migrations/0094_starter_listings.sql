-- ST-083 slice 1 (design Docs/design/ST-083-starter-listings.md §9, DEC-124): listings taken from OpenStreetMap, which
-- nobody sees until staff switch them on. Listed for the 03 §2 and §3.15 update in ST-086.
--   A starter listing is a business with source ADMIN_SEEDED that nobody ever managed (NEVER_MANAGED). It is stored
--   PUBLISHED; the view below leaves it out while the switch is off. Once claimed it is MANAGED and the switch no
--   longer concerns it. branches.is_unclaimed_listing stays unused: the management status says it.
-- Runs before the API and the worker that read it; the previous ones run on it unchanged, as no such listing exists.

-- Where a point came from: the map. The owner's own changes keep their two sources (branch_location_changes), and
-- no client can send this one.
ALTER TABLE provider.branches
  DROP CONSTRAINT ck_branches_location_source,
  ADD CONSTRAINT ck_branches_location_source CHECK (location_source IN ('OWNER_GPS', 'GEOCODED_ADDRESS', 'OSM'));

-- At most one row; none means off. Shown only by a decision (DEC-nnn), which the row names.
CREATE TABLE provider.starter_listing_switch (
  is_only_row boolean PRIMARY KEY DEFAULT true CHECK (is_only_row),
  is_shown boolean NOT NULL,
  decision text CONSTRAINT ck_starter_switch_decision CHECK (decision ~ '^DEC-[0-9]{3,4}$'),
  changed_at timestamptz NOT NULL,
  CONSTRAINT ck_starter_switch_shown_by_decision CHECK (NOT is_shown OR decision IS NOT NULL));

-- One row for each map file that was stored: which file, how old its map was, and by which version of our rules.
-- Written before the first place, so a run that stopped has one too, without finished_at.
CREATE TABLE provider.starter_reads (
  id uuid PRIMARY KEY,
  file_sha256 bytea NOT NULL CHECK (octet_length(file_sha256) = 32),
  map_date timestamptz NOT NULL,
  rules_version integer NOT NULL CHECK (rules_version > 0),
  started_at timestamptz NOT NULL,
  finished_at timestamptz CHECK (finished_at >= started_at));

-- One row for each place read from the map (lawyer pack 2, L-67): taken or not, by which rule, and in which read last.
-- Never a name.
CREATE TABLE provider.starter_places (
  map_type text NOT NULL CHECK (map_type IN ('node', 'way', 'relation')),
  map_id bigint NOT NULL CHECK (map_id > 0),
  outcome text NOT NULL CHECK (outcome IN ('TAKEN', 'LEFT_OUT', 'GONE')),
  rule text CHECK (rule ~ '^[A-Z_]{3,40}$'),
  read_id uuid NOT NULL REFERENCES provider.starter_reads (id),
  business_id uuid REFERENCES provider.businesses (id),
  -- What staff corrected by hand, which a later read leaves as it is (slice 3 writes it).
  corrected_fields text[] NOT NULL DEFAULT '{}'
    CHECK (corrected_fields <@ ARRAY['NAME', 'CATEGORY', 'STREET', 'POINT']),
  PRIMARY KEY (map_type, map_id),
  CONSTRAINT ck_starter_places_taken CHECK ((outcome = 'TAKEN') = (business_id IS NOT NULL)),
  CONSTRAINT ck_starter_places_rule CHECK ((outcome = 'TAKEN') = (rule IS NULL)));
CREATE UNIQUE INDEX ux_starter_places_business ON provider.starter_places (business_id) WHERE business_id IS NOT NULL;

-- A listing that staff removed for good (slice 3 writes it): keyed hashes of its map id and of each of its names with
-- its rough place, so that the map's next file doesn't bring it back. Without the key they say nothing. The place's
-- own row goes, as the map's id leads to the name on the public map.
CREATE TABLE provider.starter_removals (
  id uuid PRIMARY KEY,
  key_version smallint NOT NULL CHECK (key_version > 0),
  map_id_hash bytea NOT NULL CHECK (octet_length(map_id_hash) = 32),
  name_place_hashes bytea[] NOT NULL CHECK (cardinality(name_place_hashes) > 0),
  removed_at timestamptz NOT NULL DEFAULT now());

-- 0086's view with the switch in its WHERE and nothing else changed. The condition is StarterListings.VisibleSql, word
-- for word: the readers of provider.businesses that don't use this view ask the same (StarterListingSwitchTests).
CREATE OR REPLACE VIEW provider.v_public_branches AS
SELECT
  branch.id AS branch_id,
  branch.business_id,
  branch.name,
  branch.name_kn,
  business.display_name AS business_name,
  business.display_name_kn AS business_name_kn,
  business.description,
  business.slug,
  branch.location_type,
  CASE WHEN branch.location_type <> 'SERVICE_AREA_ONLY' THEN branch.public_point END AS public_point,
  CASE WHEN branch.location_type <> 'SERVICE_AREA_ONLY' THEN branch.public_address_text END AS public_address_text,
  branch.locality_id,
  (SELECT ST_Multi(ST_Union(area.coverage::geometry))::geography(MultiPolygon,4326)
     FROM provider.service_areas area WHERE area.branch_id = branch.id) AS coverage,
  (SELECT coalesce(jsonb_agg(jsonb_build_object('kind', contact.kind, 'value', contact.value,
            'isPrimary', contact.is_primary) ORDER BY contact.kind, contact.is_primary DESC, contact.id), '[]'::jsonb)
     FROM provider.branch_contacts contact
     WHERE contact.branch_id = branch.id AND contact.is_public) AS public_contacts,
  business.verification_status,
  business.verified_at,
  business.operational_status,
  business.management_status,
  branch.data_stale_since,
  branch.published_at,
  branch.updated_at AS branch_updated_at,
  business.updated_at AS business_updated_at,
  (SELECT coalesce(array_agg(category.category_id ORDER BY category.is_primary DESC, category.category_id),
            '{}'::uuid[])
     FROM provider.business_categories category
     WHERE category.business_id = branch.business_id) AS category_ids,
  coalesce(branch.location_type <> 'SERVICE_AREA_ONLY' AND branch.location_source = 'GEOCODED_ADDRESS', false)
    AS is_location_approximate,
  branch.version AS branch_version,
  business.version AS business_version,
  business.management_changed_at,
  EXISTS (SELECT 1 FROM provider.branch_hours hours WHERE hours.branch_id = branch.id) AS has_hours,
  business.approved_website_url AS website
FROM provider.branches branch
JOIN provider.businesses business ON business.id = branch.business_id
WHERE branch.status = 'PUBLISHED' AND branch.archived_at IS NULL
  AND business.publication_status = 'PUBLISHED' AND business.archived_at IS NULL
  AND business.operational_status <> 'SUSPENDED'
  AND (business.source <> 'ADMIN_SEEDED' OR business.management_status <> 'NEVER_MANAGED'
       OR EXISTS (SELECT 1 FROM provider.starter_listing_switch WHERE is_shown));
