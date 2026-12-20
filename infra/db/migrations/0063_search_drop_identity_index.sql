-- ST-060 slice 6 (design Docs/design/ST-060-offers.md §23.14 item 1; A-16, AR-1): ix_sd_identity_prefix (0062)
-- serves the exact-model path, and nothing else reads ix_sd_identity (0017), so it goes. Its own file, so a drop that
-- waits too long for running searches rolls back only itself. DROP INDEX takes ACCESS EXCLUSIVE on search_documents:
-- searches queue behind it for at most the lock timeout, as 0034's ALTERs do.
SET LOCAL lock_timeout = '5s';

DROP INDEX search.ix_sd_identity;
