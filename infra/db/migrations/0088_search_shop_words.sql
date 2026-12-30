-- BUG-012, BUG-011 (DEC-110; design Docs/design/BUG-007-second-look.md §2): "electrical shop" asks for shops. The word
-- says what kind of result is wanted, so a shop's document needn't hold it, as it had to until now.

ALTER TABLE taxonomy.search_synonyms DROP CONSTRAINT ck_search_synonyms_kind;
ALTER TABLE taxonomy.search_synonyms ADD CONSTRAINT ck_search_synonyms_kind
  CHECK (kind IN ('SYNONYM','TRANSLITERATION','SPELLING','BRAND','UNIT','COMPOUND','FILLER','RENTAL','SHOP'));

-- They expand to nothing. Matched by their exact text, so each spelling is a row; a row an admin already added is
-- kept. The release still running while this one is deployed reads them as synonyms without other forms (its
-- QueryVocabulary leaves only FILLER and RENTAL out of them), so there "shop" is a keyword as it was. Kannada's "shop"
-- stays a filler too (0030), so it leaves every query as before, in both releases.
INSERT INTO taxonomy.search_synonyms (id, locale, term_normalized, expands_to, kind) VALUES
 ('0193e000-0000-7000-8000-000000000241', 'en', 'shop', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000242', 'en', 'shops', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000243', 'en', 'store', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000244', 'en', 'stores', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000245', 'en', 'showroom', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000246', 'en', 'showrooms', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000247', 'en', 'dealer', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000248', 'en', 'dealers', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000249', 'kn', 'ಅಂಗಡಿ', '{}', 'SHOP'),
 ('0193e000-0000-7000-8000-000000000250', 'kn-Latn', 'angadi', '{}', 'SHOP')
ON CONFLICT (locale, term_normalized, kind) DO NOTHING;
