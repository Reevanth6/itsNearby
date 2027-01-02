-- BUG-100 (design §5; DEC-132), step one of two: where the check of a shop's texts for barred words is stored. Nothing
-- public reads it yet: a later migration switches the views, once every stored row has been checked.
--
-- On each row that customers read a text from:
--   words_list_version  the version of the word list the texts were last read with; 0 is "not checked"
--   words_checked_at    when
--   words_hidden        the held texts, by their code
ALTER TABLE provider.businesses
  ADD COLUMN words_list_version integer NOT NULL DEFAULT 0 CHECK (words_list_version >= 0),
  ADD COLUMN words_checked_at timestamptz,
  ADD COLUMN words_hidden text[] NOT NULL DEFAULT '{}' CHECK (words_hidden <@ ARRAY['DESCRIPTION']);
ALTER TABLE provider.branches
  ADD COLUMN words_list_version integer NOT NULL DEFAULT 0 CHECK (words_list_version >= 0),
  ADD COLUMN words_checked_at timestamptz,
  ADD COLUMN words_hidden text[] NOT NULL DEFAULT '{}' CHECK (words_hidden <@ ARRAY['NAME', 'ADDRESS']);
ALTER TABLE provider.branch_special_hours
  ADD COLUMN words_list_version integer NOT NULL DEFAULT 0 CHECK (words_list_version >= 0),
  ADD COLUMN words_checked_at timestamptz,
  ADD COLUMN words_hidden text[] NOT NULL DEFAULT '{}' CHECK (words_hidden <@ ARRAY['LABEL']);
ALTER TABLE catalog.offers
  ADD COLUMN words_list_version integer NOT NULL DEFAULT 0 CHECK (words_list_version >= 0),
  ADD COLUMN words_checked_at timestamptz,
  ADD COLUMN words_hidden text[] NOT NULL DEFAULT '{}' CHECK (words_hidden <@ ARRAY['ITEM']);

-- The job's question, every few minutes: which rows were last read with an older list? Normally none.
CREATE INDEX ix_businesses_words_list ON provider.businesses (words_list_version);
CREATE INDEX ix_branches_words_list ON provider.branches (words_list_version);
CREATE INDEX ix_branch_special_hours_words_list ON provider.branch_special_hours (words_list_version);
CREATE INDEX ix_offers_words_list ON catalog.offers (words_list_version);
-- And which held labels are of days that are over, so that nobody has to look at them any more?
CREATE INDEX ix_branch_special_hours_held ON provider.branch_special_hours (date_to)
  WHERE words_hidden <> ARRAY[]::text[];

-- The check is no change of the shop's: it moves neither the version (an owner with an open form would get a 412) nor
-- updated_at (the public "last updated"). A check that changes what customers see moves the version itself.
DROP TRIGGER trg_businesses_touch ON provider.businesses;
CREATE TRIGGER trg_businesses_touch BEFORE UPDATE ON provider.businesses
  FOR EACH ROW WHEN (OLD.words_checked_at IS NOT DISTINCT FROM NEW.words_checked_at)
  EXECUTE FUNCTION platform.touch_row();
DROP TRIGGER trg_branches_touch ON provider.branches;
CREATE TRIGGER trg_branches_touch BEFORE UPDATE ON provider.branches
  FOR EACH ROW WHEN (OLD.words_checked_at IS NOT DISTINCT FROM NEW.words_checked_at)
  EXECUTE FUNCTION platform.touch_row();
DROP TRIGGER trg_branch_special_hours_touch ON provider.branch_special_hours;
CREATE TRIGGER trg_branch_special_hours_touch BEFORE UPDATE ON provider.branch_special_hours
  FOR EACH ROW WHEN (OLD.words_checked_at IS NOT DISTINCT FROM NEW.words_checked_at)
  EXECUTE FUNCTION platform.touch_row();
DROP TRIGGER trg_offers_touch ON catalog.offers;
CREATE TRIGGER trg_offers_touch BEFORE UPDATE ON catalog.offers
  FOR EACH ROW WHEN (OLD.words_checked_at IS NOT DISTINCT FROM NEW.words_checked_at)
  EXECUTE FUNCTION platform.touch_row();

-- A changed text is an unchecked one, whoever writes it: an older release, or a path that forgets the check.
CREATE FUNCTION platform.uncheck_words() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN NEW.words_list_version := 0; RETURN NEW; END $$;
CREATE TRIGGER trg_businesses_words BEFORE UPDATE OF description ON provider.businesses
  FOR EACH ROW WHEN (OLD.description IS DISTINCT FROM NEW.description)
  EXECUTE FUNCTION platform.uncheck_words();
