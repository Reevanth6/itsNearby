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
