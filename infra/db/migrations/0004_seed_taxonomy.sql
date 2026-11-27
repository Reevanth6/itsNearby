-- Seed data. Build default (provisional): OD-02 priority neighbourhoods, OD-03 four priority clusters,
-- OD-07 global freshness windows. Replace when those decisions are closed.

INSERT INTO taxonomy.localities (id, name_en, name_kn, aliases, centroid, is_priority_neighborhood) VALUES
 ('0193a000-0000-7000-8000-000000000001','Whitefield','ವೈಟ್‌ಫೀಲ್ಡ್','{whitefield,vaitfild}', ST_GeogFromText('POINT(77.7500 12.9698)'), true),
 ('0193a000-0000-7000-8000-000000000002','Koramangala','ಕೋರಮಂಗಲ','{koramangala,kormangala}', ST_GeogFromText('POINT(77.6245 12.9352)'), true),
 ('0193a000-0000-7000-8000-000000000003','Jayanagar','ಜಯನಗರ','{jayanagar,jaynagar}', ST_GeogFromText('POINT(77.5938 12.9250)'), true),
 ('0193a000-0000-7000-8000-000000000004','Indiranagar','ಇಂದಿರಾನಗರ','{indiranagar,indranagar}', ST_GeogFromText('POINT(77.6408 12.9784)'), true),
 ('0193a000-0000-7000-8000-000000000005','HSR Layout','ಎಚ್‌ಎಸ್‌ಆರ್ ಲೇಔಟ್','{hsr,hsr layout}', ST_GeogFromText('POINT(77.6474 12.9116)'), true),
 ('0193a000-0000-7000-8000-000000000006','Malleshwaram','ಮಲ್ಲೇಶ್ವರಂ','{malleswaram,malleshwaram}', ST_GeogFromText('POINT(77.5713 13.0035)'), false),
 ('0193a000-0000-7000-8000-000000000007','Majestic','ಮೆಜೆಸ್ಟಿಕ್','{majestic,kempegowda bus station}', ST_GeogFromText('POINT(77.5713 12.9767)'), false);

INSERT INTO taxonomy.categories (id, parent_id, slug, kind, cluster, depth, path, sort_order, icon_key) VALUES
 ('0193b000-0000-7000-8000-000000000001', NULL, 'home-services',       'SERVICE', 'HOME_SERVICES',       0, '/home-services/', 1, 'home'),
 ('0193b000-0000-7000-8000-000000000002', NULL, 'electrical-hardware', 'PRODUCT', 'ELECTRICAL_HARDWARE', 0, '/electrical-hardware/', 2, 'bolt'),
 ('0193b000-0000-7000-8000-000000000003', NULL, 'appliance-repair',    'SERVICE', 'APPLIANCE_REPAIR',    0, '/appliance-repair/', 3, 'wrench'),
 ('0193b000-0000-7000-8000-000000000004', NULL, 'everyday-retail',     'PRODUCT', 'EVERYDAY_RETAIL',     0, '/everyday-retail/', 4, 'bag'),
 ('0193b000-0000-7000-8000-000000000011', '0193b000-0000-7000-8000-000000000001', 'plumbing',     'SERVICE', 'HOME_SERVICES', 1, '/home-services/plumbing/', 1, NULL),
 ('0193b000-0000-7000-8000-000000000012', '0193b000-0000-7000-8000-000000000001', 'electrician',  'SERVICE', 'HOME_SERVICES', 1, '/home-services/electrician/', 2, NULL),
 ('0193b000-0000-7000-8000-000000000021', '0193b000-0000-7000-8000-000000000002', 'fans',         'PRODUCT', 'ELECTRICAL_HARDWARE', 1, '/electrical-hardware/fans/', 1, NULL),
 ('0193b000-0000-7000-8000-000000000031', '0193b000-0000-7000-8000-000000000003', 'ac-repair',    'SERVICE', 'APPLIANCE_REPAIR', 1, '/appliance-repair/ac-repair/', 1, NULL),
 ('0193b000-0000-7000-8000-000000000041', '0193b000-0000-7000-8000-000000000004', 'groceries',    'PRODUCT', 'EVERYDAY_RETAIL', 1, '/everyday-retail/groceries/', 1, NULL);

INSERT INTO taxonomy.category_translations (category_id, locale, name) VALUES
 ('0193b000-0000-7000-8000-000000000001','en','Home services'),       ('0193b000-0000-7000-8000-000000000001','kn','ಗೃಹ ಸೇವೆಗಳು'),
 ('0193b000-0000-7000-8000-000000000002','en','Electrical & hardware'),('0193b000-0000-7000-8000-000000000002','kn','ವಿದ್ಯುತ್ ಮತ್ತು ಹಾರ್ಡ್‌ವೇರ್'),
 ('0193b000-0000-7000-8000-000000000003','en','Appliance repair'),    ('0193b000-0000-7000-8000-000000000003','kn','ಉಪಕರಣ ದುರಸ್ತಿ'),
 ('0193b000-0000-7000-8000-000000000004','en','Everyday retail'),     ('0193b000-0000-7000-8000-000000000004','kn','ದಿನಸಿ ಮತ್ತು ಚಿಲ್ಲರೆ'),
 ('0193b000-0000-7000-8000-000000000011','en','Plumbing'),            ('0193b000-0000-7000-8000-000000000011','kn','ಕೊಳಾಯಿ'),
 ('0193b000-0000-7000-8000-000000000012','en','Electrician'),         ('0193b000-0000-7000-8000-000000000012','kn','ಎಲೆಕ್ಟ್ರಿಷಿಯನ್'),
 ('0193b000-0000-7000-8000-000000000021','en','Fans'),                ('0193b000-0000-7000-8000-000000000021','kn','ಫ್ಯಾನ್‌ಗಳು'),
 ('0193b000-0000-7000-8000-000000000031','en','AC repair'),           ('0193b000-0000-7000-8000-000000000031','kn','ಎಸಿ ದುರಸ್ತಿ'),
 ('0193b000-0000-7000-8000-000000000041','en','Groceries'),           ('0193b000-0000-7000-8000-000000000041','kn','ದಿನಸಿ');

-- SRCH-02.1 fixture: Kannada and transliterated aliases for Plumbing.
INSERT INTO taxonomy.category_aliases (id, category_id, locale, alias, normalized_alias, source) VALUES
 ('0193c000-0000-7000-8000-000000000001','0193b000-0000-7000-8000-000000000011','kn','ನಲ್ಲಿ ರಿಪೇರಿ','ನಲ್ಲಿ ರಿಪೇರಿ','CURATED'),
 ('0193c000-0000-7000-8000-000000000002','0193b000-0000-7000-8000-000000000011','kn-Latn','nalli repair','nalli repair','CURATED'),
 ('0193c000-0000-7000-8000-000000000003','0193b000-0000-7000-8000-000000000011','en','tap repair','tap repair','CURATED');

-- OD-07 global freshness defaults (03 §3.3).
INSERT INTO taxonomy.freshness_policies (id, category_id, field, fresh_for, reminder_after, hide_claim_after) VALUES
 ('0193d000-0000-7000-8000-000000000001', NULL, 'PRICE',           '30 days', '25 days', '60 days'),
 ('0193d000-0000-7000-8000-000000000002', NULL, 'STOCK',           '72 hours','48 hours','7 days'),
 ('0193d000-0000-7000-8000-000000000003', NULL, 'SERVICE_DETAILS', '90 days', '80 days', '180 days');
