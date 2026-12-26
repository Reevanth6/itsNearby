-- ST-115 slice 1b (design Docs/design/ST-115-account-and-data.md §4; security review S-1): the file a person downloads
-- with everything we have about them is stored sealed (AES-256-GCM, FieldEncryptor), bound to its request and column.
-- Additive (ARC-08.4): content stays for the files the previous release made and can still make during a deploy; each
-- is gone 7 days later (DEC-008), and a later migration drops the column. The CHECK keeps a row from holding neither
-- or both.
ALTER TABLE identity.data_exports
  ALTER COLUMN content DROP NOT NULL,
  ADD COLUMN content_ciphertext bytea,
  ADD COLUMN key_version smallint,
  ADD CONSTRAINT ck_data_export_content CHECK (num_nonnulls(content, content_ciphertext) = 1
    AND (content_ciphertext IS NULL) = (key_version IS NULL));
