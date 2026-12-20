-- ST-060 slice 6 (design Docs/design/ST-060-offers.md §23.14 item 3; search-relevance SR-1): the exact-model path
-- needs the query's brand, which only a BRAND synonym names (KeywordFinder), and no migration or seed had one. Curated
-- brands (source CURATED, admin-managed like the rest of the vocabulary; a row an admin already added is kept): every
-- brand of the relevance documents and the common brands of the four priority clusters, each as its own term with
-- expands_to its display name, and common misspellings as rows of their own that expand to the same name. English and
-- Latin only: Kannada work is deferred (owner, 2026-12-13).
--
-- More than the arm changes: a query of a brand and no category is a PRODUCT search (IntentRules), the suggestions
-- offer these brands (SuggestionIndex), and ST-037 counts the brands searched. The owner approves this list before it
-- reaches a shared database (design §23.14 item 3); migrations are forward-only, so a later change is a new file or
-- the admin editor.
INSERT INTO taxonomy.search_synonyms (id, locale, term_normalized, expands_to, kind) VALUES
 ('0193e000-0000-7000-8000-000000000135', 'en', 'aashirvaad', '{"Aashirvaad"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000136', 'en', 'ashirvad', '{"Aashirvaad"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000137', 'en', 'aashirvad', '{"Aashirvaad"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000138', 'en', 'anchor', '{"Anchor"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000139', 'en', 'asian paints', '{"Asian Paints"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000013a', 'en', 'birla white', '{"Birla White"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000013b', 'en', 'bosch', '{"Bosch"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000013c', 'en', 'bosh', '{"Bosch"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000013d', 'en', 'colgate', '{"Colgate"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000013e', 'en', 'crompton', '{"Crompton"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000013f', 'en', 'cromton', '{"Crompton"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000140', 'en', 'crompten', '{"Crompton"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000141', 'en', 'dorset', '{"Dorset"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000142', 'en', 'exide', '{"Exide"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000143', 'en', 'finolex', '{"Finolex"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000144', 'en', 'godrej', '{"Godrej"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000145', 'en', 'godraj', '{"Godrej"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000146', 'en', 'havells', '{"Havells"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000147', 'en', 'havels', '{"Havells"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000148', 'en', 'havel', '{"Havells"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000149', 'en', 'hindware', '{"Hindware"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000014a', 'en', 'hindwear', '{"Hindware"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000014b', 'en', 'jsw', '{"JSW"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000014c', 'en', 'jaquar', '{"Jaquar"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000014e', 'en', 'kent', '{"Kent"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000014f', 'en', 'legrand', '{"Legrand"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000150', 'en', 'luminous', '{"Luminous"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000151', 'en', 'luminus', '{"Luminous"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000152', 'en', 'nandini', '{"Nandini"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000153', 'en', 'oral b', '{"Oral-B"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000154', 'en', 'philips', '{"Philips"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000155', 'en', 'philps', '{"Philips"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000156', 'en', 'phillips', '{"Philips"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000157', 'en', 'sintex', '{"Sintex"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000158', 'en', 'supreme', '{"Supreme"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000159', 'en', 'surf excel', '{"Surf Excel"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000015a', 'en', 'ultratech', '{"UltraTech"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000015b', 'en', 'usha', '{"Usha"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000015c', 'en', 'wipro', '{"Wipro"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000015d', 'en', 'lg', '{"LG"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000015e', 'en', 'samsung', '{"Samsung"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000015f', 'en', 'samsang', '{"Samsung"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000160', 'en', 'whirlpool', '{"Whirlpool"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000161', 'en', 'whirlpol', '{"Whirlpool"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000162', 'en', 'voltas', '{"Voltas"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000163', 'en', 'daikin', '{"Daikin"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000164', 'en', 'blue star', '{"Blue Star"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000165', 'en', 'ifb', '{"IFB"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000166', 'en', 'bajaj', '{"Bajaj"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000167', 'en', 'prestige', '{"Prestige"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000168', 'en', 'prestig', '{"Prestige"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000169', 'en', 'butterfly', '{"Butterfly"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000016a', 'en', 'orient', '{"Orient"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000016b', 'en', 'polycab', '{"Polycab"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000016c', 'en', 'v guard', '{"V-Guard"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000016d', 'en', 'aquaguard', '{"Aquaguard"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000016e', 'en', 'pigeon', '{"Pigeon"}', 'BRAND'),
 ('0193e000-0000-7000-8000-00000000016f', 'en', 'amul', '{"Amul"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000170', 'en', 'britannia', '{"Britannia"}', 'BRAND'),
 ('0193e000-0000-7000-8000-000000000171', 'en', 'tata', '{"Tata"}', 'BRAND')
ON CONFLICT (locale, term_normalized, kind) DO NOTHING;
