-- ST-052 AD-03 (design §27–§30, DEC-045): a moderator escalates a STANDARD case to the platform admins
-- (API-90.4a), or links a claim on the claimant's own draft to the listing it duplicates (API-90.4b).
--   escalated_at, escalated_by, escalation_reason  the one escalation a case can have (STANDARD → HIGH_RISK);
--                                                  its note is a staff note (verification_case_notes, S-5).
--   linked_at, linked_by                           who moved the claim; they can't decide it (security S-11).
-- Additions, listed for the 03 §3.2 update in ST-086.

ALTER TABLE provider.verification_cases
  ADD COLUMN escalated_at timestamptz,
  ADD COLUMN escalated_by uuid,
  ADD COLUMN escalation_reason text
    CONSTRAINT ck_vcase_escalation_reason
      CHECK (escalation_reason IN ('SUSPECTED_FRAUD','EVIDENCE_UNCLEAR','POLICY_QUESTION','OTHER')),
  ADD COLUMN linked_at timestamptz,
  ADD COLUMN linked_by uuid,
  ADD CONSTRAINT ck_vcase_escalation_whole
    CHECK ((escalated_at IS NULL) = (escalated_by IS NULL) AND (escalated_at IS NULL) = (escalation_reason IS NULL)),
  ADD CONSTRAINT ck_vcase_link_whole CHECK ((linked_at IS NULL) = (linked_by IS NULL));
