-- BUG-014 and BUG-015: two sign-in limits that could be passed. Additions to 03 §3.1, listed for ST-086.

-- ID-X1, 90 days absolute: when the session's family signed in. The limit was counted from the family's oldest row,
-- but the hourly purge (ARC-04.8) deletes a row 30 days after its expiry, so the limit moved on with the purge and a
-- session in regular use never ended. Nullable for one release (ARC-08.4): the previous release writes rows without
-- it, and the API counts those from their created_at.
ALTER TABLE identity.sessions ADD COLUMN family_started_at timestamptz;

-- DB-01.1: the send limits count a phone's rows, so a phone has one spelling, as in ck_users_phone_e164. NOT VALID: a
-- row the previous release took with a line break must not stop this migration; the purge deletes it after 24 h.
ALTER TABLE identity.otp_challenges
  ADD CONSTRAINT ck_otp_phone_e164 CHECK (phone_e164 ~ '^\+[1-9][0-9]{7,14}$') NOT VALID;