CREATE TRIGGER trg_branches_words BEFORE UPDATE OF name, name_kn, public_address_text ON provider.branches
  FOR EACH ROW WHEN ((OLD.name, OLD.name_kn, OLD.public_address_text)
    IS DISTINCT FROM (NEW.name, NEW.name_kn, NEW.public_address_text))
  EXECUTE FUNCTION platform.uncheck_words();
CREATE TRIGGER trg_branch_special_hours_words BEFORE UPDATE OF note ON provider.branch_special_hours
  FOR EACH ROW WHEN (OLD.note IS DISTINCT FROM NEW.note)
  EXECUTE FUNCTION platform.uncheck_words();
-- A catalog item's own texts are never updated, so an offer's texts change with its item only when it points at another.
CREATE TRIGGER trg_offers_words
  BEFORE UPDATE OF catalog_item_id, title_override, title_override_kn, description, description_kn, price_unit,
    price_unit_kn, attributes, batches ON catalog.offers
  FOR EACH ROW WHEN ((OLD.catalog_item_id, OLD.title_override, OLD.title_override_kn, OLD.description,
      OLD.description_kn, OLD.price_unit, OLD.price_unit_kn, OLD.attributes, OLD.batches)
    IS DISTINCT FROM (NEW.catalog_item_id, NEW.title_override, NEW.title_override_kn, NEW.description,
      NEW.description_kn, NEW.price_unit, NEW.price_unit_kn, NEW.attributes, NEW.batches))
  EXECUTE FUNCTION platform.uncheck_words();

-- One row for each held text: the staff's list, what their decision names, a business's earlier refusals, and the
-- record that the block ran. Never the text, only its hash. ENDED: the owner changed or removed it. The two tables are
-- alike, one for each module (ARC-02.3).
CREATE TABLE provider.text_holds (
  id uuid PRIMARY KEY,
  subject_id uuid NOT NULL,                      -- the business, the branch or the special hours, by the field
  business_id uuid NOT NULL,
  field text NOT NULL CHECK (field IN ('DESCRIPTION', 'NAME', 'ADDRESS', 'LABEL')),
  state text NOT NULL CHECK (state IN ('WAITING', 'CLEARED', 'REFUSED', 'ENDED')),
  text_hash bytea NOT NULL CHECK (octet_length(text_hash) = 32),
  words_found text[] NOT NULL,                   -- as the list writes them; emptied when the hold ends
  list_version integer NOT NULL CHECK (list_version > 0),
  is_after_refusal boolean NOT NULL,             -- waits whatever the list says, as staff refused the text before it
  reason_code text CHECK (reason_code ~ '^[A-Z_]{3,40}$'),
  decided_by uuid, decided_at timestamptz,
  ended_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT ck_text_holds_ended CHECK ((state = 'ENDED') = (ended_at IS NOT NULL)),
  CONSTRAINT ck_text_holds_waiting CHECK (state <> 'WAITING' OR decided_at IS NULL));
CREATE UNIQUE INDEX ux_text_holds_standing ON provider.text_holds (subject_id, field) WHERE state <> 'ENDED';
CREATE INDEX ix_text_holds_subject ON provider.text_holds (subject_id, field, created_at);
CREATE INDEX ix_text_holds_business ON provider.text_holds (business_id, state);
CREATE INDEX ix_text_holds_waiting ON provider.text_holds (created_at, id) WHERE state = 'WAITING';

CREATE TABLE catalog.offer_holds (
  id uuid PRIMARY KEY,
  subject_id uuid NOT NULL,                      -- the offer
  business_id uuid NOT NULL,
  field text NOT NULL CHECK (field = 'ITEM'),
  state text NOT NULL CHECK (state IN ('WAITING', 'CLEARED', 'REFUSED', 'ENDED')),
  text_hash bytea NOT NULL CHECK (octet_length(text_hash) = 32),
  words_found text[] NOT NULL,
  list_version integer NOT NULL CHECK (list_version > 0),
  is_after_refusal boolean NOT NULL,
  reason_code text CHECK (reason_code ~ '^[A-Z_]{3,40}$'),
  decided_by uuid, decided_at timestamptz,
  ended_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT ck_offer_holds_ended CHECK ((state = 'ENDED') = (ended_at IS NOT NULL)),
  CONSTRAINT ck_offer_holds_waiting CHECK (state <> 'WAITING' OR decided_at IS NULL));
CREATE UNIQUE INDEX ux_offer_holds_standing ON catalog.offer_holds (subject_id, field) WHERE state <> 'ENDED';
CREATE INDEX ix_offer_holds_subject ON catalog.offer_holds (subject_id, field, created_at);
CREATE INDEX ix_offer_holds_business ON catalog.offer_holds (business_id, state);
CREATE INDEX ix_offer_holds_waiting ON catalog.offer_holds (created_at, id) WHERE state = 'WAITING';
