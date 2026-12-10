-- BUG-015, DB-01.1: the send limits count a phone's rows, so a phone has one spelling, as in ck_users_phone_e164.
-- NOT VALID: a row the previous release took with a line break must not stop this migration; the purge deletes it
-- after 24 h. An addition to 03 §3.1, listed for ST-086.
--
-- Not in 0028: each file is one transaction and keeps its locks until the end, and a request uses both tables, so a
-- file that locked both could deadlock with it.
ALTER TABLE identity.otp_challenges
  ADD CONSTRAINT ck_otp_phone_e164 CHECK (phone_e164 ~ '^\+[1-9][0-9]{7,14}$') NOT VALID;
