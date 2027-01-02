-- BUG-089 (design Docs/design/BUG-089-place-reads.md §2.2): 0095's indexes serve the filter for verified businesses,
-- and while ix_sd_verified (0026) is there the planner prefers it where it is many times slower.
-- DROP INDEX takes ACCESS EXCLUSIVE, and searches queue behind it while it waits. They are refused after 2 s
-- (Search:ReadTimeoutMs), so it waits less; a drop that times out isn't recorded, and the next deploy runs it again.
SET LOCAL lock_timeout = '1s';

DROP INDEX search.ix_sd_verified;
