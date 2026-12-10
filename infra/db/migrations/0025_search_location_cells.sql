-- ST-034, DEC-024: location cells, so a search reads the documents near its origin, not every match in the city.
-- On 5 lakh documents a keyword search spent its time on matches across Bengaluru that its radius then dropped: a
-- location condition beside the text one can't narrow a GIN scan, and the planner wouldn't AND a separate location
-- index with it. A document now lists the geohash5 cells of its place in `location_cells`, and the text, trigram and
-- category GIN indexes include that column, so one index scan finds the matches in a ring's cells (07 SR-3).

-- The geohash5 cells (0.0439453125 degrees square: 13 longitude bits and 12 latitude bits, aligned on 0) that a shape
-- touches, each named by its geohash after the prefix. Null for an empty shape.
CREATE FUNCTION search.geohash5_cells(shape geometry, prefix text) RETURNS text[]
  LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
  RETURN (
    SELECT array_agg(prefix || ST_GeoHash(ST_SetSRID(ST_MakePoint((cell_column + 0.5) * cell.size_degrees,
             (cell_row + 0.5) * cell.size_degrees), 4326), 5) ORDER BY cell_column, cell_row)
    FROM (VALUES (0.0439453125::float8)) AS cell(size_degrees)
    CROSS JOIN LATERAL generate_series(floor(ST_XMin(shape) / cell.size_degrees)::int,
      floor(ST_XMax(shape) / cell.size_degrees)::int) AS cell_column
    CROSS JOIN LATERAL generate_series(floor(ST_YMin(shape) / cell.size_degrees)::int,
      floor(ST_YMax(shape) / cell.size_degrees)::int) AS cell_row
    WHERE ST_Intersects(shape, ST_MakeEnvelope(cell_column * cell.size_degrees, cell_row * cell.size_degrees,
      (cell_column + 1) * cell.size_degrees, (cell_row + 1) * cell.size_degrees, 4326)));

-- A document's service-area cells carry its kind, so a query of only a place reads the offers covering the origin
-- without the branches' (DEC-024).
CREATE FUNCTION search.coverage_cell_prefix(doc_kind text) RETURNS text
  LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
  RETURN CASE WHEN doc_kind = 'OFFER' THEN 'co' ELSE 'cb' END;

-- The cell of the origin that a service area covering it touches, among documents of this kind.
CREATE FUNCTION search.covering_cell(origin geography, doc_kind text) RETURNS text
  LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
  RETURN search.coverage_cell_prefix(doc_kind) || ST_GeoHash(origin::geometry, 5);

-- A document's cells: 'p' and the cell of its storefront point (07 SD-2), and its kind's prefix and every cell its
-- generalised service area touches (07 SD-3). A service-area-only provider has no point (LOC-05.1).
CREATE FUNCTION search.location_cells(doc_kind text, public_point geography, coverage geography) RETURNS text[]
  LANGUAGE sql IMMUTABLE PARALLEL SAFE
  RETURN CASE WHEN public_point IS NULL THEN '{}'::text[] ELSE ARRAY['p' || ST_GeoHash(public_point::geometry, 5)] END
    || coalesce(search.geohash5_cells(coverage::geometry, search.coverage_cell_prefix(doc_kind)), '{}'::text[]);

-- The cells a ring can reach: 'p' and every cell within radius_meters of the origin on PostGIS's sphere (the circle's
-- bounding box: latitude ± the radius in degrees, longitude ± that over the cosine at the box's poleward edge, which
-- is at least the circle's widest longitude; 0.1 % wider for rounding), and the origin's own cell under both kinds'
-- service-area prefixes (covering_cell). A document in none of them can't be in the ring.
CREATE FUNCTION search.ring_cells(origin geography, radius_meters float8) RETURNS text[]
  LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
  RETURN (
    SELECT search.geohash5_cells(ST_Expand(origin::geometry,
             reach.degrees / cos(radians(least(abs(ST_Y(origin::geometry)) + reach.degrees, 89))), reach.degrees), 'p')
           || ARRAY[search.covering_cell(origin, 'OFFER'), search.covering_cell(origin, 'BRANCH')]
    FROM (SELECT degrees(radius_meters / 6371008.7714) * 1.001 AS degrees) AS reach);

-- Rewrites the table once (128 s on 5 lakh documents, all of this file under an exclusive lock). An indexer update
-- recomputes the cells; one that changes neither place writes the same cells, so a freshness update stays HOT
-- (07 SD-7) unless the row stores them compressed, as Postgres did from about 70 cells (a service area some 40 km
-- across): every write of such a row enters its cells in the three GIN indexes again (DEC-024).
ALTER TABLE search.search_documents ADD COLUMN location_cells text[] NOT NULL
  GENERATED ALWAYS AS (search.location_cells(doc_kind, public_point, coverage)) STORED;

DROP INDEX search.gix_sd_tsv;
DROP INDEX search.ix_sd_trgm;
DROP INDEX search.ix_sd_categories;
-- Search checks a service area with planar ST_Covers on the cells' candidates (DEC-024), so nothing reads this.
DROP INDEX search.gx_sd_coverage;
CREATE INDEX gix_sd_tsv_cells ON search.search_documents USING gin(tsv, location_cells) WHERE is_searchable;
CREATE INDEX ix_sd_trgm_cells ON search.search_documents
  USING gin(trigram_text gin_trgm_ops, location_cells) WHERE is_searchable;
-- Not partial: the indexer also finds unsearchable documents of a changed category (TaxonomyChanged).
CREATE INDEX ix_sd_categories_cells ON search.search_documents USING gin(category_ids, location_cells);
-- A price filter on a query of only a place: the nearest-first read would otherwise walk the point index past every
-- document the filter rejects (01 §3.5).
CREATE INDEX ix_sd_price ON search.search_documents (price_amount)
  WHERE is_searchable AND price_type IN ('FIXED', 'STARTING_AT');
