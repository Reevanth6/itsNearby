using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040: businesses and branches for the profile tests, one of each visibility case, written before each test and
/// deleted after it. Nothing in the product writes these tables yet (DEC-030). The rows hold what must never reach a
/// guest (security review ST-040 S-1): phones and an email (public and not), pincodes, a legal name, a suspension
/// reason and a live-status note with a phone in it.
/// </summary>
internal static class ProfileSeed
{
    /// <summary>Monday 2026-12-14, 12:00 in Bengaluru.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 14, 6, 30, 0, TimeSpan.Zero);

    public const string Plumbing = "0193b000-0000-7000-8000-000000000011";
    public const string Koramangala = "0193a000-0000-7000-8000-000000000002";

    public const string MainBusiness = "0194c040-0000-7000-8000-000000000001";
    public const string SuspendedBusiness = "0194c040-0000-7000-8000-000000000002";
    public const string HiddenBusiness = "0194c040-0000-7000-8000-000000000003";
    public const string ArchivedBusiness = "0194c040-0000-7000-8000-000000000004";
    public const string ClosedBusiness = "0194c040-0000-7000-8000-000000000005";

    public const string Storefront = "0194c040-0000-7000-8000-000000000011";
    public const string ServiceAreaOnly = "0194c040-0000-7000-8000-000000000012";
    public const string HiddenBranch = "0194c040-0000-7000-8000-000000000013";
    public const string ArchivedBranch = "0194c040-0000-7000-8000-000000000014";
    public const string DraftBranch = "0194c040-0000-7000-8000-000000000015";
    public const string BranchOfSuspended = "0194c040-0000-7000-8000-000000000016";
    public const string BranchOfHidden = "0194c040-0000-7000-8000-000000000017";
    public const string BranchOfArchived = "0194c040-0000-7000-8000-000000000018";
    public const string BranchOfClosed = "0194c040-0000-7000-8000-000000000019";

    /// <summary>The seeded contact values; none may appear in a guest's answer (API-21.0).</summary>
    public static readonly string[] ContactValues =
        ["+919876543210", "+919812345678", "shop@sharma.example", "+919876500000"];

