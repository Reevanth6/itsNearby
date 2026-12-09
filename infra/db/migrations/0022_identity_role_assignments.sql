-- ST-033 (DEC-020 part 5): minimal staff roles. identity.role_assignments is the 03 §3.1 DDL. Admin endpoints check
-- an ACTIVE MODERATOR or PLATFORM_ADMIN row (03 §4.15 M/A). Until invitations (ST-102) and the staff screens
-- (API-90.15, ST-081) exist, staff roles are granted and revoked by an ops SQL step (developer notes, ST-033).
-- Business roles (OWNER, BRANCH_MANAGER, CATALOG_EDITOR) arrive with claims (ST-050).

CREATE TABLE identity.role_assignments (
  id           uuid PRIMARY KEY,
  user_id      uuid NOT NULL REFERENCES identity.users(id),
  role         text NOT NULL CHECK (role IN ('OWNER','BRANCH_MANAGER','CATALOG_EDITOR','MODERATOR','PLATFORM_ADMIN','SUPPORT_AGENT','BILLING_ADMIN')),
  business_id  uuid,          -- required for OWNER/BRANCH_MANAGER/CATALOG_EDITOR (FK to provider.businesses enforced logically; same DB FK allowed)
  branch_id    uuid,          -- null => all branches of business (OWNER) ; required for BRANCH_MANAGER/CATALOG_EDITOR
  permissions  text[] NOT NULL DEFAULT '{}',   -- delegated fine-grained perms, see 4.2
  status       text NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE','REVOKED','SUSPENDED')),
  granted_by   uuid REFERENCES identity.users(id),
  granted_reason text,
  revoked_at   timestamptz, revoked_by uuid, revoke_reason text,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1,
  CONSTRAINT ck_scope CHECK (
    (role IN ('MODERATOR','PLATFORM_ADMIN','SUPPORT_AGENT','BILLING_ADMIN') AND business_id IS NULL AND branch_id IS NULL) OR
    (role = 'OWNER' AND business_id IS NOT NULL AND branch_id IS NULL) OR
    (role IN ('BRANCH_MANAGER','CATALOG_EDITOR') AND business_id IS NOT NULL AND branch_id IS NOT NULL))
);
CREATE UNIQUE INDEX ux_role_scoped_active ON identity.role_assignments
  (user_id, role, coalesce(business_id,'00000000-0000-0000-0000-000000000000'), coalesce(branch_id,'00000000-0000-0000-0000-000000000000'))
  WHERE status='ACTIVE';
CREATE INDEX ix_role_user_role ON identity.role_assignments(user_id, role) WHERE status='ACTIVE';
CREATE INDEX ix_role_business_branch ON identity.role_assignments(business_id, branch_id) WHERE status='ACTIVE';
CREATE TRIGGER trg_role_assignments_touch BEFORE UPDATE ON identity.role_assignments
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();
