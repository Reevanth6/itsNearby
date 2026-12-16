-- ST-051 slice 1 (design Docs/design/ST-051-branch-creation.md §4, §5, §13; security review ST-051 S-1..S-3):
-- how a branch's point was found, a location waiting for staff, the private address of a service-area provider, and
-- the history of location changes. Listed for the 03 §2 update in ST-086.

-- 03 §2 as written, bound to its branch; the restrictive DB role is launch item D6 (ST-084). Deleted when the branch
-- is archived (security S-3), so no FK from branches points at it: branches.private_address_id stays unused.
CREATE TABLE provider.branch_private_addresses (
  id uuid PRIMARY KEY,
  branch_id uuid NOT NULL UNIQUE REFERENCES provider.branches (id),
  address_ciphertext bytea NOT NULL,   -- AES-GCM JSON {line1, line2, landmark, pincode}; AAD branch id + column
  point_ciphertext bytea,              -- AES-GCM "lat,lon"; AAD branch id + column
  key_version smallint NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version integer NOT NULL DEFAULT 1);
CREATE TRIGGER trg_branch_private_addresses_touch BEFORE UPDATE ON provider.branch_private_addresses
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

-- 01 §4.4: where the point came from. A location that needs staff (§13) waits in the pending_* columns while a
-- PUBLISHED branch keeps its public point; a DRAFT branch keeps its point there too and can't be published.
ALTER TABLE provider.branches
  ADD COLUMN location_source text CONSTRAINT ck_branches_location_source
    CHECK (location_source IN ('OWNER_GPS', 'GEOCODED_ADDRESS')),
  ADD COLUMN location_accuracy_m integer CONSTRAINT ck_branches_location_accuracy CHECK (location_accuracy_m >= 0),
  ADD COLUMN location_confirmed_at timestamptz,
  ADD COLUMN location_review_reason text CONSTRAINT ck_branches_location_review_reason
    CHECK (location_review_reason IN ('MOVED_FAR', 'GPS_FAR_FROM_ADDRESS', 'GPS_UNCHECKED', 'CHANGE_LIMIT')),
  ADD COLUMN pending_public_point geography(Point, 4326),
  ADD COLUMN pending_public_address_text text
    CONSTRAINT ck_branches_pending_address CHECK (char_length(pending_public_address_text) <= 300),
  ADD COLUMN pending_location_source text CONSTRAINT ck_branches_pending_location_source
    CHECK (pending_location_source IN ('OWNER_GPS', 'GEOCODED_ADDRESS')),
  ADD COLUMN pending_location_accuracy_m integer
    CONSTRAINT ck_branches_pending_location_accuracy CHECK (pending_location_accuracy_m >= 0),
  ADD CONSTRAINT ck_branches_pending_has_reason
    CHECK (pending_public_point IS NULL OR location_review_reason IS NOT NULL);

-- Slice 5's staff list, oldest first (architect §11).
CREATE INDEX ix_branches_location_review ON provider.branches (updated_at, id)
  WHERE location_review_reason IS NOT NULL;

-- Append-only: the change limit counts the last 30 days' rows (01 §4.4), so nothing deletes them (architect §11).
-- Account deletion anonymises the user row and keeps its id (DB-01.4), as claim_status_history does.
CREATE TABLE provider.branch_location_changes (
  id uuid PRIMARY KEY,
  branch_id uuid NOT NULL REFERENCES provider.branches (id),
  location_source text NOT NULL CHECK (location_source IN ('OWNER_GPS', 'GEOCODED_ADDRESS')),
  moved_m integer CHECK (moved_m >= 0),
  review_reason text CHECK (review_reason IN ('MOVED_FAR', 'GPS_FAR_FROM_ADDRESS', 'GPS_UNCHECKED', 'CHANGE_LIMIT')),
  actor_user_id uuid,
  occurred_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_branch_location_changes_branch ON provider.branch_location_changes (branch_id, occurred_at DESC);
CREATE TRIGGER trg_branch_location_changes_append_only BEFORE UPDATE OR DELETE ON provider.branch_location_changes
  FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();

-- 01 §4.4 PROVISIONAL: geocoder calls per user and India day (ShopLocation:GeocodeRequestsPerUserPerDay), counted
-- here so every API replica shares the count (architect review ST-051 §11). The counting upsert deletes the user's
-- earlier days, so a user has at most one row. Only a user id and a count: no address or query is kept.
CREATE TABLE provider.geocode_request_counts (
  user_id uuid NOT NULL,
  day date NOT NULL,
  requests integer NOT NULL CHECK (requests > 0),
  PRIMARY KEY (user_id, day));

-- What another module may read of localities and service regions (ARC-02.3): names and boundaries for the branch
-- checks. Columns are appended, so existing readers of the view are unchanged.
CREATE OR REPLACE VIEW taxonomy.v_public_localities AS
SELECT id AS locality_id, slug::text AS slug, centroid, name_en, name_kn, boundary
FROM taxonomy.localities;

CREATE VIEW taxonomy.v_public_service_regions AS
SELECT code, boundary FROM taxonomy.service_regions;
