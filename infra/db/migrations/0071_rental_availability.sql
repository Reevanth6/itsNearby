-- ST-111 (RENT-03, RENT-04, DEC-086; design Docs/design/ST-111-rental-availability.md): whether a rental can be had, as
-- its owner last said. Three states; what customers read of them is worked out when it is read, never stored (SM-05).

ALTER TABLE catalog.offers
  ADD COLUMN rental_status text
    CONSTRAINT ck_offers_rental_status CHECK (rental_status IN ('AVAILABLE','FROM_DATE','UNAVAILABLE')),
  ADD COLUMN rental_available_from date,
  ADD COLUMN rental_confirmed_at timestamptz,
  ADD CONSTRAINT ck_offers_rental_confirmed CHECK ((rental_status IS NULL) = (rental_confirmed_at IS NULL)),
  ADD CONSTRAINT ck_offers_rental_date
    CHECK ((rental_available_from IS NOT NULL) = (coalesce(rental_status, '') = 'FROM_DATE'));

-- DEC-086: "available now" is current for 5 days. It joins the price, stock and details windows (01 5.4). No reminder
-- is sent yet (NOT-01), so its two other times say the same.
ALTER TABLE taxonomy.freshness_policies DROP CONSTRAINT freshness_policies_field_check;
ALTER TABLE taxonomy.freshness_policies ADD CONSTRAINT ck_freshness_policies_field
  CHECK (field IN ('PRICE','STOCK','SERVICE_DETAILS','AVAILABILITY'));
INSERT INTO taxonomy.freshness_policies (id, category_id, field, fresh_for, reminder_after, hide_claim_after) VALUES
  ('0193d000-0000-7000-8000-000000000004', NULL, 'AVAILABILITY', '5 days', '5 days', '5 days');

-- The same view (0059) with the three columns at its end, which a running older API doesn't read.
CREATE OR REPLACE VIEW catalog.v_public_offers AS
SELECT
  offer.id AS offer_id,
  offer.branch_id,
  offer.business_id,
  offer.catalog_item_id,
  item.category_id,
  item.kind,
  item.brand,
  item.model,
  item.identity_key,
  coalesce(offer.title_override, item.canonical_name) AS title,
  coalesce(offer.title_override_kn, item.canonical_name_kn) AS title_kn,
  item.attributes || offer.attributes AS attributes,
  offer.description,
  offer.description_kn,
  offer.price_type,
  offer.price_amount,
  offer.price_max_amount,
  offer.currency,
  offer.price_unit,
  offer.price_unit_kn,
  offer.price_min_hours,
  offer.mrp_amount,
  offer.price_confirmed_at,
  offer.stock_status,
  offer.stock_confirmed_at,
  offer.service_details_confirmed_at,
  offer.valid_until,
  offer.batches,
  offer.published_at,
  offer.updated_at,
  offer.version,
  branch.branch_version,
  branch.business_version,
  branch.management_status,
  branch.management_changed_at,
  offer.rental_status,
  offer.rental_available_from,
  offer.rental_confirmed_at
FROM catalog.offers offer
JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
JOIN provider.v_public_branches branch
  ON branch.branch_id = offer.branch_id AND branch.business_id = offer.business_id
WHERE offer.status = 'PUBLISHED' AND (offer.valid_until IS NULL OR offer.valid_until > now()) AND item.is_active;
