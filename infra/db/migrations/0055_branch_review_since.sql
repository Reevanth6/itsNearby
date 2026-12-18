-- ST-051 slice 5 (design Docs/design/ST-051-branch-creation.md §26.2 as amended by §27 F2, F12 and §31; security
-- review ST-051 S-13, S-18): the staff checks of flagged branches. Listed for the 03 §2 update in ST-086.
--   location_review_since, contact_review_since: when each flag went up, so the staff lists keep their order while
--     the owner edits the branch (updated_at moves on every write). Set with the reason, cleared with it.
--   pending_locality_id, pending_pincode: a waiting point's locality and pincode wait with it, so the public row keeps
--     the old ones until staff clear the flag (S-13). No foreign key: Provider reads localities only through
--     taxonomy.v_public_localities (ARC-02.3), as branches.locality_id does (0032). The pincode check is 0032's.
-- Columns first, then one backfill, then the checks (validated at once: this file runs in one transaction, which the
-- ALTER TABLE already holds ACCESS EXCLUSIVE in, F12).
ALTER TABLE provider.branches
  ADD COLUMN location_review_since timestamptz,
  ADD COLUMN contact_review_since timestamptz,
  ADD COLUMN pending_locality_id uuid,
  ADD COLUMN pending_pincode text CONSTRAINT ck_branches_pending_pincode CHECK (pending_pincode ~ '^5[0-9]{5}$');

-- One UPDATE, so a branch with both flags moves its version once (the touch trigger); harmless before launch, when
-- only test databases hold flagged rows. updated_at in SET reads the row before the update. A waiting point's
-- locality and pincode were written to the public columns until now, so they are copied to the pending ones.
UPDATE provider.branches
SET location_review_since = CASE WHEN location_review_reason IS NOT NULL THEN updated_at END,
    contact_review_since = CASE WHEN contact_review_reason IS NOT NULL THEN updated_at END,
    pending_locality_id = CASE WHEN pending_public_point IS NOT NULL THEN locality_id END,
    pending_pincode = CASE WHEN pending_public_point IS NOT NULL THEN pincode END
WHERE location_review_reason IS NOT NULL OR contact_review_reason IS NOT NULL;

ALTER TABLE provider.branches
  ADD CONSTRAINT ck_branches_location_review_since
    CHECK ((location_review_reason IS NULL) = (location_review_since IS NULL)),
  ADD CONSTRAINT ck_branches_contact_review_since
    CHECK ((contact_review_reason IS NULL) = (contact_review_since IS NULL)),
  -- The waiting point, its locality, pincode and source are set and cleared together (F2, S-13); with
  -- ck_branches_pending_has_reason, none of them is set without a reason.
  ADD CONSTRAINT ck_branches_pending_together
    CHECK (num_nulls(pending_public_point, pending_locality_id, pending_pincode, pending_location_source) IN (0, 4)),
  -- S-18: a service-area-only branch shows no point, so nothing of one waits and no location rule flags it.
  ADD CONSTRAINT ck_branches_service_area_no_pending
    CHECK (location_type <> 'SERVICE_AREA_ONLY'
           OR (pending_public_point IS NULL AND pending_public_address_text IS NULL AND pending_locality_id IS NULL
               AND pending_pincode IS NULL AND pending_location_source IS NULL
               AND pending_location_accuracy_m IS NULL AND location_review_reason IS NULL));

-- 0032's check let only a DRAFT shop have no point. A staff REJECT of a draft's flagged point now leaves one without
-- (§26.4), and its owner may archive it (SM-04 "any → ARCHIVED"), so an archived shop may have none too; a public
-- status still needs one.
ALTER TABLE provider.branches
  DROP CONSTRAINT ck_point_by_type,
  ADD CONSTRAINT ck_point_by_type CHECK (
     (location_type = 'SERVICE_AREA_ONLY' AND public_point IS NULL AND public_address_text IS NULL) OR
     (location_type IN ('STOREFRONT','HYBRID') AND (status IN ('DRAFT', 'ARCHIVED') OR public_point IS NOT NULL)));

-- The staff lists, oldest flag first (§26.3); they replace 0051's and 0052's (updated_at, id) indexes, which nothing
-- else reads.
CREATE INDEX ix_branches_location_review_since ON provider.branches (location_review_since, id)
  WHERE location_review_reason IS NOT NULL;
CREATE INDEX ix_branches_contact_review_since ON provider.branches (contact_review_since, id)
  WHERE contact_review_reason IS NOT NULL;
DROP INDEX provider.ix_branches_location_review;
DROP INDEX provider.ix_branches_contact_review;
