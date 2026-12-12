-- Public provider businesses and branches behind the search documents already loaded (ST-040 slice 2, design note
-- ST-040-slice2-search-hydration §6): a search now fills its cards from the Provider module and drops a card whose
-- branch isn't public (07 SR-2 step 4), so documents with no branch behind them would measure an empty page.
-- perf/run.sh runs it after perf/data/search-documents.sql, and perf/relevance/run.sh after seed.sql; each removes
-- the rows again when it exits (lib/stack.sh's remove_provider_branches), by the slug prefix it passes.
--
-- Variables (psql -v):
--   document_prefix: the id prefix of the documents to put branches behind, e.g. 00000000-0000-7000-9000;
--   slug_prefix:     the businesses' slug prefix, by which their rows are removed, e.g. perf-synthetic-;
--   open_percent:    the share of branches, 0 to 100, open now and live AVAILABLE (search-availability.js's filters).
--
-- One business per document business id and one PUBLISHED branch per document branch id, named after the branch's
-- own document (a provider document's id is its branch id), else its first offer's. Every branch has weekly hours,
-- so every card computes them: an open branch is open all day (00:01 to 00:00 the next day), a closed one only for
-- an hour twelve hours from now. The open ones are live AVAILABLE until 23 hours from now.
-- search.branch_availability gets the rows the worker's daily refresh would write from those hours, cut to the same
-- week, so the filters don't wait for the job. Which branches are open comes from a hash of the branch id: the same
-- documents always give the same open branches.

BEGIN ISOLATION LEVEL READ COMMITTED;

CREATE FUNCTION pg_temp.unit_hash(seed text) RETURNS float8 LANGUAGE sql IMMUTABLE AS $$
  SELECT ('x' || substr(md5(seed), 1, 8))::bit(32)::bigint / 4294967296.0
$$;

CREATE TEMPORARY TABLE perf_branch ON COMMIT DROP AS
SELECT DISTINCT ON (document.branch_id)
  document.branch_id, document.business_id, document.location_type, document.public_point,
  document.category_ids[1] AS category_id, document.title, document.management_status,
  pg_temp.unit_hash(document.branch_id::text || 'open') < :open_percent / 100.0 AS is_open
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

-- ISO days 1 to 7. Twelve hours from now in Bengaluru, rounded down to the minute, so the closed branches' hour is
-- far from now whenever the run starts.
INSERT INTO provider.branch_hours (id, branch_id, day_of_week, opens_at, closes_at)
SELECT gen_random_uuid(), branch_id, day_of_week,
  CASE WHEN is_open THEN time '00:01' ELSE closed_opens_at END,
  CASE WHEN is_open THEN time '00:00' ELSE closed_opens_at + interval '1 hour' END
FROM perf_branch
CROSS JOIN generate_series(1, 7) AS day_of_week
CROSS JOIN (SELECT date_trunc('minute', (now() AT TIME ZONE 'Asia/Kolkata')::time + interval '12 hours')::time
  AS closed_opens_at) AS closed_hour;

INSERT INTO provider.branch_live_status (branch_id, status, set_by, set_at, expires_at)
SELECT branch_id, 'AVAILABLE', gen_random_uuid(), now(), now() + interval '23 hours'
FROM perf_branch
WHERE is_open;

-- As BranchAvailabilityWriter writes them (Search:Availability:PeriodDays 8): an open branch's day-long periods run
-- together, a closed one's hour starts in twelve hours.
INSERT INTO search.branch_availability (branch_id, open_periods, periods_until, live_available_until, computed_at)
SELECT branch_id,
  CASE WHEN is_open THEN tstzmultirange(tstzrange(now() - interval '1 day', now() + interval '8 days'))
    ELSE tstzmultirange(tstzrange(now() + interval '12 hours', now() + interval '13 hours')) END,
  now() + interval '8 days',
  CASE WHEN is_open THEN now() + interval '23 hours' END,
  now()
FROM perf_branch;

COMMIT;

VACUUM (ANALYZE) provider.businesses, provider.branches, provider.branch_hours, provider.branch_live_status,
  search.branch_availability;
