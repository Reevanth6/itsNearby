-- ST-023, DEC-010 §1, DEC-011 §5: the ReqSec/08 §3 launch catalog, in the 08 §1.3 hierarchy (cluster → category
-- → sub-category). Every category gets its kind, English and Kannada names, aliases and the behaviour profile of
-- 08 §2/§5; attributes and freshness windows only for the 08 §2 examples (sarees, classes, groceries stock).
-- Kannada names and aliases are drafts: a native speaker reviews them before launch (DEC-010 §1, NFR-11).
-- Build defaults (provisional, DEC-012): admins change all of it later (OPS-01, API-90.10).
--
-- Rules for what 08 §3 lists (DEC-011 §5, DEC-012):
-- - An item listed in two clusters ("also 3.19"), or twice under different names, is one category in its first
--   cluster; the other name is an alias.
-- - The §3.26 blocked items, loan agents (Q11) and animal breeders (Q12) get no category.
-- - Examples in parentheses ("Fans (ceiling, table, …)") are aliases. Bold groups in 3.5 and "Sarees" in 3.6 are
--   categories whose items are sub-categories; "Clinics & doctors" lists its specialities as sub-categories.
--
-- The four seeded roots (Home services, Electrical & hardware, Appliance repair, Everyday retail) were really
-- clusters. Their children keep their ids and become root categories of their cluster; the old roots are
-- deactivated, not deleted, so their ids never point at something else.

-- Behaviour profiles by 08 §2/§5 rule. NULL fields inherit from the parent category, then (is_restricted only) the
-- cluster, then the platform default (DEC-010 §2).
CREATE TEMPORARY TABLE catalog_profile_template (
  key text PRIMARY KEY,
  typical_location_type text, allowed_location_types text[], allowed_price_types text[], required_credential text,
  is_stock_tracked boolean, is_restricted boolean, is_directory_only boolean, are_reviews_enabled boolean,
  review_dimensions text[], are_promotions_allowed boolean
) ON COMMIT DROP;

INSERT INTO catalog_profile_template VALUES
 -- Location and stock by 08 §3 legend: SA service-area, HY hybrid, SF storefront; P product, S service, M mixed.
 ('SA', 'SERVICE_AREA_ONLY', NULL, NULL, NULL, false, NULL, NULL, NULL, '{punctuality,price_fairness}', NULL),
 ('HY', 'HYBRID', NULL, NULL, NULL, false, NULL, NULL, NULL, '{punctuality,price_fairness}', NULL),
 ('SF_P', 'STOREFRONT', NULL, NULL, NULL, true, NULL, NULL, NULL, NULL, NULL),
 ('SF_S', 'STOREFRONT', NULL, NULL, NULL, false, NULL, NULL, NULL, NULL, NULL),
 -- 08 §2 example: classes are hybrid and reviewed on teaching quality and punctuality.
 ('CLASS', 'HYBRID', NULL, NULL, NULL, false, NULL, NULL, NULL, '{teaching_quality,punctuality}', NULL),
 -- Q6: individual home tutors wait for ID verification (R1); tuition centres list now.
 ('HOME_TUTOR', 'SERVICE_AREA_ONLY', NULL, NULL, NULL, false, true, NULL, NULL, NULL, NULL),
 -- Q2: a medical registration number; consultation fees only as STARTING_AT; service review dimensions only.
 ('MEDICAL', 'STOREFRONT', NULL, '{STARTING_AT}', 'MEDICAL_REGISTRATION', false, true, NULL, NULL,
  '{waiting_time,staff_behaviour,cleanliness}', NULL),
 -- Q3: listed as a business; no per-medicine stock (prescription drugs), so stock is not tracked.
 ('PHARMACY', 'STOREFRONT', NULL, NULL, NULL, false, true, NULL, NULL, NULL, NULL),
 -- Q4 lawyers and notaries, Q11 banks: a directory entry with no prices, promotions, ratings or reviews.
 ('DIRECTORY', 'STOREFRONT', NULL, '{}', NULL, false, true, true, false, '{}', false),
 -- Q11: gold loan and money exchange only for RBI-regulated entities, as directory listings.
 ('DIRECTORY_RBI', 'STOREFRONT', NULL, '{}', 'RBI_REGISTRATION', false, true, true, false, '{}', false),
 -- Q5: real-estate agents need a RERA registration number.
 ('RERA', 'STOREFRONT', NULL, NULL, 'RERA_REGISTRATION', false, true, NULL, NULL, NULL, NULL),
 -- Q5: PGs and hostels list as businesses only, never single rooms.
 ('PG', 'STOREFRONT', NULL, NULL, NULL, false, true, NULL, NULL, NULL, NULL),
 -- Q8: spa and massage are storefront only, with a trade licence, and pre-moderated.
 ('SPA', 'STOREFRONT', '{STOREFRONT}', NULL, 'TRADE_LICENCE', false, true, NULL, NULL, NULL, NULL),
 -- Q9: home-made food needs an FSSAI registration or licence number.
 ('HOME_FOOD', 'SERVICE_AREA_ONLY', NULL, NULL, 'FSSAI_REGISTRATION', false, true, NULL, NULL, NULL, NULL),
 -- Q10 astrology and vastu: no outcome claims (moderation).
 ('NO_CLAIMS', 'HYBRID', NULL, NULL, NULL, false, true, NULL, NULL, NULL, NULL),
 -- Q13 RTO and document agents: shown with "Not a government office".
 ('NOT_GOVERNMENT', 'STOREFRONT', NULL, NULL, NULL, false, true, NULL, NULL, NULL, NULL),
 -- Q14 funeral and last rites: no promotions or sponsored placement.
 ('FUNERAL', 'SERVICE_AREA_ONLY', NULL, NULL, NULL, false, NULL, NULL, NULL, NULL, false),
 -- 3.16 is "restricted in part": its unmarked items are not restricted, although the cluster is.
 ('OPEN_OFFICE', 'STOREFRONT', NULL, NULL, NULL, false, false, NULL, NULL, NULL, NULL),
 -- Q7 pre-schools, day care and crèches: allowed, a licence optional ("Licence verified" when given). Not
 -- restricted, in whichever cluster they sit: Q6 (R1 with ID checks) covers individual carers, not centres.
 ('LICENCE_OPTIONAL', 'STOREFRONT', NULL, NULL, NULL, false, false, NULL, NULL, NULL, NULL);

-- One row per category. `number` is the id suffix and the order within the parent; the five categories seeded by
-- 0004 keep their numbers (11, 12, 21, 31, 41), which already come first in their clusters. `cluster` is set on
-- root categories; sub-categories take their root's. Aliases are 'locale:alias' separated by '; ', with locale
-- en, kn or kn-Latn (Kannada written in Latin letters).
CREATE TEMPORARY TABLE catalog_seed (
  number int PRIMARY KEY,
  slug text NOT NULL UNIQUE,
  parent_slug text,
  cluster text,
  kind text NOT NULL,
  profile text REFERENCES catalog_profile_template(key),
  name_en text NOT NULL,
  name_kn text NOT NULL,
  aliases text NOT NULL,
  CHECK ((parent_slug IS NULL) = (cluster IS NOT NULL))
) ON COMMIT DROP;

