-- ST-042, UX-WEB-02, DEC-035 (architect review §11 q2): the sitemap's category × locality pages. A pair is listed,
-- and its page indexed, only when enough first-party branches are in it. The worker counts them once a day into
-- search.sitemap_category_localities, so the API's read never aggregates over search_documents.
--
-- A branch is in a locality when its own locality is that one, or when its service area covers the locality's centre
-- (the gazetteer has no boundaries yet). A branch is in a category when one of its documents has that category or a
-- category below it, as the search's category filter finds it.

-- ARC-02.3: Taxonomy's contract for the category tree; each active category with itself and every category above
-- it, up to the first inactive one. The search's category filter takes a category's visible subtree, so a document
-- under an inactive category never counts for the categories above it. The rest of visibility (the cluster) is the
-- API's: it drops pairs of a category it doesn't show.
CREATE VIEW taxonomy.v_public_category_ancestors AS
WITH RECURSIVE chain AS (
  SELECT category.id AS category_id, category.id AS ancestor_id, category.parent_id
  FROM taxonomy.categories category
  WHERE category.is_active
  UNION ALL
  SELECT chain.category_id, parent.id, parent.parent_id
  FROM chain
  JOIN taxonomy.categories parent ON parent.id = chain.parent_id
  WHERE parent.is_active
)
SELECT category_id, ancestor_id FROM chain;

-- ARC-02.3: Taxonomy's contract for where a gazetteer locality is.
CREATE VIEW taxonomy.v_public_localities AS
SELECT id AS locality_id, slug::text AS slug, centroid
FROM taxonomy.localities;

CREATE TABLE search.sitemap_category_localities (
  category_id uuid NOT NULL,
  locality_id uuid NOT NULL,
  first_party_count integer NOT NULL CONSTRAINT ck_sitemap_pairs_count CHECK (first_party_count > 0),
  refreshed_at timestamptz NOT NULL,
  CONSTRAINT pk_sitemap_category_localities PRIMARY KEY (category_id, locality_id)
);
COMMENT ON TABLE search.sitemap_category_localities IS
  'ST-042: the category × locality pairs with at least Search:Sitemap:MinimumFirstPartyCount first-party branches, '
  'rewritten daily by the search.sitemap-pairs-refresh job.';

-- The same lesson as 0037: on citext `~` ignores case, so the category slug check let capitals through.
ALTER TABLE taxonomy.categories
  DROP CONSTRAINT categories_slug_check,
  ADD CONSTRAINT ck_categories_slug CHECK (slug::text ~ '^[a-z0-9]+(-[a-z0-9]+)*$');
