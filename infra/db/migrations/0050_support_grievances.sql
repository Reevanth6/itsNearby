-- ST-080 slice 1 (LEG-01, API-70.12; design Docs/design/ST-080-legal-and-grievances.md §3, §10; DEC-047): grievances
-- raised by guests and users, in a schema of their own (the Support module).
--   ticket_number        GRV- and 8 random characters, stored upper-case; never sequential.
--   description_enc,     AES-GCM with key_version (DB-00.9, security ST-080 S-5); the contacts are what the complainant
--   contact_*_enc        gave, unverified.
--   contact_*_hash       HMAC(pepper, ticket number + normalised contact): the status lookup compares these, so a
--                        contact alone matches nothing across tickets (architect §9 4).
--   device_key, ip_key   the guest keys the daily limits count (GuestKeys; S-1); kept for the limit windows only and
--                        cleared by the retention job after a day.
--   acknowledge_by,      the SLA, fixed at creation (24 h and 15 days, provisional, LEG-05 c).
--   resolve_by
-- Decided tickets lose their personal data a year after the decision (GrievanceRetentionJob, S-11). Additions,
-- listed for 03 §3 and 05 §4 in ST-086.

CREATE SCHEMA IF NOT EXISTS support;

CREATE TABLE support.grievances (
  id                 uuid PRIMARY KEY,
  ticket_number      text NOT NULL CONSTRAINT uq_grievance_ticket UNIQUE
                       CONSTRAINT ck_grievance_ticket CHECK (ticket_number ~ '^GRV-[A-Z2-9]{8}$'),
  category           text NOT NULL
                       CHECK (category IN ('CONTENT','PRIVACY','ACCOUNT','IMPERSONATION','OTHER')),
  target_type        text CHECK (target_type IN ('BUSINESS','BRANCH','REVIEW','MEDIA','USER')),
  target_id          uuid,
  description_enc    bytea,
  contact_email_enc  bytea,
  contact_phone_enc  bytea,
  contact_email_hash bytea,
  contact_phone_hash bytea,
  key_version        smallint,
  user_id            uuid,
  device_key         bytea,
  ip_key             bytea,
  status             text NOT NULL DEFAULT 'RECEIVED'
                       CHECK (status IN ('RECEIVED','ACKNOWLEDGED','IN_PROGRESS','RESOLVED','REJECTED')),
  acknowledge_by     timestamptz NOT NULL,
  resolve_by         timestamptz NOT NULL,
  acknowledged_at    timestamptz,
  decided_at         timestamptz,
  assigned_to        uuid,
  outcome_note_enc   bytea,
  reason_code        text,
  linked_moderation_case_id uuid,
  personal_data_removed_at  timestamptz,
  created_at         timestamptz NOT NULL,
  version            integer NOT NULL DEFAULT 1,
  CONSTRAINT ck_grievance_target_whole CHECK ((target_type IS NULL) = (target_id IS NULL)),
  CONSTRAINT ck_grievance_decided CHECK ((status IN ('RESOLVED','REJECTED')) = (decided_at IS NOT NULL)),
  CONSTRAINT ck_grievance_key_version CHECK ((key_version IS NULL) = (description_enc IS NULL))
);

-- The daily limits (design §10) read recent rows by each key.
CREATE INDEX ix_grievance_device ON support.grievances (device_key, created_at) WHERE device_key IS NOT NULL;
CREATE INDEX ix_grievance_ip ON support.grievances (ip_key, created_at) WHERE ip_key IS NOT NULL;
CREATE INDEX ix_grievance_user ON support.grievances (user_id, created_at) WHERE user_id IS NOT NULL;
CREATE INDEX ix_grievance_created ON support.grievances (created_at);
-- The staff queue's SLA filter (API-90.21) and the retention job.
CREATE INDEX ix_grievance_open_due ON support.grievances (resolve_by) WHERE decided_at IS NULL;
CREATE INDEX ix_grievance_decided ON support.grievances (decided_at)
  WHERE decided_at IS NOT NULL AND personal_data_removed_at IS NULL;

-- Append-only: every status change, with who made it. No contact, description or note (S-7).
CREATE TABLE support.grievance_history (
  id            uuid PRIMARY KEY,
  grievance_id  uuid NOT NULL REFERENCES support.grievances (id),
  from_status   text,
  to_status     text NOT NULL,
  actor_user_id uuid,
  created_at    timestamptz NOT NULL
);
CREATE INDEX ix_grievance_history ON support.grievance_history (grievance_id, created_at);

-- Failed status lookups (S-2): counted per ticket, per IP key and per contact hash, an hour back. Rows older than a
-- day are deleted by the retention job.
CREATE TABLE support.grievance_lookup_failures (
  id            uuid PRIMARY KEY,
  ticket_number text NOT NULL,
  ip_key        bytea,
  contact_hash  bytea NOT NULL,
  failed_at     timestamptz NOT NULL
);
CREATE INDEX ix_glf_ticket ON support.grievance_lookup_failures (ticket_number, failed_at);
CREATE INDEX ix_glf_ip ON support.grievance_lookup_failures (ip_key, failed_at) WHERE ip_key IS NOT NULL;
CREATE INDEX ix_glf_contact ON support.grievance_lookup_failures (contact_hash, failed_at);
