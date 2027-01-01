-- BUG-103 (DEC-122; 08 §5 Q4): lawyers and notaries are hidden for now. An inactive category is in no list, page,
-- search, suggestion or sitemap, and no business can choose it. Nothing is deleted: showing one again is an UPDATE of
-- its row, and the second statement's row then goes, as 0073 has the same word under Notary.
UPDATE taxonomy.categories SET is_active = false WHERE slug IN ('lawyers-advocates', 'notary');

-- "House rent agreement" asks for a paper. With Notary hidden it would be read as a house on rent, so Documentation
-- agents takes the word. The id follows 0073: the category's catalog number × 100 + the position.
INSERT INTO taxonomy.category_rented_items (id, category_id, locale, term_normalized, is_home)
SELECT ('0193b200-0000-7000-8000-' || lpad((right(category.id::text, 12)::bigint * 100 + 1)::text, 12, '0'))::uuid,
  category.id, 'en', 'agreement', false
FROM taxonomy.categories category
WHERE category.slug = 'documentation-agents'
ON CONFLICT (category_id, locale, term_normalized) DO NOTHING;
