-- Flexible taxonomy (product owner, 2026-11-27): category clusters are admin-managed data, not a fixed CHECK list.
-- Replaces the 5-value CHECK on taxonomy.categories.cluster (03 §3.3) with a reference table. See ReqSec/08.
CREATE TABLE taxonomy.clusters (
  code        text PRIMARY KEY CHECK (code ~ '^[A-Z][A-Z0-9_]{2,40}$'),
  name_en     text NOT NULL CHECK (char_length(name_en) BETWEEN 2 AND 80),
  name_kn     text,
  sort_order  int NOT NULL DEFAULT 0,
  is_active   boolean NOT NULL DEFAULT true,
  is_restricted boolean NOT NULL DEFAULT false,   -- needs extra verification/policy before listing (08 §3)
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), version integer NOT NULL DEFAULT 1);
CREATE TRIGGER trg_clusters_touch BEFORE UPDATE ON taxonomy.clusters FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

INSERT INTO taxonomy.clusters (code, name_en, name_kn, sort_order, is_restricted) VALUES
 ('HOME_SERVICES',        'Home services',                 'ಗೃಹ ಸೇವೆಗಳು',               1,  false),
 ('APPLIANCE_REPAIR',     'Appliance & electronics repair', 'ಉಪಕರಣ ದುರಸ್ತಿ',              2,  false),
 ('ELECTRICAL_HARDWARE',  'Electrical, hardware & building','ವಿದ್ಯುತ್ ಮತ್ತು ಹಾರ್ಡ್‌ವೇರ್',     3,  false),
 ('EVERYDAY_RETAIL',      'Groceries & daily needs',       'ದಿನಸಿ ಮತ್ತು ದೈನಂದಿನ ಅಗತ್ಯಗಳು',  4,  false),
 ('CLASSES_LEARNING',     'Classes & learning',            'ತರಗತಿಗಳು ಮತ್ತು ಕಲಿಕೆ',          5,  false),
 ('CLOTHING_TEXTILES',    'Clothing & textiles',           'ಬಟ್ಟೆ ಮತ್ತು ಜವಳಿ',             6,  false),
 ('FOOD_DINING',          'Food & dining',                 'ಆಹಾರ ಮತ್ತು ಊಟ',               7,  false),
 ('BEAUTY_WELLNESS',      'Beauty & wellness',             'ಸೌಂದರ್ಯ ಮತ್ತು ಸ್ವಾಸ್ಥ್ಯ',        8,  false),
 ('HEALTH_MEDICAL',       'Health & medical',              'ಆರೋಗ್ಯ ಮತ್ತು ವೈದ್ಯಕೀಯ',         9,  true),
 ('AUTOMOTIVE',           'Vehicles & automotive',         'ವಾಹನ ಸೇವೆಗಳು',               10, false),
 ('ELECTRONICS_MOBILE',   'Mobiles, computers & electronics','ಮೊಬೈಲ್ ಮತ್ತು ಎಲೆಕ್ಟ್ರಾನಿಕ್ಸ್',   11, false),
 ('FURNITURE_HOME',       'Furniture & home décor',        'ಪೀಠೋಪಕರಣ ಮತ್ತು ಗೃಹಾಲಂಕಾರ',      12, false),
 ('JEWELLERY_ACCESSORIES','Jewellery, watches & accessories','ಆಭರಣ ಮತ್ತು ಪರಿಕರಗಳು',         13, false),
 ('EVENTS_OCCASIONS',     'Events, weddings & occasions',  'ಕಾರ್ಯಕ್ರಮ ಮತ್ತು ಮದುವೆ ಸೇವೆಗಳು',  14, false),
 ('RELIGIOUS_CULTURAL',   'Religious & cultural services', 'ಧಾರ್ಮಿಕ ಮತ್ತು ಸಾಂಸ್ಕೃತಿಕ ಸೇವೆಗಳು', 15, false),
 ('PROFESSIONAL_SERVICES','Professional & business services','ವೃತ್ತಿಪರ ಸೇವೆಗಳು',             16, true),
 ('PRINTING_STATIONERY',  'Printing, stationery & books',  'ಮುದ್ರಣ ಮತ್ತು ಲೇಖನ ಸಾಮಗ್ರಿ',       17, false),
 ('PETS',                 'Pets & animals',                'ಸಾಕುಪ್ರಾಣಿಗಳು',               18, false),
 ('SPORTS_FITNESS',       'Sports & fitness',              'ಕ್ರೀಡೆ ಮತ್ತು ಫಿಟ್‌ನೆಸ್',          19, false),
 ('TRAVEL_TRANSPORT',     'Travel, transport & logistics', 'ಪ್ರಯಾಣ ಮತ್ತು ಸಾರಿಗೆ',          20, false),
 ('CARE_DOMESTIC',        'Childcare, eldercare & domestic help','ಮಕ್ಕಳ, ಹಿರಿಯರ ಆರೈಕೆ ಮತ್ತು ಮನೆಗೆಲಸ', 21, true),
 ('STAY_RENTALS',         'PGs, stays & rentals',          'ಪಿಜಿ, ವಸತಿ ಮತ್ತು ಬಾಡಿಗೆ',        22, false),
 ('GARDEN_AGRI',          'Garden, plants & agriculture',  'ತೋಟ, ಸಸ್ಯ ಮತ್ತು ಕೃಷಿ',         23, false),
 ('HOBBIES_GIFTS',        'Toys, hobbies & gifts',         'ಆಟಿಕೆ, ಹವ್ಯಾಸ ಮತ್ತು ಉಡುಗೊರೆ',    24, false),
 ('FINANCE',              'Banking & finance',             'ಬ್ಯಾಂಕಿಂಗ್ ಮತ್ತು ಹಣಕಾಸು',        25, true),
 ('OTHER',                'Other',                         'ಇತರೆ',                      99, false);

ALTER TABLE taxonomy.categories DROP CONSTRAINT IF EXISTS categories_cluster_check;
ALTER TABLE taxonomy.categories
  ADD CONSTRAINT fk_categories_cluster FOREIGN KEY (cluster) REFERENCES taxonomy.clusters(code);
