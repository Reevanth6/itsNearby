-- ST-042, UX-WEB-02, DEC-041: each locality gets a URL slug for the category × locality pages
-- (/{locale}/c/{category-slug}/{locality-slug}). Same rule as the category slugs (03 §3): lowercase ASCII words
-- joined by hyphens, built from the English name. A name with no ASCII letter or digit gives "locality".
--
-- The existing rows: same-named localities are told apart by a number, the broadest place (SUBURB, then TOWN, …)
-- keeping the plain slug, ties by id, so the slugs are the same on every database. The backfill is not an edit:
-- the touch trigger is off while it runs, so versions and updated_at stay as they were.
-- A new row (an admin's, LOC-01.5) without a slug gets one from the same rule and the first free number.

ALTER TABLE taxonomy.localities ADD COLUMN slug citext;

-- IMMUTABLE holds because unaccent is given its dictionary by name, not found through the search path.
CREATE FUNCTION taxonomy.slug_of(name text) RETURNS text
LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$
  SELECT coalesce(nullif(trim(BOTH '-' FROM regexp_replace(
                    lower(public.unaccent('public.unaccent'::regdictionary, name)), '[^a-z0-9]+', '-', 'g')), ''),
                  'locality')
$$;

ALTER TABLE taxonomy.localities DISABLE TRIGGER trg_localities_touch;

-- First the plain slugs, one for the broadest place of each name; then the others in the same order, each with the
-- first free number, so a numbered slug never takes the plain slug of another name ("Beguru 2" keeps beguru-2).
CREATE TEMPORARY TABLE locality_slug_order ON COMMIT DROP AS
SELECT id, base_slug,
       row_number() OVER (PARTITION BY base_slug ORDER BY breadth, id) AS place_in_name
FROM (
  SELECT id, taxonomy.slug_of(name_en) AS base_slug,
         CASE kind
           WHEN 'SUBURB' THEN 1 WHEN 'TOWN' THEN 2 WHEN 'QUARTER' THEN 3 WHEN 'NEIGHBOURHOOD' THEN 4
           WHEN 'LOCALITY' THEN 5 WHEN 'VILLAGE' THEN 6 ELSE 7
         END AS breadth
  FROM taxonomy.localities
) named;

UPDATE taxonomy.localities locality
SET slug = ordered.base_slug
FROM locality_slug_order ordered
WHERE ordered.id = locality.id AND ordered.place_in_name = 1;

DO $$
DECLARE
  later record;
  number_in_name integer;
  candidate text;
BEGIN
  FOR later IN SELECT id, base_slug FROM locality_slug_order WHERE place_in_name > 1
               ORDER BY base_slug, place_in_name LOOP
    number_in_name := 2;
    candidate := later.base_slug || '-2';
    WHILE EXISTS (SELECT 1 FROM taxonomy.localities WHERE slug = candidate) LOOP
      number_in_name := number_in_name + 1;
      candidate := later.base_slug || '-' || number_in_name;
    END LOOP;
    UPDATE taxonomy.localities SET slug = candidate WHERE id = later.id;
  END LOOP;
END
$$;

ALTER TABLE taxonomy.localities ENABLE TRIGGER trg_localities_touch;

ALTER TABLE taxonomy.localities
  ALTER COLUMN slug SET NOT NULL,
  -- Cast to text: on citext `~` ignores case, and a slug is lowercase.
  ADD CONSTRAINT ck_localities_slug CHECK (slug::text ~ '^[a-z0-9]+(-[a-z0-9]+)*$');
CREATE UNIQUE INDEX ux_localities_slug ON taxonomy.localities (slug);
COMMENT ON COLUMN taxonomy.localities.slug IS
  'URL key of the category × locality pages (ST-042). Never reused for another locality, and kept when the '
  'locality is renamed.';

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
