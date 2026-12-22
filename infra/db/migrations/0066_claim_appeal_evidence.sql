-- ST-093 (DEC-066; design Docs/design/ST-093-appeal-files.md §4.4): the files an appeal sends with its reason, as a
-- reply's are kept in claim_responses.evidence_ids. Ids of the claim's evidence attached since the rejection, sorted;
-- empty for an appeal with no new files and for every appeal made before this. Additive with a constant default: the
-- previous release inserts appeals without it and never reads it (ARC-08.4).
ALTER TABLE provider.claim_appeals
  ADD COLUMN evidence_ids uuid[] NOT NULL DEFAULT '{}';

-- BUG-022, security review ST-093 S-1: the worker's gauge of closed claims whose evidence has no retention date yet
-- reads this every minute, so it scans only unpurged, undated rows (a few per open claim), never the whole table.
CREATE INDEX ix_claim_evidence_undated ON provider.claim_evidence(claim_id)
  WHERE purged_at IS NULL AND retention_until IS NULL;
