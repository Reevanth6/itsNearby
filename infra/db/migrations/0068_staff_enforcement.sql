-- ST-081 slice 2 (design Docs/design/ST-081-find-and-suspend.md §4; DEC-076; OPS-01.3): what a business was when staff
-- suspended it, so that lifting the suspension puts it back: a shop closed for repairs must not come back as open.
-- suspension_reason (0032, unused until now) holds the staff's reason code, which no provider answer or event carries.
-- Additive: the previous release writes none of these, and nothing but SQL has suspended a business before this file.
ALTER TABLE provider.businesses
  ADD COLUMN suspended_from_status text CONSTRAINT ck_business_suspended_from_status CHECK (
    suspended_from_status IN ('ACTIVE', 'TEMPORARILY_CLOSED', 'PERMANENTLY_CLOSED')),
  ADD COLUMN suspended_from_reason_code text,
  ADD COLUMN suspended_from_reopens_on date;

UPDATE provider.businesses SET suspended_from_status = 'ACTIVE' WHERE operational_status = 'SUSPENDED';

ALTER TABLE provider.businesses
  ADD CONSTRAINT ck_business_suspended_from CHECK (
    (operational_status = 'SUSPENDED') = (suspended_from_status IS NOT NULL)
    AND (suspended_from_status IS NOT NULL
         OR (suspended_from_reason_code IS NULL AND suspended_from_reopens_on IS NULL)));

-- §3: one row each time an admin looks a phone number up, to count at most 60 an hour. Who asked and whom it found,
-- never the number. Rows older than a day are deleted hourly (identity.retention-cleanup); the audit row stays.
CREATE TABLE identity.staff_user_lookups (
  id            uuid PRIMARY KEY,
  staff_user_id uuid NOT NULL REFERENCES identity.users(id),
  found_user_id uuid REFERENCES identity.users(id),
  looked_up_at  timestamptz NOT NULL
);
CREATE INDEX ix_staff_user_lookups_staff ON identity.staff_user_lookups(staff_user_id, looked_up_at);
CREATE INDEX ix_staff_user_lookups_time ON identity.staff_user_lookups(looked_up_at);
