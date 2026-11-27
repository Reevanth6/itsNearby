-- 03 §3.12 Platform: outbox, inbox, jobs, dead letters, idempotency, rate limits.
-- ADR-02: outbox_events is designed for monthly partitioning; it stays unpartitioned
-- until volume needs it (the PK would have to include occurred_at).
CREATE TABLE platform.outbox_events (
  id uuid PRIMARY KEY, type text NOT NULL, version smallint NOT NULL DEFAULT 1,
  aggregate_type text NOT NULL, aggregate_id uuid NOT NULL, payload jsonb NOT NULL,
  correlation_id uuid NOT NULL, causation_id uuid, actor_user_id uuid,
  occurred_at timestamptz NOT NULL DEFAULT now(), available_at timestamptz NOT NULL DEFAULT now(),
  published_at timestamptz, attempts smallint NOT NULL DEFAULT 0, last_error text);
CREATE INDEX ix_outbox_unpublished ON platform.outbox_events(available_at, id) WHERE published_at IS NULL;

CREATE TABLE platform.inbox_consumptions (
  consumer text NOT NULL, event_id uuid NOT NULL,
  status text NOT NULL DEFAULT 'DONE' CHECK (status IN ('DONE','FAILED')),
  processed_at timestamptz NOT NULL DEFAULT now(), PRIMARY KEY (consumer, event_id));

CREATE TABLE platform.jobs (
  id uuid PRIMARY KEY, queue text NOT NULL, type text NOT NULL, payload jsonb NOT NULL,
  status text NOT NULL DEFAULT 'QUEUED' CHECK (status IN ('QUEUED','RUNNING','SUCCEEDED','FAILED','DEAD','CANCELLED')),
  run_at timestamptz NOT NULL DEFAULT now(), attempts smallint NOT NULL DEFAULT 0, max_attempts smallint NOT NULL DEFAULT 10,
  locked_by text, locked_until timestamptz, dedup_key text, correlation_id uuid, last_error text,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), version integer NOT NULL DEFAULT 1);
CREATE INDEX ix_jobs_due ON platform.jobs(queue, run_at) WHERE status='QUEUED';
CREATE UNIQUE INDEX ux_jobs_dedup_active ON platform.jobs(dedup_key) WHERE dedup_key IS NOT NULL AND status IN ('QUEUED','RUNNING');
CREATE TRIGGER trg_jobs_touch BEFORE UPDATE ON platform.jobs FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

CREATE TABLE platform.job_attempts (
  id uuid PRIMARY KEY, job_id uuid NOT NULL REFERENCES platform.jobs(id), attempt smallint NOT NULL,
  started_at timestamptz NOT NULL, finished_at timestamptz, outcome text, error text);

CREATE TABLE platform.dead_letters (
  id uuid PRIMARY KEY, source text NOT NULL CHECK (source IN ('OUTBOX','JOB')), source_id uuid NOT NULL,
  consumer text, payload jsonb NOT NULL, error text, created_at timestamptz NOT NULL DEFAULT now(),
  replayed_at timestamptz, replayed_by uuid);

CREATE TABLE platform.idempotency_keys (
  scope text NOT NULL, key text NOT NULL CHECK (char_length(key) BETWEEN 8 AND 128), method text NOT NULL, path text NOT NULL,
  request_hash bytea NOT NULL, status text NOT NULL CHECK (status IN ('IN_PROGRESS','COMPLETED')),
  response_status smallint, response_body jsonb, created_at timestamptz NOT NULL DEFAULT now(), expires_at timestamptz NOT NULL,
  PRIMARY KEY (scope, key));

CREATE TABLE platform.rate_limit_buckets (bucket_key text PRIMARY KEY, tokens real NOT NULL, refilled_at timestamptz NOT NULL);
