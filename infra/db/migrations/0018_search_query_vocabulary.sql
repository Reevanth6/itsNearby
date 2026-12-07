-- ST-031 query understanding: vocabulary 01 §3.2 names that the seed lacked, in the 03 §3.3 tables
-- (taxonomy.search_synonyms, taxonomy.category_aliases). Admin-managed like the rest (source CURATED); a row an admin
-- already added is kept.

-- Step 5a: "pakka" (Kannada for "beside", in Latin letters) is one of the filler phrases the step lists. Fillers
-- also match by sound, so "ಪಕ್ಕ" (the Kannada spelling) is removed with it.
INSERT INTO taxonomy.search_synonyms (id, locale, term_normalized, expands_to, kind) VALUES
 ('0193e000-0000-7000-8000-000000000017', 'kn-Latn', 'pakka', '{}', 'FILLER')
ON CONFLICT (locale, term_normalized, kind) DO NOTHING;

-- Step 6: "ನಲ್ಲಿ" (tap) alone finds Plumbing, as the step's example says; "nalli" is how it is typed in Latin letters.
INSERT INTO taxonomy.category_aliases (id, category_id, locale, alias, normalized_alias, source) VALUES
 ('0193c000-0000-7000-8000-000000000004', '0193b000-0000-7000-8000-000000000011',
  'kn', 'ನಲ್ಲಿ', 'ನಲ್ಲಿ', 'CURATED'),
 ('0193c000-0000-7000-8000-000000000005', '0193b000-0000-7000-8000-000000000011',
  'kn-Latn', 'nalli', 'nalli', 'CURATED')
ON CONFLICT (locale, normalized_alias, category_id) DO NOTHING;
