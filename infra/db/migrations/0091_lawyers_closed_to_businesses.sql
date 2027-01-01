-- BUG-103 (DEC-123, 08 §5 Q4): no lawyer or notary can join for the pilot. Advocates may not advertise, and whether even
-- a plain listing is safe is the lawyer's question (pack 2, L-42). As in 0069: customers still see the two categories, a
-- listing already in one stays, and opening one later is an UPDATE of its row.

UPDATE taxonomy.category_profiles profile SET is_closed_to_businesses = true
FROM taxonomy.categories category
WHERE category.id = profile.category_id AND category.slug IN ('lawyers-advocates', 'notary');
