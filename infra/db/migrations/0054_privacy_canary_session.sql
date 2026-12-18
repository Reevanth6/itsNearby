-- ST-082 slice 3 (design Docs/design/ST-082-observability.md §11, §13): the privacy canary's signed-in session. The
-- canary reads the signed-in profile as a seeded account; refresh tokens rotate (DEC-009), so the newest one is kept
-- here, encrypted (DB-00.9), not in configuration. One row per environment. seed_sha256 is the SHA-256 of the
-- configured first token: a new seed in configuration starts the chain again. A NULL token means the chain broke (a
-- refused refresh) and the canary waits for a new seed. Written only by the worker's canary job.
-- Additions, listed for 03 §3 in ST-086.

CREATE TABLE platform.privacy_canary_session (
  id                 smallint PRIMARY KEY CHECK (id = 1),
  seed_sha256        bytea NOT NULL CHECK (octet_length(seed_sha256) = 32),
  refresh_token_enc  bytea,
  key_version        smallint,
  created_at         timestamptz NOT NULL DEFAULT now(),
  updated_at         timestamptz NOT NULL DEFAULT now(),
  version            integer NOT NULL DEFAULT 1,
  CONSTRAINT ck_privacy_canary_session_key CHECK ((refresh_token_enc IS NULL) = (key_version IS NULL))
);
CREATE TRIGGER trg_privacy_canary_session_touch BEFORE UPDATE ON platform.privacy_canary_session
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();
