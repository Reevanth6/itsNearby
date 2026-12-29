-- ST-119 (01 §3.6, f_quality): how complete a listing is joins the ranking. Search reads whether a branch has weekly
-- hours from Provider's public view (ARC-02.3), so the view gains one column at its end; the rest is 0059's, unchanged.
-- Documents written before this keep a quality score of 0 until they are indexed again (developer notes: the rebuild).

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
  business.management_changed_at,
  EXISTS (SELECT 1 FROM provider.branch_hours hours WHERE hours.branch_id = branch.id) AS has_hours
FROM provider.branches branch
JOIN provider.businesses business ON business.id = branch.business_id
WHERE branch.status = 'PUBLISHED' AND branch.archived_at IS NULL
  AND business.publication_status = 'PUBLISHED' AND business.archived_at IS NULL
  AND business.operational_status <> 'SUSPENDED';
