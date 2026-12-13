-- ST-042, UX-WEB-02, DEC-035: each locality gets a URL slug for the category × locality pages
-- (/{locale}/c/{category-slug}/{locality-slug}). Same rule as the category slugs (03 §3): lowercase ASCII words
-- joined by hyphens, built from the English name. A name with no ASCII letter or digit gives "locality".
--
-- The existing rows: same-named localities are told apart by a number, the broadest place (SUBURB, then TOWN, …)
-- keeping the plain slug, ties by id, so the slugs are the same on every database. The backfill is not an edit:
-- the touch trigger is off while it runs, so versions and updated_at stay as they were.
-- A new row (an admin's, LOC-01.5) without a slug gets one from the same rule and the first free number.

ALTER TABLE taxonomy.localities ADD COLUMN slug citext;

CREATE FUNCTION taxonomy.slug_of(name text) RETURNS text
LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$
  SELECT coalesce(nullif(trim(BOTH '-' FROM regexp_replace(lower(public.unaccent(name)), '[^a-z0-9]+', '-', 'g')),
                         ''),
                  'locality')
$$;

ALTER TABLE taxonomy.localities DISABLE TRIGGER trg_localities_touch;

WITH named AS (
  SELECT id, taxonomy.slug_of(name_en) AS base_slug,
         CASE kind
           WHEN 'SUBURB' THEN 1 WHEN 'TOWN' THEN 2 WHEN 'QUARTER' THEN 3 WHEN 'NEIGHBOURHOOD' THEN 4
           WHEN 'LOCALITY' THEN 5 WHEN 'VILLAGE' THEN 6 ELSE 7
         END AS breadth
  FROM taxonomy.localities
),
numbered AS (
  SELECT id, base_slug,
         row_number() OVER (PARTITION BY base_slug ORDER BY breadth, id) AS place_in_name
  FROM named
)
UPDATE taxonomy.localities locality
SET slug = CASE WHEN numbered.place_in_name = 1 THEN numbered.base_slug
                ELSE numbered.base_slug || '-' || numbered.place_in_name END
FROM numbered
WHERE numbered.id = locality.id;

ALTER TABLE taxonomy.localities ENABLE TRIGGER trg_localities_touch;

ALTER TABLE taxonomy.localities
  ALTER COLUMN slug SET NOT NULL,
  ADD CONSTRAINT ck_localities_slug CHECK (slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$');
CREATE UNIQUE INDEX ux_localities_slug ON taxonomy.localities (slug);
COMMENT ON COLUMN taxonomy.localities.slug IS
  'URL key of the category × locality pages (ST-042). Never reused for another locality.';

-- A new locality without a slug gets the first free one. Two inserts of the same name at once may pick the same
-- slug; the unique index then refuses the second, which the admin retries (LOC-01.5 edits are rare and manual).
CREATE FUNCTION taxonomy.fill_locality_slug() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
  base_slug text := taxonomy.slug_of(NEW.name_en);
  number_in_name integer := 1;
BEGIN
  IF NEW.slug IS NOT NULL THEN
    RETURN NEW;
  END IF;
  NEW.slug := base_slug;
  WHILE EXISTS (SELECT 1 FROM taxonomy.localities WHERE slug = NEW.slug) LOOP
    number_in_name := number_in_name + 1;
    NEW.slug := base_slug || '-' || number_in_name;
  END LOOP;
  RETURN NEW;
END
$$;

CREATE TRIGGER trg_localities_fill_slug BEFORE INSERT ON taxonomy.localities
  FOR EACH ROW EXECUTE FUNCTION taxonomy.fill_locality_slug();
