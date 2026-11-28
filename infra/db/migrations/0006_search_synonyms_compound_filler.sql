-- 01 §3.2 steps 5a/5b (approved 2026-11-27): FILLER phrases ("near me") and COMPOUND joined/split words.
ALTER TABLE taxonomy.search_synonyms DROP CONSTRAINT IF EXISTS search_synonyms_kind_check;
ALTER TABLE taxonomy.search_synonyms ADD CONSTRAINT ck_search_synonyms_kind
  CHECK (kind IN ('SYNONYM','TRANSLITERATION','SPELLING','BRAND','UNIT','COMPOUND','FILLER'));

-- Seed (admin-extendable). FILLER rows expand to nothing: the phrase is removed and the current origin is used.
INSERT INTO taxonomy.search_synonyms (id, locale, term_normalized, expands_to, kind) VALUES
 ('0193e000-0000-7000-8000-000000000001','en','near by','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000002','en','nearby','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000003','en','near me','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000004','en','close by','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000005','en','around me','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000006','kn','ಹತ್ತಿರ','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000007','kn','ಹತ್ರ','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000008','kn-Latn','hatra','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000009','kn-Latn','hattira','{}','FILLER'),
 ('0193e000-0000-7000-8000-000000000011','en','tooth brush','{toothbrush}','COMPOUND'),
 ('0193e000-0000-7000-8000-000000000012','en','toothbrush','{tooth brush}','COMPOUND'),
 ('0193e000-0000-7000-8000-000000000013','en','silk saree','{silksaree}','COMPOUND'),
 ('0193e000-0000-7000-8000-000000000014','en','silksaree','{silk saree}','COMPOUND'),
 ('0193e000-0000-7000-8000-000000000015','en','bharata natyam','{bharatanatyam}','COMPOUND'),
 ('0193e000-0000-7000-8000-000000000016','en','bharatanatyam','{bharata natyam}','COMPOUND');
