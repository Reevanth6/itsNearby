-- Public provider businesses and branches behind the search documents already loaded (ST-040 slice 2, design note
-- ST-040-slice2-search-hydration §6): a search now fills its cards from the Provider module and drops a card whose
-- branch isn't public (07 SR-2 step 4), so documents with no branch behind them would measure an empty page.
-- perf/run.sh runs it after perf/data/search-documents.sql, and perf/relevance/run.sh after seed.sql; each removes
-- the rows again when it exits (lib/stack.sh's remove_provider_branches), by the slug prefix it passes.
--
-- Variables (psql -v):
--   document_prefix: the id prefix of the documents to put branches behind, e.g. 00000000-0000-7000-9000;
--   slug_prefix:     the businesses' slug prefix, by which their rows are removed, e.g. perf-synthetic-;
--   open_percent:    the share of branches, 0 to 100, open now and live AVAILABLE (search-availability.js's filters);
--   special_percent: the share of branches, 0 to 100, with special hours today (the same as their weekly hours), so
--                    the open-now filter reads their open periods instead of their weekly pattern (design §11).
--
-- One business per document business id and one PUBLISHED branch per document branch id, named after the branch's
-- own document (a provider document's id is its branch id), else its first offer's. Every branch has weekly hours,
-- so every card computes them: an open branch is open all day (00:00 to 24:00), a closed one for 30 to 49 minutes
-- starting 12 hours and 0 to 99 minutes from now, which gives about 2000 weekly patterns, as many hours as a city's
-- branches might share. The open ones are live AVAILABLE until 23 hours from now.
-- search.branch_availability, search.hours_patterns and the documents' copies get what the worker's daily refresh
-- would write from those hours (the periods cut to the same week), so the filters don't wait for the job. Which
-- branches are open comes from a hash of the branch id: the same documents always give the same open branches.

BEGIN ISOLATION LEVEL READ COMMITTED;

CREATE FUNCTION pg_temp.unit_hash(seed text) RETURNS float8 LANGUAGE sql IMMUTABLE AS $$
  SELECT ('x' || substr(md5(seed), 1, 8))::bit(32)::bigint / 4294967296.0
$$;

CREATE TEMPORARY TABLE perf_branch ON COMMIT DROP AS
SELECT DISTINCT ON (document.branch_id)
  document.branch_id, document.business_id, document.location_type, document.public_point,
  document.category_ids[1] AS category_id, document.title, document.management_status,
  pg_temp.unit_hash(document.branch_id::text || 'open') < :open_percent / 100.0 AS is_open,
  pg_temp.unit_hash(document.branch_id::text || 'special') < :special_percent / 100.0 AS has_special_hours,
  floor(pg_temp.unit_hash(document.branch_id::text || 'start') * 100)::int AS closed_start_minutes,
  30 + floor(pg_temp.unit_hash(document.branch_id::text || 'length') * 20)::int AS closed_length_minutes
FROM search.search_documents document
WHERE document.id BETWEEN (:'document_prefix' || '-000000000000')::uuid
  AND (:'document_prefix' || '-ffffffffffff')::uuid
ORDER BY document.branch_id, document.id <> document.branch_id, document.id;

INSERT INTO provider.businesses (id, display_name, slug, source, publication_status, operational_status,
  management_status, primary_category_id)
SELECT DISTINCT ON (business_id) business_id, left(title, 120), :'slug_prefix' || business_id, 'FIRST_PARTY',
  'PUBLISHED', 'ACTIVE', management_status, category_id
FROM perf_branch
ORDER BY business_id, branch_id;

INSERT INTO provider.branches (id, business_id, name, location_type, public_point, status, published_at)
SELECT branch_id, business_id, left(title, 120), location_type, public_point, 'PUBLISHED', now()
FROM perf_branch;

-- ISO days 1 to 7. Twelve hours from now in Bengaluru, rounded down to the minute, so the closed branches' window is
-- far from now whenever the run starts.
CREATE TEMPORARY TABLE perf_hours ON COMMIT DROP AS
SELECT branch_id, day_of_week,
  CASE WHEN is_open THEN time '00:00' ELSE closed_opens_at END AS opens_at,
  CASE WHEN is_open THEN time '24:00' ELSE closed_opens_at + make_interval(mins => closed_length_minutes) END
    AS closes_at
FROM perf_branch
CROSS JOIN generate_series(1, 7) AS day_of_week
CROSS JOIN LATERAL (SELECT date_trunc('minute', (now() AT TIME ZONE 'Asia/Kolkata')::time + interval '12 hours'
  + make_interval(mins => closed_start_minutes))::time AS closed_opens_at) AS closed_hour;

INSERT INTO provider.branch_hours (id, branch_id, day_of_week, opens_at, closes_at)
SELECT gen_random_uuid(), branch_id, day_of_week, opens_at, closes_at FROM perf_hours;

-- Today's special hours, the same as the weekly ones, so the answer doesn't change, only how the filter reaches it.
INSERT INTO provider.branch_special_hours (id, branch_id, date_from, date_to, kind, opens_at, closes_at)
SELECT gen_random_uuid(), branch.branch_id, today.date, today.date, 'SPECIAL_HOURS', hours.opens_at, hours.closes_at
FROM perf_branch branch
CROSS JOIN (SELECT (now() AT TIME ZONE 'Asia/Kolkata')::date AS date) AS today
JOIN perf_hours hours ON hours.branch_id = branch.branch_id
  AND hours.day_of_week = extract(isodow FROM today.date)::int
WHERE branch.has_special_hours;

-- The minutes of the week each branch's hours keep open, as OpeningHours.WeeklyOpenMinutes builds them: overnight
-- hours run into the next day, Sunday's into Monday.
CREATE TEMPORARY TABLE perf_pattern ON COMMIT DROP AS
WITH hours_minutes AS (
  SELECT branch_id, (day_of_week - 1) * 1440 + extract(epoch FROM opens_at)::int / 60 AS start_minute,
    (day_of_week - 1) * 1440 + extract(epoch FROM closes_at)::int / 60
      + CASE WHEN closes_at > opens_at THEN 0 ELSE 1440 END AS end_minute
  FROM perf_hours)
SELECT branch_id, range_agg(minutes) AS weekly_open_minutes
FROM (
  SELECT branch_id, int4range(start_minute, least(end_minute, 10080)) AS minutes FROM hours_minutes
  UNION ALL
  SELECT branch_id, int4range(0, end_minute - 10080) FROM hours_minutes WHERE end_minute > 10080
) AS ranges
GROUP BY branch_id;

INSERT INTO search.hours_patterns (weekly_open_minutes)
SELECT DISTINCT weekly_open_minutes FROM perf_pattern ORDER BY 1
ON CONFLICT (weekly_open_minutes) DO NOTHING;

INSERT INTO provider.branch_live_status (branch_id, status, set_by, set_at, expires_at)
SELECT branch_id, 'AVAILABLE', gen_random_uuid(), now(), now() + interval '23 hours'
FROM perf_branch
WHERE is_open;

-- As BranchAvailabilityWriter writes them (Search:Availability:PeriodDays 8): an open branch's day-long periods run
-- together, a closed one's window starts in twelve hours and some minutes.
INSERT INTO search.branch_availability (branch_id, open_periods, periods_until, hours_pattern_id,
  hours_override_dates, live_available_until, computed_at)
SELECT branch.branch_id,
  CASE WHEN branch.is_open THEN tstzmultirange(tstzrange(now() - interval '1 day', now() + interval '8 days'))
    ELSE tstzmultirange(tstzrange(now() + interval '12 hours' + make_interval(mins => branch.closed_start_minutes),
      now() + interval '12 hours' + make_interval(mins => branch.closed_start_minutes + branch.closed_length_minutes)))
    END,
  now() + interval '8 days',
  pattern.id,
  CASE WHEN branch.has_special_hours THEN datemultirange(daterange(today.date, today.date + 1)) END,
  CASE WHEN branch.is_open THEN now() + interval '23 hours' END,
  now()
FROM perf_branch branch
CROSS JOIN (SELECT (now() AT TIME ZONE 'Asia/Kolkata')::date AS date) AS today
JOIN perf_pattern ON perf_pattern.branch_id = branch.branch_id
JOIN search.hours_patterns pattern ON pattern.weekly_open_minutes = perf_pattern.weekly_open_minutes;

-- The documents' copies, as the writer's update leaves them. One UPDATE of every document doubles the table (each row
-- gets a new version), so VACUUM FULL below rewrites it as a fresh load would have.
UPDATE search.search_documents document
SET hours_pattern_id = availability.hours_pattern_id, hours_override_dates = availability.hours_override_dates,
  live_available_until = availability.live_available_until
FROM search.branch_availability availability
WHERE availability.branch_id = document.branch_id
  AND document.id BETWEEN (:'document_prefix' || '-000000000000')::uuid
    AND (:'document_prefix' || '-ffffffffffff')::uuid;

COMMIT;

VACUUM (ANALYZE) provider.businesses, provider.branches, provider.branch_hours, provider.branch_special_hours,
  provider.branch_live_status, search.branch_availability, search.hours_patterns;
VACUUM (FULL, ANALYZE) search.search_documents;
