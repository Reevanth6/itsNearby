-- ST-040 follow-up (architect review, MAJOR): the open-now filter takes its weekly-pattern shortcut only while every
-- patterned branch's computed window still covers the request (min(periods_until) > now), and otherwise reads each
-- branch's own open periods, which end with its window: a stopped refresh fails closed. This index makes that min
-- one probe. Rows without a pattern (the indexer's placeholders) never take the shortcut, so they aren't counted.
SET LOCAL lock_timeout = '5s';
CREATE INDEX ix_branch_availability_until ON search.branch_availability (periods_until)
  WHERE hours_pattern_id IS NOT NULL;
