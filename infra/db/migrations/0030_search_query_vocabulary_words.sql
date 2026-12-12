-- ST-034 (NFR-05): query vocabulary for words people type that the catalog's names and aliases don't hold, in
-- 03 §3.3's taxonomy.search_synonyms (01 §3.2 steps 5a and 6). Admin-managed like the rest; a row an admin already
-- added is kept. Every search needs each of its words in a document (SearchSql.Keywords), so one unknown word left
-- the whole query with nothing: these 22 rows took the relevance corpus from 89.5 % to 98.2 % (developer notes).
-- The Kannada forms are drafts until a fluent reader confirms them (05 §9, launch item A6).

INSERT INTO taxonomy.search_synonyms (id, locale, term_normalized, expands_to, kind) VALUES
 -- Step 5a: "shop" in Kannada, and "they do" ("laptop repair maadtare"), say nothing about what is wanted. A query
 -- of only these words is empty and finds nothing, as "near me" alone does.
 ('0193e000-0000-7000-8000-000000000101', 'kn', 'ಅಂಗಡಿ', '{}', 'FILLER'),
 ('0193e000-0000-7000-8000-000000000102', 'kn-Latn', 'angadi', '{}', 'FILLER'),
 ('0193e000-0000-7000-8000-000000000103', 'kn-Latn', 'maadtare', '{}', 'FILLER'),
 -- Step 6: Kannada typed in Latin letters, and English words borrowed into Kannada as they are spelt there.
 ('0193e000-0000-7000-8000-000000000111', 'kn-Latn', 'ripeari', '{repair}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000112', 'kn-Latn', 'friju', '{fridge,refrigerator}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000113', 'kn-Latn', 'tivi', '{tv,television}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000114', 'kn-Latn', 'fyaan', '{fan}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000115', 'kn-Latn', 'simentu', '{cement}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000116', 'kn-Latn', 'neerina', '{water}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000117', 'kn-Latn', 'eletrishiyan', '{electrician}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000122', 'kn', 'ಟ್ಯಾಂಕ್', '{tank}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000123', 'kn', 'ವೈರ್', '{wire}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000124', 'kn', 'ಬಲ್ಬ್', '{bulb}', 'TRANSLITERATION'),
 ('0193e000-0000-7000-8000-000000000125', 'kn', 'ಬ್ಯಾಟರಿ', '{battery}', 'TRANSLITERATION'),
 -- Kannada words and their English ones ("of water", "paint", "replacement", "of fruit").
 ('0193e000-0000-7000-8000-000000000121', 'kn', 'ನೀರಿನ', '{water}', 'SYNONYM'),
 ('0193e000-0000-7000-8000-000000000126', 'kn', 'ಬಣ್ಣ', '{paint,paints}', 'SYNONYM'),
 ('0193e000-0000-7000-8000-000000000127', 'kn', 'ಬದಲಾವಣೆ', '{replacement}', 'SYNONYM'),
 ('0193e000-0000-7000-8000-000000000128', 'kn', 'ಹಣ್ಣಿನ', '{fruit,fruits}', 'SYNONYM'),
 -- Common misspellings of shop words. Typo tolerance in general is the similar-title match's (DEC-025); these are
 -- what it misses because the word is short or most of it changed.
 ('0193e000-0000-7000-8000-000000000131', 'en', 'blub', '{bulb}', 'SPELLING'),
 ('0193e000-0000-7000-8000-000000000132', 'en', 'bakary', '{bakery}', 'SPELLING'),
 ('0193e000-0000-7000-8000-000000000133', 'en', 'grocry', '{grocery}', 'SPELLING'),
 ('0193e000-0000-7000-8000-000000000134', 'en', 'refrigirator', '{refrigerator}', 'SPELLING')
ON CONFLICT (locale, term_normalized, kind) DO NOTHING;
