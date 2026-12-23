-- ST-064 slice 0 (DEC-078; design Docs/design/ST-064-category-rules.md §3): the categories no business can enter yet,
-- because the rule 08 §5 sets for them isn't built: a credential to check (Q2, Q5, Q8, Q9, Q11), individuals who wait
-- for R1's ID checks (Q6), or a label we don't show (Q13); and banks, which only we list (Q11). NULL inherits
-- (08 §1.6); the platform default is open, so the default-complete check gains the column. Opening one later is an
-- UPDATE of its row, not code.
-- Customers still see these categories; a listing already in one stays. 0068 is ST-081's, on its own branch.

ALTER TABLE taxonomy.category_profiles ADD COLUMN is_closed_to_businesses boolean;
UPDATE taxonomy.category_profiles SET is_closed_to_businesses = false WHERE category_id IS NULL;
ALTER TABLE taxonomy.category_profiles DROP CONSTRAINT ck_category_profiles_default_complete;
ALTER TABLE taxonomy.category_profiles ADD CONSTRAINT ck_category_profiles_default_complete
  CHECK (category_id IS NOT NULL OR (
    typical_location_type IS NOT NULL AND allowed_location_types IS NOT NULL AND allowed_price_types IS NOT NULL
    AND required_credential IS NOT NULL AND is_stock_tracked IS NOT NULL AND is_restricted IS NOT NULL
    AND is_directory_only IS NOT NULL AND are_reviews_enabled IS NOT NULL AND review_dimensions IS NOT NULL
    AND are_promotions_allowed IS NOT NULL AND are_batches_allowed IS NOT NULL
    AND is_closed_to_businesses IS NOT NULL));

-- 0015 gives each of these a profile row of its own; the six kinds of doctor inherit from Clinics & doctors.
UPDATE taxonomy.category_profiles profile SET is_closed_to_businesses = true
FROM taxonomy.categories category
WHERE category.id = profile.category_id AND category.slug IN (
  'clinics-doctors', 'hospitals-nursing-homes', 'ayush',                                       -- Q2
  'real-estate-agents',                                                                        -- Q5
  'home-tutors', 'babysitters-nannies', 'elder-care-attendants', 'maids-housekeeping', 'cooks',
  'personal-drivers',                                                                          -- Q6
  'spa-massage',                                                                               -- Q8
  'home-made-food-tiffin',                                                                     -- Q9
  'money-exchange', 'gold-loan', 'banks-atms',                                                 -- Q11
  'rto-documentation-agents', 'documentation-agents');                                         -- Q13
