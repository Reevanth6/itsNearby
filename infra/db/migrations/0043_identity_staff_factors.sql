-- ST-091 (01 §1.3–1.4, UX-AD-01, DEC-040): the staff second factor. A MODERATOR or PLATFORM_ADMIN enrols a TOTP
-- authenticator with a one-time enrolment code given out of band (security review ST-091 S-1), then verifies a code
-- on each session; staff endpoints need that verification within 12 hours and use within 30 minutes.
--
-- The TOTP secret is encrypted by the application (AES-GCM, key_version, bound to its row and column, DB-00.9).
-- Enrolment codes are kept only as an HMAC with the server pepper.

CREATE TABLE identity.staff_factors (
  id                uuid PRIMARY KEY,
  user_id           uuid NOT NULL REFERENCES identity.users(id),
  kind              text NOT NULL CHECK (kind IN ('TOTP')),
  status            text NOT NULL CHECK (status IN ('PENDING', 'ACTIVE', 'REVOKED')),
  secret_ciphertext bytea NOT NULL,
  key_version       smallint NOT NULL,
  last_used_step    bigint,
  failed_attempts   int NOT NULL DEFAULT 0 CHECK (failed_attempts >= 0),
  -- Locks since locks_counted_from: the third within 24 hours keeps the factor locked until a reset (S-2).
  lock_count        int NOT NULL DEFAULT 0 CHECK (lock_count >= 0),
  locks_counted_from timestamptz,
  locked_until      timestamptz,
  created_at        timestamptz NOT NULL DEFAULT now(),
  confirmed_at      timestamptz,
  revoked_at        timestamptz,
  CONSTRAINT ck_staff_factors_confirmed CHECK (status <> 'ACTIVE' OR confirmed_at IS NOT NULL),
  CONSTRAINT ck_staff_factors_revoked CHECK ((status = 'REVOKED') = (revoked_at IS NOT NULL))
);
-- One live factor per staff member: a second enrolment waits for the first to be revoked.
CREATE UNIQUE INDEX ux_staff_factors_live ON identity.staff_factors (user_id) WHERE status IN ('PENDING', 'ACTIVE');

CREATE TABLE identity.staff_enrolment_codes (
  id         uuid PRIMARY KEY,
  user_id    uuid NOT NULL REFERENCES identity.users(id),
  code_hash  bytea NOT NULL,
  expires_at timestamptz NOT NULL,
  used_at    timestamptz,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX ux_staff_enrolment_codes_hash ON identity.staff_enrolment_codes (code_hash);
CREATE INDEX ix_staff_enrolment_codes_user ON identity.staff_enrolment_codes (user_id) WHERE used_at IS NULL;

-- Set by a TOTP verify on this session only, and carried to the rotated row by a refresh. NULL on a new sign-in.
ALTER TABLE identity.sessions
  ADD COLUMN staff_verified_at timestamptz,
  ADD COLUMN staff_seen_at     timestamptz;
