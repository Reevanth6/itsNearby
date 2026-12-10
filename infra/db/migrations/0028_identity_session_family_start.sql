-- BUG-014, ID-X1 (90 days absolute): when the session's family signed in. The limit was counted from the family's
-- oldest row, but the hourly purge (ARC-04.8) deletes a row 30 days after its expiry, so the limit moved on with the
-- purge and a session in regular use never ended. Nullable for one release (ARC-08.4): the previous release writes rows
-- without it, and the API counts those from their created_at. An addition to 03 §3.1, listed for ST-086.
ALTER TABLE identity.sessions ADD COLUMN family_started_at timestamptz;
