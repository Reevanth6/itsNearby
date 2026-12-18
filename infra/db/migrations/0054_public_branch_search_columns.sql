-- ST-051 slice 4b (design Docs/design/ST-051-branch-creation.md §17.1, §20, §21): what the branch search document
-- source and the cards read of a public branch. Four columns appended to the 03 §3.15 contract, so its readers don't
-- change (ARC-08.4); listed for 03 §3.15 in ST-086.
--   category_ids: the business's categories, the primary first (a branch has none of its own; 01 §4.4); empty when
--     the business has none. Search may not read business_categories (ARC-02.3).
--   is_location_approximate: the public point came from a geocoded address, not the owner's GPS (01 §4.4: distances
--     shown as "~"). False for a SERVICE_AREA_ONLY branch, which has no public point, and for rows from before 0051.
--   branch_version, business_version: the rows' version. Every write that changes what this view shows updates the
--     branch or the business row, whose touch_row trigger raises its version; a later story that edits a published
--     business's categories must update the business row too. Search's document version is their sum.
-- The rest is 0032's view as it was: public branches only, an allowlist with no private address (LOC-05).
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
  business.version AS business_version
FROM provider.branches branch
JOIN provider.businesses business ON business.id = branch.business_id
WHERE branch.status = 'PUBLISHED' AND branch.archived_at IS NULL
  AND business.publication_status = 'PUBLISHED' AND business.archived_at IS NULL
  AND business.operational_status <> 'SUSPENDED';
