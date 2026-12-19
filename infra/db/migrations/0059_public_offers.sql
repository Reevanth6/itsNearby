-- ST-060 slice 2 (design Docs/design/ST-060-offers.md §3, §20, §23; DEC-052): the public allowlist of offers, and
-- what the expiry and purge jobs read.
--   provider.v_public_branches gains management_changed_at (security review S-9), appended so its readers don't
--     change (ARC-08.4). The rest is 0054's view as it was.
--   catalog.v_public_offers (03 §3.15): the one visibility rule every public reader of offers uses, written once
--     (developer lesson "every statement of a read batch applies the same visibility rule"): PUBLISHED, not past its
--     valid_until, its item active, and its branch in provider.v_public_branches under the offer's own business
--     (S-1). It reads Provider's public view, never its tables (ARC-02.3), so a Provider migration that replaces
--     v_public_branches must keep its columns (CREATE OR REPLACE appends only) or recreate this view too. No SKU,
--     stock quantity, import job, actor id or location: readers that need the branch's place read
--     v_public_branches themselves (§13, LOC-05).
--   BRIN indexes on the histories' times: the retention steps (§23.4.1, S-7) find rows older than a cut-off in tables
--     that only grow, in time order, so a block range index finds them for a fraction of a B-tree's size and insert
--     cost, where a sequential scan would read every confirmation each day.
--   ix_offers_removed: the purge's removed offers, in id order (its keyset cursor). Only REMOVED rows that were never
--     suspended are in it, so an ordinary offer write never touches it.
-- Listed for ST-086 (03 §3.15): the view's columns and the new v_public_branches column.

CREATE OR REPLACE VIEW provider.v_public_branches AS
SELECT
  branch.id AS branch_id,
  branch.business_id,
  branch.name,
  branch.name_kn,
  business.display_name AS business_name,
  business.display_name_kn AS business_name_kn,
  business.description,
  business.slug,
  branch.location_type,
  CASE WHEN branch.location_type <> 'SERVICE_AREA_ONLY' THEN branch.public_point END AS public_point,
  CASE WHEN branch.location_type <> 'SERVICE_AREA_ONLY' THEN branch.public_address_text END AS public_address_text,
  branch.locality_id,
  (SELECT ST_Multi(ST_Union(area.coverage::geometry))::geography(MultiPolygon,4326)
     FROM provider.service_areas area WHERE area.branch_id = branch.id) AS coverage,
  (SELECT coalesce(jsonb_agg(jsonb_build_object('kind', contact.kind, 'value', contact.value,
            'isPrimary', contact.is_primary) ORDER BY contact.kind, contact.is_primary DESC, contact.id), '[]'::jsonb)
     FROM provider.branch_contacts contact
     WHERE contact.branch_id = branch.id AND contact.is_public) AS public_contacts,
  business.verification_status,
  business.verified_at,
  business.operational_status,
  business.management_status,
  branch.data_stale_since,
  branch.published_at,
  branch.updated_at AS branch_updated_at,
  business.updated_at AS business_updated_at,
  (SELECT coalesce(array_agg(category.category_id ORDER BY category.is_primary DESC, category.category_id),
            '{}'::uuid[])
     FROM provider.business_categories category
     WHERE category.business_id = branch.business_id) AS category_ids,
  coalesce(branch.location_type <> 'SERVICE_AREA_ONLY' AND branch.location_source = 'GEOCODED_ADDRESS', false)
    AS is_location_approximate,
  branch.version AS branch_version,
  business.version AS business_version,
  business.management_changed_at
FROM provider.branches branch
JOIN provider.businesses business ON business.id = branch.business_id
WHERE branch.status = 'PUBLISHED' AND branch.archived_at IS NULL
  AND business.publication_status = 'PUBLISHED' AND business.archived_at IS NULL
  AND business.operational_status <> 'SUSPENDED';

CREATE VIEW catalog.v_public_offers AS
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
  branch.management_changed_at
FROM catalog.offers offer
JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
JOIN provider.v_public_branches branch
  ON branch.branch_id = offer.branch_id AND branch.business_id = offer.business_id
WHERE offer.status = 'PUBLISHED' AND (offer.valid_until IS NULL OR offer.valid_until > now()) AND item.is_active;

CREATE INDEX bix_price_hist_occurred ON catalog.offer_price_history USING brin (occurred_at);
CREATE INDEX bix_stock_conf_confirmed ON catalog.offer_stock_confirmations USING brin (confirmed_at);
CREATE INDEX bix_service_conf_confirmed ON catalog.offer_service_confirmations USING brin (confirmed_at);
CREATE INDEX ix_offers_removed ON catalog.offers (id) WHERE status = 'REMOVED' AND suspended_at IS NULL;
