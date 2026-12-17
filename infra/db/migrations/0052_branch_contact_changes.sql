-- ST-051 slice 3 (design Docs/design/ST-051-branch-creation.md §15; DEC-050): 01 §4.5's phone rule. A VERIFIED
-- branch's phone change takes effect at once and is audited; the 4th in 30 days flags the branch for staff. Listed
-- for the 03 §2 update in ST-086. Service areas and contacts themselves use migration 0032's tables as they are.

-- Slice 5's staff list shows this beside location_review_reason. The phones stay public meanwhile: the rule asks for
-- a check, not a hold (01 §4.5 "effective immediately").
ALTER TABLE provider.branches
  ADD COLUMN contact_review_reason text CONSTRAINT ck_branches_contact_review_reason
    CHECK (contact_review_reason IN ('PHONE_CHANGE_LIMIT'));

CREATE INDEX ix_branches_contact_review ON provider.branches (updated_at, id)
  WHERE contact_review_reason IS NOT NULL;

-- Append-only: the limit counts the last 30 days' rows, so nothing deletes them (as branch_location_changes).
-- previous_phones are the branch's public numbers before the change, for the staff who check it; account deletion
-- keeps actor_user_id, since it anonymises the user row and keeps its id (DB-01.4).
CREATE TABLE provider.branch_contact_changes (
  id uuid PRIMARY KEY,
  branch_id uuid NOT NULL REFERENCES provider.branches (id),
  previous_phones text[] NOT NULL CHECK (cardinality(previous_phones) >= 1),
  actor_user_id uuid,
  occurred_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_branch_contact_changes_branch ON provider.branch_contact_changes (branch_id, occurred_at DESC);
CREATE TRIGGER trg_branch_contact_changes_append_only BEFORE UPDATE OR DELETE ON provider.branch_contact_changes
  FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();
