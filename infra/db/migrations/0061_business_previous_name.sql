-- ST-053 slice b0b (design Docs/design/ST-053-provider-dashboard.md §21.3, §24; DEC-056; security review ST-053 S-24):
-- the names a business had before its last approved rename, for staff. The audit rows of a rename hold field codes
-- only (§22.4), so without these columns the replaced name would be kept nowhere.
-- Listed for the 03 §2/§3.2 update in ST-086:
--   businesses.previous_display_name, previous_display_name_kn  the public names a staff APPROVE replaced; a later
--     approved rename overwrites them, so only the last pair is kept. Staff-only: never in a provider or public answer.
--   businesses.previous_name_replaced_at  when that APPROVE committed.

ALTER TABLE provider.businesses
  ADD COLUMN previous_display_name text
    CONSTRAINT ck_business_previous_name_length CHECK (char_length(previous_display_name) BETWEEN 2 AND 120),
  ADD COLUMN previous_display_name_kn text
    CONSTRAINT ck_business_previous_name_kn_length CHECK (char_length(previous_display_name_kn) <= 120),
  ADD COLUMN previous_name_replaced_at timestamptz,
  -- The English name and the time are set together; a Kannada name is kept only with them (it may have had none).
  ADD CONSTRAINT ck_business_previous_name_together
    CHECK (num_nulls(previous_display_name, previous_name_replaced_at) IN (0, 2)
           AND (previous_display_name_kn IS NULL OR previous_display_name IS NOT NULL));
