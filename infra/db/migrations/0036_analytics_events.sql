-- ST-041 (API-21.6, ENG-04, ANA rules): raw analytics events, exactly as 03 §3.9 gives the table. The first writer is
-- POST /v1/events/contact-click (CALL_CLICK, DIRECTIONS_CLICK, WHATSAPP_CLICK); API-21.7's guest events come later.
-- No user id, IP or phone is ever stored (ANA rules). Partitioned by month so retention drops a month at once
-- (architect review ST-041 §10): the worker's analytics.partition-maintenance job keeps this month and the next two
-- and drops months older than Analytics:RawEventRetentionDays (90, OD-11 provisional). There is no default
-- partition: a row outside every month fails its insert rather than block a later month's attach.

CREATE TABLE analytics.analytics_events (
  id uuid NOT NULL,
  occurred_at timestamptz NOT NULL,
  received_at timestamptz NOT NULL DEFAULT now(),
  event_name text NOT NULL CHECK (event_name IN ('SEARCH_PERFORMED','RESULT_IMPRESSION','PROFILE_VIEW','CALL_CLICK',
    'DIRECTIONS_CLICK','WHATSAPP_CLICK','OFFER_VIEW','MAP_TOGGLE','SEARCH_THIS_AREA','FAVORITE_ADDED',
    'ALERT_CREATED')),
  anon_session_id uuid NOT NULL,                     -- rotating; not user_id
  branch_id uuid, business_id uuid, offer_id uuid, category_id uuid, locality_id uuid,
  result_kind text, rank_position smallint, client text CHECK (client IN ('WEB','ANDROID','IOS')),
  props jsonb NOT NULL DEFAULT '{}',
  PRIMARY KEY (id, occurred_at)
) PARTITION BY RANGE (occurred_at);

CREATE INDEX ix_ae_branch_time ON analytics.analytics_events (branch_id, occurred_at);

-- This month and the next two, in UTC, named analytics_events_yYYYYmMM: the rule of the job's
-- EventPartitions.MonthsFrom, so its first run finds them made.
DO $$
DECLARE
  month_start timestamptz;
BEGIN
  FOR month_offset IN 0..2 LOOP
    month_start := date_trunc('month', now() AT TIME ZONE 'UTC') AT TIME ZONE 'UTC'
                   + make_interval(months => month_offset);
    EXECUTE format('CREATE TABLE analytics.%I PARTITION OF analytics.analytics_events FOR VALUES FROM (%L) TO (%L)',
                   'analytics_events_y' || to_char(month_start AT TIME ZONE 'UTC', 'YYYY"m"MM'),
                   month_start, month_start + interval '1 month');
  END LOOP;
END $$;
