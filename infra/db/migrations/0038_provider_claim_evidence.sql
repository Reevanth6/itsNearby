-- ST-050 slice 2b (design Docs/design/ST-050-business-claims.md §6): the evidence of a claim and its verification
-- case (03 §3.2 provider.claim_evidence, provider.verification_cases; PROV-02, PROV-03.3, PROV-03.5).
-- Additions, listed for the 03 §3.2 update in ST-086:
--   ux_claim_evidence_media     a file is attached to a claim at most once.
--   ck_claim_evidence_reference a ciphertext always has its key version (DB-00.9).

CREATE TABLE provider.claim_evidence (
  id uuid PRIMARY KEY, claim_id uuid NOT NULL REFERENCES provider.claims(id),
  evidence_type text NOT NULL CHECK (evidence_type IN
    ('GST_CERTIFICATE','SHOP_ESTABLISHMENT_LICENSE','UTILITY_BILL','TRADE_LICENSE','STOREFRONT_PHOTO',
     'BUSINESS_PHONE_OTP','UDYAM_REGISTRATION','OTHER')),
  media_asset_id uuid,                 -- media.media_assets, under the evidence/ prefix
  reference_ciphertext bytea,          -- e.g. GSTIN, AES-GCM; associated data: evidence id and column
  key_version smallint,
  status text NOT NULL DEFAULT 'SUBMITTED' CHECK (status IN ('SUBMITTED','ACCEPTED','INSUFFICIENT','REJECTED')),
  reviewed_by uuid, reviewed_at timestamptz, retention_until timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT ck_claim_evidence_reference CHECK ((reference_ciphertext IS NULL) = (key_version IS NULL)));
CREATE INDEX ix_claim_evidence_claim ON provider.claim_evidence(claim_id);
CREATE UNIQUE INDEX ux_claim_evidence_media ON provider.claim_evidence(claim_id, media_asset_id)
  WHERE media_asset_id IS NOT NULL;

CREATE TABLE provider.verification_cases (
  id uuid PRIMARY KEY, claim_id uuid NOT NULL UNIQUE REFERENCES provider.claims(id),
  queue text NOT NULL DEFAULT 'STANDARD' CHECK (queue IN ('STANDARD','CONFLICT','HIGH_RISK','APPEAL','REVERIFICATION')),
  assigned_to uuid, sla_due_at timestamptz, priority smallint NOT NULL DEFAULT 3,
  status text NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN','ASSIGNED','WAITING_ON_CLAIMANT','DECIDED','CLOSED')),
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1);
CREATE INDEX ix_vcase_queue ON provider.verification_cases(queue, status, sla_due_at);

-- Claims in one conflict group (PROV-03.3), for the moderator and for the next claim that joins it.
CREATE INDEX ix_claims_conflict_group ON provider.claims(conflict_group_id) WHERE conflict_group_id IS NOT NULL;
