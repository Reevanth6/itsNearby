-- ST-113 (RENT-10, DEC-090; design Docs/design/ST-113-rental-search.md): "bike on rent" finds who rents bikes out. Two
-- facts: the words that say "on rent", and what each category rents out. English only while Kannada is on hold.

ALTER TABLE taxonomy.search_synonyms DROP CONSTRAINT ck_search_synonyms_kind;
ALTER TABLE taxonomy.search_synonyms ADD CONSTRAINT ck_search_synonyms_kind
  CHECK (kind IN ('SYNONYM','TRANSLITERATION','SPELLING','BRAND','UNIT','COMPOUND','FILLER','RENTAL'));

-- They expand to nothing. Matched by their exact text, so each spelling is a row.
INSERT INTO taxonomy.search_synonyms (id, locale, term_normalized, expands_to, kind)
SELECT ('0193e000-0000-7000-8000-' || lpad(to_hex(512 + word.position), 12, '0'))::uuid, 'en', word.term, '{}', 'RENTAL'
FROM unnest(ARRAY[
  'rent', 'rents', 'rental', 'rentals', 'renting', 'on rent', 'for rent', 'on rental', 'for rental', 'rent a',
  'rent an', 'hire', 'on hire', 'for hire', 'hire a', 'hire an', 'lease', 'on lease', 'for lease', 'to let'
]) WITH ORDINALITY AS word(term, position)
ON CONFLICT (locale, term_normalized, kind) DO NOTHING;

-- What people ask to rent from a category. Not an alias: "sofa" alone means buying one, so only a query with a rental
-- word reads this. A term may be in several categories.
CREATE TABLE taxonomy.category_rented_items (
  id uuid PRIMARY KEY,
  category_id uuid NOT NULL REFERENCES taxonomy.categories(id),
  locale text NOT NULL CONSTRAINT ck_category_rented_items_locale CHECK (locale IN ('en','kn','kn-Latn','mixed')),
  term_normalized text NOT NULL CONSTRAINT ck_category_rented_items_term CHECK (term_normalized <> ''),
  -- A house, flat or room: the answer then says that single homes aren't listed (08 §5 Q5, RENT-09).
  is_home boolean NOT NULL DEFAULT false,
  is_active boolean NOT NULL DEFAULT true,
  created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(),
  version integer NOT NULL DEFAULT 1);
CREATE UNIQUE INDEX ux_category_rented_items ON taxonomy.category_rented_items(category_id, locale, term_normalized);
CREATE TRIGGER trg_category_rented_items_touch BEFORE UPDATE ON taxonomy.category_rented_items
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();

-- Ids follow 0015: the category's catalog number × 100 + the position. The number is its id's last twelve characters,
-- decimal digits in every curated category. A plural matches its singular by sound.
INSERT INTO taxonomy.category_rented_items (id, category_id, locale, term_normalized, is_home)
SELECT ('0193b200-0000-7000-8000-'
        || lpad((right(category.id::text, 12)::bigint * 100 + item.position)::text, 12, '0'))::uuid,
  category.id, 'en', item.term, rented.is_home
FROM (VALUES
  ('self-drive-rentals', false, ARRAY['bike', 'car', 'scooter', 'scooty', 'two wheeler', 'motorcycle', 'motorbike',
    'activa', 'bicycle', 'cycle', 'electric scooter', 'suv', 'self drive', 'self drive car', 'self drive bike',
    'vehicle']),
  ('furniture-appliance-rental', false, ARRAY['furniture', 'sofa', 'sofa set', 'bed', 'cot', 'mattress', 'table',
    'dining table', 'study table', 'wardrobe', 'almirah', 'appliance', 'home appliance', 'fridge', 'refrigerator',
    'washing machine', 'tv', 'television', 'ac', 'air conditioner', 'cooler', 'air cooler', 'microwave',
    'water purifier']),
  ('costume-ethnic-wear-rental', false, ARRAY['costume', 'fancy dress', 'dress', 'lehenga', 'sherwani', 'saree', 'gown',
    'suit', 'blazer', 'tuxedo', 'ethnic wear', 'wedding dress']),
  ('event-equipment-rental', false, ARRAY['event equipment', 'party equipment', 'chair', 'tent', 'speaker',
    'sound system', 'mic', 'projector', 'generator', 'led screen', 'light', 'stage', 'camera']),
  ('tent-shamiana-chairs', false, ARRAY['chair', 'tent', 'shamiana', 'pandal']),
  ('sound-lights-dj', false, ARRAY['sound system', 'speaker', 'mic', 'light', 'dj']),
  ('medical-equipment', false, ARRAY['medical equipment', 'wheelchair', 'hospital bed', 'oxygen concentrator',
    'oxygen cylinder']),
  -- A meeting room isn't a home.
  ('co-working-spaces', false, ARRAY['meeting room', 'conference room', 'office', 'office space', 'desk']),
  ('storage-warehousing', false, ARRAY['warehouse', 'godown', 'storage space']),
  -- "House rent agreement" asks for the agreement.
  ('notary', false, ARRAY['agreement']),
  ('pg-hostels', true, ARRAY['house', 'home', 'flat', 'apartment', 'room', 'single room', '1bhk', '2bhk', '3bhk', 'bhk',
    'villa', 'accommodation']),
  ('service-apartments-guest-houses', true, ARRAY['house', 'home', 'flat', 'apartment', 'room', 'single room', '1bhk',
    '2bhk', '3bhk', 'bhk', 'villa', 'accommodation'])
) AS rented(slug, is_home, terms)
JOIN taxonomy.categories category ON category.slug = rented.slug
CROSS JOIN LATERAL unnest(rented.terms) WITH ORDINALITY AS item(term, position)
ON CONFLICT (category_id, locale, term_normalized) DO NOTHING;

-- "Self drive" says renting without a rental word, and only "self drive car" was known.
INSERT INTO taxonomy.category_aliases (id, category_id, locale, alias, normalized_alias, source)
SELECT ('0193b300-0000-7000-8000-' || lpad(alias.position::text, 12, '0'))::uuid, category.id, 'en', alias.text,
  alias.text, 'CURATED'
FROM taxonomy.categories category
CROSS JOIN unnest(ARRAY['self drive', 'self drive bike', 'self driving car']) WITH ORDINALITY AS alias(text, position)
WHERE category.slug = 'self-drive-rentals'
ON CONFLICT (locale, normalized_alias, category_id) DO NOTHING;
