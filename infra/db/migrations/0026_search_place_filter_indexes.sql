-- ST-034, DEC-024: bounds for a query of only a place with a filter. Its reads go nearest first through the point
-- index and stop once they hold enough documents the filters pass (07 SR-2). On 5 lakh documents a filter that
-- passes almost none ("minRating=5", a price type no branch has) made them walk the whole index: 4-5 s.

-- The box around every point within radius_meters of the origin: the one PostGIS's own ST_DWithin gives the point
-- index (_ST_Expand). As an index condition beside a nearest-first order it ends the read at the radius; ST_DWithin
-- there makes the planner read the whole radius and sort (320 ms for 1,000 branches, where the box takes 25 ms).
CREATE FUNCTION search.reach_box(origin geography, radius_meters float8) RETURNS geography
  LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
  RETURN _ST_Expand(origin, radius_meters);

-- Each kind by place: results take offers nearest first, then branches, and a filter can leave one kind out. From
-- gx_sd_point, which holds both, a read for one kind walks past all of the other nearby. A shop's offers share its
-- point (up to 1,000 a branch, ENT-01): beside 400 such shops a search of providers only took 1.9 s, now 7 ms. Among
-- 3.6 lakh branches with 2,000 offers, as at launch, a search of offers only took 163 ms, now 4 ms. gx_sd_point stays
-- for the probe of both kinds.
CREATE INDEX gx_sd_offer_point ON search.search_documents USING gist (public_point)
  WHERE is_searchable AND doc_kind = 'OFFER';
CREATE INDEX gx_sd_branch_point ON search.search_documents USING gist (public_point)
  WHERE is_searchable AND doc_kind = 'BRANCH';

-- An index per filter of 01 §3.5 that can pass few documents, so the planner can read those and sort them by
-- distance instead of walking the radius. A price range already has ix_sd_price (migration 0025). Each indexes a
-- column that stock and freshness updates leave alone, so they stay HOT (07 SD-7). The in-stock filter has none for
-- that reason: on 20,000 offers, with stock_status in a partial index's predicate, no stock change was HOT and
-- together they took 3.5 s and 53 MB of WAL, where without it all were HOT, in 0.3 s and 2 MB.
CREATE INDEX ix_sd_rating ON search.search_documents (rating_avg) WHERE is_searchable AND rating_avg IS NOT NULL;
CREATE INDEX ix_sd_verified ON search.search_documents (doc_kind) WHERE is_searchable AND is_verified_provider;
CREATE INDEX ix_sd_price_type ON search.search_documents (price_type) WHERE is_searchable AND price_type IS NOT NULL;
