-- ST-050 slice 3a (design Docs/design/ST-050-business-claims.md §1): after a decision. Appeals (03 §3.2
-- provider.claim_appeals, PROV-03.2, API-40.23) and the claimant's responses to an information request (API-40.22).
-- Additions, listed for the 03 §3.2 update in ST-086:
--   provider.claim_responses   append-only; API-40.22's note and evidence ids have no table in 03 §3.2.
--   ix_claim_appeals_claim     the "once per rejection" check reads a claim's appeals.

CREATE TABLE provider.claim_appeals (
  id uuid PRIMARY KEY, claim_id uuid NOT NULL REFERENCES provider.claims(id), appellant_user_id uuid NOT NULL,
  reason text NOT NULL CHECK (char_length(reason) BETWEEN 20 AND 2000),
  status text NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN','UPHELD','DENIED','WITHDRAWN')),
  decided_by uuid, decided_at timestamptz, decision_note text,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1);
CREATE UNIQUE INDEX ux_appeal_one_open ON provider.claim_appeals(claim_id) WHERE status = 'OPEN';
CREATE INDEX ix_claim_appeals_claim ON provider.claim_appeals(claim_id, created_at);

CREATE TABLE provider.claim_responses (   -- append-only
  id uuid PRIMARY KEY,
  claim_id uuid NOT NULL REFERENCES provider.claims(id),
  responder_user_id uuid NOT NULL,
  note text NOT NULL CHECK (char_length(note) BETWEEN 1 AND 1000),
  evidence_ids uuid[] NOT NULL DEFAULT '{}',
  created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_claim_responses_claim ON provider.claim_responses(claim_id, created_at);
CREATE TRIGGER trg_claim_responses_append_only BEFORE UPDATE OR DELETE ON provider.claim_responses
  FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();

-- The expiry job finds waiting claims by status, then dates each request by its history row (SM-02, 14 days):
-- updated_at can't date it, as the DB-00.14 trigger moves it on every change.
CREATE INDEX ix_claims_info_requested ON provider.claims(id) WHERE status = 'INFO_REQUESTED';
