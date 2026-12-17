-- ST-082 slice 1 (design Docs/design/ST-082-observability.md §11, architect review A-2): the W3C traceparent of the
-- request that wrote an outbox event or queued a job, so the worker's span can link back to it. Nullable and
-- additive (ARC-08.4): rows written before this, by a recurring schedule or with telemetry off have none, and an
-- older release that doesn't write it keeps working.
-- Additions, listed for 03 §3 in ST-086.

ALTER TABLE platform.outbox_events ADD COLUMN traceparent text
  CONSTRAINT ck_outbox_events_traceparent
    CHECK (traceparent ~ '^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$');

ALTER TABLE platform.jobs ADD COLUMN traceparent text
  CONSTRAINT ck_jobs_traceparent
    CHECK (traceparent ~ '^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$');
