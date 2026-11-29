-- ST-010 review: the 01 §1.2 phone lockout ("after 3 locked challenges in 24 h → 1 h block") is measured from
-- when a challenge locked. Additive (ARC-08.4); listed for the 03 §3.1 spec update in ST-086.
ALTER TABLE identity.otp_challenges ADD COLUMN locked_at timestamptz;

-- Older LOCKED rows get their expiry (errs on the long side), and the CHECK makes "every LOCKED row has
-- locked_at" a guarantee, so the block can never silently fail open.
UPDATE identity.otp_challenges SET locked_at = expires_at WHERE status = 'LOCKED' AND locked_at IS NULL;
ALTER TABLE identity.otp_challenges
  ADD CONSTRAINT ck_otp_locked_has_locked_at CHECK (status <> 'LOCKED' OR locked_at IS NOT NULL);
