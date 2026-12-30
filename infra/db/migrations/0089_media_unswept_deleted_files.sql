-- BUG-078: the hourly sweep (media.unfinished-upload-cleanup) also takes the files that were deleted, so that neither
-- an upload nor a scan's copy stored after the deletion stays. Its index holds those rows as well. An upload purged as
-- FAILED is never swept, so it stays out. The release still running while this one is deployed asks for READY and
-- BLOCKED files only, which this index holds too.
CREATE INDEX ix_media_unswept ON media.media_assets(created_at)
  WHERE upload_key_swept_at IS NULL AND processing_status <> 'FAILED'
    AND (deleted_at IS NOT NULL OR processing_status IN ('READY','BLOCKED'));
DROP INDEX media.ix_media_upload_key_unswept;