INSERT INTO catalog_seed VALUES
 -- 3.1 Home services (SA mostly)
 (11, 'plumbing', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Plumbing', 'ಕೊಳಾಯಿ',
  'en:plumber; en:pipe leakage; kn:ಪ್ಲಂಬರ್; kn-Latn:plumbar'),
 (12, 'electrician', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Electrician', 'ಎಲೆಕ್ಟ್ರಿಷಿಯನ್',
  'en:electrical repair; en:wiring repair; en:electrican; kn:ವಿದ್ಯುತ್ ರಿಪೇರಿ; kn:ಕರೆಂಟ್ ಕೆಲಸ; kn-Latn:current kelasa'),
 (1003, 'carpentry', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Carpentry', 'ಮರಗೆಲಸ',
  'en:carpenter; kn:ಬಡಗಿ; kn:ಕಾರ್ಪೆಂಟರ್; kn-Latn:badagi'),
 (1004, 'painting-wall-texture', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Painting & wall texture',
  'ಪೇಂಟಿಂಗ್ ಮತ್ತು ಗೋಡೆ ಟೆಕ್ಸ್ಚರ್', 'en:house painter; en:painter; kn:ಬಣ್ಣ ಹಚ್ಚುವುದು; kn:ಪೇಂಟರ್'),
 (1005, 'waterproofing-leakage-repair', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Waterproofing & leakage repair',
  'ವಾಟರ್‌ಪ್ರೂಫಿಂಗ್ ಮತ್ತು ಸೋರಿಕೆ ದುರಸ್ತಿ', 'en:roof leakage; en:seepage; kn:ಸೋರಿಕೆ ರಿಪೇರಿ; kn-Latn:sorike'),
 (1006, 'pest-control', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Pest control', 'ಕೀಟ ನಿಯಂತ್ರಣ',
  'en:termite control; en:cockroach control; kn:ಗೆದ್ದಲು ನಿಯಂತ್ರಣ; kn:ಪೆಸ್ಟ್ ಕಂಟ್ರೋಲ್'),
 (1007, 'home-deep-cleaning', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Home deep cleaning',
  'ಮನೆಯ ಸಂಪೂರ್ಣ ಸ್ವಚ್ಛತೆ', 'en:house cleaning; en:full home cleaning; kn:ಮನೆ ಸ್ವಚ್ಛತೆ; kn-Latn:mane cleaning'),
 (1008, 'bathroom-kitchen-cleaning', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Bathroom & kitchen cleaning',
  'ಸ್ನಾನಗೃಹ ಮತ್ತು ಅಡುಗೆಮನೆ ಸ್ವಚ್ಛತೆ', 'en:bathroom cleaning; en:kitchen cleaning; kn:ಬಾತ್‌ರೂಮ್ ಕ್ಲೀನಿಂಗ್'),
 (1009, 'sofa-carpet-mattress-cleaning', NULL, 'HOME_SERVICES', 'SERVICE', 'SA',
  'Sofa, carpet & mattress cleaning', 'ಸೋಫಾ, ಕಾರ್ಪೆಟ್ ಮತ್ತು ಹಾಸಿಗೆ ಸ್ವಚ್ಛತೆ',
  'en:sofa cleaning; en:carpet shampooing; kn:ಸೋಫಾ ಕ್ಲೀನಿಂಗ್'),
 (1010, 'water-tank-sump-cleaning', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Water tank & sump cleaning',
  'ನೀರಿನ ಟ್ಯಾಂಕ್ ಮತ್ತು ಸಂಪ್ ಸ್ವಚ್ಛತೆ', 'en:tank cleaning; en:sump cleaning; kn:ಸಂಪ್ ಕ್ಲೀನಿಂಗ್'),
 (1011, 'masonry-civil-repair', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Masonry & civil repair',
  'ಗಾರೆ ಮತ್ತು ಸಿವಿಲ್ ದುರಸ್ತಿ', 'en:mason; en:civil work; kn:ಮೇಸ್ತ್ರಿ; kn-Latn:gaare kelasa'),
 (1012, 'tiling-flooring', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Tiling & flooring', 'ಟೈಲ್ಸ್ ಮತ್ತು ನೆಲಹಾಸು ಕೆಲಸ',
  'en:tile fitting; en:flooring work; kn:ಟೈಲ್ಸ್ ಕೆಲಸ'),
 (1013, 'false-ceiling-pop', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'False ceiling & POP',
  'ಫಾಲ್ಸ್ ಸೀಲಿಂಗ್ ಮತ್ತು ಪಿಒಪಿ', 'en:gypsum ceiling; en:pop work'),
 (1014, 'modular-kitchen-interiors', NULL, 'HOME_SERVICES', 'SERVICE', 'HY', 'Modular kitchen & interiors',
  'ಮಾಡ್ಯುಲರ್ ಅಡುಗೆಮನೆ ಮತ್ತು ಒಳಾಂಗಣ', 'en:interior work; en:wardrobe; kn:ಇಂಟೀರಿಯರ್'),
 (1015, 'glass-aluminium-work', NULL, 'HOME_SERVICES', 'SERVICE', 'HY', 'Glass & aluminium work',
  'ಗಾಜು ಮತ್ತು ಅಲ್ಯೂಮಿನಿಯಂ ಕೆಲಸ', 'en:aluminium windows; en:glass partition; en:aluminum work'),
 (1016, 'welding-fabrication', NULL, 'HOME_SERVICES', 'SERVICE', 'HY', 'Welding & fabrication',
  'ವೆಲ್ಡಿಂಗ್ ಮತ್ತು ಫ್ಯಾಬ್ರಿಕೇಶನ್', 'en:gate welding; en:grill work; en:welder; kn:ಗ್ರಿಲ್ ಕೆಲಸ'),
 (1017, 'roofing-sheet-work', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Roofing & sheet work',
  'ಛಾವಣಿ ಮತ್ತು ಶೀಟ್ ಕೆಲಸ', 'en:roof sheet; en:shed work'),
 (1018, 'locksmith-key-duplication', NULL, 'HOME_SERVICES', 'SERVICE', 'HY', 'Locksmith & key duplication',
  'ಬೀಗ ರಿಪೇರಿ ಮತ್ತು ಕೀ ನಕಲು', 'en:key maker; en:duplicate key; kn:ಕೀ ಮಾಡುವವರು; kn-Latn:beega'),
 (1019, 'borewell-drilling-repair', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Borewell drilling & repair',
  'ಬೋರ್‌ವೆಲ್ ಕೊರೆಯುವಿಕೆ ಮತ್ತು ದುರಸ್ತಿ', 'en:bore well; kn:ಬೋರ್‌ವೆಲ್'),
 (1020, 'motor-pump-repair', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Motor & pump repair',
  'ಮೋಟಾರ್ ಮತ್ತು ಪಂಪ್ ದುರಸ್ತಿ', 'en:water pump repair; en:motor rewinding; kn:ಮೋಟಾರ್ ರಿಪೇರಿ'),
 (1021, 'gardening-landscaping', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Gardening & landscaping',
  'ತೋಟಗಾರಿಕೆ ಮತ್ತು ಭೂದೃಶ್ಯ ವಿನ್ಯಾಸ', 'en:gardener; en:landscaping; kn:ಮಾಲಿ; kn-Latn:maali'),
 (1022, 'packers-movers', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Packers & movers', 'ಪ್ಯಾಕರ್ಸ್ ಮತ್ತು ಮೂವರ್ಸ್',
  'en:house shifting; en:relocation; en:packers and movers; kn:ಮನೆ ಸ್ಥಳಾಂತರ'),
 (1023, 'home-sanitisation', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Home sanitisation', 'ಮನೆ ಸ್ಯಾನಿಟೈಸೇಶನ್',
  'en:sanitization; en:disinfection'),
 (1024, 'cctv-intercom-installation', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'CCTV & intercom installation',
  'ಸಿಸಿಟಿವಿ ಮತ್ತು ಇಂಟರ್‌ಕಾಮ್ ಅಳವಡಿಕೆ', 'en:cctv camera installation; en:video door phone'),
 (1025, 'inverter-ups-solar-installation', NULL, 'HOME_SERVICES', 'SERVICE', 'SA',
  'Inverter, UPS & solar installation', 'ಇನ್ವರ್ಟರ್, ಯುಪಿಎಸ್ ಮತ್ತು ಸೋಲಾರ್ ಅಳವಡಿಕೆ',
  'en:solar panel installation; en:ups installation'),
 (1026, 'gas-stove-lpg-pipeline-repair', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Gas stove & LPG pipeline repair',
  'ಗ್ಯಾಸ್ ಸ್ಟವ್ ಮತ್ತು ಎಲ್‌ಪಿಜಿ ಪೈಪ್‌ಲೈನ್ ದುರಸ್ತಿ', 'en:gas stove repair; en:gas leak; kn:ಗ್ಯಾಸ್ ಒಲೆ ರಿಪೇರಿ'),
 (1027, 'chimney-hob-cleaning', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Chimney & hob cleaning',
  'ಚಿಮಣಿ ಮತ್ತು ಹಾಬ್ ಸ್ವಚ್ಛತೆ', 'en:kitchen chimney cleaning'),
 (1028, 'curtains-blinds-mosquito-net-fitting', NULL, 'HOME_SERVICES', 'SERVICE', 'SA',
  'Curtains, blinds & mosquito-net fitting', 'ಪರದೆ, ಬ್ಲೈಂಡ್ಸ್ ಮತ್ತು ಸೊಳ್ಳೆ ಪರದೆ ಅಳವಡಿಕೆ',
  'en:mosquito net; en:curtain fitting; kn:ಸೊಳ್ಳೆ ಬಲೆ'),
 (1029, 'invisible-grills-safety-nets', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Invisible grills & safety nets',
  'ಇನ್ವಿಸಿಬಲ್ ಗ್ರಿಲ್ ಮತ್ತು ಸುರಕ್ಷತಾ ಬಲೆ', 'en:balcony safety net; en:pigeon net'),
 (1030, 'furniture-assembly-repair', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Furniture assembly & repair',
  'ಪೀಠೋಪಕರಣ ಜೋಡಣೆ ಮತ್ತು ದುರಸ್ತಿ', 'en:furniture repair'),
 (1031, 'handyman', NULL, 'HOME_SERVICES', 'SERVICE', 'SA', 'Handyman', 'ಸಣ್ಣಪುಟ್ಟ ಕೆಲಸಗಾರರು',
  'en:odd jobs; en:handy man; kn:ಹ್ಯಾಂಡಿಮ್ಯಾನ್'),

 -- 3.2 Appliance & electronics repair (SA / HY)
 (31, 'ac-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'SA', 'AC service & repair', 'ಎಸಿ ಸೇವೆ ಮತ್ತು ದುರಸ್ತಿ',
  'en:ac repair; en:ac service; en:air conditioner repair; kn:ಎಸಿ ರಿಪೇರಿ'),
 (2002, 'refrigerator-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'SA', 'Refrigerator repair',
  'ಫ್ರಿಡ್ಜ್ ದುರಸ್ತಿ', 'en:fridge repair; kn:ಫ್ರಿಜ್ ರಿಪೇರಿ'),
 (2003, 'washing-machine-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'SA', 'Washing machine repair',
  'ವಾಷಿಂಗ್ ಮಷೀನ್ ದುರಸ್ತಿ', 'en:washer repair; kn:ವಾಷಿಂಗ್ ಮಷೀನ್ ರಿಪೇರಿ'),
 (2004, 'microwave-oven-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Microwave & oven repair',
  'ಮೈಕ್ರೋವೇವ್ ಮತ್ತು ಓವನ್ ದುರಸ್ತಿ', 'en:oven repair'),
 (2005, 'tv-home-theatre-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'SA', 'TV & home theatre repair',
  'ಟಿವಿ ಮತ್ತು ಹೋಮ್ ಥಿಯೇಟರ್ ದುರಸ್ತಿ', 'en:television repair; en:tv repair; kn:ಟಿವಿ ರಿಪೇರಿ'),
 (2006, 'water-purifier-service', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'SA', 'RO & water purifier service',
  'ಆರ್‌ಒ ಮತ್ತು ನೀರು ಶುದ್ಧೀಕರಣ ಯಂತ್ರ ಸೇವೆ', 'en:ro service; en:water filter service; kn:ಆರ್‌ಒ ಸರ್ವೀಸ್'),
 (2007, 'geyser-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'SA', 'Geyser repair', 'ಗೀಸರ್ ದುರಸ್ತಿ',
  'en:water heater repair; kn:ಗೀಸರ್ ರಿಪೇರಿ'),
 (2008, 'mixer-grinder-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Mixer, grinder & wet grinder repair',
  'ಮಿಕ್ಸರ್, ಗ್ರೈಂಡರ್ ಮತ್ತು ವೆಟ್ ಗ್ರೈಂಡರ್ ದುರಸ್ತಿ', 'en:mixie repair; en:wet grinder; kn:ಮಿಕ್ಸಿ ರಿಪೇರಿ'),
 (2009, 'fan-cooler-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Fan & cooler repair',
  'ಫ್ಯಾನ್ ಮತ್ತು ಕೂಲರ್ ದುರಸ್ತಿ', 'en:fan repair; en:air cooler repair'),
 (2010, 'laptop-computer-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Laptop & computer repair',
  'ಲ್ಯಾಪ್‌ಟಾಪ್ ಮತ್ತು ಕಂಪ್ಯೂಟರ್ ದುರಸ್ತಿ', 'en:computer repair; en:laptop service; kn:ಲ್ಯಾಪ್‌ಟಾಪ್ ರಿಪೇರಿ'),
 (2011, 'mobile-phone-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Mobile phone repair',
  'ಮೊಬೈಲ್ ಫೋನ್ ದುರಸ್ತಿ', 'en:phone repair; en:screen replacement; kn:ಮೊಬೈಲ್ ರಿಪೇರಿ'),
 (2012, 'printer-photocopier-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Printer & photocopier repair',
  'ಪ್ರಿಂಟರ್ ಮತ್ತು ಫೋಟೋಕಾಪಿಯರ್ ದುರಸ್ತಿ', 'en:printer repair; en:xerox machine repair'),
 (2013, 'inverter-battery-service', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'SA', 'Inverter & battery service',
  'ಇನ್ವರ್ಟರ್ ಮತ್ತು ಬ್ಯಾಟರಿ ಸೇವೆ', 'en:inverter repair; en:battery service'),
 (2014, 'sewing-machine-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Sewing machine repair',
  'ಹೊಲಿಗೆ ಯಂತ್ರ ದುರಸ್ತಿ', 'en:tailoring machine repair; kn:ಟೈಲರಿಂಗ್ ಮಷೀನ್ ರಿಪೇರಿ'),
 (2015, 'watch-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Watch repair', 'ಗಡಿಯಾರ ದುರಸ್ತಿ',
  'en:watch battery change; kn:ವಾಚ್ ರಿಪೇರಿ'),
 (2016, 'camera-gaming-console-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'HY', 'Camera & gaming console repair',
  'ಕ್ಯಾಮೆರಾ ಮತ್ತು ಗೇಮಿಂಗ್ ಕನ್ಸೋಲ್ ದುರಸ್ತಿ', 'en:camera repair; en:console repair'),
 (2017, 'chimney-repair', NULL, 'APPLIANCE_REPAIR', 'SERVICE', 'SA', 'Chimney repair', 'ಚಿಮಣಿ ದುರಸ್ತಿ',
  'en:kitchen chimney repair'),

 -- 3.3 Electrical, hardware & building materials (SF, P)
 (21, 'fans', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Fans', 'ಫ್ಯಾನ್‌ಗಳು',
  'en:ceiling fan; en:table fan; en:exhaust fan; en:pedestal fan; kn:ಸೀಲಿಂಗ್ ಫ್ಯಾನ್'),
 (3002, 'lights-led', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Lights & LED', 'ದೀಪಗಳು ಮತ್ತು ಎಲ್‌ಇಡಿ',
  'en:led bulb; en:tube light; kn:ಲೈಟ್'),
 (3003, 'switches-sockets-wiring', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Switches, sockets & wiring',
  'ಸ್ವಿಚ್, ಸಾಕೆಟ್ ಮತ್ತು ವೈರಿಂಗ್ ಸಾಮಗ್ರಿ', 'en:switch board; en:plug socket'),
 (3004, 'cables-wires', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Cables & wires', 'ಕೇಬಲ್ ಮತ್ತು ವೈರ್‌ಗಳು',
  'en:electrical wire'),
 (3005, 'mcb-db-electrical-panels', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'MCB, DB & electrical panels',
  'ಎಂಸಿಬಿ, ಡಿಬಿ ಮತ್ತು ವಿದ್ಯುತ್ ಪ್ಯಾನೆಲ್‌ಗಳು', 'en:mcb; en:distribution board; en:circuit breaker'),
 (3006, 'power-hand-tools', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Power tools & hand tools',
  'ಪವರ್ ಟೂಲ್ಸ್ ಮತ್ತು ಕೈ ಉಪಕರಣಗಳು', 'en:drill machine; en:tools'),
 (3007, 'paints-painting-supplies', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Paints & painting supplies',
  'ಬಣ್ಣಗಳು ಮತ್ತು ಪೇಂಟಿಂಗ್ ಸಾಮಗ್ರಿ', 'en:paint shop; en:wall putty; kn:ಪೇಂಟ್ ಅಂಗಡಿ'),
 (3008, 'plumbing-materials', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Plumbing materials',
  'ಕೊಳಾಯಿ ಸಾಮಗ್ರಿ', 'en:pipes; en:taps; en:pipe fittings; en:pvc pipe; kn:ಪೈಪ್'),
 (3009, 'sanitaryware-bath-fittings', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Sanitaryware & bath fittings',
  'ಸ್ಯಾನಿಟರಿವೇರ್ ಮತ್ತು ಸ್ನಾನಗೃಹ ಫಿಟ್ಟಿಂಗ್ಸ್', 'en:sanitary ware; en:wash basin; en:commode'),
 (3010, 'tiles-granite', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Tiles & granite', 'ಟೈಲ್ಸ್ ಮತ್ತು ಗ್ರಾನೈಟ್',
  'en:marble; en:floor tiles'),
 (3011, 'plywood-laminates-boards', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Plywood, laminates & boards',
  'ಪ್ಲೈವುಡ್, ಲ್ಯಾಮಿನೇಟ್ ಮತ್ತು ಬೋರ್ಡ್‌ಗಳು', 'en:plywood shop; en:laminate sheets'),
 (3012, 'cement-sand-aggregates', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Cement, sand & aggregates',
  'ಸಿಮೆಂಟ್, ಮರಳು ಮತ್ತು ಜಲ್ಲಿ', 'en:jelly stones; en:m sand; kn:ಜಲ್ಲಿ ಕಲ್ಲು; kn-Latn:jalli'),
 (3013, 'steel-tmt-bars', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Steel & TMT bars',
  'ಉಕ್ಕು ಮತ್ತು ಟಿಎಂಟಿ ಕಂಬಿಗಳು', 'en:steel rods; kn:ಕಬ್ಬಿಣದ ಕಂಬಿ; kn-Latn:kambi'),
 (3014, 'glass-mirrors', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Glass & mirrors', 'ಗಾಜು ಮತ್ತು ಕನ್ನಡಿಗಳು',
  'en:glass shop'),
 (3015, 'locks-door-hardware', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Locks & door hardware',
  'ಬೀಗಗಳು ಮತ್ತು ಬಾಗಿಲು ಹಾರ್ಡ್‌ವೇರ್', 'en:door handles; en:hinges; kn:ಬೀಗ'),
 (3016, 'batteries-inverters', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Batteries & inverters',
  'ಬ್ಯಾಟರಿಗಳು ಮತ್ತು ಇನ್ವರ್ಟರ್‌ಗಳು', 'en:inverter battery; en:ups'),
 (3017, 'solar-panels-water-heaters', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Solar panels & water heaters',
  'ಸೋಲಾರ್ ಪ್ಯಾನೆಲ್ ಮತ್ತು ವಾಟರ್ ಹೀಟರ್‌ಗಳು', 'en:solar water heater; en:geyser'),
 (3018, 'water-tanks', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Water tanks', 'ನೀರಿನ ಟ್ಯಾಂಕ್‌ಗಳು',
  'en:overhead tank; en:plastic tank'),
 (3019, 'safety-fire-equipment', NULL, 'ELECTRICAL_HARDWARE', 'PRODUCT', 'SF_P', 'Safety & fire equipment',
  'ಸುರಕ್ಷತೆ ಮತ್ತು ಅಗ್ನಿಶಾಮಕ ಉಪಕರಣಗಳು', 'en:fire extinguisher; en:safety shoes'),

 -- 3.4 Groceries & daily needs (SF, P)
 (41, 'kirana-general-store', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Kirana & general store',
  'ಕಿರಾಣಿ ಮತ್ತು ಜನರಲ್ ಸ್ಟೋರ್',
  'en:groceries; en:grocery store; en:provision store; kn:ದಿನಸಿ; kn:ದಿನಸಿ ಅಂಗಡಿ; kn-Latn:kirani angadi'),
 (4002, 'supermarket', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Supermarket', 'ಸೂಪರ್‌ಮಾರ್ಕೆಟ್',
  'en:super market; en:hypermarket'),
 (4003, 'fruits-vegetables', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Fruits & vegetables', 'ಹಣ್ಣು ಮತ್ತು ತರಕಾರಿ',
  'en:vegetable shop; en:fruit shop; kn:ತರಕಾರಿ ಅಂಗಡಿ; kn-Latn:tarakari'),
 (4004, 'milk-dairy', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Milk & dairy', 'ಹಾಲು ಮತ್ತು ಹೈನು ಉತ್ಪನ್ನಗಳು',
  'en:milk booth; en:curd; kn:ಮೊಸರು; kn-Latn:haalu'),
 (4005, 'meat-chicken-fish', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Meat, chicken & fish',
  'ಮಾಂಸ, ಕೋಳಿ ಮತ್ತು ಮೀನು', 'en:chicken shop; en:mutton shop; en:fish market; kn:ಮಟನ್; kn-Latn:koli'),
 (4006, 'eggs', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Eggs', 'ಮೊಟ್ಟೆ', 'en:egg shop; kn-Latn:motte'),
 (4007, 'bakery', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Bakery', 'ಬೇಕರಿ',
  'en:bakeries; en:cake shop; en:bakeries and cake shops; kn:ಕೇಕ್ ಅಂಗಡಿ'),
 (4008, 'sweets-snacks', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Sweets & snacks',
  'ಸಿಹಿ ಮತ್ತು ಕುರುಕಲು ತಿಂಡಿಗಳು', 'en:sweet shop; en:namkeen; en:mixture; kn:ಸ್ವೀಟ್ ಅಂಗಡಿ; kn-Latn:sihi'),
 (4009, 'dry-fruits-spices', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Dry fruits & spices',
  'ಒಣಹಣ್ಣು ಮತ್ತು ಮಸಾಲೆ ಪದಾರ್ಥಗಳು', 'en:masala; en:dry fruits; kn:ಮಸಾಲೆ'),
 (4010, 'organic-millet-stores', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Organic & millet stores',
  'ಸಾವಯವ ಮತ್ತು ಸಿರಿಧಾನ್ಯ ಅಂಗಡಿಗಳು', 'en:millets; en:organic store; kn:ಸಿರಿಧಾನ್ಯ; kn-Latn:siridhanya'),
 (4011, 'drinking-water-cans', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Drinking water cans',
  'ಕುಡಿಯುವ ನೀರಿನ ಕ್ಯಾನ್‌ಗಳು', 'en:water can; en:mineral water can; kn:ನೀರಿನ ಕ್ಯಾನ್'),
 (4012, 'lpg-distributor', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'LPG distributor', 'ಎಲ್‌ಪಿಜಿ ವಿತರಕರು',
  'en:gas agency; en:gas cylinder; kn:ಗ್ಯಾಸ್ ಸಿಲಿಂಡರ್'),
 (4013, 'pooja-items', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Pooja items', 'ಪೂಜಾ ಸಾಮಗ್ರಿ',
  'en:temple items; en:temple and pooja items; en:puja items; kn:ಪೂಜಾ ಸಾಮಾನು; kn-Latn:pooja saamagri'),
 (4014, 'flowers-garlands', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Flowers & garlands', 'ಹೂವು ಮತ್ತು ಹಾರಗಳು',
  'en:flower shop; en:florist; kn:ಹೂವಿನ ಅಂಗಡಿ; kn-Latn:hoovu'),
 (4015, 'personal-care-toiletries', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Personal care & toiletries',
  'ವೈಯಕ್ತಿಕ ಆರೈಕೆ ಮತ್ತು ಸ್ನಾನದ ಸಾಮಗ್ರಿ', 'en:toothbrush; en:soap; en:shampoo; en:toiletries'),
 (4016, 'household-cleaning-supplies', NULL, 'EVERYDAY_RETAIL', 'PRODUCT', 'SF_P', 'Household & cleaning supplies',
  'ಮನೆಬಳಕೆ ಮತ್ತು ಸ್ವಚ್ಛತಾ ಸಾಮಗ್ರಿ', 'en:detergent; en:phenyl; en:cleaning products'),
 (4017, 'newspaper-milk-delivery', NULL, 'EVERYDAY_RETAIL', 'SERVICE', 'SA', 'Newspaper & milk delivery agents',
  'ಪತ್ರಿಕೆ ಮತ್ತು ಹಾಲು ವಿತರಣೆ ಏಜೆಂಟರು', 'en:newspaper delivery; en:milk delivery; en:paper boy'),

 -- 3.5 Classes & learning (HY / SA; in person only, 08 §4 G-2)
 (5001, 'dance-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Dance', 'ನೃತ್ಯ',
  'en:dance school; en:dance classes; kn:ನೃತ್ಯ ತರಗತಿ; kn-Latn:nrutya'),
 (5002, 'bharatanatyam', 'dance-classes', NULL, 'SERVICE', NULL, 'Bharatanatyam', 'ಭರತನಾಟ್ಯ',
  'en:bharathanatyam; en:barathnatyam; en:bharata natyam; kn-Latn:bharatanatya'),
 (5003, 'kuchipudi', 'dance-classes', NULL, 'SERVICE', NULL, 'Kuchipudi', 'ಕೂಚಿಪುಡಿ', 'en:kuchupudi'),
 (5004, 'kathak', 'dance-classes', NULL, 'SERVICE', NULL, 'Kathak', 'ಕಥಕ್', 'en:katak'),
 (5005, 'mohiniyattam', 'dance-classes', NULL, 'SERVICE', NULL, 'Mohiniyattam', 'ಮೋಹಿನಿಯಾಟ್ಟಂ', 'en:mohiniattam'),
 (5006, 'odissi', 'dance-classes', NULL, 'SERVICE', NULL, 'Odissi', 'ಒಡಿಸ್ಸಿ', 'en:odisi'),
 (5007, 'folk-dance', 'dance-classes', NULL, 'SERVICE', NULL, 'Folk dance', 'ಜಾನಪದ ನೃತ್ಯ',
  'en:dollu kunitha; en:yakshagana; kn:ಡೊಳ್ಳು ಕುಣಿತ; kn:ಯಕ್ಷಗಾನ; kn-Latn:janapada'),
 (5008, 'western-hip-hop-contemporary', 'dance-classes', NULL, 'SERVICE', NULL, 'Western, hip-hop & contemporary',
  'ಪಾಶ್ಚಾತ್ಯ, ಹಿಪ್-ಹಾಪ್ ಮತ್ತು ಸಮಕಾಲೀನ ನೃತ್ಯ', 'en:hip hop; en:western dance; en:contemporary dance'),
 (5009, 'bollywood-dance', 'dance-classes', NULL, 'SERVICE', NULL, 'Bollywood', 'ಬಾಲಿವುಡ್ ನೃತ್ಯ',
  'en:bollywood dance; en:film dance; kn:ಸಿನಿಮಾ ನೃತ್ಯ'),
 (5010, 'salsa-ballroom', 'dance-classes', NULL, 'SERVICE', NULL, 'Salsa & ballroom', 'ಸಾಲ್ಸಾ ಮತ್ತು ಬಾಲ್‌ರೂಮ್ ನೃತ್ಯ',
  'en:salsa; en:ballroom dance'),
 (5011, 'zumba', 'dance-classes', NULL, 'SERVICE', NULL, 'Zumba', 'ಜುಂಬಾ', 'en:zumba fitness'),
 (5012, 'kids-dance', 'dance-classes', NULL, 'SERVICE', NULL, 'Kids'' dance', 'ಮಕ್ಕಳ ನೃತ್ಯ', 'en:dance for kids'),
 (5013, 'vocal-music-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Music, vocal', 'ಗಾಯನ ಸಂಗೀತ',
  'en:singing classes; en:music classes; kn:ಸಂಗೀತ ತರಗತಿ; kn-Latn:sangeetha'),
 (5014, 'carnatic-vocal', 'vocal-music-classes', NULL, 'SERVICE', NULL, 'Carnatic', 'ಕರ್ನಾಟಕ ಸಂಗೀತ',
  'en:carnatic music; en:karnatic; kn-Latn:karnataka sangeetha'),
 (5015, 'hindustani-vocal', 'vocal-music-classes', NULL, 'SERVICE', NULL, 'Hindustani', 'ಹಿಂದೂಸ್ತಾನಿ ಸಂಗೀತ',
  'en:hindustani music'),
 (5016, 'light-film-music', 'vocal-music-classes', NULL, 'SERVICE', NULL, 'Light & film music',
  'ಸುಗಮ ಸಂಗೀತ ಮತ್ತು ಚಲನಚಿತ್ರ ಗೀತೆ', 'en:light music; en:film songs; kn-Latn:sugama sangeetha'),
 (5017, 'bhajans-devotional', 'vocal-music-classes', NULL, 'SERVICE', NULL, 'Bhajans & devotional',
  'ಭಜನೆ ಮತ್ತು ಭಕ್ತಿಗೀತೆ', 'en:bhajan; en:devotional songs; kn-Latn:bhajane'),
 (5018, 'western-vocal', 'vocal-music-classes', NULL, 'SERVICE', NULL, 'Western vocal', 'ಪಾಶ್ಚಾತ್ಯ ಗಾಯನ',
  'en:western singing'),
 (5019, 'instrument-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Music, instruments', 'ವಾದ್ಯ ಸಂಗೀತ',
  'en:instrument classes; en:music lessons'),
 (5020, 'veena', 'instrument-classes', NULL, 'SERVICE', NULL, 'Veena', 'ವೀಣೆ', 'en:veena classes; en:vina'),
 (5021, 'mridangam', 'instrument-classes', NULL, 'SERVICE', NULL, 'Mridangam', 'ಮೃದಂಗ', 'en:mrudangam; en:mridanga'),
 (5022, 'violin', 'instrument-classes', NULL, 'SERVICE', NULL, 'Violin', 'ಪಿಟೀಲು', 'en:violin classes; kn:ವಯಲಿನ್'),
 (5023, 'flute', 'instrument-classes', NULL, 'SERVICE', NULL, 'Flute', 'ಕೊಳಲು', 'en:flute classes; kn-Latn:kolalu'),
 (5024, 'tabla', 'instrument-classes', NULL, 'SERVICE', NULL, 'Tabla', 'ತಬಲಾ', 'en:tabala'),
 (5025, 'sitar', 'instrument-classes', NULL, 'SERVICE', NULL, 'Sitar', 'ಸಿತಾರ್', 'en:sitaar'),
 (5026, 'guitar', 'instrument-classes', NULL, 'SERVICE', NULL, 'Guitar', 'ಗಿಟಾರ್', 'en:gitar; en:guitar classes'),
 (5027, 'keyboard-piano', 'instrument-classes', NULL, 'SERVICE', NULL, 'Keyboard & piano', 'ಕೀಬೋರ್ಡ್ ಮತ್ತು ಪಿಯಾನೋ',
  'en:piano classes; en:keyboard classes'),
 (5028, 'drums', 'instrument-classes', NULL, 'SERVICE', NULL, 'Drums', 'ಡ್ರಮ್ಸ್', 'en:drum classes'),
 (5029, 'ukulele', 'instrument-classes', NULL, 'SERVICE', NULL, 'Ukulele', 'ಯುಕುಲೇಲೆ', 'en:ukelele'),
 (5030, 'harmonium', 'instrument-classes', NULL, 'SERVICE', NULL, 'Harmonium', 'ಹಾರ್ಮೋನಿಯಂ',
  'en:harmonium classes'),
 (5031, 'nadaswaram', 'instrument-classes', NULL, 'SERVICE', NULL, 'Nadaswaram', 'ನಾದಸ್ವರ',
  'en:nagaswaram; en:nadaswara'),
 (5032, 'art-craft-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Art & craft', 'ಕಲೆ ಮತ್ತು ಕರಕುಶಲ',
  'en:art classes; en:craft classes'),
 (5033, 'drawing-painting', 'art-craft-classes', NULL, 'SERVICE', NULL, 'Drawing & painting', 'ಚಿತ್ರಕಲೆ',
  'en:drawing classes; en:painting classes; kn-Latn:chitrakale'),
 (5034, 'sketching', 'art-craft-classes', NULL, 'SERVICE', NULL, 'Sketching', 'ರೇಖಾಚಿತ್ರ', 'en:pencil sketch'),
 (5035, 'rangoli', 'art-craft-classes', NULL, 'SERVICE', NULL, 'Rangoli', 'ರಂಗೋಲಿ', 'en:rangoli classes'),
 (5036, 'pottery', 'art-craft-classes', NULL, 'SERVICE', NULL, 'Pottery', 'ಕುಂಬಾರಿಕೆ',
  'en:pottery classes; kn:ಪಾಟರಿ'),
 (5037, 'clay-modelling', 'art-craft-classes', NULL, 'SERVICE', NULL, 'Clay modelling', 'ಜೇಡಿಮಣ್ಣಿನ ಮಾದರಿ ತಯಾರಿಕೆ',
  'en:clay art; en:clay modeling'),
 (5038, 'calligraphy', 'art-craft-classes', NULL, 'SERVICE', NULL, 'Calligraphy', 'ಸುಂದರ ಬರವಣಿಗೆ ಕಲೆ',
  'en:calligraphy classes; kn:ಕ್ಯಾಲಿಗ್ರಫಿ'),
 (5039, 'craft-diy', 'art-craft-classes', NULL, 'SERVICE', NULL, 'Craft & DIY', 'ಕರಕುಶಲ ಮತ್ತು ಡಿಐವೈ',
  'en:diy classes'),
 (5040, 'tanjore-mysore-painting', 'art-craft-classes', NULL, 'SERVICE', NULL, 'Tanjore & Mysore painting',
  'ತಂಜಾವೂರು ಮತ್ತು ಮೈಸೂರು ಚಿತ್ರಕಲೆ', 'en:tanjore painting; en:mysore painting; en:thanjavur painting'),
 (5041, 'academic-tuition', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Academic tuition', 'ಶೈಕ್ಷಣಿಕ ಟ್ಯೂಷನ್',
  'en:tuition; en:tuition centre; en:coaching centre; kn:ಟ್ಯೂಷನ್'),
 (5042, 'pre-primary-tuition', 'academic-tuition', NULL, 'SERVICE', NULL, 'Pre-primary', 'ಪೂರ್ವ ಪ್ರಾಥಮಿಕ',
  'en:lkg ukg tuition; en:nursery tuition'),
 (5043, 'primary-tuition', 'academic-tuition', NULL, 'SERVICE', NULL, 'Primary', 'ಪ್ರಾಥಮಿಕ', 'en:primary tuition'),
 (5044, 'middle-school-tuition', 'academic-tuition', NULL, 'SERVICE', NULL, 'Middle school', 'ಹಿರಿಯ ಪ್ರಾಥಮಿಕ',
  'en:middle school tuition'),
 (5045, 'high-school-tuition', 'academic-tuition', NULL, 'SERVICE', NULL, 'High school', 'ಪ್ರೌಢಶಾಲೆ',
  'en:sslc tuition; en:state board; en:cbse; en:icse; en:igcse; en:ib board; en:class 10 tuition'),
 (5046, 'pu-tuition', 'academic-tuition', NULL, 'SERVICE', NULL, 'PU & class 11–12', 'ಪಿಯು ಮತ್ತು 11–12ನೇ ತರಗತಿ',
  'en:puc tuition; en:pu science; en:pu commerce; en:pu arts; en:class 12 tuition'),
 (5047, 'subject-tutors', 'academic-tuition', NULL, 'SERVICE', NULL, 'Subject tutors', 'ವಿಷಯವಾರು ಬೋಧಕರು',
  'en:maths tuition; en:science tuition; en:english tuition; en:kannada tuition; en:hindi tuition'),
 (5048, 'home-tutors', 'academic-tuition', NULL, 'SERVICE', 'HOME_TUTOR', 'Home tutors', 'ಮನೆ ಪಾಠ ಬೋಧಕರು',
  'en:home tuition; en:private tutor; kn-Latn:mane paata'),
 (5049, 'competitive-exam-coaching', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Competitive exams',
  'ಸ್ಪರ್ಧಾತ್ಮಕ ಪರೀಕ್ಷೆಗಳು', 'en:entrance coaching; en:competitive exam coaching'),
 (5050, 'neet-coaching', 'competitive-exam-coaching', NULL, 'SERVICE', NULL, 'NEET', 'ನೀಟ್',
  'en:neet coaching; en:medical entrance'),
 (5051, 'jee-coaching', 'competitive-exam-coaching', NULL, 'SERVICE', NULL, 'JEE', 'ಜೆಇಇ',
  'en:jee coaching; en:iit coaching'),
 (5052, 'kcet-coaching', 'competitive-exam-coaching', NULL, 'SERVICE', NULL, 'KCET', 'ಕೆಸಿಇಟಿ',
  'en:cet coaching; en:kcet coaching'),
 (5053, 'ca-cs-coaching', 'competitive-exam-coaching', NULL, 'SERVICE', NULL, 'CA & CS', 'ಸಿಎ ಮತ್ತು ಸಿಎಸ್',
  'en:ca coaching; en:cs coaching'),
 (5054, 'upsc-kpsc-coaching', 'competitive-exam-coaching', NULL, 'SERVICE', NULL, 'UPSC & KPSC',
  'ಯುಪಿಎಸ್‌ಸಿ ಮತ್ತು ಕೆಪಿಎಸ್‌ಸಿ', 'en:ias coaching; en:upsc coaching; en:kpsc coaching'),
 (5055, 'banking-ssc-coaching', 'competitive-exam-coaching', NULL, 'SERVICE', NULL, 'Banking & SSC',
  'ಬ್ಯಾಂಕಿಂಗ್ ಮತ್ತು ಎಸ್‌ಎಸ್‌ಸಿ', 'en:bank exam coaching; en:ssc coaching'),
 (5056, 'cat-gre-gmat-coaching', 'competitive-exam-coaching', NULL, 'SERVICE', NULL, 'CAT, GRE & GMAT',
  'ಕ್ಯಾಟ್, ಜಿಆರ್‌ಇ ಮತ್ತು ಜಿಮ್ಯಾಟ್', 'en:mba entrance; en:gre coaching; en:gmat coaching'),
 (5057, 'ielts-toefl-coaching', 'competitive-exam-coaching', NULL, 'SERVICE', NULL, 'IELTS & TOEFL',
  'ಐಇಎಲ್‌ಟಿಎಸ್ ಮತ್ತು ಟೋಫೆಲ್', 'en:ielts coaching; en:toefl coaching'),
 (5058, 'language-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Languages', 'ಭಾಷೆಗಳು',
  'en:language classes; en:language course; kn:ಭಾಷಾ ತರಗತಿ'),
 (5059, 'spoken-english', 'language-classes', NULL, 'SERVICE', NULL, 'Spoken English', 'ಸ್ಪೋಕನ್ ಇಂಗ್ಲಿಷ್',
  'en:english speaking course; en:spoken english classes'),
 (5060, 'kannada-classes', 'language-classes', NULL, 'SERVICE', NULL, 'Kannada', 'ಕನ್ನಡ',
  'en:learn kannada; en:kannada classes'),
 (5061, 'hindi-classes', 'language-classes', NULL, 'SERVICE', NULL, 'Hindi', 'ಹಿಂದಿ',
  'en:learn hindi; en:hindi classes'),
 (5062, 'sanskrit-shlokas', 'language-classes', NULL, 'SERVICE', NULL, 'Sanskrit & shlokas', 'ಸಂಸ್ಕೃತ ಮತ್ತು ಶ್ಲೋಕಗಳು',
  'en:sloka classes; en:shloka; en:sanskrit classes'),
 (5063, 'french-classes', 'language-classes', NULL, 'SERVICE', NULL, 'French', 'ಫ್ರೆಂಚ್', 'en:learn french'),
 (5064, 'german-classes', 'language-classes', NULL, 'SERVICE', NULL, 'German', 'ಜರ್ಮನ್', 'en:learn german'),
 (5065, 'japanese-classes', 'language-classes', NULL, 'SERVICE', NULL, 'Japanese', 'ಜಪಾನೀಸ್', 'en:learn japanese'),
 (5066, 'spanish-classes', 'language-classes', NULL, 'SERVICE', NULL, 'Spanish', 'ಸ್ಪ್ಯಾನಿಷ್', 'en:learn spanish'),
 (5067, 'technology-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Technology', 'ತಂತ್ರಜ್ಞಾನ',
  'en:computer classes; en:it training'),
 (5068, 'computer-basics', 'technology-classes', NULL, 'SERVICE', NULL, 'Computer basics', 'ಕಂಪ್ಯೂಟರ್ ಮೂಲಪಾಠ',
  'en:basic computer course; en:ms office'),
 (5069, 'coding-for-kids', 'technology-classes', NULL, 'SERVICE', NULL, 'Coding for kids', 'ಮಕ್ಕಳಿಗೆ ಕೋಡಿಂಗ್',
  'en:kids coding; en:scratch programming'),
 (5070, 'programming-data', 'technology-classes', NULL, 'SERVICE', NULL, 'Programming & data',
  'ಪ್ರೋಗ್ರಾಮಿಂಗ್ ಮತ್ತು ಡೇಟಾ', 'en:python course; en:java course; en:data science'),
 (5071, 'robotics-stem', 'technology-classes', NULL, 'SERVICE', NULL, 'Robotics & STEM', 'ರೋಬೋಟಿಕ್ಸ್ ಮತ್ತು ಸ್ಟೆಮ್',
  'en:robotics classes'),
 (5072, 'tally-accounting-software', 'technology-classes', NULL, 'SERVICE', NULL, 'Tally & accounting software',
  'ಟ್ಯಾಲಿ ಮತ್ತು ಲೆಕ್ಕಪತ್ರ ತಂತ್ರಾಂಶ', 'en:tally course; en:gst course'),
 (5073, 'graphic-design-classes', 'technology-classes', NULL, 'SERVICE', NULL, 'Graphic design', 'ಗ್ರಾಫಿಕ್ ವಿನ್ಯಾಸ',
  'en:graphic design course; en:photoshop course'),
 (5074, 'digital-marketing-classes', 'technology-classes', NULL, 'SERVICE', NULL, 'Digital marketing',
  'ಡಿಜಿಟಲ್ ಮಾರ್ಕೆಟಿಂಗ್', 'en:digital marketing course; en:seo course'),
 (5075, 'mind-skills-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Mind skills', 'ಬೌದ್ಧಿಕ ಕೌಶಲಗಳು',
  'en:brain development'),
 (5076, 'abacus', 'mind-skills-classes', NULL, 'SERVICE', NULL, 'Abacus', 'ಅಬಾಕಸ್', 'en:abacus classes'),
 (5077, 'vedic-maths', 'mind-skills-classes', NULL, 'SERVICE', NULL, 'Vedic maths', 'ವೈದಿಕ ಗಣಿತ', 'en:vedic math'),
 (5078, 'chess', 'mind-skills-classes', NULL, 'SERVICE', NULL, 'Chess', 'ಚದುರಂಗ', 'en:chess classes; kn:ಚೆಸ್'),
 (5079, 'handwriting', 'mind-skills-classes', NULL, 'SERVICE', NULL, 'Handwriting', 'ಕೈಬರಹ',
  'en:handwriting improvement'),
 (5080, 'public-speaking', 'mind-skills-classes', NULL, 'SERVICE', NULL, 'Public speaking', 'ಸಾರ್ವಜನಿಕ ಭಾಷಣ',
  'en:speech classes; en:communication skills'),
 (5081, 'memory-skills', 'mind-skills-classes', NULL, 'SERVICE', NULL, 'Memory skills', 'ಸ್ಮರಣ ಶಕ್ತಿ',
  'en:memory training'),
 (5082, 'sports-coaching', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Sports coaching', 'ಕ್ರೀಡಾ ತರಬೇತಿ',
  'en:sports academy; en:coaching camp'),
 (5083, 'cricket-coaching', 'sports-coaching', NULL, 'SERVICE', NULL, 'Cricket', 'ಕ್ರಿಕೆಟ್',
  'en:cricket academy; en:cricket coaching'),
 (5084, 'football-coaching', 'sports-coaching', NULL, 'SERVICE', NULL, 'Football', 'ಫುಟ್‌ಬಾಲ್',
  'en:soccer; en:football coaching'),
 (5085, 'badminton-coaching', 'sports-coaching', NULL, 'SERVICE', NULL, 'Badminton', 'ಬ್ಯಾಡ್ಮಿಂಟನ್',
  'en:shuttle; en:badminton coaching'),
 (5086, 'tennis-coaching', 'sports-coaching', NULL, 'SERVICE', NULL, 'Tennis', 'ಟೆನಿಸ್', 'en:tennis coaching'),
 (5087, 'table-tennis-coaching', 'sports-coaching', NULL, 'SERVICE', NULL, 'Table tennis', 'ಟೇಬಲ್ ಟೆನಿಸ್',
  'en:ping pong'),
 (5088, 'swimming-lessons', 'sports-coaching', NULL, 'SERVICE', NULL, 'Swimming', 'ಈಜು',
  'en:swimming classes; kn-Latn:eeju'),
 (5089, 'skating', 'sports-coaching', NULL, 'SERVICE', NULL, 'Skating', 'ಸ್ಕೇಟಿಂಗ್', 'en:skating classes'),
 (5090, 'basketball-coaching', 'sports-coaching', NULL, 'SERVICE', NULL, 'Basketball', 'ಬಾಸ್ಕೆಟ್‌ಬಾಲ್',
  'en:basketball coaching'),
 (5091, 'athletics', 'sports-coaching', NULL, 'SERVICE', NULL, 'Athletics', 'ಅಥ್ಲೆಟಿಕ್ಸ್', 'en:running coaching'),
 (5092, 'karate', 'sports-coaching', NULL, 'SERVICE', NULL, 'Karate', 'ಕರಾಟೆ', 'en:karate classes'),
 (5093, 'taekwondo', 'sports-coaching', NULL, 'SERVICE', NULL, 'Taekwondo', 'ಟೇಕ್ವಾಂಡೋ', 'en:taekwando'),
 (5094, 'kalaripayattu', 'sports-coaching', NULL, 'SERVICE', NULL, 'Kalaripayattu', 'ಕಳರಿಪಯಟ್ಟು', 'en:kalari'),
 (5095, 'boxing', 'sports-coaching', NULL, 'SERVICE', NULL, 'Boxing', 'ಬಾಕ್ಸಿಂಗ್', 'en:boxing classes'),
 (5096, 'archery', 'sports-coaching', NULL, 'SERVICE', NULL, 'Archery', 'ಬಿಲ್ಲುಗಾರಿಕೆ', 'en:archery classes'),
 (5097, 'fitness-wellbeing-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Fitness & wellbeing classes',
  'ಫಿಟ್‌ನೆಸ್ ಮತ್ತು ಸ್ವಾಸ್ಥ್ಯ ತರಗತಿಗಳು', 'en:fitness classes'),
 (5098, 'yoga', 'fitness-wellbeing-classes', NULL, 'SERVICE', NULL, 'Yoga', 'ಯೋಗ', 'en:yoga classes'),
 (5099, 'meditation', 'fitness-wellbeing-classes', NULL, 'SERVICE', NULL, 'Meditation', 'ಧ್ಯಾನ',
  'en:meditation classes; kn-Latn:dhyana'),
 (5100, 'pilates', 'fitness-wellbeing-classes', NULL, 'SERVICE', NULL, 'Pilates', 'ಪಿಲಾಟೀಸ್', 'en:pilates classes'),
 (5101, 'aerobics', 'fitness-wellbeing-classes', NULL, 'SERVICE', NULL, 'Aerobics', 'ಏರೋಬಿಕ್ಸ್',
  'en:aerobics classes'),
 (5102, 'vocational-skills-classes', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Life & vocational skills',
  'ಜೀವನ ಮತ್ತು ವೃತ್ತಿ ಕೌಶಲಗಳು', 'en:vocational training'),
 (5103, 'driving-school', 'vocational-skills-classes', NULL, 'SERVICE', NULL, 'Driving school', 'ಡ್ರೈವಿಂಗ್ ಶಾಲೆ',
  'en:driving classes; en:car driving classes; kn:ಡ್ರೈವಿಂಗ್ ಸ್ಕೂಲ್'),
 (5104, 'cooking-baking-classes', 'vocational-skills-classes', NULL, 'SERVICE', NULL, 'Cooking & baking',
  'ಅಡುಗೆ ಮತ್ತು ಬೇಕಿಂಗ್', 'en:cooking classes; en:baking classes'),
 (5105, 'tailoring-embroidery-classes', 'vocational-skills-classes', NULL, 'SERVICE', NULL, 'Tailoring & embroidery',
  'ಹೊಲಿಗೆ ಮತ್ತು ಕಸೂತಿ', 'en:tailoring course; en:stitching classes'),
 (5106, 'beautician-makeup-course', 'vocational-skills-classes', NULL, 'SERVICE', NULL,
  'Beautician & makeup course', 'ಬ್ಯೂಟಿಷಿಯನ್ ಮತ್ತು ಮೇಕಪ್ ಕೋರ್ಸ್', 'en:beautician course; en:makeup course'),
 (5107, 'mehendi-classes', 'vocational-skills-classes', NULL, 'SERVICE', NULL, 'Mehendi', 'ಮೆಹೆಂದಿ',
  'en:mehndi course; en:mehendi classes'),
 (5108, 'photography-classes', 'vocational-skills-classes', NULL, 'SERVICE', NULL, 'Photography', 'ಛಾಯಾಗ್ರಹಣ',
  'en:photography course'),
 (5109, 'theatre-acting', 'vocational-skills-classes', NULL, 'SERVICE', NULL, 'Theatre & acting',
  'ರಂಗಭೂಮಿ ಮತ್ತು ಅಭಿನಯ', 'en:acting classes; en:drama classes'),
 (5110, 'film-making', 'vocational-skills-classes', NULL, 'SERVICE', NULL, 'Film-making', 'ಚಲನಚಿತ್ರ ನಿರ್ಮಾಣ',
  'en:filmmaking course'),
 (5111, 'gardening-workshops', 'vocational-skills-classes', NULL, 'SERVICE', NULL, 'Gardening workshops',
  'ತೋಟಗಾರಿಕೆ ಕಾರ್ಯಾಗಾರಗಳು', 'en:gardening classes'),
 (5112, 'early-childhood', NULL, 'CLASSES_LEARNING', 'SERVICE', 'CLASS', 'Early childhood', 'ಆರಂಭಿಕ ಬಾಲ್ಯ',
  'en:early learning'),
 (5113, 'pre-school-play-school', 'early-childhood', NULL, 'SERVICE', 'LICENCE_OPTIONAL', 'Pre-school & play school',
  'ಪೂರ್ವ ಪ್ರಾಥಮಿಕ ಶಾಲೆ ಮತ್ತು ಆಟದ ಶಾಲೆ',
  'en:play school; en:preschool; en:kindergarten; en:montessori; en:nursery school; en:nursery'),
 (5114, 'activity-centres', 'early-childhood', NULL, 'SERVICE', NULL, 'Activity centres', 'ಚಟುವಟಿಕೆ ಕೇಂದ್ರಗಳು',
  'en:activity centre; en:hobby classes'),
 (5115, 'summer-camps', 'early-childhood', NULL, 'SERVICE', NULL, 'Summer camps', 'ಬೇಸಿಗೆ ಶಿಬಿರಗಳು',
  'en:summer camp; kn-Latn:besige shibira'),

 -- 3.6 Clothing & textiles (SF, P; tailoring S)
 (6001, 'sarees', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Sarees', 'ಸೀರೆಗಳು',
  'en:saree shop; en:sari; kn:ಸೀರೆ ಅಂಗಡಿ; kn-Latn:seere'),
 (6002, 'silk-sarees', 'sarees', NULL, 'PRODUCT', NULL, 'Silk sarees', 'ರೇಷ್ಮೆ ಸೀರೆಗಳು',
  'en:silk saree; en:mysore silk; en:kanjeevaram; en:kanchipuram; en:ilkal; en:molakalmuru; en:banarasi; '
  'kn:ಮೈಸೂರು ಸಿಲ್ಕ್; kn:ಇಳಕಲ್ ಸೀರೆ; kn-Latn:reshme seere'),
 (6003, 'cotton-sarees', 'sarees', NULL, 'PRODUCT', NULL, 'Cotton sarees', 'ಹತ್ತಿ ಸೀರೆಗಳು',
  'en:cotton saree; kn:ಕಾಟನ್ ಸೀರೆ; kn-Latn:hatti seere'),
 (6004, 'designer-sarees', 'sarees', NULL, 'PRODUCT', NULL, 'Designer sarees', 'ಡಿಸೈನರ್ ಸೀರೆಗಳು',
  'en:party wear saree; en:fancy saree'),
 (6005, 'saree-draping', 'sarees', NULL, 'SERVICE', 'HY', 'Saree draping & pre-pleating',
  'ಸೀರೆ ಉಡಿಸುವಿಕೆ ಮತ್ತು ನೆರಿಗೆ', 'en:saree draping; en:saree pre pleating; en:prepleating'),
 (6006, 'menswear', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Menswear', 'ಪುರುಷರ ಉಡುಪು',
  'en:mens clothing; en:gents wear'),
 (6007, 'womenswear', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Womenswear', 'ಮಹಿಳೆಯರ ಉಡುಪು',
  'en:ladies wear; en:women clothing'),
 (6008, 'kidswear', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Kidswear', 'ಮಕ್ಕಳ ಉಡುಪು',
  'en:kids clothing; en:baby clothes'),
 (6009, 'ethnic-wear', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Ethnic wear', 'ಸಾಂಪ್ರದಾಯಿಕ ಉಡುಪು',
  'en:kurta; en:lehenga; en:dhoti; en:veshti; en:panche; kn:ಪಂಚೆ; kn:ಕುರ್ತಾ'),
 (6010, 'western-wear', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Western wear', 'ಪಾಶ್ಚಾತ್ಯ ಉಡುಪು',
  'en:jeans; en:t shirts'),
 (6011, 'innerwear', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Innerwear', 'ಒಳ ಉಡುಪು',
  'en:lingerie; en:undergarments'),
 (6012, 'sportswear', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Sportswear', 'ಕ್ರೀಡಾ ಉಡುಪು',
  'en:track pants; en:gym wear'),
 (6013, 'school-uniforms', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'School uniforms', 'ಶಾಲಾ ಸಮವಸ್ತ್ರ',
  'en:uniform shop; kn-Latn:samavastra'),
 (6014, 'fabrics-dress-materials', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Fabrics & dress materials',
  'ಬಟ್ಟೆ ಮತ್ತು ಡ್ರೆಸ್ ಮೆಟೀರಿಯಲ್', 'en:cloth shop; en:textiles; en:dress material'),
 (6015, 'handloom-khadi', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Handloom & khadi', 'ಕೈಮಗ್ಗ ಮತ್ತು ಖಾದಿ',
  'en:handloom; en:khadi bhandar'),
 (6016, 'footwear', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Footwear', 'ಪಾದರಕ್ಷೆ',
  'en:shoes; en:chappals; en:sandals; kn:ಚಪ್ಪಲಿ'),
 (6017, 'bags-luggage', NULL, 'CLOTHING_TEXTILES', 'PRODUCT', 'SF_P', 'Bags & luggage', 'ಬ್ಯಾಗ್ ಮತ್ತು ಲಗೇಜ್',
  'en:suitcase; en:trolley bag; en:school bags'),
 (6018, 'tailoring-stitching', NULL, 'CLOTHING_TEXTILES', 'SERVICE', 'SF_S', 'Tailoring & stitching',
  'ಟೈಲರಿಂಗ್ ಮತ್ತು ಹೊಲಿಗೆ', 'en:tailor; en:stitching; en:ladies tailor; kn:ದರ್ಜಿ; kn:ಟೈಲರ್; kn-Latn:darji'),
 (6019, 'blouse-stitching', NULL, 'CLOTHING_TEXTILES', 'SERVICE', 'SF_S', 'Blouse stitching', 'ರವಿಕೆ ಹೊಲಿಗೆ',
  'en:blouse tailor; en:blouse designer; kn:ಬ್ಲೌಸ್ ಹೊಲಿಗೆ; kn-Latn:ravike'),
 (6020, 'alterations', NULL, 'CLOTHING_TEXTILES', 'SERVICE', 'SF_S', 'Alterations', 'ಬಟ್ಟೆ ಮಾರ್ಪಾಡು',
  'en:alteration; en:dress alteration'),
 (6021, 'embroidery-aari-work', NULL, 'CLOTHING_TEXTILES', 'SERVICE', 'SF_S', 'Embroidery & aari work',
  'ಕಸೂತಿ ಮತ್ತು ಆರಿ ಕೆಲಸ', 'en:aari work; en:maggam work; en:zardosi'),
 (6022, 'costume-ethnic-wear-rental', NULL, 'CLOTHING_TEXTILES', 'SERVICE', 'SF_S', 'Costume & ethnic-wear rental',
  'ವೇಷಭೂಷಣ ಮತ್ತು ಸಾಂಪ್ರದಾಯಿಕ ಉಡುಪು ಬಾಡಿಗೆ', 'en:costume rental; en:fancy dress rental; en:lehenga rental'),

 -- 3.7 Food & dining (SF, M). Discovery and call only, no ordering (D001). Bakeries, cake shops and sweet shops
 -- are 3.4 categories (Bakery, Sweets & snacks); caterers (3.14) are Catering.
 (7001, 'restaurants', NULL, 'FOOD_DINING', 'MIXED', 'SF_S', 'Restaurants', 'ರೆಸ್ಟೋರೆಂಟ್‌ಗಳು',
  'en:restaurant; en:hotel; kn:ಹೋಟೆಲ್'),
 (7002, 'darshini-tiffin-centres', NULL, 'FOOD_DINING', 'MIXED', 'SF_S', 'Darshini & tiffin centres',
  'ದರ್ಶಿನಿ ಮತ್ತು ಟಿಫಿನ್ ಸೆಂಟರ್‌ಗಳು', 'en:darshini; en:tiffin centre; en:breakfast; en:idli vada; kn:ಟಿಫಿನ್'),
 (7003, 'military-hotels', NULL, 'FOOD_DINING', 'MIXED', 'SF_S', 'Military hotels', 'ಮಿಲಿಟರಿ ಹೋಟೆಲ್‌ಗಳು',
  'en:military hotel; en:non veg hotel; en:biryani'),
 (7004, 'cafes', NULL, 'FOOD_DINING', 'MIXED', 'SF_S', 'Cafés', 'ಕೆಫೆಗಳು', 'en:cafe; en:coffee shop; kn:ಕಾಫಿ'),
 (7005, 'juice-chaat', NULL, 'FOOD_DINING', 'MIXED', 'SF_S', 'Juice & chaat', 'ಜ್ಯೂಸ್ ಮತ್ತು ಚಾಟ್',
  'en:juice shop; en:chaat; en:pani puri; en:gobi manchurian'),
 (7006, 'ice-cream', NULL, 'FOOD_DINING', 'MIXED', 'SF_S', 'Ice cream', 'ಐಸ್ ಕ್ರೀಮ್',
  'en:ice cream parlour; en:icecream'),
 (7007, 'mess-meals', NULL, 'FOOD_DINING', 'MIXED', 'SF_S', 'Mess & meals', 'ಮೆಸ್ ಮತ್ತು ಊಟ',
  'en:mess; en:meals; en:thali; kn-Latn:oota'),
 (7008, 'home-made-food-tiffin', NULL, 'FOOD_DINING', 'MIXED', 'HOME_FOOD', 'Home-made food & tiffin services',
  'ಮನೆ ಅಡುಗೆ ಮತ್ತು ಟಿಫಿನ್ ಸೇವೆಗಳು', 'en:home food; en:tiffin service; en:lunch box delivery; kn-Latn:mane oota'),
 (7009, 'catering', NULL, 'FOOD_DINING', 'SERVICE', 'SA', 'Catering', 'ಕ್ಯಾಟರಿಂಗ್',
  'en:caterers; en:catering service; kn:ಅಡುಗೆ ಗುತ್ತಿಗೆ'),
 (7010, 'cloud-kitchens', NULL, 'FOOD_DINING', 'MIXED', 'SA', 'Cloud kitchens', 'ಕ್ಲೌಡ್ ಕಿಚನ್‌ಗಳು',
  'en:cloud kitchen; en:delivery kitchen'),

 -- 3.8 Beauty & wellness (SF / SA). Makeup artists (3.14) are Bridal makeup; gyms (3.19) are Gym.
 (8001, 'salon-barber', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SF_S', 'Salon & barber', 'ಸಲೂನ್ ಮತ್ತು ಕ್ಷೌರಿಕ',
  'en:haircut; en:hair cut; en:barber shop; en:mens salon; kn:ಕಟಿಂಗ್ ಶಾಪ್; kn-Latn:kshaura'),
 (8002, 'beauty-parlour', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SF_S', 'Beauty parlour', 'ಬ್ಯೂಟಿ ಪಾರ್ಲರ್',
  'en:beauty parlor; en:ladies parlour; en:threading; en:facial'),
 (8003, 'bridal-makeup', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'HY', 'Bridal makeup', 'ವಧುವಿನ ಮೇಕಪ್',
  'en:makeup artist; en:makeup artists; en:bridal makeup artist'),
 (8004, 'home-salon-services', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SA', 'Home salon services',
  'ಮನೆಯಲ್ಲೇ ಸಲೂನ್ ಸೇವೆ', 'en:salon at home; en:home beautician'),
 (8005, 'mehendi-artist', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SA', 'Mehendi artist', 'ಮೆಹೆಂದಿ ಕಲಾವಿದರು',
  'en:mehndi; en:henna; en:bridal mehendi; kn:ಗೋರಂಟಿ'),
 (8006, 'nail-art', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SF_S', 'Nail art', 'ನೇಲ್ ಆರ್ಟ್',
  'en:nail salon; en:manicure'),
 (8007, 'spa-massage', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SPA', 'Spa & massage', 'ಸ್ಪಾ ಮತ್ತು ಮಸಾಜ್',
  'en:spa; en:massage centre'),
 (8008, 'tattoo-piercing', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SF_S', 'Tattoo & piercing', 'ಟ್ಯಾಟೂ ಮತ್ತು ಪಿಯರ್ಸಿಂಗ್',
  'en:tattoo studio; en:ear piercing; kn:ಹಚ್ಚೆ'),
 (8009, 'gym', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SF_S', 'Gym', 'ಜಿಮ್',
  'en:gyms and fitness centres; en:fitness centre; en:gymnasium'),
 (8010, 'ayurvedic-wellness-centres', NULL, 'BEAUTY_WELLNESS', 'SERVICE', 'SF_S', 'Ayurvedic wellness centres',
  'ಆಯುರ್ವೇದ ಸ್ವಾಸ್ಥ್ಯ ಕೇಂದ್ರಗಳು', 'en:ayurvedic massage; en:wellness centre'),

 -- 3.9 Health & medical (restricted cluster). Eyewear (3.13) is Eye clinics & opticians.
 (9001, 'pharmacy', NULL, 'HEALTH_MEDICAL', 'PRODUCT', 'PHARMACY', 'Pharmacy & medical store',
  'ಔಷಧಾಲಯ ಮತ್ತು ಮೆಡಿಕಲ್ ಸ್ಟೋರ್', 'en:pharmacy; en:chemist; en:medical shop; en:druggist; kn:ಮೆಡಿಕಲ್ ಶಾಪ್'),
 (9002, 'clinics-doctors', NULL, 'HEALTH_MEDICAL', 'SERVICE', 'MEDICAL', 'Clinics & doctors',
  'ಕ್ಲಿನಿಕ್‌ಗಳು ಮತ್ತು ವೈದ್ಯರು', 'en:doctor; en:clinic; kn:ಡಾಕ್ಟರ್; kn:ವೈದ್ಯರು'),
 (9003, 'general-physician', 'clinics-doctors', NULL, 'SERVICE', NULL, 'General physician', 'ಸಾಮಾನ್ಯ ವೈದ್ಯರು',
  'en:gp; en:general practitioner; en:family doctor'),
 (9004, 'dentist', 'clinics-doctors', NULL, 'SERVICE', NULL, 'Dentist', 'ದಂತ ವೈದ್ಯರು',
  'en:dental clinic; en:teeth doctor; kn:ಹಲ್ಲಿನ ಡಾಕ್ಟರ್'),
 (9005, 'paediatrician', 'clinics-doctors', NULL, 'SERVICE', NULL, 'Paediatrician', 'ಮಕ್ಕಳ ವೈದ್ಯರು',
  'en:pediatrician; en:child specialist; en:kids doctor'),
 (9006, 'gynaecologist', 'clinics-doctors', NULL, 'SERVICE', NULL, 'Gynaecologist', 'ಸ್ತ್ರೀರೋಗ ತಜ್ಞರು',
  'en:gynecologist; en:lady doctor'),
 (9007, 'dermatologist', 'clinics-doctors', NULL, 'SERVICE', NULL, 'Dermatologist', 'ಚರ್ಮರೋಗ ತಜ್ಞರು',
  'en:skin doctor; en:skin specialist'),
 (9008, 'ent-specialist', 'clinics-doctors', NULL, 'SERVICE', NULL, 'ENT specialist', 'ಕಿವಿ, ಮೂಗು, ಗಂಟಲು ತಜ್ಞರು',
  'en:ent doctor; en:ear nose throat'),
 (9009, 'hospitals-nursing-homes', NULL, 'HEALTH_MEDICAL', 'SERVICE', 'MEDICAL', 'Hospitals & nursing homes',
  'ಆಸ್ಪತ್ರೆಗಳು ಮತ್ತು ನರ್ಸಿಂಗ್ ಹೋಮ್‌ಗಳು', 'en:hospital; en:nursing home; kn:ಹಾಸ್ಪಿಟಲ್; kn-Latn:aaspatre'),
 (9010, 'diagnostic-labs', NULL, 'HEALTH_MEDICAL', 'SERVICE', 'HY', 'Diagnostic labs & sample collection',
  'ರೋಗನಿರ್ಣಯ ಪ್ರಯೋಗಾಲಯ ಮತ್ತು ಮಾದರಿ ಸಂಗ್ರಹ',
  'en:blood test; en:lab test; en:diagnostic centre; en:home sample collection; kn:ಲ್ಯಾಬ್'),
 (9011, 'physiotherapy', NULL, 'HEALTH_MEDICAL', 'SERVICE', 'HY', 'Physiotherapy', 'ಫಿಸಿಯೋಥೆರಪಿ',
  'en:physio; en:physiotherapist'),
 (9012, 'eye-clinics-opticians', NULL, 'HEALTH_MEDICAL', 'MIXED', 'SF_S', 'Eye clinics & opticians',
  'ಕಣ್ಣಿನ ಚಿಕಿತ್ಸಾಲಯ ಮತ್ತು ಕನ್ನಡಕ ಅಂಗಡಿ',
  'en:eyewear; en:spectacles; en:optical shop; en:eye hospital; en:contact lens; kn:ಕನ್ನಡಕ'),
 (9013, 'ayush', NULL, 'HEALTH_MEDICAL', 'SERVICE', 'MEDICAL', 'Ayurveda, homeopathy, siddha & unani',
  'ಆಯುರ್ವೇದ, ಹೋಮಿಯೋಪತಿ, ಸಿದ್ಧ ಮತ್ತು ಯುನಾನಿ',
  'en:ayush; en:ayurvedic doctor; en:homeopathy clinic; en:panchakarma'),
 (9014, 'home-nursing-caretakers', NULL, 'HEALTH_MEDICAL', 'SERVICE', 'SA', 'Home nursing & caretakers',
  'ಮನೆ ಶುಶ್ರೂಷೆ ಮತ್ತು ಆರೈಕೆದಾರರು', 'en:home nurse; en:patient care; en:caretaker'),
 (9015, 'medical-equipment', NULL, 'HEALTH_MEDICAL', 'MIXED', 'SF_P', 'Medical equipment sale & rental',
  'ವೈದ್ಯಕೀಯ ಉಪಕರಣ ಮಾರಾಟ ಮತ್ತು ಬಾಡಿಗೆ', 'en:wheelchair; en:oxygen concentrator; en:hospital bed rental'),
 (9016, 'ambulance-services', NULL, 'HEALTH_MEDICAL', 'SERVICE', 'SA', 'Ambulance services',
  'ಆಂಬ್ಯುಲೆನ್ಸ್ ಸೇವೆಗಳು', 'en:ambulance'),
 (9017, 'counselling-mental-health', NULL, 'HEALTH_MEDICAL', 'SERVICE', 'SF_S', 'Counselling & mental health',
  'ಆಪ್ತಸಮಾಲೋಚನೆ ಮತ್ತು ಮಾನಸಿಕ ಆರೋಗ್ಯ', 'en:counsellor; en:counseling; en:psychologist; en:therapist'),

 -- 3.10 Vehicles & automotive (SF / SA). Driving school (also 3.5) is in Classes; bike and car rental (3.20) are
 -- Self-drive rentals.
 (10001, 'car-service-repair', NULL, 'AUTOMOTIVE', 'SERVICE', 'SF_S', 'Car service & repair',
  'ಕಾರು ಸರ್ವೀಸ್ ಮತ್ತು ದುರಸ್ತಿ', 'en:car mechanic; en:car garage; en:car service centre; kn:ಕಾರ್ ಗ್ಯಾರೇಜ್'),
 (10002, 'bike-service-mechanic', NULL, 'AUTOMOTIVE', 'SERVICE', 'SF_S', 'Bike service & mechanic',
  'ಬೈಕ್ ಸರ್ವೀಸ್ ಮತ್ತು ಮೆಕ್ಯಾನಿಕ್', 'en:two wheeler service; en:bike mechanic; en:scooter repair'),
 (10003, 'tyres-puncture-repair', NULL, 'AUTOMOTIVE', 'MIXED', 'SF_S', 'Tyres & puncture repair',
  'ಟೈರ್ ಮತ್ತು ಪಂಕ್ಚರ್ ದುರಸ್ತಿ', 'en:puncture shop; en:tyre shop; en:tire; kn:ಪಂಕ್ಚರ್'),
 (10004, 'car-wash-detailing', NULL, 'AUTOMOTIVE', 'SERVICE', 'HY', 'Car wash & detailing',
  'ಕಾರ್ ವಾಶ್ ಮತ್ತು ಡಿಟೇಲಿಂಗ್', 'en:car cleaning; en:car polish; en:bike wash'),
 (10005, 'denting-painting', NULL, 'AUTOMOTIVE', 'SERVICE', 'SF_S', 'Denting & painting', 'ಡೆಂಟಿಂಗ್ ಮತ್ತು ಪೇಂಟಿಂಗ್',
  'en:car body repair; en:dent repair'),
 (10006, 'vehicle-batteries', NULL, 'AUTOMOTIVE', 'PRODUCT', 'SF_P', 'Vehicle batteries', 'ವಾಹನ ಬ್ಯಾಟರಿಗಳು',
  'en:car battery; en:bike battery'),
 (10007, 'spare-parts-accessories', NULL, 'AUTOMOTIVE', 'PRODUCT', 'SF_P', 'Spare parts & accessories',
  'ಬಿಡಿಭಾಗಗಳು ಮತ್ತು ಪರಿಕರಗಳು', 'en:auto parts; en:car accessories; en:bike accessories'),
 (10008, 'towing-roadside-help', NULL, 'AUTOMOTIVE', 'SERVICE', 'SA', 'Towing & roadside help',
  'ಟೋಯಿಂಗ್ ಮತ್ತು ರಸ್ತೆಬದಿ ನೆರವು', 'en:towing; en:breakdown service; en:crane service'),
 (10009, 'ev-charging-service', NULL, 'AUTOMOTIVE', 'SERVICE', 'SF_S', 'EV charging & EV service',
  'ಇವಿ ಚಾರ್ಜಿಂಗ್ ಮತ್ತು ಇವಿ ಸರ್ವೀಸ್',
  'en:ev charging station; en:electric vehicle charging; en:electric scooter service'),
 (10010, 'self-drive-rentals', NULL, 'AUTOMOTIVE', 'SERVICE', 'SF_S', 'Self-drive rentals', 'ಸ್ವಯಂ ಚಾಲನೆ ಬಾಡಿಗೆ ವಾಹನ',
  'en:bike rental; en:car rental; en:bike and car rental; en:self drive car'),
 (10011, 'puc-testing', NULL, 'AUTOMOTIVE', 'SERVICE', 'SF_S', 'Pollution (PUC) testing', 'ಮಾಲಿನ್ಯ (ಪಿಯುಸಿ) ಪರೀಕ್ಷೆ',
  'en:emission test; en:puc; en:pollution check'),
 (10012, 'rto-documentation-agents', NULL, 'AUTOMOTIVE', 'SERVICE', 'NOT_GOVERNMENT', 'RTO documentation agents',
  'ಆರ್‌ಟಿಒ ದಾಖಲೆ ಏಜೆಂಟರು', 'en:rto agent; en:driving licence agent; en:vehicle registration'),

 -- 3.11 Mobiles, computers & electronics (SF, P)
 (11001, 'mobile-phones-accessories', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'Mobile phones & accessories',
  'ಮೊಬೈಲ್ ಫೋನ್ ಮತ್ತು ಪರಿಕರಗಳು', 'en:mobile shop; en:phone shop; en:smartphone; kn:ಮೊಬೈಲ್ ಅಂಗಡಿ'),
 (11002, 'laptops-computers', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'Laptops & computers',
  'ಲ್ಯಾಪ್‌ಟಾಪ್ ಮತ್ತು ಕಂಪ್ಯೂಟರ್‌ಗಳು', 'en:computer shop; en:desktop'),
 (11003, 'computer-peripherals', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'Computer peripherals',
  'ಕಂಪ್ಯೂಟರ್ ಪೆರಿಫೆರಲ್‌ಗಳು', 'en:keyboard; en:mouse; en:printer; en:monitor'),
 (11004, 'tvs-home-appliances', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'TVs & home appliances',
  'ಟಿವಿ ಮತ್ತು ಗೃಹೋಪಯೋಗಿ ಉಪಕರಣಗಳು', 'en:electronics showroom; en:television; en:home appliances retail'),
 (11005, 'cameras', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'Cameras', 'ಕ್ಯಾಮೆರಾಗಳು',
  'en:camera shop; en:dslr'),
 (11006, 'cctv-security-devices', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'CCTV & security devices',
  'ಸಿಸಿಟಿವಿ ಮತ್ತು ಭದ್ರತಾ ಸಾಧನಗಳು', 'en:cctv camera; en:security camera'),
 (11007, 'gaming', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'Gaming', 'ಗೇಮಿಂಗ್',
  'en:video games; en:gaming console'),
 (11008, 'refurbished-electronics', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'Refurbished electronics',
  'ನವೀಕರಿಸಿದ ಎಲೆಕ್ಟ್ರಾನಿಕ್ಸ್', 'en:second hand mobile; en:used laptop; en:refurbished'),
 (11009, 'electronics-components', NULL, 'ELECTRONICS_MOBILE', 'PRODUCT', 'SF_P', 'Electronics components',
  'ಎಲೆಕ್ಟ್ರಾನಿಕ್ ಬಿಡಿಭಾಗಗಳು', 'en:electronic parts; en:electronic components'),

 -- 3.12 Furniture & home décor (SF, P)
 (12001, 'furniture', NULL, 'FURNITURE_HOME', 'PRODUCT', 'SF_P', 'Furniture', 'ಪೀಠೋಪಕರಣಗಳು',
  'en:furniture shop; en:sofa; en:bed; kn:ಫರ್ನಿಚರ್'),
 (12002, 'mattresses', NULL, 'FURNITURE_HOME', 'PRODUCT', 'SF_P', 'Mattresses', 'ಹಾಸಿಗೆಗಳು',
  'en:mattress; kn-Latn:haasige'),
 (12003, 'home-decor', NULL, 'FURNITURE_HOME', 'PRODUCT', 'SF_P', 'Home décor', 'ಗೃಹಾಲಂಕಾರ',
  'en:home decor; en:decor items'),
 (12004, 'curtains-upholstery', NULL, 'FURNITURE_HOME', 'PRODUCT', 'SF_P', 'Curtains & upholstery',
  'ಪರದೆ ಮತ್ತು ಅಪ್ಹೋಲ್ಸ್ಟರಿ', 'en:curtain shop; en:sofa covers'),
 (12005, 'kitchenware-utensils', NULL, 'FURNITURE_HOME', 'PRODUCT', 'SF_P', 'Kitchenware & utensils',
  'ಅಡುಗೆ ಸಾಮಗ್ರಿ ಮತ್ತು ಪಾತ್ರೆಗಳು', 'en:utensils; en:steel vessels; en:cookware; kn:ಪಾತ್ರೆ ಅಂಗಡಿ; kn-Latn:paatre'),
 (12006, 'carpets-rugs', NULL, 'FURNITURE_HOME', 'PRODUCT', 'SF_P', 'Carpets & rugs', 'ಕಾರ್ಪೆಟ್ ಮತ್ತು ರಗ್ಗುಗಳು',
  'en:carpet; en:door mats'),
 (12007, 'lighting-decor', NULL, 'FURNITURE_HOME', 'PRODUCT', 'SF_P', 'Lighting décor', 'ಅಲಂಕಾರಿಕ ದೀಪಗಳು',
  'en:lighting decor; en:chandelier; en:decorative lights'),
 (12008, 'furniture-appliance-rental', NULL, 'FURNITURE_HOME', 'SERVICE', 'SF_S', 'Furniture & appliance rental',
  'ಪೀಠೋಪಕರಣ ಮತ್ತು ಉಪಕರಣ ಬಾಡಿಗೆ', 'en:furniture on rent; en:appliance rental'),

 -- 3.13 Jewellery, watches & accessories (SF, P)
 (13001, 'gold-diamond-jewellery', NULL, 'JEWELLERY_ACCESSORIES', 'PRODUCT', 'SF_P', 'Gold & diamond jewellery',
  'ಚಿನ್ನ ಮತ್ತು ವಜ್ರದ ಆಭರಣಗಳು', 'en:jewellery shop; en:jewelry; en:gold shop; kn:ಚಿನ್ನದ ಅಂಗಡಿ; kn-Latn:chinna'),
 (13002, 'silver-articles', NULL, 'JEWELLERY_ACCESSORIES', 'PRODUCT', 'SF_P', 'Silver articles', 'ಬೆಳ್ಳಿ ವಸ್ತುಗಳು',
  'en:silver shop; kn-Latn:belli'),
 (13003, 'imitation-fashion-jewellery', NULL, 'JEWELLERY_ACCESSORIES', 'PRODUCT', 'SF_P',
  'Imitation & fashion jewellery', 'ಕೃತಕ ಮತ್ತು ಫ್ಯಾಷನ್ ಆಭರಣಗಳು',
  'en:imitation jewelry; en:artificial jewellery; en:covering jewellery'),
 (13004, 'jewellery-repair-polishing', NULL, 'JEWELLERY_ACCESSORIES', 'SERVICE', 'SF_S', 'Jewellery repair & polishing',
  'ಆಭರಣ ದುರಸ್ತಿ ಮತ್ತು ಪಾಲಿಶ್', 'en:gold polishing; en:jewelry repair'),
 (13005, 'watches', NULL, 'JEWELLERY_ACCESSORIES', 'PRODUCT', 'SF_P', 'Watches', 'ಕೈಗಡಿಯಾರಗಳು',
  'en:watch shop; kn:ವಾಚ್'),
 (13006, 'bags-belts-wallets', NULL, 'JEWELLERY_ACCESSORIES', 'PRODUCT', 'SF_P', 'Bags, belts & wallets',
  'ಬ್ಯಾಗ್, ಬೆಲ್ಟ್ ಮತ್ತು ವಾಲೆಟ್‌ಗಳು', 'en:handbags; en:purse; en:leather goods'),

 -- 3.14 Events, weddings & occasions (SA / HY)
 (14001, 'event-planners', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Event planners', 'ಕಾರ್ಯಕ್ರಮ ಯೋಜಕರು',
  'en:event management; en:event organiser'),
 (14002, 'wedding-planners', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Wedding planners', 'ಮದುವೆ ಯೋಜಕರು',
  'en:wedding planner; en:marriage planner'),
 (14003, 'decorators-flower-decoration', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Decorators & flower decoration',
  'ಅಲಂಕಾರಕರು ಮತ್ತು ಹೂವಿನ ಅಲಂಕಾರ', 'en:decoration; en:balloon decoration; en:stage decoration; en:mantap decoration'),
 (14004, 'photographers-videographers', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Photographers & videographers',
  'ಛಾಯಾಗ್ರಾಹಕರು ಮತ್ತು ವಿಡಿಯೋಗ್ರಾಫರ್‌ಗಳು', 'en:photographer; en:wedding photography; en:videography; kn:ಫೋಟೋಗ್ರಾಫರ್'),
 (14005, 'function-party-halls', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SF_S', 'Function & party halls',
  'ಕಲ್ಯಾಣ ಮಂಟಪ ಮತ್ತು ಪಾರ್ಟಿ ಹಾಲ್‌ಗಳು',
  'en:marriage hall; en:kalyana mantapa; en:party hall; en:banquet hall; kn:ಛತ್ರ; kn-Latn:choultry'),
 (14006, 'tent-shamiana-chairs', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Tent, shamiana & chairs',
  'ಟೆಂಟ್, ಶಾಮಿಯಾನ ಮತ್ತು ಕುರ್ಚಿಗಳು', 'en:shamiana; en:pandal; en:chair rental'),
 (14007, 'sound-lights-dj', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Sound, lights & DJ', 'ಧ್ವನಿ, ದೀಪ ಮತ್ತು ಡಿಜೆ',
  'en:dj; en:sound system rental'),
 (14008, 'band-nadaswaram-live-music', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Band, nadaswaram & live music',
  'ಬ್ಯಾಂಡ್, ನಾದಸ್ವರ ಮತ್ತು ನೇರ ಸಂಗೀತ', 'en:wedding band; en:live band; en:mangala vadya'),
 (14009, 'invitation-printing', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SF_S', 'Invitation printing',
  'ಆಮಂತ್ರಣ ಪತ್ರಿಕೆ ಮುದ್ರಣ', 'en:wedding cards; en:invitation cards; kn:ಲಗ್ನ ಪತ್ರಿಕೆ; kn-Latn:lagna patrike'),
 (14010, 'cake-makers', NULL, 'EVENTS_OCCASIONS', 'MIXED', 'HY', 'Cake makers', 'ಕೇಕ್ ತಯಾರಕರು',
  'en:custom cakes; en:birthday cake; en:home baker'),
 (14011, 'return-gifts', NULL, 'EVENTS_OCCASIONS', 'PRODUCT', 'SF_P', 'Return gifts', 'ರಿಟರ್ನ್ ಗಿಫ್ಟ್‌ಗಳು',
  'en:return gift; en:thamboola items'),
 (14012, 'kids-party-entertainers', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Kids'' party entertainers',
  'ಮಕ್ಕಳ ಪಾರ್ಟಿ ಮನರಂಜನೆ', 'en:birthday party entertainer; en:clown; en:balloon artist'),
 (14013, 'magicians-anchors', NULL, 'EVENTS_OCCASIONS', 'SERVICE', 'SA', 'Magicians & anchors',
  'ಜಾದೂಗಾರರು ಮತ್ತು ನಿರೂಪಕರು', 'en:magician; en:emcee; en:anchor'),

 -- 3.15 Religious & cultural services (SA). Temple & pooja items (also 3.4) are Pooja items.
 (15001, 'purohit-priest-services', NULL, 'RELIGIOUS_CULTURAL', 'SERVICE', 'SA', 'Purohit & priest services',
  'ಪುರೋಹಿತ ಮತ್ತು ಅರ್ಚಕ ಸೇವೆಗಳು',
  'en:pooja; en:homa; en:havan; en:griha pravesha; en:wedding priest; en:pandit; kn:ಪೂಜೆ; kn:ಹೋಮ; kn:ಗೃಹಪ್ರವೇಶ'),
 (15002, 'astrology-horoscope', NULL, 'RELIGIOUS_CULTURAL', 'SERVICE', 'NO_CLAIMS', 'Astrology & horoscope',
  'ಜ್ಯೋತಿಷ್ಯ ಮತ್ತು ಜಾತಕ', 'en:astrologer; en:jathaka; en:kundli; kn-Latn:jyotishya'),
 (15003, 'vastu-consultants', NULL, 'RELIGIOUS_CULTURAL', 'SERVICE', 'NO_CLAIMS', 'Vastu consultants',
  'ವಾಸ್ತು ಸಲಹೆಗಾರರು', 'en:vaastu; en:vastu shastra'),
 (15004, 'funeral-last-rites', NULL, 'RELIGIOUS_CULTURAL', 'SERVICE', 'FUNERAL', 'Funeral & last-rites services',
  'ಅಂತ್ಯಸಂಸ್ಕಾರ ಸೇವೆಗಳು', 'en:funeral services; en:last rites; en:hearse; en:freezer box'),

 -- 3.16 Professional & business services (restricted in part)
 (16001, 'ca-tax-gst-filing', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE', 'CA, tax & GST filing',
  'ಸಿಎ, ತೆರಿಗೆ ಮತ್ತು ಜಿಎಸ್‌ಟಿ ಸಲ್ಲಿಕೆ',
  'en:chartered accountant; en:income tax filing; en:itr filing; en:gst registration; en:auditor'),
 (16002, 'accountants-bookkeeping', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE',
  'Accountants & bookkeeping', 'ಲೆಕ್ಕಿಗರು ಮತ್ತು ಲೆಕ್ಕಪತ್ರ ನಿರ್ವಹಣೆ', 'en:accountant; en:bookkeeper'),
 (16003, 'lawyers-advocates', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'DIRECTORY', 'Lawyers & advocates', 'ವಕೀಲರು',
  'en:lawyer; en:advocate; en:legal advice; kn-Latn:vakeelaru'),
 (16004, 'notary', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'DIRECTORY', 'Notary', 'ನೋಟರಿ',
  'en:notary public; en:affidavit'),
 (16005, 'real-estate-agents', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'RERA', 'Real-estate agents & brokers',
  'ರಿಯಲ್ ಎಸ್ಟೇಟ್ ಏಜೆಂಟರು ಮತ್ತು ದಲ್ಲಾಳಿಗಳು', 'en:property dealer; en:house broker; en:rental broker; kn:ಬ್ರೋಕರ್'),
 (16006, 'architects', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE', 'Architects', 'ವಾಸ್ತುಶಿಲ್ಪಿಗಳು',
  'en:architect; en:building plan'),
 (16007, 'interior-designers', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE', 'Interior designers',
  'ಒಳಾಂಗಣ ವಿನ್ಯಾಸಕರು', 'en:interior designer; en:interior design'),
 -- No 08 §5 rule covers insurance agents yet: the cluster's restriction applies.
 (16008, 'insurance-agents', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'SF_S', 'Insurance agents', 'ವಿಮಾ ಏಜೆಂಟರು',
  'en:insurance; en:lic agent; en:health insurance'),
 (16009, 'documentation-agents', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'NOT_GOVERNMENT', 'Documentation agents',
  'ದಾಖಲೆ ಸೇವಾ ಏಜೆಂಟರು', 'en:passport agent; en:pan card; en:aadhaar help; en:documentation services'),
 (16010, 'translation', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE', 'Translation', 'ಅನುವಾದ ಸೇವೆಗಳು',
  'en:translator; en:translation services'),
 (16011, 'digital-marketing-web-design', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE',
  'Digital marketing & web design', 'ಡಿಜಿಟಲ್ ಮಾರ್ಕೆಟಿಂಗ್ ಮತ್ತು ವೆಬ್ ವಿನ್ಯಾಸ',
  'en:website design; en:seo services; en:social media marketing'),
 (16012, 'it-support-networking', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE', 'IT support & networking',
  'ಐಟಿ ಬೆಂಬಲ ಮತ್ತು ನೆಟ್‌ವರ್ಕಿಂಗ್', 'en:computer support; en:networking; en:wifi setup'),
 (16013, 'courier-parcel-services', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE',
  'Courier & parcel services',
  'ಕೊರಿಯರ್ ಮತ್ತು ಪಾರ್ಸೆಲ್ ಸೇವೆಗಳು', 'en:courier; en:parcel service; en:courier service'),
 (16014, 'security-services-guards', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE',
  'Security services & guards', 'ಭದ್ರತಾ ಸೇವೆಗಳು ಮತ್ತು ಕಾವಲುಗಾರರು', 'en:security guard; en:watchman'),
 (16015, 'manpower-agencies', NULL, 'PROFESSIONAL_SERVICES', 'SERVICE', 'OPEN_OFFICE', 'Manpower agencies',
  'ಮಾನವಶಕ್ತಿ ಏಜೆನ್ಸಿಗಳು', 'en:manpower; en:staffing agency; en:labour contractor'),

 -- 3.17 Printing, stationery & books (SF)
 (17001, 'xerox-printing', NULL, 'PRINTING_STATIONERY', 'SERVICE', 'SF_S', 'Xerox & printing', 'ಜೆರಾಕ್ಸ್ ಮತ್ತು ಮುದ್ರಣ',
  'en:photocopy; en:xerox shop; en:print out; kn:ಪ್ರಿಂಟ್'),
 (17002, 'dtp-lamination', NULL, 'PRINTING_STATIONERY', 'SERVICE', 'SF_S', 'DTP & lamination',
  'ಡಿಟಿಪಿ ಮತ್ತು ಲ್ಯಾಮಿನೇಶನ್', 'en:lamination; en:typing centre'),
 (17003, 'flex-banner-printing', NULL, 'PRINTING_STATIONERY', 'SERVICE', 'SF_S', 'Flex & banner printing',
  'ಫ್ಲೆಕ್ಸ್ ಮತ್ತು ಬ್ಯಾನರ್ ಮುದ್ರಣ', 'en:flex printing; en:banner'),
 (17004, 'visiting-cards', NULL, 'PRINTING_STATIONERY', 'SERVICE', 'SF_S', 'Visiting cards', 'ವಿಸಿಟಿಂಗ್ ಕಾರ್ಡ್‌ಗಳು',
  'en:business cards'),
 (17005, 'stationery', NULL, 'PRINTING_STATIONERY', 'PRODUCT', 'SF_P', 'Stationery', 'ಲೇಖನ ಸಾಮಗ್ರಿ',
  'en:stationery shop; en:stationary; kn:ಸ್ಟೇಷನರಿ'),
 (17006, 'school-office-supplies', NULL, 'PRINTING_STATIONERY', 'PRODUCT', 'SF_P', 'School & office supplies',
  'ಶಾಲಾ ಮತ್ತು ಕಚೇರಿ ಸಾಮಗ್ರಿ', 'en:office supplies; en:school supplies; en:notebooks'),
 (17007, 'bookstores', NULL, 'PRINTING_STATIONERY', 'PRODUCT', 'SF_P', 'Bookstores', 'ಪುಸ್ತಕ ಮಳಿಗೆಗಳು',
  'en:book shop; en:books; kn:ಪುಸ್ತಕದ ಅಂಗಡಿ; kn-Latn:pustaka'),
 (17008, 'second-hand-books', NULL, 'PRINTING_STATIONERY', 'PRODUCT', 'SF_P', 'Second-hand books', 'ಹಳೆಯ ಪುಸ್ತಕಗಳು',
  'en:used books; en:old books'),
 (17009, 'rubber-stamps', NULL, 'PRINTING_STATIONERY', 'SERVICE', 'SF_S', 'Rubber stamps', 'ರಬ್ಬರ್ ಸ್ಟ್ಯಾಂಪ್‌ಗಳು',
  'en:seal maker; en:stamp maker'),

 -- 3.18 Pets & animals. Pet sale and breeders get no category (Q12).
 (18001, 'pet-shops-food', NULL, 'PETS', 'PRODUCT', 'SF_P', 'Pet shops & pet food', 'ಸಾಕುಪ್ರಾಣಿ ಅಂಗಡಿ ಮತ್ತು ಆಹಾರ',
  'en:pet shop; en:pet store; en:dog food; en:cat food'),
 (18002, 'veterinary-clinics', NULL, 'PETS', 'SERVICE', 'SF_S', 'Veterinary clinics', 'ಪಶುವೈದ್ಯಕೀಯ ಚಿಕಿತ್ಸಾಲಯಗಳು',
  'en:vet; en:veterinarian; en:animal hospital; en:pet clinic; kn-Latn:pashu vaidya'),
 (18003, 'pet-grooming', NULL, 'PETS', 'SERVICE', 'HY', 'Pet grooming', 'ಸಾಕುಪ್ರಾಣಿ ಅಂದಗೊಳಿಸುವಿಕೆ',
  'en:dog grooming; en:pet spa'),
 (18004, 'pet-boarding-daycare', NULL, 'PETS', 'SERVICE', 'SF_S', 'Pet boarding & daycare',
  'ಸಾಕುಪ್ರಾಣಿ ವಸತಿ ಮತ್ತು ಡೇಕೇರ್', 'en:dog boarding; en:pet hostel'),
 (18005, 'pet-training', NULL, 'PETS', 'SERVICE', 'HY', 'Pet training', 'ಸಾಕುಪ್ರಾಣಿ ತರಬೇತಿ',
  'en:dog training; en:dog trainer'),
 (18006, 'aquariums-fish', NULL, 'PETS', 'PRODUCT', 'SF_P', 'Aquariums & fish', 'ಅಕ್ವೇರಿಯಂ ಮತ್ತು ಮೀನುಗಳು',
  'en:aquarium shop; en:fish tank'),

 -- 3.19 Sports & fitness. Gyms & fitness centres (also 3.8) are Gym.
 (19001, 'sports-goods-shops', NULL, 'SPORTS_FITNESS', 'PRODUCT', 'SF_P', 'Sports goods shops',
  'ಕ್ರೀಡಾ ಸಾಮಗ್ರಿ ಅಂಗಡಿಗಳು', 'en:sports shop; en:sports store; en:cricket bat'),
 (19002, 'turf-courts-grounds', NULL, 'SPORTS_FITNESS', 'SERVICE', 'SF_S', 'Turf, courts & grounds',
  'ಟರ್ಫ್, ಅಂಕಣಗಳು ಮತ್ತು ಮೈದಾನಗಳು', 'en:football turf; en:badminton court; en:box cricket'),
 (19003, 'swimming-pools', NULL, 'SPORTS_FITNESS', 'SERVICE', 'SF_S', 'Swimming pools', 'ಈಜುಕೊಳಗಳು',
  'en:swimming pool; kn-Latn:eejukola'),
 (19004, 'cycling-shops-repair', NULL, 'SPORTS_FITNESS', 'MIXED', 'SF_S', 'Cycling shops & repair',
  'ಸೈಕಲ್ ಅಂಗಡಿ ಮತ್ತು ದುರಸ್ತಿ', 'en:bicycle shop; en:cycle repair; kn:ಸೈಕಲ್ ಶಾಪ್'),
 (19005, 'personal-trainers', NULL, 'SPORTS_FITNESS', 'SERVICE', 'SA', 'Personal trainers', 'ವೈಯಕ್ತಿಕ ತರಬೇತುದಾರರು',
  'en:personal trainer; en:fitness trainer'),

 -- 3.20 Travel, transport & logistics. Packers & movers (3.1), courier (3.16) and bike & car rental (3.10) are
 -- categories there.
 (20001, 'travel-agents-tour-operators', NULL, 'TRAVEL_TRANSPORT', 'SERVICE', 'SF_S', 'Travel agents & tour operators',
  'ಪ್ರಯಾಣ ಏಜೆಂಟರು ಮತ್ತು ಪ್ರವಾಸ ಆಯೋಜಕರು', 'en:travel agency; en:tour packages; en:tours and travels'),
 (20002, 'taxi-cab-operators', NULL, 'TRAVEL_TRANSPORT', 'SERVICE', 'SA', 'Taxi & cab operators',
  'ಟ್ಯಾಕ್ಸಿ ಮತ್ತು ಕ್ಯಾಬ್ ಸೇವೆಗಳು', 'en:taxi; en:cab; en:outstation cab; en:airport taxi'),
 (20003, 'tempo-goods-transport', NULL, 'TRAVEL_TRANSPORT', 'SERVICE', 'SA', 'Tempo & goods transport',
  'ಟೆಂಪೋ ಮತ್ತು ಸರಕು ಸಾಗಣೆ', 'en:goods vehicle; en:mini truck; en:tempo; en:lorry'),
 (20004, 'bus-train-ticket-agents', NULL, 'TRAVEL_TRANSPORT', 'SERVICE', 'SF_S', 'Bus & train ticket agents',
  'ಬಸ್ ಮತ್ತು ರೈಲು ಟಿಕೆಟ್ ಏಜೆಂಟರು', 'en:ticket booking; en:bus tickets; en:train tickets'),

 -- 3.21 Childcare, eldercare & domestic help (restricted cluster). R0: registered agencies only; individuals
 -- from R1 with ID verification (Q6).
 (21001, 'day-care-creche', NULL, 'CARE_DOMESTIC', 'SERVICE', 'LICENCE_OPTIONAL', 'Day care & crèche',
  'ಡೇ ಕೇರ್ ಮತ್ತು ಶಿಶುಪಾಲನಾ ಕೇಂದ್ರ', 'en:daycare; en:creche; en:baby care centre'),
 (21002, 'babysitters-nannies', NULL, 'CARE_DOMESTIC', 'SERVICE', 'SA', 'Babysitters & nannies', 'ಮಕ್ಕಳ ಆರೈಕೆದಾರರು',
  'en:babysitter; en:nanny; en:ayah'),
 (21003, 'elder-care-attendants', NULL, 'CARE_DOMESTIC', 'SERVICE', 'SA', 'Elder care & attendants',
  'ಹಿರಿಯರ ಆರೈಕೆ ಮತ್ತು ಸಹಾಯಕರು', 'en:elderly care; en:old age care; en:attendant'),
 (21004, 'maids-housekeeping', NULL, 'CARE_DOMESTIC', 'SERVICE', 'SA', 'Maids & housekeeping', 'ಮನೆಗೆಲಸದವರು',
  'en:maid; en:house maid; en:domestic help; en:housekeeping'),
 (21005, 'cooks', NULL, 'CARE_DOMESTIC', 'SERVICE', 'SA', 'Cooks', 'ಅಡುಗೆಯವರು',
  'en:cook; en:home cook; kn-Latn:adugeyavaru'),
 (21006, 'personal-drivers', NULL, 'CARE_DOMESTIC', 'SERVICE', 'SA', 'Personal drivers', 'ವೈಯಕ್ತಿಕ ಚಾಲಕರು',
  'en:driver; en:acting driver; en:car driver'),

 -- 3.22 PGs, stays & rentals
 (22001, 'pg-hostels', NULL, 'STAY_RENTALS', 'SERVICE', 'PG', 'PG & hostels', 'ಪಿಜಿ ಮತ್ತು ವಸತಿ ನಿಲಯಗಳು',
  'en:pg; en:paying guest; en:hostel; en:ladies pg; en:mens pg'),
 (22002, 'service-apartments-guest-houses', NULL, 'STAY_RENTALS', 'SERVICE', 'SF_S',
  'Service apartments & guest houses', 'ಸರ್ವೀಸ್ ಅಪಾರ್ಟ್‌ಮೆಂಟ್ ಮತ್ತು ಅತಿಥಿ ಗೃಹಗಳು',
  'en:guest house; en:lodge; en:service apartment'),
 (22003, 'co-working-spaces', NULL, 'STAY_RENTALS', 'SERVICE', 'SF_S', 'Co-working spaces', 'ಸಹ-ಕೆಲಸದ ಸ್ಥಳಗಳು',
  'en:coworking; en:shared office'),
 (22004, 'storage-warehousing', NULL, 'STAY_RENTALS', 'SERVICE', 'SF_S', 'Storage & warehousing',
  'ಸಂಗ್ರಹಣೆ ಮತ್ತು ಗೋದಾಮು', 'en:warehouse; en:storage space; en:godown'),
 (22005, 'event-equipment-rental', NULL, 'STAY_RENTALS', 'SERVICE', 'SA', 'Event equipment rental',
  'ಕಾರ್ಯಕ್ರಮ ಉಪಕರಣ ಬಾಡಿಗೆ', 'en:party rentals; en:equipment hire'),

 -- 3.23 Garden, plants & agriculture
 (23001, 'plant-nurseries', NULL, 'GARDEN_AGRI', 'PRODUCT', 'SF_P', 'Plant nurseries', 'ಸಸ್ಯ ನರ್ಸರಿಗಳು',
  'en:nursery; en:plants; en:plant shop; kn:ನರ್ಸರಿ'),
 (23002, 'garden-tools-pots', NULL, 'GARDEN_AGRI', 'PRODUCT', 'SF_P', 'Garden tools & pots',
  'ತೋಟದ ಉಪಕರಣ ಮತ್ತು ಕುಂಡಗಳು', 'en:flower pots; en:garden tools'),
 (23003, 'seeds-fertilisers', NULL, 'GARDEN_AGRI', 'PRODUCT', 'SF_P', 'Seeds & fertilisers', 'ಬೀಜ ಮತ್ತು ಗೊಬ್ಬರ',
  'en:seeds; en:fertilizer; en:manure; kn-Latn:gobbara'),
 (23004, 'terrace-gardening-services', NULL, 'GARDEN_AGRI', 'SERVICE', 'SA', 'Terrace gardening services',
  'ತಾರಸಿ ತೋಟ ಸೇವೆಗಳು', 'en:terrace garden; en:kitchen garden'),
 (23005, 'agricultural-equipment-supplies', NULL, 'GARDEN_AGRI', 'PRODUCT', 'SF_P',
  'Agricultural equipment & supplies', 'ಕೃಷಿ ಉಪಕರಣ ಮತ್ತು ಸಾಮಗ್ರಿ',
  'en:farm equipment; en:sprayer; en:agri supplies'),

 -- 3.24 Toys, hobbies & gifts
 (24001, 'toy-stores', NULL, 'HOBBIES_GIFTS', 'PRODUCT', 'SF_P', 'Toy stores', 'ಆಟಿಕೆ ಅಂಗಡಿಗಳು',
  'en:toys; en:toy shop'),
 (24002, 'gift-shops', NULL, 'HOBBIES_GIFTS', 'PRODUCT', 'SF_P', 'Gift shops', 'ಉಡುಗೊರೆ ಅಂಗಡಿಗಳು',
  'en:gift shop; en:gifts'),
 (24003, 'musical-instrument-shops', NULL, 'HOBBIES_GIFTS', 'PRODUCT', 'SF_P', 'Musical instrument shops',
  'ಸಂಗೀತ ವಾದ್ಯ ಅಂಗಡಿಗಳು', 'en:music shop; en:guitar shop'),
 (24004, 'art-craft-supplies', NULL, 'HOBBIES_GIFTS', 'PRODUCT', 'SF_P', 'Art & craft supplies',
  'ಕಲೆ ಮತ್ತು ಕರಕುಶಲ ಸಾಮಗ್ರಿ', 'en:art supplies; en:craft materials'),
 (24005, 'hobby-collectibles', NULL, 'HOBBIES_GIFTS', 'PRODUCT', 'SF_P', 'Hobby & collectibles',
  'ಹವ್ಯಾಸ ಮತ್ತು ಸಂಗ್ರಹ ವಸ್ತುಗಳು', 'en:collectibles; en:coins and stamps'),
 (24006, 'party-supplies', NULL, 'HOBBIES_GIFTS', 'PRODUCT', 'SF_P', 'Party supplies', 'ಪಾರ್ಟಿ ಸಾಮಗ್ರಿ',
  'en:balloons; en:party items'),
 (24007, 'handicrafts', NULL, 'HOBBIES_GIFTS', 'PRODUCT', 'SF_P', 'Handicrafts', 'ಕರಕುಶಲ ವಸ್ತುಗಳು',
  'en:channapatna toys; en:sandalwood items; en:handicraft; kn:ಚನ್ನಪಟ್ಟಣ ಗೊಂಬೆ; kn-Latn:channapatna gombe'),

 -- 3.25 Banking & finance (restricted cluster). Loan agents get no category (Q11).
 (25001, 'banks-atms', NULL, 'FINANCE', 'SERVICE', 'DIRECTORY', 'Banks & ATMs', 'ಬ್ಯಾಂಕ್ ಮತ್ತು ಎಟಿಎಂಗಳು',
  'en:bank; en:atm'),
 (25002, 'money-exchange', NULL, 'FINANCE', 'SERVICE', 'DIRECTORY_RBI', 'Money exchange', 'ಹಣ ವಿನಿಮಯ',
  'en:forex; en:currency exchange'),
 (25003, 'gold-loan', NULL, 'FINANCE', 'SERVICE', 'DIRECTORY_RBI', 'Gold loan', 'ಚಿನ್ನದ ಸಾಲ',
  'en:gold loan company; kn-Latn:chinnada saala');

-- Ids follow the seed's pattern (0004): a fixed UUIDv7-shaped prefix and the row number.
CREATE FUNCTION pg_temp.catalog_id(prefix text, number bigint) RETURNS uuid
  LANGUAGE sql IMMUTABLE AS $$ SELECT (prefix || lpad(number::text, 12, '0'))::uuid $$;

-- Depth and path from the parent chain. sort_order is the catalog position: a root is its cluster's sort order
-- × 1000 + its position, a sub-category its parent's × 100 + its position. API-20.6 lists the roots of every
-- cluster at once, and search breaks ties by sort order, so both follow the catalog: cluster, category,
-- sub-category. This fits two levels; a third would overflow int from cluster 3 on (DEC-012 §4).
CREATE TEMPORARY TABLE catalog_tree ON COMMIT DROP AS
WITH RECURSIVE positioned_seed AS (
  SELECT seed.*,
    row_number() OVER (PARTITION BY coalesce(seed.parent_slug, seed.cluster) ORDER BY seed.number) AS position
  FROM catalog_seed seed),
tree AS (
  SELECT positioned.number, positioned.slug, positioned.cluster, 0 AS depth, '/' || positioned.slug || '/' AS path,
    cluster.sort_order * 1000 + positioned.position::int AS sort_order
  FROM positioned_seed positioned JOIN taxonomy.clusters cluster ON cluster.code = positioned.cluster
  WHERE positioned.parent_slug IS NULL
  UNION ALL
  SELECT positioned.number, positioned.slug, tree.cluster, tree.depth + 1, tree.path || positioned.slug || '/',
    tree.sort_order * 100 + positioned.position::int
  FROM positioned_seed positioned JOIN tree ON positioned.parent_slug = tree.slug)
SELECT tree.*, seed.parent_slug, seed.kind
FROM tree
JOIN catalog_seed seed ON seed.number = tree.number;

-- Every row above is in the tree, so a bad parent_slug or an unknown cluster stops the migration. Positions stay
-- inside their slot: at most 999 roots per cluster and 99 sub-categories per parent, at most two levels.
DO $$
BEGIN
  IF (SELECT count(*) FROM catalog_tree) <> (SELECT count(*) FROM catalog_seed) THEN
    RAISE EXCEPTION 'catalog seed: % rows are not under a known parent and cluster',
      (SELECT count(*) FROM catalog_seed) - (SELECT count(*) FROM catalog_tree);
  END IF;
  IF EXISTS (SELECT 1 FROM catalog_seed WHERE parent_slug IS NULL GROUP BY cluster HAVING count(*) > 999)
    OR EXISTS (SELECT 1 FROM catalog_seed WHERE parent_slug IS NOT NULL GROUP BY parent_slug HAVING count(*) > 99)
    OR EXISTS (SELECT 1 FROM catalog_tree WHERE depth > 1) THEN
    RAISE EXCEPTION 'catalog seed: too many categories in one slot, or deeper than two levels, for its sort orders';
  END IF;
END $$;

INSERT INTO taxonomy.categories (id, parent_id, slug, kind, cluster, depth, path, sort_order)
SELECT pg_temp.catalog_id('0193b000-0000-7000-8000-', category.number),
  pg_temp.catalog_id('0193b000-0000-7000-8000-', parent.number), category.slug, category.kind, category.cluster,
  category.depth, category.path, category.sort_order
FROM catalog_tree category
LEFT JOIN catalog_seed parent ON parent.slug = category.parent_slug
ORDER BY category.depth, category.number
ON CONFLICT (id) DO UPDATE SET parent_id = EXCLUDED.parent_id, slug = EXCLUDED.slug, kind = EXCLUDED.kind,
  cluster = EXCLUDED.cluster, depth = EXCLUDED.depth, path = EXCLUDED.path, sort_order = EXCLUDED.sort_order;

INSERT INTO taxonomy.category_translations (category_id, locale, name)
SELECT pg_temp.catalog_id('0193b000-0000-7000-8000-', seed.number), translation.locale, translation.name
FROM catalog_seed seed
CROSS JOIN LATERAL (VALUES ('en', seed.name_en), ('kn', seed.name_kn)) AS translation(locale, name)
ON CONFLICT (category_id, locale) DO UPDATE SET name = EXCLUDED.name;

-- normalized_alias is lower case; the API folds aliases further when it loads them (DEC-010, TextMatch).
INSERT INTO taxonomy.category_aliases (id, category_id, locale, alias, normalized_alias, source)
SELECT pg_temp.catalog_id('0193c000-0000-7000-8001-', seed.number * 100 + entry.position),
  pg_temp.catalog_id('0193b000-0000-7000-8000-', seed.number), split_part(entry.text, ':', 1),
  btrim(substr(entry.text, strpos(entry.text, ':') + 1)),
  lower(btrim(substr(entry.text, strpos(entry.text, ':') + 1))), 'CURATED'
FROM catalog_seed seed
CROSS JOIN LATERAL regexp_split_to_table(seed.aliases, ';\s*') WITH ORDINALITY AS entry(text, position)
ON CONFLICT (locale, normalized_alias, category_id) DO NOTHING;

INSERT INTO taxonomy.category_profiles (id, category_id, typical_location_type, allowed_location_types,
  allowed_price_types, required_credential, is_stock_tracked, is_restricted, is_directory_only, are_reviews_enabled,
  review_dimensions, are_promotions_allowed)
SELECT pg_temp.catalog_id('0193e000-0000-7000-8001-', seed.number),
  pg_temp.catalog_id('0193b000-0000-7000-8000-', seed.number), template.typical_location_type,
  template.allowed_location_types, template.allowed_price_types, template.required_credential,
  template.is_stock_tracked, template.is_restricted, template.is_directory_only, template.are_reviews_enabled,
  template.review_dimensions, template.are_promotions_allowed
FROM catalog_seed seed
JOIN catalog_profile_template template ON template.key = seed.profile;

-- 08 §2 attributes. Sarees: on each saree product (not the draping service). Classes: on each class group, which
-- its sub-categories inherit by key. Class batches are offer data (08 §4 G-3), not an attribute.
-- Enum values are codes; their EN/KN labels come with the provider forms (Epic 5/6).
INSERT INTO taxonomy.attribute_definitions (id, category_id, key, data_type, enum_values, label_en, label_kn)
SELECT pg_temp.catalog_id('0193b100-0000-7000-8000-', seed.number * 100 + attribute.position),
  pg_temp.catalog_id('0193b000-0000-7000-8000-', seed.number), attribute.key, attribute.data_type,
  attribute.enum_values, attribute.label_en, attribute.label_kn
FROM catalog_seed seed
JOIN (VALUES
  ('SAREE', 1, 'fabric', 'ENUM', '{SILK,COTTON,COTTON_SILK,GEORGETTE,CHIFFON,CREPE,LINEN,SYNTHETIC}'::text[],
   'Fabric', 'ಬಟ್ಟೆಯ ವಿಧ'),
  ('SAREE', 2, 'weave', 'TEXT', NULL, 'Weave', 'ನೇಯ್ಗೆ'),
  ('SAREE', 3, 'origin', 'ENUM', '{MYSORE,KANJEEVARAM,ILKAL,MOLAKALMURU,BANARASI,OTHER}', 'Origin', 'ಮೂಲ ಸ್ಥಳ'),
  ('SAREE', 4, 'colour', 'TEXT', NULL, 'Colour', 'ಬಣ್ಣ'),
  ('SAREE', 5, 'occasion', 'ENUM', '{WEDDING,FESTIVE,PARTY,OFFICE,DAILY}', 'Occasion', 'ಸಂದರ್ಭ'),
  ('CLASS', 1, 'age_group', 'ENUM', '{UNDER_5,AGE_5_TO_12,AGE_13_TO_17,ADULTS,ALL_AGES}', 'Age group', 'ವಯೋಮಾನ'),
  ('CLASS', 2, 'level', 'ENUM', '{BEGINNER,INTERMEDIATE,ADVANCED,ALL_LEVELS}', 'Level', 'ಹಂತ'),
  ('CLASS', 3, 'mode', 'ENUM', '{GROUP,ONE_TO_ONE}', 'Mode', 'ತರಗತಿ ವಿಧಾನ')
) AS attribute(owner, position, key, data_type, enum_values, label_en, label_kn)
  ON (attribute.owner = 'SAREE' AND seed.parent_slug = 'sarees' AND seed.kind = 'PRODUCT')
  OR (attribute.owner = 'CLASS' AND seed.cluster = 'CLASSES_LEARNING');

-- 08 §2 freshness examples with the 01 §5.4 reminders: groceries stock 2 days (reminder 12 h before), class fees
-- 90 days (reminder 1 day before). Stale after twice the window. Rows go on root categories (only roots have
-- `cluster` set here): stock on every grocery product category, not the delivery agents (a service); fees on every
-- class group. Sub-categories inherit from their parent (01 §5.4).
INSERT INTO taxonomy.freshness_policies (id, category_id, field, fresh_for, reminder_after, hide_claim_after)
SELECT pg_temp.catalog_id('0193d000-0000-7000-8001-', seed.number),
  pg_temp.catalog_id('0193b000-0000-7000-8000-', seed.number), freshness_window.field, freshness_window.fresh_for,
  freshness_window.reminder_after, freshness_window.hide_claim_after
FROM catalog_seed seed
JOIN (VALUES
  ('EVERYDAY_RETAIL', 'STOCK', interval '2 days', interval '36 hours', interval '4 days', true),
  ('CLASSES_LEARNING', 'PRICE', interval '90 days', interval '89 days', interval '180 days', false)
) AS freshness_window(cluster, field, fresh_for, reminder_after, hide_claim_after, is_for_products_only)
  ON freshness_window.cluster = seed.cluster AND (seed.kind = 'PRODUCT' OR NOT freshness_window.is_for_products_only);

-- The old roots were clusters (DEC-010 §1); their children now sit directly under the cluster. Their 0013 build
-- default profiles go too ("ST-023 replaces these"), so reactivating one would not bring back an outdated profile.
DELETE FROM taxonomy.category_profiles
WHERE category_id IN ('0193b000-0000-7000-8000-000000000001', '0193b000-0000-7000-8000-000000000002',
                      '0193b000-0000-7000-8000-000000000003', '0193b000-0000-7000-8000-000000000004');
UPDATE taxonomy.categories SET is_active = false
WHERE id IN ('0193b000-0000-7000-8000-000000000001', '0193b000-0000-7000-8000-000000000002',
             '0193b000-0000-7000-8000-000000000003', '0193b000-0000-7000-8000-000000000004');

DROP FUNCTION pg_temp.catalog_id(text, bigint);
