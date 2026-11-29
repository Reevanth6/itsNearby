-- 03 §3.1 identity.step_up_grants, for ST-012 step-up OTP (API-10.6, 01 §1.3, V2-OWN-01.3).
-- DDL from the spec plus token_hash: the client presents an opaque token (X-Step-Up-Token), stored only as its
-- SHA-256, so a grant can't be used by guessing its id. Listed for the 03 §3.1 update in ST-086.
CREATE TABLE identity.step_up_grants (
  id uuid PRIMARY KEY,
  session_id uuid NOT NULL REFERENCES identity.sessions(id),
  purpose text NOT NULL,
  otp_challenge_id uuid REFERENCES identity.otp_challenges(id),
  expires_at timestamptz NOT NULL,
  used_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  token_hash bytea NOT NULL
);
CREATE UNIQUE INDEX ux_step_up_token ON identity.step_up_grants(token_hash);
CREATE INDEX ix_step_up_session ON identity.step_up_grants(session_id);
