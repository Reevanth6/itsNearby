-- ST-034, DEC-024: bounds for a query of only a place with a filter. Its reads go nearest first through the point
-- index and stop once they hold enough documents the filters pass (07 SR-2). On 5 lakh documents a filter that
-- passes almost none ("minRating=5", a price type no branch has) made them walk the whole index: 4-5 s.

-- The box around every point within radius_meters of the origin: the one PostGIS's own ST_DWithin gives the point
-- index (_ST_Expand). As an index condition beside a nearest-first order it ends the read at the radius; ST_DWithin
-- there makes the planner read the whole radius and sort (320 ms for 1,000 branches, where the box takes 25 ms).
CREATE FUNCTION search.reach_box(origin geography, radius_meters float8) RETURNS geography
  LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
  RETURN _ST_Expand(origin, radius_meters);

-- An index per filter of 01 §3.5 that can pass few documents, so the planner can read those and sort them by
-- distance instead of walking the radius. A price range already has ix_sd_price (migration 0025). Each indexes a
-- column that freshness updates leave alone, so they stay HOT (07 SD-7).
CREATE INDEX ix_sd_rating ON search.search_documents (rating_avg) WHERE is_searchable AND rating_avg IS NOT NULL;
CREATE INDEX ix_sd_verified ON search.search_documents (doc_kind) WHERE is_searchable AND is_verified_provider;
CREATE INDEX ix_sd_price_type ON search.search_documents (price_type) WHERE is_searchable AND price_type IS NOT NULL;
-- The in-stock filter's freshness window varies by category, so it can't be an index condition: the index holds the
-- offers it can pass.
CREATE INDEX ix_sd_in_stock ON search.search_documents (id)
  WHERE is_searchable AND doc_kind = 'OFFER' AND management_status = 'MANAGED'
    AND stock_status IN ('IN_STOCK', 'LOW_STOCK');
