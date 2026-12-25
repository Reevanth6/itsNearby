-- ST-110 (RENT-01, RENT-02, DEC-085; design Docs/design/ST-110-rental-offers.md): the four rental categories. Their
-- offers carry a rent per hour, day, week or month (the price's unit, 08 G-1), so only the two price types that take a
-- unit, and these details, none required. A category is a rental when it defines `rental_min_period`; making another
-- one a rental is a row here, not code. PG and co-living wait for ST-114.

UPDATE taxonomy.category_profiles profile SET allowed_price_types = '{FIXED,STARTING_AT}'
FROM taxonomy.categories category
WHERE category.id = profile.category_id AND category.slug IN (
  'self-drive-rentals', 'furniture-appliance-rental', 'costume-ethnic-wear-rental', 'event-equipment-rental');

-- Ids follow 0015: the category's catalog number × 100 + the position; the number is its id's last twelve digits.
INSERT INTO taxonomy.attribute_definitions (id, category_id, key, data_type, enum_values, enum_labels_en,
  enum_labels_kn, label_en, label_kn)
SELECT ('0193b100-0000-7000-8000-'
        || lpad((right(category.id::text, 12)::bigint * 100 + detail.position)::text, 12, '0'))::uuid,
  category.id, detail.key, detail.data_type, detail.codes, detail.codes_en, detail.codes_kn, detail.label_en,
  detail.label_kn
FROM taxonomy.categories category
CROSS JOIN (VALUES
  (1, 'rental_min', 'NUMBER', NULL::text[], NULL::text[], NULL::text[], 'Shortest rental', 'ಕನಿಷ್ಠ ಬಾಡಿಗೆ ಅವಧಿ'),
  (2, 'rental_min_period', 'ENUM', '{HOUR,DAY,WEEK,MONTH}', '{Hours,Days,Weeks,Months}', '{ಗಂಟೆ,ದಿನ,ವಾರ,ತಿಂಗಳು}',
   'Shortest rental, counted in', 'ಕನಿಷ್ಠ ಅವಧಿಯ ಅಳತೆ'),
  (3, 'rental_deposit', 'TEXT', NULL, NULL, NULL, 'Deposit', 'ಠೇವಣಿ'),
  (4, 'rental_driving_licence', 'BOOLEAN', NULL, NULL, NULL, 'Driving licence', 'ಚಾಲನಾ ಪರವಾನಗಿ'),
  (5, 'rental_id_proof', 'BOOLEAN', NULL, NULL, NULL, 'ID proof', 'ಗುರುತಿನ ಪುರಾವೆ'),
  (6, 'rental_address_proof', 'BOOLEAN', NULL, NULL, NULL, 'Address proof', 'ವಿಳಾಸದ ಪುರಾವೆ'),
  (7, 'rental_bring', 'TEXT', NULL, NULL, NULL, 'Anything else to bring', 'ತರಬೇಕಾದ ಇತರೆ')
) AS detail(position, key, data_type, codes, codes_en, codes_kn, label_en, label_kn)
WHERE category.slug IN (
  'self-drive-rentals', 'furniture-appliance-rental', 'costume-ethnic-wear-rental', 'event-equipment-rental');
