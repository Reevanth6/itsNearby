-- ST-052 follow-up (architect review of the ST-091 follow-up's merge, 2026-12-15): an evidence view is a
-- one-use token that lives a day, so it goes with its evidence. Without this, a later hard delete of evidence
-- (account erasure, DB-01.4) would fail on the foreign key. Evidence is only marked purged today.

ALTER TABLE provider.evidence_views
  DROP CONSTRAINT evidence_views_evidence_id_fkey,
  ADD CONSTRAINT fk_evidence_views_evidence
    FOREIGN KEY (evidence_id) REFERENCES provider.claim_evidence(id) ON DELETE CASCADE;
