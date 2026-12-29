-- ST-119 slice 7 (design Docs/design/ST-119-before-launch.md §4; PROV-02.1, INV-04): what a claimant would like an
-- existing listing to say, kept with their claim until it is decided. Listed for the 03 §3.2 update in ST-086.
-- Read by the claimant alone: no public view, search source or staff query reads it, and approving the claim copies
-- nothing out of it. The daily claim retention deletes it (ClaimRetention.ListingDraftKeepUntilSql).
CREATE TABLE provider.claim_listing_drafts (
  claim_id uuid PRIMARY KEY REFERENCES provider.claims(id),
  -- The same limits as provider.businesses (0032), whose fields these become.
  display_name text NOT NULL CONSTRAINT ck_claim_listing_drafts_display_name
    CHECK (char_length(display_name) BETWEEN 2 AND 120),
  description text CONSTRAINT ck_claim_listing_drafts_description CHECK (char_length(description) <= 2000),
  website_url text CONSTRAINT ck_claim_listing_drafts_website_url CHECK (website_url ~* '^https://'),
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(),
  version integer NOT NULL DEFAULT 1);
CREATE TRIGGER trg_claim_listing_drafts_touch BEFORE UPDATE ON provider.claim_listing_drafts
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();
