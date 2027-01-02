-- BUG-108 (DEC-128): the record that a staff member opened a claim's file is kept as long as the file, no longer a
-- day as 0045 says: an owner can't take back a file that staff opened, and staff delete only a file they opened. Both
-- rules, and the delete that follows a claim's file (0047), look the rows up by the file.
-- The claim evidence retention job now deletes the rows (ClaimEvidenceRetentionJob).
-- A plain CREATE INDEX: the table is small, and no environment holds real claims before launch.
-- The job's own read has no index, on purpose: it reads the whole table once a day, in the worker. That is at most 60
-- rows an hour for each staff member, so it stays cheap to some lakh rows. Past that, index (created_at, id), and
-- build any index here with CONCURRENTLY, by hand first as 0078 says.
CREATE INDEX ix_evidence_views_evidence ON provider.evidence_views(evidence_id);
