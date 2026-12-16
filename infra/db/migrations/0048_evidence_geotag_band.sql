-- ST-052 slice 4 (design §19-§22; security review ST-052 Q3, S-6..S-10): the storefront photo's geotag as a band.
-- The photo's GPS point is measured in the worker's memory against the named business's storefront points and is
-- never stored; the stored file has no metadata. A band says what the photo records, which its uploader can edit.

ALTER TABLE media.media_assets
  ADD COLUMN subject_business_id uuid,   -- the business the uploader named (API-60.1 businessId); not an owner
  ADD COLUMN geotag_band text CHECK (geotag_band IN
    ('WITHIN_100_M','WITHIN_1_KM','OVER_1_KM','NO_GPS','NO_STOREFRONT','NOT_MEASURED')),
  ADD COLUMN geotag_business_id uuid;    -- the business the band was measured against

COMMENT ON COLUMN media.media_assets.content_sha256 IS
  'SHA-256 the uploader sent until the scan; after a clean scan, the stored file''s (metadata stripped, ST-052).';

ALTER TABLE provider.claim_evidence
  ADD COLUMN geotag_band text CHECK (geotag_band IN
    ('WITHIN_100_M','WITHIN_1_KM','OVER_1_KM','NO_GPS','NO_STOREFRONT','NOT_MEASURED'));
