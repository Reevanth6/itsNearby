-- BUG-078: the hourly sweep (media.unfinished-upload-cleanup) also takes the files that were deleted, so that neither
-- an upload nor a scan's copy stored after the deletion stays. Its index holds those rows as well. The release still
-- running while this one is deployed asks for READY and BLOCKED files only, which this index holds too.
-- Listed for the 03 §3.5 update in ST-086.
CREATE INDEX ix_media_unswept ON media.media_assets(created_at)
  WHERE upload_key_swept_at IS NULL AND (deleted_at IS NOT NULL OR processing_status IN ('READY','BLOCKED'));
DROP INDEX media.ix_media_upload_key_unswept;

-- Files deleted before this: a deletion took one object only, and gave up after its last try. The sweep goes over each
-- of them once more; deleting an object that is gone does nothing.
UPDATE media.media_assets SET upload_key_swept_at = NULL
WHERE deleted_at IS NOT NULL AND upload_key_swept_at IS NOT NULL;
