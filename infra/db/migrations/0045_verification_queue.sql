-- ST-052 slice 1 (design Docs/design/ST-052-verification-queue.md §3, §5; security review ST-052 S-1, S-3): the
-- staff queue's assignment time, and the one-use views of claim evidence.
--
-- A staff member opens a file in two calls: an audited POST makes a view, bound to the staff member's session and
-- valid 60 s, and a GET streams the file once for it. The same rows count views per staff member for the hourly
-- limit; rows older than a day are deleted by the next view of the same staff member.
-- Additions, listed for the 03 §3.2 update in ST-086: verification_cases.assigned_at, provider.evidence_views.

ALTER TABLE provider.verification_cases ADD COLUMN assigned_at timestamptz;

CREATE TABLE provider.evidence_views (
  id            uuid PRIMARY KEY,
  evidence_id   uuid NOT NULL REFERENCES provider.claim_evidence(id),
  staff_user_id uuid NOT NULL,
  session_id    uuid NOT NULL,
  created_at    timestamptz NOT NULL,
  expires_at    timestamptz NOT NULL,
  used_at       timestamptz,
  CONSTRAINT ck_evidence_view_expiry CHECK (expires_at > created_at));
CREATE INDEX ix_evidence_views_staff ON provider.evidence_views(staff_user_id, created_at);

-- The queue, oldest due date first, for any status filter (design §3). A partial index on the open statuses
-- would not serve the status filter, which comes as a parameter (architect review of slice 1).
CREATE INDEX ix_vcase_status_due ON provider.verification_cases(status, sla_due_at, id);

-- Every case gets a due date at submit (ST-050 slice 2b); the queue's cursor needs one (architect review A-7).
UPDATE provider.verification_cases SET sla_due_at = created_at WHERE sla_due_at IS NULL;
ALTER TABLE provider.verification_cases ALTER COLUMN sla_due_at SET NOT NULL;
