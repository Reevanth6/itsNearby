-- ST-116 (design Docs/design/ST-116-claim-words.md §6; DEC-099 item 3): the clear copy of a person's data file, kept by
-- 0077 for the files of the release before it, goes. Only sealed files are left.
-- ARC-08.4 asks for two releases for a column dropped. Nothing is deployed anywhere yet, so no earlier release can run
-- on this schema; the exception ends with the first deployment (ST-084). A file still in the clear is deleted: the
-- person can ask for it again.
DELETE FROM identity.data_exports WHERE content_ciphertext IS NULL;

ALTER TABLE identity.data_exports
  DROP CONSTRAINT ck_data_export_content,
  DROP COLUMN content,
  ALTER COLUMN content_ciphertext SET NOT NULL,
  ALTER COLUMN key_version SET NOT NULL;