    // updated_at is written as well: a profile's last update must not depend on the day the tests run.
    private const string SeedSql = """
        INSERT INTO provider.businesses (id, display_name, display_name_kn, legal_name, slug, description, source,
          verification_status, verified_at, publication_status, operational_status, management_status,
          suspension_reason, primary_category_id, website_url, created_by, archived_at, updated_at)
        VALUES
          (@MainBusiness::uuid, 'Sharma Plumbing', 'ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್', 'Ramesh Kumar Sharma', 'st040-sharma-plumbing',
           'Taps, pipes and tanks since 1998.', 'FIRST_PARTY', 'VERIFIED', @verifiedAt, 'PUBLISHED', 'ACTIVE',
           'MANAGED', NULL, @Plumbing::uuid, 'https://sharma.example', gen_random_uuid(), NULL, @seededAt),
          (@SuspendedBusiness::uuid, 'Suspended Plumbing', NULL, NULL, 'st040-suspended', NULL, 'FIRST_PARTY',
           'UNVERIFIED', NULL, 'PUBLISHED', 'ACTIVE', 'MANAGED', NULL, @Plumbing::uuid, NULL, NULL, NULL,
           @seededAt),
          (@HiddenBusiness::uuid, 'Hidden Plumbing', NULL, NULL, 'st040-hidden', NULL, 'FIRST_PARTY',
           'UNVERIFIED', NULL, 'HIDDEN', 'ACTIVE', 'MANAGED', NULL, @Plumbing::uuid, NULL, NULL, NULL, @seededAt),
          (@ArchivedBusiness::uuid, 'Archived Plumbing', NULL, NULL, 'st040-archived', NULL, 'FIRST_PARTY',
           'UNVERIFIED', NULL, 'PUBLISHED', 'ACTIVE', 'MANAGED', NULL, @Plumbing::uuid, NULL, NULL, @verifiedAt,
           @seededAt),
          (@ClosedBusiness::uuid, 'Closed Plumbing', NULL, NULL, 'st040-closed', NULL, 'ADMIN_SEEDED',
           'UNVERIFIED', NULL, 'PUBLISHED', 'TEMPORARILY_CLOSED', 'UNMANAGED', NULL, @Plumbing::uuid, NULL, NULL,
           NULL, @seededAt);

        UPDATE provider.businesses
        SET operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE', suspension_reason = 'FRAUD'
        WHERE id = @SuspendedBusiness::uuid;

        INSERT INTO provider.business_categories (business_id, category_id, is_primary)
        VALUES (@MainBusiness::uuid, @Plumbing::uuid, true), (@ClosedBusiness::uuid, @Plumbing::uuid, true);

        INSERT INTO provider.branches (id, business_id, name, name_kn, location_type, public_point,
          public_address_text, locality_id, pincode, status, archived_at, data_stale_since,
          updated_at)
        VALUES
          (@Storefront::uuid, @MainBusiness::uuid, 'Sharma Plumbing Koramangala', 'ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ',
           'STOREFRONT', ST_GeogFromText('POINT(77.6245 12.9352)'), '12, 80 Feet Road', @Koramangala::uuid,
           '560034', 'PUBLISHED', NULL, NULL, @seededAt),
          (@ServiceAreaOnly::uuid, @MainBusiness::uuid, 'Sharma Plumbing Home Visits', NULL, 'SERVICE_AREA_ONLY',
           NULL, NULL, @Koramangala::uuid, '560095', 'PUBLISHED', NULL, NULL, @seededAt),
          (@HiddenBranch::uuid, @MainBusiness::uuid, 'Hidden branch', NULL, 'STOREFRONT',
           ST_GeogFromText('POINT(77.6 12.9)'), NULL, NULL, NULL, 'HIDDEN', NULL, NULL, @seededAt),
          (@ArchivedBranch::uuid, @MainBusiness::uuid, 'Archived branch', NULL, 'STOREFRONT',
           ST_GeogFromText('POINT(77.6 12.9)'), NULL, NULL, NULL, 'PUBLISHED', @verifiedAt, NULL, @seededAt),
          (@DraftBranch::uuid, @MainBusiness::uuid, 'Draft branch', NULL, 'STOREFRONT', NULL, NULL, NULL, NULL,
           'DRAFT', NULL, NULL, @seededAt),
          (@BranchOfSuspended::uuid, @SuspendedBusiness::uuid, 'Suspended branch', NULL, 'STOREFRONT',
           ST_GeogFromText('POINT(77.6 12.9)'), NULL, NULL, NULL, 'PUBLISHED', NULL, NULL, @seededAt),
          (@BranchOfHidden::uuid, @HiddenBusiness::uuid, 'Branch of hidden', NULL, 'STOREFRONT',
           ST_GeogFromText('POINT(77.6 12.9)'), NULL, NULL, NULL, 'PUBLISHED', NULL, NULL, @seededAt),
          (@BranchOfArchived::uuid, @ArchivedBusiness::uuid, 'Branch of archived', NULL, 'STOREFRONT',
           ST_GeogFromText('POINT(77.6 12.9)'), NULL, NULL, NULL, 'PUBLISHED', NULL, NULL, @seededAt),
          (@BranchOfClosed::uuid, @ClosedBusiness::uuid, 'Closed branch', NULL, 'STOREFRONT',
           ST_GeogFromText('POINT(77.6 12.9)'), NULL, NULL, NULL, 'PUBLISHED', NULL, @verifiedAt, @seededAt);

        INSERT INTO provider.branch_contacts (id, branch_id, kind, value, is_primary, is_public, source)
        VALUES
          (gen_random_uuid(), @Storefront::uuid, 'PHONE', '+919876543210', true, true, 'PROVIDER'),
          (gen_random_uuid(), @Storefront::uuid, 'PHONE', '+919812345678', false, false, 'PROVIDER'),
          (gen_random_uuid(), @Storefront::uuid, 'EMAIL', 'shop@sharma.example', true, true, 'PROVIDER'),
          (gen_random_uuid(), @ServiceAreaOnly::uuid, 'WHATSAPP', '+919876500000', true, true, 'PROVIDER');

        INSERT INTO provider.service_areas (id, branch_id, kind, center_generalized, radius_m, locality_ids, coverage)
        SELECT gen_random_uuid(), @ServiceAreaOnly::uuid, 'RADIUS', centroid, 3000, ARRAY[@Koramangala::uuid],
               ST_Multi(ST_Buffer(centroid, 3000)::geometry)::geography
        FROM taxonomy.localities WHERE id = @Koramangala::uuid;

        INSERT INTO provider.branch_hours (id, branch_id, schedule_kind, day_of_week, opens_at, closes_at,
          updated_at)
        SELECT gen_random_uuid(), branch_id::uuid, kind, day, opens::time, closes::time, @seededAt
        FROM (VALUES (@Storefront, 'OPENING', '09:00', '21:00'), (@ServiceAreaOnly, 'SERVICE', '00:00', '24:00'),
                     (@BranchOfClosed, 'OPENING', '09:00', '21:00')) AS hours(branch_id, kind, opens, closes)
        CROSS JOIN generate_series(1, 7) AS day;

        INSERT INTO provider.branch_special_hours (id, branch_id, date_from, date_to, kind, note, updated_at)
        VALUES (gen_random_uuid(), @Storefront::uuid, '2026-12-25', '2026-12-25', 'CLOSED', 'Christmas', @seededAt);


        INSERT INTO provider.branch_live_status (branch_id, status, set_by, set_at, expires_at, note)
        VALUES
          (@Storefront::uuid, 'AVAILABLE', gen_random_uuid(), @setAt, @expiresAt, 'Call +919876543210 first'),
          (@BranchOfClosed::uuid, 'AVAILABLE', gen_random_uuid(), @setAt, @expiresAt, NULL);
        """;

