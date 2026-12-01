-- ST-015 (DEC-008): carrying out deletion and export requests (ID-05.1, ID-05.3, DB-01.4, AC-ID-05.a), and the
-- ARC-04.6 job runner. Changes to the 03 §3 DDL, listed for the spec update in ST-086:
--   ck_users_phone_e164     replaces the unnamed phone CHECK. DB-01.4 replaces an anonymised user's phone with an
--                           `anon:` marker (SHA-256 of the user id), which the +E.164-only CHECK refuses. Only
--                           ANONYMISED rows may hold it.
--   identity.data_exports   the export file the owner downloads in the app for 7 days (DEC-008). A few KB of JSON
--                           today, so it lives here, not in object storage; revisit when exports carry media.
--   ix_sessions_user        anonymisation and the export read every session of a user, revoked ones included
--                           (ix_sessions_user_active only covers live ones).
--   ix_deletion_requests_user  the export lists every request of a user (ux_deletion_open only covers open ones).
--   ix_jobs_lease_expiry    the job runner polls for expired leases every second (ARC-04.6).

ALTER TABLE identity.users DROP CONSTRAINT users_phone_e164_check;
ALTER TABLE identity.users ADD CONSTRAINT ck_users_phone_e164 CHECK (
  phone_e164 ~ '^\+[1-9][0-9]{7,14}$'
  OR (status = 'ANONYMISED' AND phone_e164 ~ '^anon:[0-9a-f]{64}$'));

CREATE TABLE identity.data_exports (
  request_id uuid PRIMARY KEY REFERENCES identity.deletion_requests(id),
  user_id    uuid NOT NULL REFERENCES identity.users(id),
  content    jsonb NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  expires_at timestamptz NOT NULL);
CREATE INDEX ix_data_exports_user ON identity.data_exports(user_id);

CREATE INDEX ix_sessions_user ON identity.sessions(user_id);
CREATE INDEX ix_deletion_requests_user ON identity.deletion_requests(user_id, created_at);
CREATE INDEX ix_jobs_lease_expiry ON platform.jobs(locked_until) WHERE status = 'RUNNING';
