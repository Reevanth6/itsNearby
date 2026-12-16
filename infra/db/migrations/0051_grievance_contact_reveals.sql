-- ST-080 slice 2 (API-90.21, OPS-01.7; design Docs/design/ST-080-legal-and-grievances.md §10): the staff grievance
-- queue.
--   grievance_contact_reveals  each time a staff member unmasked a grievance's contact. Counted an hour back for
--                              the per-staff limit (as evidence views are); the reveal itself is audited as
--                              GRIEVANCE_CONTACT_REVEALED. Rows older than a day are deleted by the reveal path.
-- Additions, listed for 03 §3 in ST-086.

CREATE TABLE support.grievance_contact_reveals (
  id            uuid PRIMARY KEY,
  grievance_id  uuid NOT NULL REFERENCES support.grievances (id),
  staff_user_id uuid NOT NULL,
  revealed_at   timestamptz NOT NULL
);
CREATE INDEX ix_grievance_reveals_staff ON support.grievance_contact_reveals (staff_user_id, revealed_at);

-- "Assigned to me" in the staff queue.
CREATE INDEX ix_grievance_assignee ON support.grievances (assigned_to) WHERE assigned_to IS NOT NULL;

-- The decision note is encrypted when the ticket is decided, possibly under a newer key than the one the complaint was
-- stored with, so it carries its own key version.
ALTER TABLE support.grievances ADD COLUMN outcome_note_key_version smallint;
ALTER TABLE support.grievances ADD CONSTRAINT ck_grievance_note_key_version
  CHECK ((outcome_note_key_version IS NULL) = (outcome_note_enc IS NULL));
