-- BUG-106 (DEC-128): staff may delete one file of a claim, for one reason only, that it shows an Aadhaar number. The row
-- stays, purged as the retention job purges one, and says why, so that staff and the claimant read the true reason.
-- NULL is a file the retention job deleted (OD-11), or one that is still kept.
-- Listed for the 03 §3.2 update in ST-086: claim_evidence.purge_reason.

ALTER TABLE provider.claim_evidence
  ADD COLUMN purge_reason text,
  ADD CONSTRAINT ck_claim_evidence_purge_reason
    CHECK (purge_reason IS NULL OR (purge_reason = 'SHOWS_AADHAAR' AND purged_at IS NOT NULL));
