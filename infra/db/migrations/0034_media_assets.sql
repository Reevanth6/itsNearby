-- ST-050 slice 2 (design Docs/design/ST-050-business-claims.md §6): uploaded files and their scan (03 §3.5,
-- IMG-03, SM-07). Only claim evidence is uploaded today; the other purposes come with their stories.
-- media_variants, media_links, media_jobs and ai_suggestions come with the image pipeline (IMG-01/02): evidence has
-- no variants, and its scan is a platform job.

CREATE TABLE media.license_sources (
  id uuid PRIMARY KEY, name text NOT NULL,
  license_type text NOT NULL CHECK (license_type IN
    ('PROVIDER_OWNED','LICENSED_STOCK','MANUFACTURER_PERMITTED','PLATFORM_CREATED')),
  attribution_text text, terms_url text, valid_until timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1);

CREATE TABLE media.media_assets (
  id uuid PRIMARY KEY,
  owner_type text NOT NULL CHECK (owner_type IN ('BUSINESS','USER','PLATFORM')),
  owner_business_id uuid, owner_user_id uuid,
  purpose text NOT NULL CHECK (purpose IN
    ('OFFER_IMAGE','BRANCH_IMAGE','LOGO','TEMPLATE_IMAGE','REVIEW_PHOTO','CLAIM_EVIDENCE','REPORT_EVIDENCE',
     'IMPORT_FILE')),
  original_object_key text NOT NULL, bucket text NOT NULL CHECK (bucket IN ('PRIVATE','EVIDENCE','QUARANTINE')),
  mime_type text NOT NULL CHECK (mime_type IN
    ('image/jpeg','image/png','image/webp','image/heic','application/pdf','text/csv',
     'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet')),
  size_bytes bigint NOT NULL CHECK (size_bytes > 0), content_sha256 bytea, width int, height int,
  rights text NOT NULL CHECK (rights IN ('OWNER_ATTESTED','LICENSED','PLATFORM')),
  rights_attested_by uuid, rights_attested_at timestamptz,
  license_source_id uuid REFERENCES media.license_sources(id),
  is_representative boolean NOT NULL DEFAULT false,
  processing_status text NOT NULL DEFAULT 'PENDING_UPLOAD' CHECK (processing_status IN
    ('PENDING_UPLOAD','UPLOADED','SCANNING','BLOCKED','PROCESSING','READY','FAILED')),
  moderation_status text NOT NULL DEFAULT 'PENDING' CHECK (moderation_status IN
    ('PENDING','APPROVED','REJECTED','NOT_REQUIRED')),
  block_reason text CHECK (block_reason IN
    ('malware_detected','decode_failed','dimensions_out_of_range','content_policy')),
  approved_variant_id uuid, deleted_at timestamptz,
  upload_key_swept_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1);
CREATE INDEX ix_media_owner_status ON media.media_assets(owner_business_id, processing_status);
CREATE INDEX ix_media_hash ON media.media_assets(content_sha256);
-- Additions, listed for the 03 §3.5 update in ST-086: the daily upload limit per user (security review ST-050 S-5)
-- and the purge of uploads never completed (design §6).
CREATE INDEX ix_media_owner_user_created ON media.media_assets(owner_user_id, created_at)
  WHERE owner_user_id IS NOT NULL;
-- upload_key_swept_at: when the purge deleted the upload key once its URL had expired, so a PUT made after the scan
-- leaves nothing behind (architect review of 2a). Listed for ST-086.
CREATE INDEX ix_media_upload_key_unswept ON media.media_assets(created_at)
  WHERE upload_key_swept_at IS NULL AND processing_status IN ('READY','BLOCKED');
CREATE INDEX ix_media_pending_upload ON media.media_assets(created_at)
  WHERE processing_status = 'PENDING_UPLOAD' AND deleted_at IS NULL;
