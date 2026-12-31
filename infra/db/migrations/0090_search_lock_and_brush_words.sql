-- BUG-094 (NFR-05, 07 SD-5): "lock" finds a padlock and "brush" a toothbrush. Since BUG-085 a word that stands only
-- inside a longer one doesn't resemble it, so the words themselves have to say that they belong together. English only
-- while Kannada is on hold.

-- Matched by text or sound, so a plural needs no row of its own: "locks" and "brushes" read these too. Each row therefore
-- lists the singular and the plural; the form that was typed is left out when it is read.
-- "Paint brush" and "hair brush" are phrases, so the "brush" in them doesn't ask for toothbrushes. So is "lock repair",
-- which asks for a locksmith ("key maker" is a name of that category) and not for a lock to buy.
INSERT INTO taxonomy.search_synonyms (id, locale, term_normalized, expands_to, kind) VALUES
 ('0193e000-0000-7000-8000-000000000261', 'en', 'lock', '{lock,locks,padlock,padlocks}', 'SYNONYM'),
 ('0193e000-0000-7000-8000-000000000262', 'en', 'padlock', '{padlock,padlocks,pad lock}', 'COMPOUND'),
 ('0193e000-0000-7000-8000-000000000263', 'en', 'pad lock', '{padlock,padlocks}', 'COMPOUND'),
 ('0193e000-0000-7000-8000-000000000264', 'en', 'brush',
  '{brush,brushes,toothbrush,toothbrushes,paintbrush,paintbrushes,hairbrush,hairbrushes}', 'SYNONYM'),
 ('0193e000-0000-7000-8000-000000000265', 'en', 'paint brush', '{paintbrush,paintbrushes}', 'COMPOUND'),
 ('0193e000-0000-7000-8000-000000000266', 'en', 'paintbrush', '{paintbrush,paintbrushes,paint brush}', 'COMPOUND'),
 ('0193e000-0000-7000-8000-000000000267', 'en', 'hair brush', '{hairbrush,hairbrushes}', 'COMPOUND'),
 ('0193e000-0000-7000-8000-000000000268', 'en', 'hairbrush', '{hairbrush,hairbrushes,hair brush}', 'COMPOUND'),
 ('0193e000-0000-7000-8000-000000000269', 'en', 'lock repair', '{locksmith,key maker}', 'SYNONYM'),
 ('0193e000-0000-7000-8000-000000000270', 'en', 'lock opening', '{locksmith,key maker}', 'SYNONYM'),
 ('0193e000-0000-7000-8000-000000000271', 'en', 'locksmith', '{lock smith,key maker}', 'SYNONYM'),
 ('0193e000-0000-7000-8000-000000000272', 'en', 'lock smith', '{locksmith,key maker}', 'SYNONYM')
ON CONFLICT (locale, term_normalized, kind) DO NOTHING;

-- "Brush" alone is no category's name: it may be for teeth, hair, paint or the floor. Hair and floor brushes have no
-- category that names them, so their titles find them. "Lock repair" is a synonym above and not a name of the
-- locksmiths: a name is also matched by likeness, and "clock repair" is like it.
INSERT INTO taxonomy.category_aliases (id, category_id, locale, alias, normalized_alias, source)
SELECT ('0193b300-0000-7000-8000-' || lpad(word.position::text, 12, '0'))::uuid, category.id, 'en', word.alias,
  word.alias, 'CURATED'
FROM (VALUES
  (101, 'locks-door-hardware', 'lock'),
  (102, 'locks-door-hardware', 'padlock'),
  (103, 'locks-door-hardware', 'door lock'),
  (104, 'paints-painting-supplies', 'paint brush'),
  (105, 'paints-painting-supplies', 'paintbrush')
) AS word(position, slug, alias)
JOIN taxonomy.categories category ON category.slug = word.slug
ON CONFLICT (locale, normalized_alias, category_id) DO NOTHING;
