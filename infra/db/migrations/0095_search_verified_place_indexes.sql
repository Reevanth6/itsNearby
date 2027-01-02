-- BUG-089, BUG-090 (design Docs/design/BUG-089-place-reads.md §2): verified documents by where they are, for a query
-- of only a place and the home's "Nearby" (ST-119). ix_sd_verified (0026) lists them by kind, so the planner read
-- every verified document to find those of one cell: 450 ms on 5 lakh documents, 27 ms with these. 0096 drops it, in a
-- file of its own, so a drop that times out doesn't roll back a finished build (as 0062 and 0063).
--
-- Their columns and conditions are in other indexes already, so an update that was HOT stays HOT (07 SD-7).
-- This file is one transaction (SqlMigrator), so not CONCURRENTLY: the builds hold SHARE on search_documents, 3 s
-- together on 5 lakh documents. Searches read on; the worker's writers wait.
-- Listed for the 03 §3.13 / 07 §3.5 update in ST-086.
SET LOCAL lock_timeout = '5s';

-- The service areas that may cover a place.
CREATE INDEX gix_sd_verified_cells ON search.search_documents USING gin (location_cells)
  WHERE is_searchable AND is_verified_provider;

-- The shops nearest to it. Offers have none: it took 11 MB and made no difference.
CREATE INDEX gx_sd_verified_branch_point ON search.search_documents USING gist (public_point)
  WHERE is_searchable AND is_verified_provider AND doc_kind = 'BRANCH';
