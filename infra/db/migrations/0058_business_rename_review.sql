-- ST-053 slice b0 (design Docs/design/ST-053-provider-dashboard.md §21 as amended by §22.3; DEC-055; security review
-- ST-053 S-13): a verified business's new name waits for staff review, as a flagged branch's point does (0055).
-- Listed for the 03 §2/§3.2 update in ST-086:
--   businesses.pending_display_name, pending_display_name_kn  the names waiting for review, as a pair: the Kannada
--     name may be NULL (a rename may name an English name alone), the English one is set exactly when a rename
--     waits. API-40.4 has no way to clear a field: a JSON null keeps it, as in ST-050.
--   businesses.name_review_since         when the rename was asked for: the staff list's order and the decision's
--                                        fencing token.
--   businesses.name_review_requested_by  who asked: the staff conflict-of-interest rule's input (01 "Platform staff
--                                        vs business roles", J10); never in a provider or public answer.
-- No check ties a waiting name to VERIFIED (architect §22.1 A1): a later write that unverifies a business (PROV-03.4's
-- re-verification, a staff revoke) should clear the four columns, and the staff list and decision act only on
-- VERIFIED businesses whatever it does.

ALTER TABLE provider.businesses
  ADD COLUMN pending_display_name text
    CONSTRAINT ck_business_pending_name_length CHECK (char_length(pending_display_name) BETWEEN 2 AND 120),
  ADD COLUMN pending_display_name_kn text
    CONSTRAINT ck_business_pending_name_kn_length CHECK (char_length(pending_display_name_kn) <= 120),
  ADD COLUMN name_review_since timestamptz,
  ADD COLUMN name_review_requested_by uuid,
  -- The English name, the time and the requester are set and cleared together; a Kannada name waits only with them.
  ADD CONSTRAINT ck_business_name_review_together
    CHECK (num_nulls(pending_display_name, name_review_since, name_review_requested_by) IN (0, 3)
           AND (pending_display_name_kn IS NULL OR pending_display_name IS NOT NULL));

-- The staff list, oldest request first (§21.3).
CREATE INDEX ix_business_name_review ON provider.businesses (name_review_since, id)
  WHERE name_review_since IS NOT NULL;
