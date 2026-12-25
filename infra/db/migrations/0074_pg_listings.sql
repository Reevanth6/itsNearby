-- ST-114 (RENT-05, 08 §5 Q5, DEC-077, DEC-091; design Docs/design/ST-114-pg-listings.md): PGs, hostels, co-living and
-- service apartments list the kinds of room they have, each once, as rentals (migration 0070). Never one room.

-- PGs took no offers until their rule existed. It does now: StayRules, in Catalog. Rent by the day, week or month.
UPDATE taxonomy.category_profiles profile
SET allowed_price_types = '{FIXED,STARTING_AT}',
    is_restricted = CASE WHEN category.slug = 'pg-hostels' THEN false ELSE profile.is_restricted END
FROM taxonomy.categories category
WHERE category.id = profile.category_id AND category.slug IN ('pg-hostels', 'service-apartments-guest-houses');

-- "co living" found nothing.
UPDATE taxonomy.category_translations translation
SET name = CASE translation.locale WHEN 'en' THEN 'PG, hostels & co-living' ELSE 'ಪಿಜಿ, ಹಾಸ್ಟೆಲ್ ಮತ್ತು ಕೋ-ಲಿವಿಂಗ್' END
FROM taxonomy.categories category
WHERE category.id = translation.category_id AND category.slug = 'pg-hostels' AND translation.locale IN ('en', 'kn');
INSERT INTO taxonomy.category_aliases (id, category_id, locale, alias, normalized_alias, source)
SELECT ('0193b300-0000-7000-8000-' || lpad((10 + alias.position)::text, 12, '0'))::uuid, category.id, 'en', alias.text,
  alias.text, 'CURATED'
FROM taxonomy.categories category
CROSS JOIN unnest(ARRAY['co living', 'coliving', 'pg hostels']) WITH ORDINALITY AS alias(text, position)
WHERE category.slug = 'pg-hostels'
ON CONFLICT (locale, normalized_alias, category_id) DO NOTHING;

-- Ids follow 0015: the category's catalog number × 100 + the position; the number is its id's last twelve digits.
-- `rental_min_period` makes it a rental, here without hours; `stay_food` makes it a stay (StayCategories).
INSERT INTO taxonomy.attribute_definitions (id, category_id, key, data_type, enum_values, enum_labels_en,
  enum_labels_kn, is_required, label_en, label_kn)
SELECT ('0193b100-0000-7000-8000-'
        || lpad((right(category.id::text, 12)::bigint * 100 + detail.position)::text, 12, '0'))::uuid,
  category.id, detail.key, detail.data_type, detail.codes, detail.codes_en, detail.codes_kn, detail.is_required,
  detail.label_en, detail.label_kn
FROM taxonomy.categories category
JOIN (VALUES
  (1, 'rental_min', 'NUMBER', NULL::text[], NULL::text[], NULL::text[], false, 'Shortest stay', 'ಕನಿಷ್ಠ ವಾಸ', false),
  (2, 'rental_min_period', 'ENUM', '{DAY,WEEK,MONTH}', '{Days,Weeks,Months}', '{ದಿನ,ವಾರ,ತಿಂಗಳು}', false,
   'Shortest stay, counted in', 'ಕನಿಷ್ಠ ವಾಸದ ಅಳತೆ', false),
  (3, 'rental_deposit', 'TEXT', NULL, NULL, NULL, false, 'Deposit', 'ಠೇವಣಿ', false),
  (5, 'rental_id_proof', 'BOOLEAN', NULL, NULL, NULL, false, 'ID proof', 'ಗುರುತಿನ ಪುರಾವೆ', false),
  (6, 'rental_address_proof', 'BOOLEAN', NULL, NULL, NULL, false, 'Address proof', 'ವಿಳಾಸದ ಪುರಾವೆ', false),
  (7, 'rental_bring', 'TEXT', NULL, NULL, NULL, false, 'Anything else to bring', 'ತರಬೇಕಾದ ಇತರೆ', false),
  (11, 'stay_sharing', 'ENUM', '{SINGLE,DOUBLE,TRIPLE,FOUR_OR_MORE}', '{Single,Double,Triple,Four or more}',
   '{ಒಬ್ಬರು,ಇಬ್ಬರು,ಮೂವರು,ನಾಲ್ವರು ಅಥವಾ ಹೆಚ್ಚು}', true, 'Sharing', 'ಹಂಚಿಕೆ', true),
  (12, 'stay_for', 'ENUM', '{WOMEN,MEN,ANYONE}', '{Women,Men,Anyone}', '{ಮಹಿಳೆಯರು,ಪುರುಷರು,ಯಾರಾದರೂ}', true,
   'Who can stay', 'ಯಾರು ಉಳಿಯಬಹುದು', true),
  (21, 'stay_food', 'BOOLEAN', NULL, NULL, NULL, false, 'Food', 'ಊಟ', false),
  (22, 'stay_wifi', 'BOOLEAN', NULL, NULL, NULL, false, 'Wi-Fi', 'ವೈ-ಫೈ', false),
  (23, 'stay_ac', 'BOOLEAN', NULL, NULL, NULL, false, 'AC', 'ಎಸಿ', false),
  (24, 'stay_attached_bathroom', 'BOOLEAN', NULL, NULL, NULL, false, 'Attached bathroom', 'ಪ್ರತ್ಯೇಕ ಸ್ನಾನಗೃಹ', false),
  (25, 'stay_laundry', 'BOOLEAN', NULL, NULL, NULL, false, 'Laundry', 'ಬಟ್ಟೆ ಒಗೆಯುವ ಸೇವೆ', false),
  (26, 'stay_housekeeping', 'BOOLEAN', NULL, NULL, NULL, false, 'Housekeeping', 'ಸ್ವಚ್ಛತಾ ಸೇವೆ', false)
) AS detail(position, key, data_type, codes, codes_en, codes_kn, is_required, label_en, label_kn, is_pg_only)
  ON category.slug = 'pg-hostels'
     OR (category.slug = 'service-apartments-guest-houses' AND NOT detail.is_pg_only);

-- "PG on rent" and "double sharing on rent" (migration 0073).
INSERT INTO taxonomy.category_rented_items (id, category_id, locale, term_normalized, is_home)
SELECT ('0193b200-0000-7000-8000-'
        || lpad((right(category.id::text, 12)::bigint * 100 + 50 + item.position)::text, 12, '0'))::uuid,
  category.id, 'en', item.term, true
FROM taxonomy.categories category
CROSS JOIN unnest(ARRAY['pg', 'pg room', 'hostel', 'sharing room', 'double sharing', 'triple sharing', 'co living'])
  WITH ORDINALITY AS item(term, position)
WHERE category.slug = 'pg-hostels'
ON CONFLICT (category_id, locale, term_normalized) DO NOTHING;
