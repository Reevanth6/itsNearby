-- ST-053 slice e0 (DEC-062; design Docs/design/ST-053-provider-dashboard.md §38.10): labels for an ENUM attribute's
-- codes, so the provider's editor shows "Cotton silk" and "ಹತ್ತಿ ರೇಷ್ಮೆ", never COTTON_SILK. One label per code, in
-- the codes' order, and only beside codes; NULL when none is recorded, and the category detail then answers a null
-- label. Additive: the previous release reads enum_values alone and never these columns (ARC-08.4).
ALTER TABLE taxonomy.attribute_definitions
  ADD COLUMN enum_labels_en text[],
  ADD COLUMN enum_labels_kn text[],
  ADD CONSTRAINT ck_attribute_enum_labels_en
    CHECK (enum_labels_en IS NULL
         OR (enum_values IS NOT NULL AND cardinality(enum_labels_en) = cardinality(enum_values))),
  ADD CONSTRAINT ck_attribute_enum_labels_kn
    CHECK (enum_labels_kn IS NULL
         OR (enum_values IS NOT NULL AND cardinality(enum_labels_kn) = cardinality(enum_values)));

-- The launch catalog's codes (0015, 08 §2). A row whose codes differ from these (an admin's change) keeps no labels
-- rather than wrong ones. The Kannada labels are drafts for the ux-localization review.
UPDATE taxonomy.attribute_definitions definition
SET enum_labels_en = label.en, enum_labels_kn = label.kn
FROM (VALUES
  ('fabric', '{SILK,COTTON,COTTON_SILK,GEORGETTE,CHIFFON,CREPE,LINEN,SYNTHETIC}'::text[],
   '{Silk,Cotton,"Cotton silk",Georgette,Chiffon,Crepe,Linen,Synthetic}'::text[],
   '{ರೇಷ್ಮೆ,ಹತ್ತಿ,"ಹತ್ತಿ ರೇಷ್ಮೆ",ಜಾರ್ಜೆಟ್,ಶಿಫಾನ್,ಕ್ರೇಪ್,ಲಿನನ್,ಸಿಂಥೆಟಿಕ್}'::text[]),
  ('origin', '{MYSORE,KANJEEVARAM,ILKAL,MOLAKALMURU,BANARASI,OTHER}',
   '{Mysore,Kanjeevaram,Ilkal,Molakalmuru,Banarasi,Other}',
   '{ಮೈಸೂರು,ಕಾಂಜೀವರಂ,ಇಳಕಲ್,ಮೊಳಕಾಲ್ಮುರು,ಬನಾರಸಿ,ಇತರೆ}'),
  ('occasion', '{WEDDING,FESTIVE,PARTY,OFFICE,DAILY}',
   '{Wedding,Festive,Party,Office,"Daily wear"}',
   '{ಮದುವೆ,ಹಬ್ಬ,ಪಾರ್ಟಿ,ಕಚೇರಿ,"ದಿನನಿತ್ಯದ ಬಳಕೆ"}'),
  ('age_group', '{UNDER_5,AGE_5_TO_12,AGE_13_TO_17,ADULTS,ALL_AGES}',
   '{"Under 5","5 to 12 years","13 to 17 years",Adults,"All ages"}',
   '{"5 ವರ್ಷದೊಳಗೆ","5 ರಿಂದ 12 ವರ್ಷ","13 ರಿಂದ 17 ವರ್ಷ",ವಯಸ್ಕರು,"ಎಲ್ಲಾ ವಯಸ್ಸಿನವರು"}'),
  ('level', '{BEGINNER,INTERMEDIATE,ADVANCED,ALL_LEVELS}',
   '{Beginner,Intermediate,Advanced,"All levels"}',
   '{ಆರಂಭಿಕ,ಮಧ್ಯಮ,ಮುಂದುವರಿದ,"ಎಲ್ಲಾ ಹಂತಗಳು"}'),
  ('mode', '{GROUP,ONE_TO_ONE}', '{Group,One-to-one}', '{ಗುಂಪು,ವೈಯಕ್ತಿಕ}')
) AS label(key, codes, en, kn)
WHERE definition.key = label.key AND definition.enum_values = label.codes;
