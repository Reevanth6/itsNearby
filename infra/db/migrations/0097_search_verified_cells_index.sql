-- BUG-089, BUG-090 (design Docs/design/BUG-089-place-reads.md §2): verified documents by where they are, for a query
-- of only a place and the home's "Nearby" (ST-119). ix_sd_verified (0026) lists them by kind, so the planner read
-- every verified document to find those of one cell: 450 ms on 5 lakh documents, 27 ms without it. 0098 drops it, in
-- a file of its own, so a drop that times out doesn't roll back a finished build (as 0062 and 0063).
--
-- None on their points: it made searches for shops with a high rating three to four times slower (design §3.2).
-- Its column and conditions are in other indexes already, so an update that was HOT stays HOT (07 SD-7).
-- This file is one transaction (SqlMigrator), so not CONCURRENTLY: the build holds SHARE on search_documents, 2 s
-- on 5 lakh documents. Searches read on; the worker's writers wait.
-- Listed for the 03 §3.13 / 07 §3.5 update in ST-086.
SET LOCAL lock_timeout = '5s';

CREATE INDEX gix_sd_verified_cells ON search.search_documents USING gin (location_cells)
  WHERE is_searchable AND is_verified_provider;
