-- ST-033 (owner, 2026-12-09; DEC-020 item 7): searches narrowed by a filter or a radius are counted too, with the
-- names of the filters that narrowed them, so the report shows gaps such as "verified plumbers" or "something
-- cheaper" in a locality and guides which providers to recruit or verify. Names only, never their values (a price,
-- a category id, a radius), so a row stays anonymous. '{}' is a search without filters. The API writes the names in
-- one fixed order (ZeroResultLog.NarrowingFilters), so one set of filters always makes one row. Not in 03 yet;
-- listed for ST-086 (03 §3.13).

ALTER TABLE search.zero_result_searches
  ADD COLUMN filters text[] NOT NULL DEFAULT '{}'
    CONSTRAINT ck_zero_result_filters CHECK (filters <@ ARRAY[
      'RADIUS', 'NO_AUTO_EXPAND', 'CATEGORY', 'RESULT_KINDS', 'PRICE_TYPES', 'MIN_PRICE', 'MAX_PRICE', 'MIN_RATING',
      'IN_STOCK', 'VERIFIED'
    ]::text[]);

-- The filters join the row's key. Its btree still starts with day, for the report's day range and the purge.
ALTER TABLE search.zero_result_searches DROP CONSTRAINT ux_zero_result_day_query_locality;
ALTER TABLE search.zero_result_searches
  ADD CONSTRAINT ux_zero_result_day_query_locality_filters
    UNIQUE NULLS NOT DISTINCT (day, normalized_query, locality_id, filters);
