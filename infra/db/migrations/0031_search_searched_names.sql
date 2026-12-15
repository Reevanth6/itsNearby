-- ST-037 (DEC-027 item 2): catalog names people search for, counted per Indian day and locality from launch day, for
-- "Most searched near you" (step 2b, R1). A typed first page the API understood as a category or a brand adds one to
-- each. Anonymous by design (ANA-01.1): no user, session, device, address, coordinates, typed text or time of day.
-- An address counts once a day per name and locality, checked in each API replica's memory only (design note
-- Docs/design/ST-037-search-counts.md, option B). Not in 03 yet; listed for ST-086 (03 §3.9's demand_daily is the
-- Analytics module's). Rows go after 90 days (Search:Retention:SearchedNameDays, ARC-04.8).

CREATE TABLE search.searched_names (
  id           uuid PRIMARY KEY,
  day          date NOT NULL,                      -- Asia/Kolkata calendar day of the searches
  locality_id  uuid,                               -- the locality searched in or nearest the origin; null when none
  name_kind    text NOT NULL CONSTRAINT ck_searched_names_kind CHECK (name_kind IN ('CATEGORY', 'BRAND')),
  category_id  uuid,
  brand_name   text CONSTRAINT ck_searched_names_brand_length CHECK (char_length(brand_name) BETWEEN 1 AND 100),
  search_count integer NOT NULL CONSTRAINT ck_searched_names_count CHECK (search_count > 0),
  -- A brand is kept by its canonical name: the taxonomy has no brand ids yet (they arrive by expand-contract).
  CONSTRAINT ck_searched_names_one_name CHECK (
    (name_kind = 'CATEGORY' AND category_id IS NOT NULL AND brand_name IS NULL)
    OR (name_kind = 'BRAND' AND brand_name IS NOT NULL AND category_id IS NULL)),
  -- Its btree starts with day, so it also serves the purge's "day <". Step 2b adds its own index for its reads.
  CONSTRAINT ux_searched_names_day_locality_name
    UNIQUE NULLS NOT DISTINCT (day, locality_id, name_kind, category_id, brand_name)
);
