-- BUG-065 (05 §4; security review ST-051 S-19): the numbers a branch had before a phone change are kept for the
-- takeover check only, so ContactHistoryRetentionJob blanks them after 90 days (BranchContacts:PreviousPhonesKeptDays).
-- Listed for the 03 §3.2 and 05 §4 updates in ST-086.
--   branch_contact_changes.previous_phones  may now also be emptied once the change is older than 30 days, whoever
--     owns the business. The row stays. 30 days is what the phone rule counts (01 §4.5): the setting may keep the
--     numbers longer, and nothing blanks them sooner but the end of the business (0072).

CREATE OR REPLACE FUNCTION provider.guard_contact_change_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'UPDATE' THEN
    IF cardinality(OLD.previous_phones) > 0 AND cardinality(NEW.previous_phones) = 0
       AND to_jsonb(NEW) - 'previous_phones' = to_jsonb(OLD) - 'previous_phones'
       AND (OLD.occurred_at < now() - interval '30 days'
            OR EXISTS (SELECT 1 FROM provider.branches branch
                       JOIN provider.businesses business ON business.id = branch.business_id
                       WHERE branch.id = OLD.branch_id
                         AND (business.management_status = 'UNMANAGED' OR business.archived_at IS NOT NULL
                              OR branch.archived_at IS NOT NULL))) THEN
      RETURN NEW;
    END IF;
  END IF;
  RAISE EXCEPTION 'append-only table %', TG_TABLE_NAME;
END $$;

-- What the daily job looks for: the few changes that still hold numbers, the oldest first.
CREATE INDEX ix_branch_contact_changes_numbers_kept ON provider.branch_contact_changes (occurred_at)
  WHERE cardinality(previous_phones) > 0;
