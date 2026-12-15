-- ST-040 slice 2: the second step of 0034's wider zero-result filters CHECK. VALIDATE CONSTRAINT reads the rows
-- under SHARE UPDATE EXCLUSIVE, so counts and the report go on meanwhile; dropping the old CHECK then lets the API
-- write OPEN_NOW and LIVE_STATUS. The lock timeout as in 0034.
SET LOCAL lock_timeout = '5s';
ALTER TABLE search.zero_result_searches VALIDATE CONSTRAINT ck_zero_result_filter_names;
ALTER TABLE search.zero_result_searches DROP CONSTRAINT ck_zero_result_filters;
