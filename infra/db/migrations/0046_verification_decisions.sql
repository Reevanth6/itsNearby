-- ST-052 slice 2 (design Docs/design/ST-052-verification-queue.md §6-§7; architect review A-4; security review
-- ST-052 S-5): what a staff decision records.
--   provider.business_status_history  03 §2, append-only: an approval moves a business's verification and
--                                     management statuses (SM-03).
--   provider.verification_case_notes  staff-only notes on a case, kept apart from the note the claimant sees (S-5).
--   verification_cases.decided_at     when the case was decided.
-- Additions, listed for the 03 §3.2 update in ST-086: verification_case_notes, verification_cases.decided_at.

CREATE TABLE provider.business_status_history (
  id            uuid PRIMARY KEY,
  business_id   uuid NOT NULL,
  dimension     text NOT NULL CHECK (dimension IN ('OPERATIONAL','MANAGEMENT','PUBLICATION','VERIFICATION')),
  from_status   text,
  to_status     text NOT NULL,
  reason_code   text NOT NULL,
  evidence_ref  uuid,
  actor_user_id uuid,
  occurred_at   timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_bsh_business ON provider.business_status_history(business_id, occurred_at DESC);
CREATE TRIGGER trg_business_status_history_append_only BEFORE UPDATE OR DELETE
  ON provider.business_status_history FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();

CREATE TABLE provider.verification_case_notes (
  id             uuid PRIMARY KEY,
  case_id        uuid NOT NULL REFERENCES provider.verification_cases(id),
  author_user_id uuid NOT NULL,
  note           text NOT NULL CHECK (char_length(note) BETWEEN 1 AND 2000),
  created_at     timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_case_notes_case ON provider.verification_case_notes(case_id, created_at);
CREATE TRIGGER trg_case_notes_append_only BEFORE UPDATE OR DELETE
  ON provider.verification_case_notes FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();

ALTER TABLE provider.verification_cases ADD COLUMN decided_at timestamptz;
