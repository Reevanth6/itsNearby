-- Security scan 2026-12-26, SR-01 (DEC-096): a phone's sign-in codes are counted apart for a device that has signed
-- in for it before. Asking for a code looks up the devices of the phone's account among all its session rows, the
-- revoked ones too (a person who signed out is still known on that device until the rows are purged, 30 days after
-- a session's end: Identity:Retention:SessionDaysAfterExpiry). ix_sessions_user_active covers only live sessions, so
-- this read would otherwise scan the table on every code request.
-- A plain CREATE INDEX, which holds off writes to the table while it builds: short here, since no environment
-- holds real sessions before launch. An environment that already has many builds it in a quiet hour, or by hand
-- with CREATE INDEX CONCURRENTLY under the same name before this file runs (it is then skipped as existing: the
-- statement below is IF NOT EXISTS).
CREATE INDEX IF NOT EXISTS ix_sessions_user_device ON identity.sessions (user_id, device_id)
  WHERE device_id IS NOT NULL;
