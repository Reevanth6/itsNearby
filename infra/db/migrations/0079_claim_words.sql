-- ST-116 (design Docs/design/ST-116-claim-words.md §3, §5, §6; DEC-099): the words of a claim go when its papers go.
-- Listed for the 03 §3.2 update in ST-086:
--   claims.closed_at         when the claim got its present closed status; NULL while it is open. Set by a trigger, so
--                            no path can forget it, with the now() its claim_status_history row takes; after its words
--                            were deleted, later than that (a closing that began before the job and waited for it), so
--                            the words that come with it are never taken for deleted ones (security review C-9).
--   claims.words_deleted_at  when its words were deleted: note, decision_note, and the notes and reasons of its
--                            replies, appeals and case. Words are due again if the claim closes again after it.
--   claim_responses.note, claim_appeals.reason, verification_case_notes.note may be NULL: deleted.
-- Additive for the previous release (ARC-08.4): it would read a NULL note only a year after a claim closed.

ALTER TABLE provider.claims
  ADD COLUMN closed_at timestamptz,
  ADD COLUMN words_deleted_at timestamptz;

-- The backfill is not an edit: the touch trigger is off while it runs, so versions and updated_at stay as they were.
ALTER TABLE provider.claims DISABLE TRIGGER trg_claims_touch;
UPDATE provider.claims claim
SET closed_at = coalesce((SELECT max(history.occurred_at) FROM provider.claim_status_history history
                          WHERE history.claim_id = claim.id AND history.to_status = claim.status),
                         claim.decided_at, claim.updated_at)
WHERE claim.status IN ('APPROVED','REJECTED','WITHDRAWN','REVOKED','EXPIRED');
ALTER TABLE provider.claims ENABLE TRIGGER trg_claims_touch;

ALTER TABLE provider.claims ADD CONSTRAINT ck_claims_closed_at
  CHECK ((closed_at IS NOT NULL) = (status IN ('APPROVED','REJECTED','WITHDRAWN','REVOKED','EXPIRED')));

CREATE FUNCTION provider.set_claim_closed_at() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  closing_at timestamptz := now();
BEGIN
  IF TG_OP = 'UPDATE' THEN
    IF NEW.status = OLD.status THEN
      RETURN NEW;
    END IF;
    -- A NULL is passed over.
    closing_at := greatest(closing_at, OLD.words_deleted_at + interval '1 microsecond');
  END IF;
  NEW.closed_at := CASE WHEN NEW.status IN ('APPROVED','REJECTED','WITHDRAWN','REVOKED','EXPIRED')
                        THEN closing_at END;
  RETURN NEW;
END $$;
CREATE TRIGGER trg_claims_closed_at BEFORE INSERT OR UPDATE OF status ON provider.claims
  FOR EACH ROW EXECUTE FUNCTION provider.set_claim_closed_at();

-- The daily job's and the gauge's read: closed claims whose words are still there, oldest first within a status.
CREATE INDEX ix_claims_words_due ON provider.claims(status, closed_at)
  WHERE closed_at IS NOT NULL AND (words_deleted_at IS NULL OR words_deleted_at < closed_at);
-- The hourly expiry of claims never sent in, and its gauge.
CREATE INDEX ix_claims_drafts ON provider.claims(created_at) WHERE status = 'DRAFT';

ALTER TABLE provider.claim_responses ALTER COLUMN note DROP NOT NULL;
ALTER TABLE provider.claim_appeals ALTER COLUMN reason DROP NOT NULL;
ALTER TABLE provider.verification_case_notes ALTER COLUMN note DROP NOT NULL;

-- The two append-only tables let one UPDATE through, as 0072 does: the note becomes NULL, nothing else changes, and the
-- row's claim is closed with its words marked deleted. The row must also be more than 360 days old, which nobody with
-- the app's credential can arrange (security review S-3): a note of last week can't be blanked, whatever its claim
-- says.
-- The shortest period is 365 days (ClaimReviewOptions checks it at start-up) and a note is never younger than the
-- closing of its claim; the 5 days are for clocks that differ. A shorter period needs a migration.
CREATE FUNCTION provider.guard_claim_words_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  claim_of_row uuid;
BEGIN
  IF TG_OP = 'UPDATE' THEN
    IF OLD.note IS NOT NULL AND NEW.note IS NULL
       AND to_jsonb(NEW) - 'note' = to_jsonb(OLD) - 'note'
       AND OLD.created_at < now() - interval '360 days' THEN
      -- Nested: only a reply has claim_id, and plpgsql reads every field a statement names.
      IF TG_TABLE_NAME = 'claim_responses' THEN
        claim_of_row := OLD.claim_id;
      ELSE
        SELECT review.claim_id INTO claim_of_row FROM provider.verification_cases review WHERE review.id = OLD.case_id;
      END IF;
      IF EXISTS (SELECT 1 FROM provider.claims claim
                 WHERE claim.id = claim_of_row AND claim.closed_at IS NOT NULL
                   AND claim.words_deleted_at >= claim.closed_at) THEN
        RETURN NEW;
      END IF;
    END IF;
  END IF;
  RAISE EXCEPTION 'append-only table %', TG_TABLE_NAME;
END $$;

DROP TRIGGER trg_claim_responses_append_only ON provider.claim_responses;
CREATE TRIGGER trg_claim_responses_guard BEFORE UPDATE OR DELETE ON provider.claim_responses
  FOR EACH ROW EXECUTE FUNCTION provider.guard_claim_words_mutation();
CREATE TRIGGER trg_claim_responses_no_truncate BEFORE TRUNCATE ON provider.claim_responses
  FOR EACH STATEMENT EXECUTE FUNCTION platform.forbid_mutation();
DROP TRIGGER trg_case_notes_append_only ON provider.verification_case_notes;
CREATE TRIGGER trg_case_notes_guard BEFORE UPDATE OR DELETE ON provider.verification_case_notes
  FOR EACH ROW EXECUTE FUNCTION provider.guard_claim_words_mutation();
CREATE TRIGGER trg_case_notes_no_truncate BEFORE TRUNCATE ON provider.verification_case_notes
  FOR EACH STATEMENT EXECUTE FUNCTION platform.forbid_mutation();
