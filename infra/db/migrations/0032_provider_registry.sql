-- ST-040 slice 1 (DEC-030): the provider read tables of 03 §3.2, copied as written with [std] and their touch_row
-- triggers (DB-00.14), and provider.v_public_branches (03 §3.15). Nothing in the product writes these tables yet;
-- claims, verification and the provider's own edits come with ST-050..ST-053.
-- Not here: provider.branch_private_addresses (ST-051, with its restricted grants and encryption; until then
-- branches.private_address_id is the plain uuid column 03 has) and claims with the rest of 03 §3.2 (ST-050, ST-052).
-- Additions, listed for the 03 §3.2 update in ST-086:
--   trg_live_status_history_append_only  03 marks the table append-only (DB-00.14).
--   v_public_branches holds public branches only (security review ST-040 S-2), so the visibility rule lives here once.

CREATE TABLE provider.businesses (
  id uuid PRIMARY KEY,
  display_name   text NOT NULL CHECK (char_length(display_name) BETWEEN 2 AND 120),
  display_name_kn text CHECK (char_length(display_name_kn) <= 120),
  legal_name     text CHECK (char_length(legal_name) <= 200),
  slug           citext NOT NULL,
  description    text CHECK (char_length(description) <= 2000),
  source         text NOT NULL CHECK (source IN ('FIRST_PARTY','CLAIMED_FROM_THIRD_PARTY','ADMIN_SEEDED')),
  verification_status text NOT NULL DEFAULT 'UNVERIFIED'
                 CHECK (verification_status IN ('UNVERIFIED','PENDING','VERIFIED','REJECTED','REVOKED')),
  verified_at    timestamptz,
  publication_status text NOT NULL DEFAULT 'DRAFT'
                 CHECK (publication_status IN ('DRAFT','PUBLISHED','HIDDEN','ARCHIVED')),
  operational_status text NOT NULL DEFAULT 'ACTIVE'                 -- D036 / V2 §6 business operation
                 CHECK (operational_status IN ('ACTIVE','TEMPORARILY_CLOSED','PERMANENTLY_CLOSED','SUSPENDED')),
  management_status text NOT NULL DEFAULT 'MANAGED'                 -- D036/D037: independent of operational status
                 CHECK (management_status IN ('MANAGED','UNMANAGED','NEVER_MANAGED')),
  management_changed_at timestamptz,
  suspension_reason text,
  primary_category_id uuid NOT NULL,
  website_url    text CHECK (website_url ~* '^https://'),
  created_by     uuid,
  archived_at    timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_business_slug ON provider.businesses(slug);
CREATE INDEX ix_business_status ON provider.businesses(publication_status, verification_status, operational_status);
CREATE INDEX ix_business_name_trgm ON provider.businesses USING gin (display_name gin_trgm_ops);
CREATE TRIGGER trg_businesses_touch BEFORE UPDATE ON provider.businesses
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE provider.business_categories (
  business_id uuid NOT NULL REFERENCES provider.businesses(id),
  category_id uuid NOT NULL, is_primary boolean NOT NULL DEFAULT false,
  PRIMARY KEY (business_id, category_id));
CREATE UNIQUE INDEX ux_business_primary_cat ON provider.business_categories(business_id) WHERE is_primary;

CREATE TABLE provider.branches (
  id uuid PRIMARY KEY,
  business_id uuid NOT NULL REFERENCES provider.businesses(id),
  name        text NOT NULL CHECK (char_length(name) BETWEEN 2 AND 120),
  name_kn     text,
  location_type text NOT NULL CHECK (location_type IN ('STOREFRONT','SERVICE_AREA_ONLY','HYBRID')),
  public_point  geography(Point,4326),           -- exact public storefront point
  public_address_text text CHECK (char_length(public_address_text) <= 300),
  locality_id   uuid,                              -- generalized area for SERVICE_AREA_ONLY display
  pincode       text CHECK (pincode ~ '^5[0-9]{5}$'),
  city          text NOT NULL DEFAULT 'Bengaluru',
  private_address_id uuid,                         -- FK provider.branch_private_addresses (ST-051)
  status        text NOT NULL DEFAULT 'DRAFT'
                CHECK (status IN ('DRAFT','PENDING_VERIFICATION','PUBLISHED','HIDDEN','SUSPENDED','ARCHIVED')),
  published_at  timestamptz,
  is_unclaimed_listing boolean NOT NULL DEFAULT false,
  data_stale_since timestamptz,                    -- D037 set when unmanaged
  archived_at   timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1,
  CONSTRAINT ck_point_by_type CHECK (
     (location_type = 'SERVICE_AREA_ONLY' AND public_point IS NULL AND public_address_text IS NULL) OR
     (location_type IN ('STOREFRONT','HYBRID') AND (status IN ('DRAFT') OR public_point IS NOT NULL)))
);
CREATE INDEX ix_branch_business_status ON provider.branches(business_id, status);
CREATE INDEX gx_branch_public_point ON provider.branches USING gist(public_point) WHERE status='PUBLISHED';
CREATE TRIGGER trg_branches_touch BEFORE UPDATE ON provider.branches
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE provider.service_areas (
  id uuid PRIMARY KEY, branch_id uuid NOT NULL REFERENCES provider.branches(id),
  kind text NOT NULL CHECK (kind IN ('RADIUS','LOCALITIES','POLYGON')),
  center_generalized geography(Point,4326),        -- for RADIUS: snapped to >= 1 km grid / locality centroid,
                                                   -- never the private point
  radius_m integer CHECK (radius_m BETWEEN 500 AND 50000),
  locality_ids uuid[],
  coverage geography(MultiPolygon,4326) NOT NULL,  -- materialised coverage used by ST_Covers
  privacy_level text NOT NULL DEFAULT 'GENERALIZED' CHECK (privacy_level IN ('GENERALIZED','LOCALITY_ONLY')),
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1);
CREATE INDEX gx_service_area_coverage ON provider.service_areas USING gist(coverage);
CREATE INDEX ix_service_area_branch ON provider.service_areas(branch_id);
CREATE TRIGGER trg_service_areas_touch BEFORE UPDATE ON provider.service_areas
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE provider.branch_contacts (
  id uuid PRIMARY KEY, branch_id uuid NOT NULL REFERENCES provider.branches(id),
  kind text NOT NULL CHECK (kind IN ('PHONE','WHATSAPP','EMAIL')),
  value text NOT NULL, is_primary boolean NOT NULL DEFAULT false, is_public boolean NOT NULL DEFAULT true,
  verified_at timestamptz,  source text NOT NULL CHECK (source IN ('PROVIDER','REPORT_CORRECTION','ADMIN')),
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1,
  CONSTRAINT ck_contact_value CHECK (
    (kind IN ('PHONE','WHATSAPP') AND value ~ '^\+91[6-9][0-9]{9}$|^\+9180[0-9]{8}$') OR
    (kind='EMAIL' AND value ~* '^[^@\s]+@[^@\s]+\.[^@\s]+$')));
CREATE UNIQUE INDEX ux_branch_primary_contact ON provider.branch_contacts(branch_id, kind) WHERE is_primary;
CREATE TRIGGER trg_branch_contacts_touch BEFORE UPDATE ON provider.branch_contacts
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE provider.branch_hours (               -- weekly regular schedule
  id uuid PRIMARY KEY, branch_id uuid NOT NULL REFERENCES provider.branches(id),
  schedule_kind text NOT NULL DEFAULT 'OPENING' CHECK (schedule_kind IN ('OPENING','SERVICE','EMERGENCY')),
  day_of_week smallint NOT NULL CHECK (day_of_week BETWEEN 1 AND 7),   -- ISO, 1=Mon
  opens_at time NOT NULL, closes_at time NOT NULL,                     -- closes_at < opens_at = crosses midnight
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1,
  CONSTRAINT ck_hours_nonzero CHECK (opens_at <> closes_at));
CREATE INDEX ix_hours_branch ON provider.branch_hours(branch_id, schedule_kind, day_of_week);
CREATE TRIGGER trg_branch_hours_touch BEFORE UPDATE ON provider.branch_hours
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE provider.branch_special_hours (       -- holidays/closures/special openings (overrides weekly)
  id uuid PRIMARY KEY, branch_id uuid NOT NULL REFERENCES provider.branches(id),
  date_from date NOT NULL, date_to date NOT NULL CHECK (date_to >= date_from),
  kind text NOT NULL CHECK (kind IN ('CLOSED','SPECIAL_HOURS','EMERGENCY_ONLY')),
  opens_at time, closes_at time, note text CHECK (char_length(note) <= 200),
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1,
  CONSTRAINT ck_special_times CHECK (
    (kind='CLOSED' AND opens_at IS NULL) OR
    (kind<>'CLOSED' AND opens_at IS NOT NULL AND closes_at IS NOT NULL)));
CREATE INDEX ix_special_branch_dates ON provider.branch_special_hours(branch_id, date_from, date_to);
CREATE TRIGGER trg_branch_special_hours_touch BEFORE UPDATE ON provider.branch_special_hours
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE provider.branch_live_status (         -- current; history in live_status_history
  branch_id uuid PRIMARY KEY REFERENCES provider.branches(id),
  status text NOT NULL CHECK (status IN ('AVAILABLE','BUSY','UNAVAILABLE')),
  set_by uuid NOT NULL, set_at timestamptz NOT NULL DEFAULT now(),   -- server timestamp only
  expires_at timestamptz NOT NULL, note text CHECK (char_length(note) <= 140),
  CONSTRAINT ck_live_exp CHECK (expires_at > set_at AND expires_at <= set_at + interval '24 hours'));
CREATE INDEX ix_live_expires ON provider.branch_live_status(expires_at);

CREATE TABLE provider.live_status_history (   -- append-only
  id uuid PRIMARY KEY, branch_id uuid NOT NULL, status text NOT NULL, set_by uuid, set_at timestamptz NOT NULL,
  expires_at timestamptz NOT NULL, cleared_reason text);
CREATE TRIGGER trg_live_status_history_append_only BEFORE UPDATE OR DELETE ON provider.live_status_history
  FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();

-- 03 §3.15: the cross-module contract for branches (ARC-02.3), an allowlist (ARC-02.5, security review ST-040 S-2).
-- Only public branches: the branch PUBLISHED, its business PUBLISHED and not SUSPENDED, neither archived. No private
-- address column, no pincode, legal name, creator or suspension reason; a SERVICE_AREA_ONLY branch has no point and
-- no address here even if a row ever held one (LOC-05). Locality names come from Taxonomy's contract, not a join.
-- The scalar subqueries run only for the columns a query selects: the view is inlined into it.
CREATE VIEW provider.v_public_branches AS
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
  business.updated_at AS business_updated_at
FROM provider.branches branch
JOIN provider.businesses business ON business.id = branch.business_id
WHERE branch.status = 'PUBLISHED' AND branch.archived_at IS NULL
  AND business.publication_status = 'PUBLISHED' AND business.archived_at IS NULL
  AND business.operational_status <> 'SUSPENDED';
