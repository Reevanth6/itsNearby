-- ST-071 (RPT-01, RPT-02; design Docs/design/ST-071-reports.md; DEC-093): "Report wrong info" and its staff queue, in
-- the Trust module's own schema.
--   report_cases       people's reports of one thing: a shop or one of its items, and a reason. No reporter and no
--   text.
--                      staff_from is the moment the case is the staff's (ahead: it is with the shop). A round is open
--                      while shop_asked_at is set and shop_answered_at isn't: only then may the shop answer.
--   reports            one for each person in a case. The keys are HMACs made with the case's id, so they match nothing
--                      elsewhere; no account is ever kept. Keys go after 90 days, texts after their case
--                      (ReportRetentionJob).
--   report_case_events what was asked, answered and decided, for staff. No one is named; the audit log names staff.
--   report_attempts    what the day's limits count: keys and a time, tied to no report. Rows go after a day.
-- Departures from 03 §3.6 are in the design (§9), for ST-086.

CREATE SCHEMA IF NOT EXISTS trust;

CREATE TABLE trust.report_cases (
  id                 uuid PRIMARY KEY,
  business_id        uuid NOT NULL,
  branch_id          uuid NOT NULL,
  offer_id           uuid,
  offer_title        text,
  subject_id         uuid NOT NULL GENERATED ALWAYS AS (coalesce(offer_id, branch_id)) STORED,
  reason             text NOT NULL CONSTRAINT ck_report_case_reason CHECK (reason IN (
                       'WRONG_PHONE','WRONG_LOCATION','WRONG_COVERAGE','WRONG_HOURS','PERMANENTLY_CLOSED',
                       'WRONG_PRICE','WRONG_STOCK','SUSPICIOUS_BEHAVIOR','OTHER')),
  status             text NOT NULL DEFAULT 'OPEN' CONSTRAINT ck_report_case_status CHECK (status IN ('OPEN','CLOSED')),
  people             integer NOT NULL CONSTRAINT ck_report_case_people CHECK (people >= 1),
  last_reported_at   timestamptz NOT NULL,
  shop_asked_at      timestamptz,
  is_asked_by_staff  boolean NOT NULL DEFAULT false,
  shop_answer        text CONSTRAINT ck_report_case_answer CHECK (shop_answer IN ('FIXED','RIGHT')),
  shop_answered_at   timestamptz,
  staff_from         timestamptz NOT NULL,
  staff_due_at       timestamptz NOT NULL,
  outcome            text CONSTRAINT ck_report_case_outcome CHECK (outcome IN (
                       'SHOP_FIXED','SHOP_SAYS_RIGHT','NOTHING_WRONG','FIXED','STAFF_ACTED','NOT_GENUINE')),
  closed_at          timestamptz,
  created_at         timestamptz NOT NULL,
  version            integer NOT NULL DEFAULT 1,
  CONSTRAINT ck_report_case_offer_whole CHECK ((offer_id IS NULL) = (offer_title IS NULL)),
  CONSTRAINT ck_report_case_answer_whole CHECK ((shop_answer IS NULL) = (shop_answered_at IS NULL)),
  CONSTRAINT ck_report_case_answer_asked CHECK (shop_answer IS NULL OR shop_asked_at IS NOT NULL),
  -- DEC-093 item 2: the shop is never asked about these.
  CONSTRAINT ck_report_case_staff_only
    CHECK (reason NOT IN ('SUSPICIOUS_BEHAVIOR','OTHER') OR shop_asked_at IS NULL),
  CONSTRAINT ck_report_case_closed_whole
    CHECK ((status = 'CLOSED') = (closed_at IS NOT NULL) AND (closed_at IS NULL) = (outcome IS NULL))
);

CREATE UNIQUE INDEX ux_report_case_open ON trust.report_cases (subject_id, reason) WHERE status = 'OPEN';
-- Intake reads a subject's latest case; the branch's day of new cases is counted.
CREATE INDEX ix_report_case_subject ON trust.report_cases (subject_id, reason, created_at DESC);
CREATE INDEX ix_report_case_branch ON trust.report_cases (branch_id, created_at);
CREATE INDEX ix_report_case_business_open ON trust.report_cases (business_id) WHERE status = 'OPEN';
CREATE INDEX ix_report_case_queue ON trust.report_cases (staff_due_at, id) WHERE status = 'OPEN';
CREATE INDEX ix_report_case_closed ON trust.report_cases (closed_at DESC, id DESC) WHERE status = 'CLOSED';

CREATE TABLE trust.reports (
  id            uuid PRIMARY KEY,
  case_id       uuid NOT NULL REFERENCES trust.report_cases (id) ON DELETE CASCADE,
  reporter_key  bytea,
  network_key   bytea,
  details_enc   bytea,
  key_version   smallint,
  reported_at   timestamptz NOT NULL,
  CONSTRAINT ck_report_details_whole CHECK ((details_enc IS NULL) = (key_version IS NULL))
);
CREATE UNIQUE INDEX ux_report_reporter ON trust.reports (case_id, reporter_key) WHERE reporter_key IS NOT NULL;
CREATE INDEX ix_report_case_time ON trust.reports (case_id, reported_at);
CREATE INDEX ix_report_kept ON trust.reports (reported_at)
  WHERE reporter_key IS NOT NULL OR network_key IS NOT NULL OR details_enc IS NOT NULL;

CREATE TABLE trust.report_case_events (
  id          uuid PRIMARY KEY,
  -- The order they were written in: one report can write two at one moment, and neither the time nor the id tells which
  -- came first. All of a case's are written under its row's lock, so their numbers follow what happened.
  position    bigint GENERATED ALWAYS AS IDENTITY,
  case_id     uuid NOT NULL REFERENCES trust.report_cases (id) ON DELETE CASCADE,
  kind        text NOT NULL CONSTRAINT ck_report_event_kind CHECK (kind IN (
                'SHOP_ASKED','STAFF_ASKED_SHOP','SHOP_ANSWERED','REOPENED','STAFF_CLOSED')),
  code        text,
  note_enc    bytea,
  key_version smallint,
  created_at  timestamptz NOT NULL,
  CONSTRAINT ck_report_event_note_whole CHECK ((note_enc IS NULL) = (key_version IS NULL))
);
CREATE INDEX ix_report_event_case ON trust.report_case_events (case_id, position);
CREATE INDEX ix_report_event_note ON trust.report_case_events (created_at) WHERE note_enc IS NOT NULL;

CREATE TABLE trust.report_attempts (
  id          uuid PRIMARY KEY,
  device_key  bytea,
  network_key bytea,
  is_fraud    boolean NOT NULL,
  created_at  timestamptz NOT NULL
);
CREATE INDEX ix_report_attempt_device ON trust.report_attempts (device_key, created_at) WHERE device_key IS NOT NULL;
CREATE INDEX ix_report_attempt_network ON trust.report_attempts (network_key, created_at) WHERE network_key IS NOT NULL;
CREATE INDEX ix_report_attempt_created ON trust.report_attempts (created_at);