    // ST-050 tests claim the seeded businesses; claim history is append-only, so the claims go with triggers off,
    // for this transaction only (SET LOCAL): a failure can't hand a pooled connection back with them still off.
    private const string DeleteClaimsSql = """
        SET LOCAL session_replication_role = replica;
        DELETE FROM provider.evidence_views WHERE evidence_id IN (
          SELECT evidence.id FROM provider.claim_evidence evidence
          JOIN provider.claims claim ON claim.id = evidence.claim_id
          WHERE claim.business_id::text LIKE '0194c040-%');
        DELETE FROM provider.claim_evidence WHERE claim_id IN (
          SELECT id FROM provider.claims WHERE business_id::text LIKE '0194c040-%');
        DELETE FROM provider.verification_case_notes WHERE case_id IN (
          SELECT review.id FROM provider.verification_cases review
          JOIN provider.claims claim ON claim.id = review.claim_id
          WHERE claim.business_id::text LIKE '0194c040-%');
        DELETE FROM provider.business_status_history WHERE business_id::text LIKE '0194c040-%';
        DELETE FROM provider.verification_cases WHERE claim_id IN (
          SELECT id FROM provider.claims WHERE business_id::text LIKE '0194c040-%');
        DELETE FROM provider.claim_responses WHERE claim_id IN (
          SELECT id FROM provider.claims WHERE business_id::text LIKE '0194c040-%');
        DELETE FROM provider.claim_appeals WHERE claim_id IN (
          SELECT id FROM provider.claims WHERE business_id::text LIKE '0194c040-%');
        DELETE FROM provider.claim_status_history WHERE claim_id IN (
          SELECT id FROM provider.claims WHERE business_id::text LIKE '0194c040-%');
        DELETE FROM provider.claim_listing_drafts WHERE claim_id IN (
          SELECT id FROM provider.claims WHERE business_id::text LIKE '0194c040-%');
        DELETE FROM provider.claims WHERE business_id::text LIKE '0194c040-%';
        """;

    private const string DeleteSql = """
        DELETE FROM provider.branch_live_status WHERE branch_id::text LIKE '0194c040-%';
        DELETE FROM provider.branch_special_hours WHERE branch_id::text LIKE '0194c040-%';
        DELETE FROM provider.branch_hours WHERE branch_id::text LIKE '0194c040-%';
        DELETE FROM provider.branch_contacts WHERE branch_id::text LIKE '0194c040-%';
        DELETE FROM provider.service_areas WHERE branch_id::text LIKE '0194c040-%';
        DELETE FROM provider.branches WHERE id::text LIKE '0194c040-%';
        DELETE FROM provider.business_categories WHERE business_id::text LIKE '0194c040-%';
        DELETE FROM provider.businesses WHERE id::text LIKE '0194c040-%';
        """;

    public static async Task WriteAsync(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await DeleteClaimsAsync(connection);
        await connection.ExecuteAsync(DeleteSql);
        await connection.ExecuteAsync(SeedSql, new
        {
            Plumbing,
            Koramangala,
            MainBusiness,
            SuspendedBusiness,
            HiddenBusiness,
            ArchivedBusiness,
            ClosedBusiness,
            Storefront,
            ServiceAreaOnly,
            HiddenBranch,
            ArchivedBranch,
            DraftBranch,
            BranchOfSuspended,
            BranchOfHidden,
            BranchOfArchived,
            BranchOfClosed,
            verifiedAt = Now.AddDays(-30).UtcDateTime,
            seededAt = Now.AddDays(-2).UtcDateTime,
            setAt = Now.AddHours(-1).UtcDateTime,
            expiresAt = Now.AddHours(3).UtcDateTime,
        });
    }

    public static async Task DeleteAsync(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await DeleteClaimsAsync(connection);
        await connection.ExecuteAsync(DeleteSql);
    }

    private static async Task DeleteClaimsAsync(NpgsqlConnection connection)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(DeleteClaimsSql, transaction: transaction);
        await transaction.CommitAsync();
    }

    /// <summary>The API with its clock at <see cref="Now"/>.</summary>
    public static DatabaseApiFactory CreateFactory(PostgresFixture database)
    {
        var clock = new TestClock();
        clock.Advance(Now - clock.UtcNow);
        return new DatabaseApiFactory(database.ConnectionString, overrides: new TestHostOverrides(Clock: clock));
    }
}
