-- ST-032 GET /v1/search (07 SR-2/SR-3): what the search query needs that search_documents (0017) doesn't have.

-- A query's keywords as one tsquery: each keyword's forms (its spellings, transliterations and number-unit splits)
-- OR-ed, the keywords AND-ed. Both functions are strict, so a null form is skipped and no forms give null (no text
-- condition). Used in an uncorrelated subquery, so the tsv GIN index can use the result.
CREATE AGGREGATE search.tsquery_any(tsquery) (SFUNC = tsquery_or, STYPE = tsquery);
CREATE AGGREGATE search.tsquery_all(tsquery) (SFUNC = tsquery_and, STYPE = tsquery);

-- 03 §3.13: a sample (at most 5 %) of first-page searches, for relevance tuning. No user, session, device or origin
-- is kept. Rows are deleted after 30 days by the worker's search.retention-cleanup job (ARC-04.8), which this index
-- serves.
CREATE TABLE search.query_interpretations (
  id uuid PRIMARY KEY,
  raw_query text NOT NULL,
  normalized text NOT NULL,
  detected_locale text,
  interpreted jsonb NOT NULL,
  confidence real,
  result_counts jsonb,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_qi_created_at ON search.query_interpretations (created_at);
