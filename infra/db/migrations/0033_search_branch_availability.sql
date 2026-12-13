-- ST-040 slice 2 (DEC-030 item 2): what the openNow and liveStatus filters of GET /v1/search ask (01 §3.5,
-- API-20.1), one row per public branch. The open-now rule stays in one place: the Provider module builds the periods
-- with the profile's OpeningHours and search only asks whether a period or a weekly pattern holds the request's
-- moment. Each document carries its branch's pattern, override dates and live expiry (below), so an hours or
-- live-status change rewrites the branch's documents; the daily roll of the periods rewrites only this table. Not in
-- 03 yet; listed for ST-086 (03 §3.13). Writers order themselves by this row's lock (07 SD-7, as
-- search_index_state): the daily BranchAvailabilityRefresh job and, once ST-050..053 publish them, the branch,
-- live-status and business events.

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

-- The daily refresh counts the rows it last wrote too long ago, which run out soon.
CREATE INDEX ix_branch_availability_computed ON search.branch_availability (computed_at);

-- The filter's fast path (design §11): a probe of the row above for every candidate cost more than the rest of the
-- search at 5 lakh documents, so each document carries what changes only when a provider changes something. The
-- weekly hours are shared patterns: the minutes of an IST week (Monday 00:00 = 0 to 10080) open by the weekly hours,
-- overnight hours running into the next day and Sunday's into Monday. Branches with the same hours share a row;
-- rows are never deleted (few and small; revisit at 10 000, design §12).
CREATE TABLE search.hours_patterns (
  id                  integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  weekly_open_minutes int4multirange NOT NULL,
  CONSTRAINT uq_hours_patterns_minutes UNIQUE (weekly_open_minutes)
);

-- The branch's pattern (null: hours not provided, never open) and the dates whose special hours override it, as the
-- writer last computed them; the indexer copies both and live_available_until onto a document it inserts.
ALTER TABLE search.branch_availability
  ADD COLUMN hours_pattern_id     integer,
  ADD COLUMN hours_override_dates datemultirange;

-- Both tables below are busy, and each ALTER takes a short exclusive lock. A long query can't queue every search
-- behind it: after the lock timeout this file rolls back, isn't recorded, and the next deploy runs it again.
SET LOCAL lock_timeout = '5s';

-- Nullable without a default, so adding them rewrites nothing. Null pattern: fails the open-now filter until the
-- availability writer has run (fails closed). The filter matches a document whose override dates touch yesterday or
-- today against its branch's open_periods above instead of the pattern. ix_sd_branch serves the writer's update of a
-- branch's documents.
ALTER TABLE search.search_documents
  ADD COLUMN hours_pattern_id     integer,
  ADD COLUMN hours_override_dates datemultirange,
  ADD COLUMN live_available_until timestamptz;
CREATE INDEX ix_sd_branch ON search.search_documents (branch_id);

-- The zero-result report names the two filters too (ZeroResultLog.NarrowingFilters). The wider CHECK goes in two files
-- (developer notes, ST-033): this one adds it NOT VALID, which checks only new rows, so the ALTER holds its lock for
-- a moment; 0034 validates it under a weaker lock and drops the old CHECK, which until then still refuses the two
-- names. Both deploy before the API that writes them.
ALTER TABLE search.zero_result_searches
  ADD CONSTRAINT ck_zero_result_filter_names CHECK (filters <@ ARRAY[
    'RADIUS', 'NO_AUTO_EXPAND', 'CATEGORY', 'RESULT_KINDS', 'PRICE_TYPES', 'MIN_PRICE', 'MAX_PRICE', 'MIN_RATING',
    'IN_STOCK', 'VERIFIED', 'OPEN_NOW', 'LIVE_STATUS'
  ]::text[]) NOT VALID;
