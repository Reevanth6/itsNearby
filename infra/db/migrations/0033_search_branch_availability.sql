-- ST-040 slice 2 (DEC-030 item 2): what the openNow and liveStatus filters of GET /v1/search ask (01 §3.5,
-- API-20.1), one row per public branch. The open-now rule stays in one place: the Provider module builds the periods
-- with the profile's OpeningHours and search only asks whether a period holds the request's moment. An offer document
-- filters on its branch's row, so an hours change rewrites one row, not every offer. Not in 03 yet; listed for ST-086
-- (03 §3.13). Writers order themselves by this row's lock (07 SD-7, as search_index_state): the daily
-- BranchAvailabilityRefresh job and, once ST-050..053 publish them, the branch, live-status and business events.

CREATE TABLE search.branch_availability (
  branch_id            uuid PRIMARY KEY,
  -- Open periods (UTC instants) from when they were computed to periods_until. Empty: never open (no hours, or a
  -- closed business, 01 §4.6).
  open_periods         tstzmultirange NOT NULL,
  periods_until        timestamptz NOT NULL,       -- past this the branch reads as closed (fails closed)
  -- When the branch's AVAILABLE live status expires, if it is AVAILABLE and shown (MANAGED, not closed, 01 §4.7,
  -- V2-LIF-03.1); else null.
  live_available_until timestamptz,
  computed_at          timestamptz NOT NULL,
  CONSTRAINT ck_branch_availability_window CHECK (periods_until > computed_at)
);

-- The daily refresh finds the rows that run out soon, and the alert counts them.
CREATE INDEX ix_branch_availability_until ON search.branch_availability (periods_until);

-- The zero-result report names the two filters too (ZeroResultLog.NarrowingFilters). The wider CHECK goes in two files
-- (developer notes, ST-033): this one adds it NOT VALID, which checks only new rows, so the ALTER holds its lock for
-- a moment; 0034 validates it under a weaker lock and drops the old CHECK, which until then still refuses the two
-- names. Both deploy before the API that writes them. A long report query can't queue every count behind the ALTER:
-- after the lock timeout this file rolls back, isn't recorded, and the next deploy runs it again.
SET LOCAL lock_timeout = '5s';
ALTER TABLE search.zero_result_searches
  ADD CONSTRAINT ck_zero_result_filter_names CHECK (filters <@ ARRAY[
    'RADIUS', 'NO_AUTO_EXPAND', 'CATEGORY', 'RESULT_KINDS', 'PRICE_TYPES', 'MIN_PRICE', 'MAX_PRICE', 'MIN_RATING',
    'IN_STOCK', 'VERIFIED', 'OPEN_NOW', 'LIVE_STATUS'
  ]::text[]) NOT VALID;
