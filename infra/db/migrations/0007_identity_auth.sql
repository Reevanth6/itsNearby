-- 03 §3.1 Identity & Access, the part ST-010 needs: users, OTP challenges, sessions (ID-02, DB-01.1/01.2).
-- DDL copied from the spec. Additions, each needed by a stated rule and noted for the spec update (ST-086):
--   otp_challenges.last_sent_at  "min 30 s between sends" (DB-01.1) needs the time of the latest send.
--   ix_otp_ip_created, ix_otp_device_created  per-IP and per-device challenge limits (DB-01.1).
--   ix_sessions_family  reuse detection revokes the whole refresh family (DB-01.2).
-- Roles, consents, step-up grants, invitations and deletion requests come with ST-011/ST-012/ST-102.

CREATE TABLE identity.users (
  id              uuid PRIMARY KEY,
  phone_e164      text NOT NULL CHECK (phone_e164 ~ '^\+[1-9][0-9]{7,14}$'),
  phone_verified_at timestamptz,
  display_name    text CHECK (char_length(display_name) BETWEEN 1 AND 60),
  preferred_locale text NOT NULL DEFAULT 'en' CHECK (preferred_locale IN ('en','kn')),
  status          text NOT NULL DEFAULT 'ACTIVE'
                  CHECK (status IN ('ACTIVE','LOCKED','SUSPENDED','DELETION_PENDING','CLOSED','ANONYMISED')),
  is_platform_staff boolean NOT NULL DEFAULT false,
  last_login_at   timestamptz,
  closed_at       timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_users_phone_active ON identity.users(phone_e164) WHERE status <> 'ANONYMISED';
CREATE TRIGGER trg_users_touch BEFORE UPDATE ON identity.users FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE identity.otp_challenges (
  id               uuid PRIMARY KEY,
  phone_e164       text NOT NULL,
  purpose          text NOT NULL CHECK (purpose IN ('LOGIN','STEP_UP','PHONE_CHANGE','BRANCH_PHONE_VERIFY')),
  code_hash        bytea NOT NULL,
  channel          text NOT NULL CHECK (channel IN ('SMS','WHATSAPP')),
  status           text NOT NULL DEFAULT 'PENDING'
                   CHECK (status IN ('PENDING','VERIFIED','EXPIRED','LOCKED','CANCELLED','SEND_FAILED')),
  attempts         smallint NOT NULL DEFAULT 0,
  max_attempts     smallint NOT NULL DEFAULT 5,
  resend_count     smallint NOT NULL DEFAULT 0,
  expires_at       timestamptz NOT NULL,
  verified_at      timestamptz,
  ip_hash          bytea, device_id text,
  provider_message_id text,
  created_at       timestamptz NOT NULL DEFAULT now(),
  last_sent_at     timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_otp_phone_created ON identity.otp_challenges(phone_e164, created_at DESC);
CREATE INDEX ix_otp_pending_exp   ON identity.otp_challenges(expires_at) WHERE status='PENDING';
CREATE INDEX ix_otp_ip_created     ON identity.otp_challenges(ip_hash, created_at DESC) WHERE ip_hash IS NOT NULL;
CREATE INDEX ix_otp_device_created ON identity.otp_challenges(device_id, created_at DESC) WHERE device_id IS NOT NULL;

CREATE TABLE identity.sessions (
  id              uuid PRIMARY KEY,
  user_id         uuid NOT NULL REFERENCES identity.users(id),
  access_token_hash  bytea NOT NULL,
  refresh_token_hash bytea NOT NULL,
  refresh_family_id  uuid NOT NULL,
  client_type     text NOT NULL CHECK (client_type IN ('WEB','ANDROID','IOS')),
  device_id       text,
  ip_hash         bytea, user_agent text,
  access_expires_at  timestamptz NOT NULL,
  refresh_expires_at timestamptz NOT NULL,
  revoked_at      timestamptz, revoke_reason text,
  last_seen_at    timestamptz,
  created_at      timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX ux_sessions_access  ON identity.sessions(access_token_hash);
CREATE UNIQUE INDEX ux_sessions_refresh ON identity.sessions(refresh_token_hash);
CREATE INDEX ix_sessions_user_active ON identity.sessions(user_id) WHERE revoked_at IS NULL;
CREATE INDEX ix_sessions_family      ON identity.sessions(refresh_family_id);
