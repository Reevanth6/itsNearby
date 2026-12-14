-- ST-090 (ARC-05.1, OPS-01.1, 03 §3.11): the append-only audit log, as 03 §3.11 gives it. Admin's IAuditLog writes
-- it in the transaction of the action it records. Partitioned by UTC month; the worker's
-- admin.audit-partition-maintenance job keeps this month and the next two and drops months older than
-- Admin:AuditRetentionDays (1095, OD-11 provisional). No default partition: a row outside every month fails its
-- insert, and with it the action (design ST-090 §2). admin.admin_actions waits for the admin console (ST-081).
--
-- Append-only (DB-00.14, security review ST-090): UPDATE and DELETE raise on every month (the row trigger on the
-- parent is cloned to each partition), TRUNCATE raises on the parent and on each month (statement triggers are not
-- cloned, so each month gets its own, here and in the job). DROP and DETACH of a month are stopped only by the
-- ADR-08 roles (ST-084, DEC-039, launch item D6).

CREATE TABLE admin.audit_events (
  id uuid NOT NULL,
  occurred_at timestamptz NOT NULL DEFAULT now(),
  actor_type text NOT NULL CHECK (actor_type IN ('USER','SERVICE','SYSTEM')),
  actor_id uuid,
  actor_role text,
  action text NOT NULL,
  target_type text NOT NULL,
  target_id uuid,
  business_id uuid,
  branch_id uuid,
  reason_code text,
  reason_text text,
  diff jsonb,
  ip_hash bytea,
  user_agent text,
  correlation_id uuid NOT NULL,
  category text NOT NULL DEFAULT 'GENERAL'
    CHECK (category IN ('GENERAL','SECURITY','FINANCIAL','PRIVACY','MODERATION','OWNERSHIP')),
  PRIMARY KEY (id, occurred_at)
) PARTITION BY RANGE (occurred_at);

CREATE INDEX ix_audit_target ON admin.audit_events (target_type, target_id, occurred_at DESC);
CREATE INDEX ix_audit_actor ON admin.audit_events (actor_id, occurred_at DESC);
CREATE INDEX ix_audit_business ON admin.audit_events (business_id, occurred_at DESC);

CREATE TRIGGER trg_audit_events_append_only BEFORE UPDATE OR DELETE ON admin.audit_events
  FOR EACH ROW EXECUTE FUNCTION platform.forbid_mutation();
CREATE TRIGGER trg_audit_events_no_truncate BEFORE TRUNCATE ON admin.audit_events
  FOR EACH STATEMENT EXECUTE FUNCTION platform.forbid_mutation();

-- V2 §7: security and financial audit as views by category.
CREATE VIEW admin.security_audit_events AS
  SELECT id, occurred_at, actor_type, actor_id, actor_role, action, target_type, target_id, business_id, branch_id,
         reason_code, reason_text, diff, ip_hash, user_agent, correlation_id, category
  FROM admin.audit_events WHERE category IN ('SECURITY','OWNERSHIP');
CREATE VIEW admin.financial_audit_events AS
  SELECT id, occurred_at, actor_type, actor_id, actor_role, action, target_type, target_id, business_id, branch_id,
         reason_code, reason_text, diff, ip_hash, user_agent, correlation_id, category
  FROM admin.audit_events WHERE category = 'FINANCIAL';

-- This month and the next two, in UTC, named audit_events_yYYYYmMM, each with its truncate guard: the rule of
-- MonthlyPartitions, so the job's first run finds them made.
DO $$
DECLARE
  month_start timestamptz;
  month_name text;
BEGIN
  FOR month_offset IN 0..2 LOOP
    month_start := date_trunc('month', now() AT TIME ZONE 'UTC') AT TIME ZONE 'UTC'
                   + make_interval(months => month_offset);
    month_name := 'audit_events_y' || to_char(month_start AT TIME ZONE 'UTC', 'YYYY"m"MM');
    EXECUTE format('CREATE TABLE admin.%I PARTITION OF admin.audit_events FOR VALUES FROM (%L) TO (%L)',
                   month_name, month_start, month_start + interval '1 month');
    EXECUTE format('CREATE TRIGGER trg_%s_no_truncate BEFORE TRUNCATE ON admin.%I '
                   'FOR EACH STATEMENT EXECUTE FUNCTION platform.forbid_mutation()', month_name, month_name);
  END LOOP;
END $$;
