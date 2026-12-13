-- ST-050 slice 1 (design Docs/design/ST-050-business-claims.md): claims on a business (03 §3.2 provider.claims,
-- PROV-01..03, SM-02) and their status history. Evidence, verification cases and appeals come with slices 2 and 3.
-- Additions, listed for the 03 §3.2 update in ST-086:
--   claims.relationship and claims.note        API-40.18 asks for both; 03 §3.2 has no column for them.
--   provider.claim_status_history              append-only; the history[] of API-40.21 and the trail of every
--                                              transition until admin.audit_events exists (ST-082).
--   businesses.duplicate_acknowledged_at       when the creator went past the duplicate warning (PROV-01.1), for the
--                                              moderator (security review ST-050 S-6).
-- Claim rows are never deleted: the limit of 3 open claims per user is counted from them (design §2).

ALTER TABLE provider.businesses ADD COLUMN duplicate_acknowledged_at timestamptz;

-- Drafts a user created, for API-40.1 and the draft creator's access (API-40.4).
CREATE INDEX ix_business_created_by ON provider.businesses(created_by) WHERE created_by IS NOT NULL;

-- The duplicate check's phone match (PROV-01.1) starts from the phone.
CREATE INDEX ix_branch_contacts_value ON provider.branch_contacts(value) WHERE is_public;

CREATE TABLE provider.claims (
  id uuid PRIMARY KEY,
  business_id uuid REFERENCES provider.businesses(id),        -- first-party/unclaimed listing
  third_party_place_id uuid,                                   -- platform.third_party_places (an external listing)
  claimant_user_id uuid NOT NULL,
  claim_type text NOT NULL CHECK (claim_type IN ('CLAIM_EXISTING','NEW_BUSINESS_VERIFICATION','RECLAIM_UNMANAGED')),
  relationship text NOT NULL CHECK (relationship IN ('OWNER','AUTHORIZED_REPRESENTATIVE')),
  note text CHECK (char_length(note) <= 1000),
  status text NOT NULL DEFAULT 'DRAFT' CHECK (status IN
    ('DRAFT','SUBMITTED','IN_REVIEW','INFO_REQUESTED','APPROVED','REJECTED','WITHDRAWN','APPEALED','REVOKED',
     'EXPIRED')),
  conflict_group_id uuid,                                      -- set when concurrent claims on same target
  risk_score smallint CHECK (risk_score BETWEEN 0 AND 100),
  decision_reason_code text, decision_note text,
  decided_by uuid, decided_at timestamptz, submitted_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1,
  CONSTRAINT ck_claim_target CHECK (business_id IS NOT NULL OR third_party_place_id IS NOT NULL));
CREATE INDEX ix_claims_business_status ON provider.claims(business_id, status);
CREATE INDEX ix_claims_claimant ON provider.claims(claimant_user_id, status);
CREATE UNIQUE INDEX ux_claim_one_open_per_user
  ON provider.claims(claimant_user_id, coalesce(business_id, third_party_place_id))
  WHERE status IN ('DRAFT','SUBMITTED','IN_REVIEW','INFO_REQUESTED','APPEALED');
CREATE TRIGGER trg_claims_touch BEFORE UPDATE ON provider.claims
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE provider.claim_status_history (   -- append-only
  id uuid PRIMARY KEY,
  claim_id uuid NOT NULL REFERENCES provider.claims(id),
  from_status text CHECK (from_status IN
    ('DRAFT','SUBMITTED','IN_REVIEW','INFO_REQUESTED','APPROVED','REJECTED','WITHDRAWN','APPEALED','REVOKED',
     'EXPIRED')),
  to_status text NOT NULL CHECK (to_status IN
    ('DRAFT','SUBMITTED','IN_REVIEW','INFO_REQUESTED','APPROVED','REJECTED','WITHDRAWN','APPEALED','REVOKED',
     'EXPIRED')),
  actor_user_id uuid,
  reason_code text,
  occurred_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_claim_history_claim ON provider.claim_status_history(claim_id, occurred_at);
CREATE TRIGGER trg_claim_status_history_append_only BEFORE UPDATE OR DELETE ON provider.claim_status_history
  FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();
