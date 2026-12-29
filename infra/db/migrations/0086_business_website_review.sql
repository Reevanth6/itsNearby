-- ST-121 (design Docs/design/ST-121-business-website.md §2, §3; DEC-107): customers see a business's website once
-- staff have approved the link. Listed for the 03 §2/§3.2 update in ST-086:
--   businesses.website_url               unchanged: the link the owner asked for. The release before this one writes it
--                                        alone, so whatever that release stores waits and is never public.
--   businesses.approved_website_url      the link customers get. Never without one asked for.
--   businesses.website_asked_at, website_asked_by  when and by whom the waiting link was asked for: the staff list's
--     order, the decision's second fence, and the rule that nobody decides what they asked for (J10). Null for a link
--     from before this and for one the previous release writes. Never in a provider, public or staff answer: who asked.
--   businesses.previous_website_url, previous_website_ended_at  the last approved link that customers no longer get,
--     and since when. Staff-only (as DEC-056 keeps the last name).
-- A link waits while the business is VERIFIED and not archived and the link asked for isn't the approved one: that is
-- BusinessWebsites.WaitsSql and the index's condition below, word for word. No column says so, so a later write that
-- takes VERIFIED away (PROV-03.4's re-verification, a staff revoke) should also put website_url back to the approved
-- link, or the next verification makes the old link wait. A reclaim does so itself (DecisionWrites), the last owner's
-- leaving empties it (OwnerDataScrub), and BusinessVerificationWritesTests fails for a new writer until it is checked.
-- Runs before the API that reads v_public_branches.website; the previous API and worker run on it unchanged.

ALTER TABLE provider.businesses
  ADD COLUMN approved_website_url text
    CONSTRAINT ck_business_approved_website CHECK (approved_website_url ~* '^https://'
      AND char_length(approved_website_url) <= 500),
  ADD COLUMN website_asked_at timestamptz,
  ADD COLUMN website_asked_by uuid,
  ADD COLUMN previous_website_url text,
  ADD COLUMN previous_website_ended_at timestamptz,
  ADD CONSTRAINT ck_business_approved_website_asked
    CHECK (approved_website_url IS NULL OR website_url IS NOT NULL),
  ADD CONSTRAINT ck_business_previous_website_together
    CHECK (num_nulls(previous_website_url, previous_website_ended_at) IN (0, 2));

-- The previous release empties website_url alone. Without this its save would break the check above; and without the
-- check the emptied link would be public again as soon as the owner asked for another one.
CREATE FUNCTION provider.end_approved_website() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  NEW.approved_website_url := NULL;
  RETURN NEW;
END $$;
CREATE TRIGGER trg_businesses_end_approved_website BEFORE UPDATE OF website_url ON provider.businesses
  FOR EACH ROW WHEN (NEW.website_url IS NULL) EXECUTE FUNCTION provider.end_approved_website();

-- The staff list, the link asked for first at the top; an older link by the day its business was created.
CREATE INDEX ix_business_website_review ON provider.businesses ((coalesce(website_asked_at, created_at)), id)
  WHERE website_url IS NOT NULL AND website_url IS DISTINCT FROM approved_website_url
    AND verification_status = 'VERIFIED' AND archived_at IS NULL;

-- 0083's view with one column at its end: the approved link, for a signed-in customer alone (API-21.0, ADR-12); the
-- profile reads it, and tells a guest only that there is one.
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
  EXISTS (SELECT 1 FROM provider.branch_hours hours WHERE hours.branch_id = branch.id) AS has_hours,
  business.approved_website_url AS website
FROM provider.branches branch
JOIN provider.businesses business ON business.id = branch.business_id
WHERE branch.status = 'PUBLISHED' AND branch.archived_at IS NULL
  AND business.publication_status = 'PUBLISHED' AND business.archived_at IS NULL
  AND business.operational_status <> 'SUSPENDED';
