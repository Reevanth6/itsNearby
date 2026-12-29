using Dapper;
using Npgsql;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040, migration 0032: the provider read tables of 03 §3.2 and <c>provider.v_public_branches</c> (03 §3.15), the
/// cross-module contract for branches: public branches only, public contacts only, never a private or service-area
/// location (security review ST-040 S-2, LOC-05).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ProviderSchemaTests(PostgresFixture database) : IAsyncLifetime
{
    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Fact]
    public async Task The_public_branch_view_has_exactly_its_allowlisted_columns()
    {
        // 03 §3.15's columns (locality names come from Taxonomy's contract), the profile's timestamps, and (0054)
        // what search's branch documents and the cards read. No pincode, private_address_id, created_by, legal_name,
        // suspension_reason or location_source (S-2).
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var columns = await connection.QueryAsync<string>("""
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'provider' AND table_name = 'v_public_branches' ORDER BY ordinal_position
            """);

        Assert.Equal([
            "branch_id", "business_id", "name", "name_kn", "business_name", "business_name_kn", "description", "slug",
            "location_type", "public_point", "public_address_text", "locality_id", "coverage", "public_contacts",
            "verification_status", "verified_at", "operational_status", "management_status", "data_stale_since",
            "published_at", "branch_updated_at", "business_updated_at", "category_ids", "is_location_approximate",
            "branch_version", "business_version",
            "management_changed_at", // 0059, ST-060 S-9: when the current management began
            "has_hours", // 0083, ST-119: whether weekly hours are entered; the public profile shows them
            "website" // 0086, ST-121: the link staff approved; the profile gives it to signed-in callers alone
        ], columns);
    }

    [Fact]
    public async Task A_branch_has_its_businesss_categories_primary_first_and_none_is_an_empty_list()
    {
        // 0054, design §17.1/§20: search reads categories here, not from business_categories (ARC-02.3); never NULL.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // A category sorting before the primary, so only "primary first" puts the primary first.
        var secondCategory = await connection.QuerySingleAsync<Guid>("""
            SELECT id FROM taxonomy.categories WHERE id < @Plumbing::uuid ORDER BY id LIMIT 1
            """, new { Plumbing }, transaction);
        await connection.ExecuteAsync("""
            INSERT INTO provider.business_categories (business_id, category_id, is_primary)
            VALUES (@MainBusiness::uuid, @secondCategory, false);
            DELETE FROM provider.business_categories WHERE business_id = @ClosedBusiness::uuid;
            """, new { MainBusiness, ClosedBusiness, secondCategory }, transaction);

        var categoryIds = (await connection.QueryAsync<(string BranchId, Guid[] CategoryIds)>("""
            SELECT branch_id::text, category_ids FROM provider.v_public_branches
            WHERE branch_id IN (@Storefront::uuid, @BranchOfClosed::uuid) ORDER BY branch_id
            """, new { Storefront, BranchOfClosed }, transaction)).ToList();

        Assert.Equal([Guid.Parse(Plumbing), secondCategory], categoryIds[0].CategoryIds);
        Assert.Empty(categoryIds[1].CategoryIds);
    }

    [Theory]
    [InlineData(Storefront, null, false)]
    [InlineData(Storefront, "OWNER_GPS", false)]
    [InlineData(Storefront, "GEOCODED_ADDRESS", true)]
    [InlineData(ServiceAreaOnly, null, false)]
    [InlineData(ServiceAreaOnly, "GEOCODED_ADDRESS", false)]
    public async Task Only_a_point_from_a_geocoded_address_is_approximate(string branchId, string? locationSource,
        bool isApproximate)
    {
        // 01 §4.4 "~" distances; a branch from before 0051 has no source, and a service area has no point (LOC-05.1).
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(
            "UPDATE provider.branches SET location_source = @locationSource WHERE id = @branchId::uuid",
            new { branchId, locationSource }, transaction);

        var isLocationApproximate = await connection.ExecuteScalarAsync<bool?>(
            "SELECT is_location_approximate FROM provider.v_public_branches WHERE branch_id = @branchId::uuid",
            new { branchId }, transaction);

        Assert.Equal(isApproximate, isLocationApproximate);
    }

    [Fact]
    public async Task The_branch_and_business_versions_rise_with_every_write_to_their_rows()
    {
        // 0054, design §17.2: search's document version is their sum, so each write must raise one of them.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        const string versionsSql = """
            SELECT branch_version::bigint, business_version FROM provider.v_public_branches
            WHERE branch_id = @Storefront::uuid
            """;
        var before = await connection.QuerySingleAsync<(long Branch, long Business)>(versionsSql, new { Storefront },
            transaction);

        await connection.ExecuteAsync("""
            UPDATE provider.branches SET name = 'Sharma Plumbing Koramangala 2' WHERE id = @Storefront::uuid;
            UPDATE provider.businesses SET description = 'Taps.' WHERE id = @MainBusiness::uuid;
            """, new { Storefront, MainBusiness }, transaction);
        var after = await connection.QuerySingleAsync<(long Branch, long Business)>(versionsSql, new { Storefront },
            transaction);

        Assert.Equal((before.Branch + 1, before.Business + 1), after);
    }

    [Fact]
    public async Task The_public_branch_view_holds_public_branches_only()
    {
        // Design §3: published branch and business, neither archived, the business not suspended.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var branchIds = await connection.QueryAsync<string>("""
            SELECT branch_id::text FROM provider.v_public_branches WHERE branch_id::text LIKE '0194c040-%'
            ORDER BY branch_id
            """);

        Assert.Equal([Storefront, ServiceAreaOnly, BranchOfClosed], branchIds);
    }

    [Fact]
    public async Task The_public_branch_view_holds_public_contacts_only()
    {
        // S-2: the non-public phone stays out; ST-041 decides who gets the rest.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var contacts = await connection.ExecuteScalarAsync<string>(
            "SELECT public_contacts::text FROM provider.v_public_branches WHERE branch_id = @Storefront::uuid",
            new { Storefront });

        Assert.Contains("+919876543210", contacts);
        Assert.Contains("shop@sharma.example", contacts);
        Assert.DoesNotContain("+919812345678", contacts);
    }

    [Fact]
    public async Task A_service_area_branch_has_coverage_and_no_point_in_the_view()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var row = await connection.QuerySingleAsync<(bool HasPoint, bool HasAddress, bool HasCoverage)>("""
            SELECT public_point IS NOT NULL, public_address_text IS NOT NULL, coverage IS NOT NULL
            FROM provider.v_public_branches WHERE branch_id = @ServiceAreaOnly::uuid
            """, new { ServiceAreaOnly });

        Assert.Equal((false, false, true), row);
    }

    [Fact]
    public async Task A_service_area_branch_cannot_store_a_point()
    {
        // 03 §3.2 ck_point_by_type, LOC-05.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync("""
            INSERT INTO provider.branches (id, business_id, name, location_type, public_point, status)
            VALUES (gen_random_uuid(), @MainBusiness::uuid, 'Leaky branch', 'SERVICE_AREA_ONLY',
                    ST_GeogFromText('POINT(77.6 12.9)'), 'PUBLISHED')
            """, new { MainBusiness }));

        Assert.Equal("ck_point_by_type", error.ConstraintName);
    }

    [Fact]
    public async Task A_day_open_all_day_is_stored_and_read_as_00_00_to_24_00()
    {
        // 01 §4.6 OPEN_24H; TimeOnly can't hold 24:00, so the store reads the times as intervals (architect review).
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var hours = await connection.QueryFirstAsync<(TimeSpan OpensAt, TimeSpan ClosesAt)>("""
            SELECT opens_at::interval, closes_at::interval FROM provider.branch_hours
            WHERE branch_id = @ServiceAreaOnly::uuid
            """, new { ServiceAreaOnly });

        Assert.Equal((TimeSpan.Zero, TimeSpan.FromDays(1)), hours);
    }

    [Fact]
    public async Task Live_status_history_is_append_only()
    {
        // 03 §3.2, DB-00.14. Rolled back, so the shared database keeps no row.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var id = Guid.CreateVersion7();
        await connection.ExecuteAsync("""
            INSERT INTO provider.live_status_history (id, branch_id, status, set_at, expires_at)
            VALUES (@id, gen_random_uuid(), 'AVAILABLE', now(), now() + interval '4 hours')
            """, new { id }, transaction);

        var error = await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync(
            "UPDATE provider.live_status_history SET status = 'BUSY' WHERE id = @id", new { id }, transaction));

        Assert.Contains("append-only", error.MessageText);
    }

    [Fact]
    public async Task The_provider_tables_have_03s_indexes()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var indexes = await connection.QueryAsync<string>(
            "SELECT indexname FROM pg_indexes WHERE schemaname = 'provider' ORDER BY indexname");

        Assert.Superset(new HashSet<string>
        {
            "ux_business_slug", "ix_business_status", "ix_business_name_trgm", "ux_business_primary_cat",
            "ix_branch_business_status", "gx_branch_public_point", "gx_service_area_coverage", "ix_service_area_branch",
            "ux_branch_primary_contact", "ix_hours_branch", "ix_special_branch_dates", "ix_live_expires",
        }, indexes.ToHashSet());
    }
}
