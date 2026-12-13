-- ST-050 slice 3b (design Docs/design/ST-050-business-claims.md §1): claim evidence retention (OD-11, PROV-02.3).
-- A purged row keeps its media id, so an attach of that file is refused while Media deletes it; its encrypted
-- reference is removed. ST-086 adds purged_at and ix_claim_evidence_due to 03 §3.2.
ALTER TABLE provider.claim_evidence ADD COLUMN purged_at timestamptz;
CREATE INDEX ix_claim_evidence_due ON provider.claim_evidence(retention_until)
  WHERE purged_at IS NULL AND retention_until IS NOT NULL;
CREATE INDEX ix_claim_evidence_media ON provider.claim_evidence(media_asset_id) WHERE media_asset_id IS NOT NULL;
