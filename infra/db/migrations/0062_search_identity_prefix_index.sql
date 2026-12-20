-- ST-060 slice 6 (design Docs/design/ST-060-offers.md §13.5, §23.14 item 1; A-16, AR-1): the exact-model path finds
-- OFFER documents by an identity_key prefix (brand|model|, 07 SR-4). The databases are created with the en_US.utf8
-- collation, under which the plain B-tree ix_sd_identity can't serve LIKE 'prefix%'; text_pattern_ops can (and a C
-- database uses it too). 0063 drops the old index, apart from this file, so a drop that times out under load doesn't
-- roll back a finished build.
--
-- This file is one transaction (SqlMigrator), so not CONCURRENTLY: the build holds SHARE on search_documents.
-- Searches read on; the worker's writers (SearchDocumentWriter, BranchAvailability, BranchOfferReindex) wait for it,
-- and one cut off by Database:CommandTimeoutSeconds fails its job, which is retried. Only documents with an identity
-- key are read into the index (offers with a brand and a model). Past 30 s of write stall at launch size, the
-- migrator needs a per-file "no transaction" marker and this becomes CONCURRENTLY (design §23.14 item 1).
-- Listed for the 03 §3.13 / 07 §3.5 update in ST-086: ix_sd_identity_prefix replaces ix_sd_identity.

-- A busy table: a long query can't queue every search behind this file. After the lock timeout it rolls back, isn't
-- recorded, and the next deploy runs it again.
SET LOCAL lock_timeout = '5s';

CREATE INDEX ix_sd_identity_prefix ON search.search_documents (identity_key text_pattern_ops)
  WHERE is_searchable AND identity_key IS NOT NULL;
