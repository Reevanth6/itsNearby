-- 03 §3.1 identity.consents and identity.deletion_requests, for ST-011 (API-10.9, API-10.10; ID-02.0, ID-05).
-- DDL from the spec. Additions, listed for the 03 §3.1 update in ST-086:
--   trg_consents_append_only  the spec marks consents append-only (DB-00.14).
--   ux_deletion_open          one open request per user and kind, so a repeated request returns the open one.

CREATE TABLE identity.consents (
  id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES identity.users(id),
  consent_type text NOT NULL CHECK (consent_type IN ('TERMS','PRIVACY','AGE_18_PLUS','MARKETING','ALERTS_PUSH','ALERTS_SMS','ALERTS_WHATSAPP','PROVIDER_WHATSAPP','PROVIDER_SMS','AI_PROCESSING')),
  granted boolean NOT NULL, policy_version text NOT NULL, source text NOT NULL CHECK (source IN ('WEB','ANDROID','IOS','ADMIN')),
  created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_consents_user_type ON identity.consents(user_id, consent_type, created_at DESC);
CREATE TRIGGER trg_consents_append_only BEFORE UPDATE OR DELETE ON identity.consents
  FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();

CREATE TABLE identity.deletion_requests (
  id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES identity.users(id),
  kind text NOT NULL CHECK (kind IN ('ACCOUNT_DELETION','DATA_EXPORT')),
  status text NOT NULL DEFAULT 'REQUESTED' CHECK (status IN ('REQUESTED','BLOCKED','PROCESSING','COMPLETED','CANCELLED')),
  blocked_reason text, scheduled_for timestamptz, completed_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1);
CREATE UNIQUE INDEX ux_deletion_open ON identity.deletion_requests(user_id, kind)
  WHERE status IN ('REQUESTED','BLOCKED','PROCESSING');
CREATE TRIGGER trg_deletion_requests_touch BEFORE UPDATE ON identity.deletion_requests
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();
