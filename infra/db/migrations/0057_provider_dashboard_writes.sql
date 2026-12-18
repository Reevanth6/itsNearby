-- ST-053 slice a2 (design Docs/design/ST-053-provider-dashboard.md §14, DEC-054; architect F5, F6; security
-- review ST-053 S-3, S-6, S-7): what the provider's hours, live-status, operational-status and contact writes need
-- beyond 03 §3.2. Listed for the 03 §2/§3.2 update in ST-086:
--   businesses.operational_reason_code  the code an owner gave for the last operational change (API-40.15), from a
--                                       list, never free text (S-7); NULL until a change is made through the API.
--   businesses.reopens_on               the date a temporarily closed business says it reopens (01 §4.6): shown,
--                                       never acted on by itself (DEC-054 item 3). Every write of
--                                       operational_status (a later staff SUSPEND included) must set or clear it
--                                       too, or ck_business_reopens_on refuses the write.
--   live_status_history.cleared_reason  why a status left the current table: REPLACED by a new set, or cleared by
--                                       the PROVIDER (SM-11 as amended by DEC-054: no EXPIRED sweep in R0).
--   provider.live_status_write_counts   S-6's 30 live-status changes a branch an hour, counted in the database so
--                                       every API replica shares it (CS-46): one row a branch, its current hour.
--   branch_contacts.is_public on EMAIL  security S-3 (ST-041 S-5): an email is public only by the owner's choice.

ALTER TABLE provider.businesses
  ADD COLUMN operational_reason_code text CONSTRAINT ck_business_operational_reason CHECK (
    operational_reason_code IN ('REOPENED', 'RENOVATION', 'HOLIDAY', 'SEASONAL', 'PERSONAL', 'CLOSED_BY_OWNER',
                                'MOVED', 'OTHER')),
  ADD COLUMN reopens_on date,
  -- Only a temporary closure has a reopening date; a write that moves the status elsewhere clears it.
  ADD CONSTRAINT ck_business_reopens_on CHECK (reopens_on IS NULL OR operational_status = 'TEMPORARILY_CLOSED');

-- Rows written before this file (tests only: nothing wrote the table) have no reason; NULL passes the check.
ALTER TABLE provider.live_status_history
  ADD CONSTRAINT ck_live_history_cleared_reason CHECK (cleared_reason IN ('REPLACED', 'PROVIDER'));

CREATE TABLE provider.live_status_write_counts (
  branch_id    uuid PRIMARY KEY REFERENCES provider.branches(id),
  window_start timestamptz NOT NULL,
  writes       integer NOT NULL CONSTRAINT ck_live_status_writes_positive CHECK (writes > 0));

-- Nothing is live yet (S-3), so no public email is lost; the touch trigger moves each row's version.
UPDATE provider.branch_contacts SET is_public = false WHERE kind = 'EMAIL' AND is_public;
