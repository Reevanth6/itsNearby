-- BUG-041 (DEC-072 item 6, 01 5.4): stock is fresh for 1 day and a price for 7, in every category; the two windows of
-- 0015 for groceries' stock and class fees go. A claim is stale after twice its window. No reminder is sent yet
-- (NOT-01): its times are 12 hours and 1 day before the window ends. Service details keep their 90 days.
UPDATE taxonomy.freshness_policies
SET fresh_for = '1 day', reminder_after = '12 hours', hide_claim_after = '2 days', updated_at = now(),
    version = version + 1
WHERE category_id IS NULL AND field = 'STOCK';

UPDATE taxonomy.freshness_policies
SET fresh_for = '7 days', reminder_after = '6 days', hide_claim_after = '14 days', updated_at = now(),
    version = version + 1
WHERE category_id IS NULL AND field = 'PRICE';

DELETE FROM taxonomy.freshness_policies WHERE category_id IS NOT NULL AND field IN ('STOCK', 'PRICE');
