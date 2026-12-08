-- ST-033 (DEC-020 part 4, owner idea 5): searches that found nothing, counted per day (IST), normalised query and
-- locality, for the admin report (GET /v1/admin/search/zero-results). Anonymous by design: no user, session, device,
-- coordinates or raw query; runs of 7 or more digits (phone numbers) are masked before a query is counted. Not in 03
-- yet; listed for ST-086 (03 §3.13). Rows go after 90 days (Search:Retention:ZeroResultDays, ARC-04.8).

CREATE TABLE search.zero_result_searches (
  id               uuid PRIMARY KEY,
  day              date NOT NULL,                  -- Asia/Kolkata calendar day of the searches
  normalized_query text NOT NULL CHECK (char_length(normalized_query) BETWEEN 1 AND 200),
  locality_id      uuid,                           -- the locality searched in or nearest the origin; null when none
  search_count     integer NOT NULL CHECK (search_count > 0),
  last_searched_at timestamptz NOT NULL,
  -- Its btree starts with day, so it also serves the report's day range and the purge's "day <".
  CONSTRAINT ux_zero_result_day_query_locality UNIQUE NULLS NOT DISTINCT (day, normalized_query, locality_id)
);
