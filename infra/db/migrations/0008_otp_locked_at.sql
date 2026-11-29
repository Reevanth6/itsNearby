-- ST-010 review: the 01 §1.2 phone lockout ("after 3 locked challenges in 24 h → 1 h block") is measured from
-- when a challenge locked. Additive (ARC-08.4); noted for the 03 §3.1 spec update (ST-086).
ALTER TABLE identity.otp_challenges ADD COLUMN locked_at timestamptz;
