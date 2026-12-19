-- ST-060 slice 3 (design Docs/design/ST-060-offers.md §3, §13, §23.4.2, §23.4.4; A-6, A-12, S-5, S-16): what the
-- OFFER search documents need.
--   search_documents.price_max_amount, price_unit, price_unit_kn, price_min_hours: the card's range, unit and
--     minimum hours (§13.6, A-12). Not indexed and not read by the candidate SQL (A-13), so a price or freshness
--     write stays HOT-able; the card read takes them for the page's offers only.
--   search.branch_offer_reindex: one row a branch whose offer documents are being rewritten (§23.4.2). A qualifying
--     BranchUpdated raises requested_generation and starts a job chain only when none runs (running_generation
--     null); the chain's last batch starts one more pass if a request came in meanwhile, else clears
--     running_generation. So a burst of branch edits makes at most one running chain and one pending pass. The row is
--     the first lock any search writer of a branch's offers takes (generation row → index state → availability →
--     documents). running_since is when the chain last ran a batch: a request finding a chain silent for longer than
--     Search:Indexing:BranchReindexStaleMinutes starts a new one, so a chain whose job died doesn't stop the branch's
--     offers from ever being reindexed again; the old chain's batches then find another generation and stop. Rows
--     stay once written (one a branch that ever had a reindex).
--   A one-off DELETE of search_index_state rows whose document no longer exists (§13.4): from now on the writer
--     deletes a document's state row with the document. A row deleted here while a writer was about to write is
--     harmless: the writer's INSERT … ON CONFLICT inserts it again, and the document's own source_version guard holds.
--   ix_sd_business: a business event finds the branches its documents are on (security review C-13: a SUSPENDED
--     business has no public branch, and its documents must still be reached). Built here, before the offer rebuild,
--     while the table holds the branch documents only, so the build's write lock is short.
-- Listed for ST-086 (03 §3.13): the four columns, the index and the table.

-- Both search tables are busy, and the ALTER takes a short exclusive lock. After the timeout this file rolls back,
-- isn't recorded, and the next deploy runs it again (as 0034).
SET LOCAL lock_timeout = '5s';

-- Nullable without a default, so adding them rewrites nothing. Shaped as catalog.offers' columns (0056).
ALTER TABLE search.search_documents
  ADD COLUMN price_max_amount numeric(12, 2),
  ADD COLUMN price_unit text,
  ADD COLUMN price_unit_kn text,
  ADD COLUMN price_min_hours smallint;

CREATE INDEX ix_sd_business ON search.search_documents (business_id);

CREATE TABLE search.branch_offer_reindex (
  branch_id            uuid PRIMARY KEY,
  requested_generation bigint NOT NULL CONSTRAINT ck_branch_offer_reindex_requested CHECK (requested_generation > 0),
  running_generation   bigint,
  running_since        timestamptz,
  CONSTRAINT ck_branch_offer_reindex_running CHECK ((running_generation IS NULL) = (running_since IS NULL)
    AND (running_generation IS NULL OR running_generation BETWEEN 1 AND requested_generation)));

DELETE FROM search.search_index_state state
WHERE NOT EXISTS (SELECT 1 FROM search.search_documents document
                  WHERE document.id = state.aggregate_id AND document.doc_kind = state.aggregate_type);
