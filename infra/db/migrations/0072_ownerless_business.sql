-- BUG-032 (design Docs/design/BUG-032-ownerless-business.md; DEC-089): what the last owner's account deletion writes.
-- Listed for the 03 §3.2 update in ST-086:
--   live_status_history.cleared_reason     UNMANAGED: the business lost its last owner (SM-11).
--   branch_contact_changes.previous_phones  may be emptied, once, for a business nobody owns any more or an archived
--     one (AC-ID-05.a). The row stays: the 30-day limit counts rows. Every other UPDATE and every DELETE is refused.

ALTER TABLE provider.live_status_history
  DROP CONSTRAINT ck_live_history_cleared_reason,
  ADD CONSTRAINT ck_live_history_cleared_reason CHECK (cleared_reason IN ('REPLACED', 'PROVIDER', 'UNMANAGED'));

-- An emptied list has no element; BranchContactService writes a row only when there was a number before.
ALTER TABLE provider.branch_contact_changes DROP CONSTRAINT branch_contact_changes_previous_phones_check;

CREATE FUNCTION provider.guard_contact_change_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'UPDATE' THEN
    IF cardinality(OLD.previous_phones) > 0 AND cardinality(NEW.previous_phones) = 0
       AND to_jsonb(NEW) - 'previous_phones' = to_jsonb(OLD) - 'previous_phones'
       AND EXISTS (SELECT 1 FROM provider.branches branch
                   JOIN provider.businesses business ON business.id = branch.business_id
                   WHERE branch.id = OLD.branch_id
                     AND (business.management_status = 'UNMANAGED' OR business.archived_at IS NOT NULL
                          OR branch.archived_at IS NOT NULL)) THEN
      RETURN NEW;
    END IF;
  END IF;
  RAISE EXCEPTION 'append-only table %', TG_TABLE_NAME;
END $$;

DROP TRIGGER trg_branch_contact_changes_append_only ON provider.branch_contact_changes;
CREATE TRIGGER trg_branch_contact_changes_guard BEFORE UPDATE OR DELETE ON provider.branch_contact_changes
  FOR EACH ROW EXECUTE FUNCTION provider.guard_contact_change_mutation();
