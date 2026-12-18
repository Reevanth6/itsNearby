using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.JsonResponses;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-020 (DEC-010, API-20.6, API-20.7, ReqSec/08): clusters, search within categories, category detail with the
/// inherited behaviour profile, and the in-memory cache (ARC-01.4), against the migrated database.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class TaxonomyApiTests(PostgresFixture database)
{
    private const string PlumbingId = "0193b000-0000-7000-8000-000000000011";
    private const string FansId = "0193b000-0000-7000-8000-000000000021";
    private const string BharatanatyamId = "0193b000-0000-7000-8000-000000005002"; // a sub-category with no profile
    private const string PublicCacheControl = "public, max-age=300";

    // A temporary tree in the restricted FINANCE cluster, removed after each test.
    private static readonly Guid TestRootId = Guid.Parse("0193f000-0000-7000-8000-000000000001");
    private static readonly Guid TestChildId = Guid.Parse("0193f000-0000-7000-8000-000000000002");
    private static readonly Guid TestHiddenId = Guid.Parse("0193f000-0000-7000-8000-000000000003");

    [Fact]
    public async Task Clusters_with_categories_are_listed_in_kannada_in_admin_order()
    {
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync("/v1/category-clusters?lang=kn");
        var items = await ItemsOfAsync(response);
        var codes = items.Select(item => item.GetProperty("code").GetString()).ToList();

        // ST-023: all 25 clusters of 08 §3 have categories; OTHER has none, so it is not listed.
        Assert.Equal(25, codes.Count);
        Assert.Equal(["HOME_SERVICES", "APPLIANCE_REPAIR", "ELECTRICAL_HARDWARE", "EVERYDAY_RETAIL"], codes.Take(4));
        Assert.Equal("FINANCE", codes[^1]);
        Assert.DoesNotContain("OTHER", codes);
        Assert.Equal("ಗೃಹ ಸೇವೆಗಳು", items[0].GetProperty("name").GetString());
        Assert.False(items[0].GetProperty("isRestricted").GetBoolean());
        Assert.Equal(PublicCacheControl, response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Home_shortcuts_are_the_ranked_clusters_in_rank_order()
    {
        // DEC-011, 08 §4 G-4: the 8 ranked clusters, all of which have categories since ST-023.
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync("/v1/category-clusters?shortcuts=true&lang=kn");
        var items = await ItemsOfAsync(response);

        Assert.Equal(
            ["HOME_SERVICES", "APPLIANCE_REPAIR", "ELECTRICAL_HARDWARE", "EVERYDAY_RETAIL", "CLASSES_LEARNING",
             "CLOTHING_TEXTILES", "AUTOMOTIVE", "BEAUTY_WELLNESS"],
            items.Select(item => item.GetProperty("code").GetString()));
        Assert.Equal("ಗೃಹ ಸೇವೆಗಳು", items[0].GetProperty("name").GetString());
        Assert.Equal(PublicCacheControl, response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task A_cluster_without_a_rank_is_not_a_home_shortcut()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await SetShortcutRankAsync(connection, "EVERYDAY_RETAIL", null);
        try
        {
            await using var factory = CreateFactory();

            var items = await ItemsOfAsync(
                await factory.CreateClient().GetAsync("/v1/category-clusters?shortcuts=true"));

            Assert.DoesNotContain("EVERYDAY_RETAIL", items.Select(item => item.GetProperty("code").GetString()));
        }
        finally
        {
            await SetShortcutRankAsync(connection, "EVERYDAY_RETAIL", 4);
        }
    }

    [Fact]
    public async Task A_ranked_cluster_without_categories_is_not_a_home_shortcut()
    {
        // DEC-011: no empty shortcut. OTHER has no categories; it takes BEAUTY_WELLNESS's rank for this test.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        try
        {
            await SetShortcutRankAsync(connection, "BEAUTY_WELLNESS", null);
            await SetShortcutRankAsync(connection, "OTHER", 8);
            await using var factory = CreateFactory();

            var items = await ItemsOfAsync(
                await factory.CreateClient().GetAsync("/v1/category-clusters?shortcuts=true"));

            Assert.Equal(7, items.Count);
            Assert.DoesNotContain("OTHER", items.Select(item => item.GetProperty("code").GetString()));
        }
        finally
        {
            // OTHER first: ranks are unique (ux_clusters_home_shortcut_rank).
            await SetShortcutRankAsync(connection, "OTHER", null);
            await SetShortcutRankAsync(connection, "BEAUTY_WELLNESS", 8);
        }
    }

    [Theory]
    [InlineData(9, "ck_clusters_home_shortcut_rank", "23514")]   // ranks are 1-8 (08 §4 G-4)
    [InlineData(1, "ux_clusters_home_shortcut_rank", "23505")]   // HOME_SERVICES already holds rank 1
    public async Task Home_shortcut_ranks_are_checked_by_the_database(int rank, string constraint, string sqlState)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        // Never committed: a rank the database wrongly accepted can't change the home for later tests.
        await using var transaction = await connection.BeginTransactionAsync();

        var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.ExecuteAsync(
            "UPDATE taxonomy.clusters SET home_shortcut_rank = @rank WHERE code = 'PETS'",
            new { rank }, transaction));

        Assert.Equal(sqlState, refused.SqlState);
        Assert.Equal(constraint, refused.ConstraintName);
    }

    [Fact]
    public async Task A_cluster_lists_its_root_categories()
    {
        await using var factory = CreateFactory();

        var items = await ItemsOfAsync(await factory.CreateClient().GetAsync("/v1/categories?cluster=HOME_SERVICES"));
        var slugs = items.Select(item => item.GetProperty("slug").GetString()).ToList();

        // ST-023: the 08 §3.1 categories in catalog order, the two seeded by 0004 first.
        Assert.Equal(31, slugs.Count);
        Assert.Equal(["plumbing", "electrician", "carpentry"], slugs.Take(3));
        Assert.Equal("handyman", slugs[^1]);
    }

    [Theory]
    [InlineData("nalli", "en")] // transliterated alias (08 §1.4, SRCH-02.1 fixture)
    [InlineData("ನಲ್ಲಿ", "kn")] // Kannada alias
    [InlineData("ಕೊಳಾಯಿ", "kn")] // Kannada name
    [InlineData("plumbng", "en")] // misspelling
    [InlineData("TAP REPAIR", "en")] // English alias, any case
    public async Task Search_within_categories_finds_names_aliases_and_misspellings(string query, string lang)
    {
        await using var factory = CreateFactory();

        var items = await ItemsOfAsync(await factory.CreateClient()
            .GetAsync($"/v1/categories?q={Uri.EscapeDataString(query)}&lang={lang}"));

        Assert.Equal(PlumbingId, items.First().GetProperty("id").GetString());
    }

    [Theory]
    [InlineData("/v1/category-clusters?shortcuts=yes")]
    [InlineData("/v1/categories?parentId=not-a-category-id")]
    public async Task Values_that_do_not_bind_are_validation_problems(string path)
    {
        // 03 §4.2: a problem+json 400 in every environment, not a bare 400 (Production) or a 500 (Development).
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await CodeOfAsync(response));
        Assert.True(response.Headers.CacheControl?.NoStore); // the exception handler marks errors no-store
    }

    [Theory]
    [InlineData($"parentId={PlumbingId}&cluster=HOME_SERVICES")]
    [InlineData($"parentId={PlumbingId}&q=tap")]
    [InlineData("q=0123456789012345678901234567890123456789012345678901234567890")] // 61 characters
    public async Task Contradictory_or_oversized_category_queries_are_refused(string queryString)
    {
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync($"/v1/categories?{queryString}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await CodeOfAsync(response));
        Assert.Null(response.Headers.CacheControl); // errors are never cached
    }

    [Fact]
    public async Task A_category_detail_carries_its_breadcrumb_and_inherited_profile()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var bharatanatyam = await JsonOfAsync(await client.GetAsync($"/v1/categories/{BharatanatyamId}?lang=kn"));
        var plumbing = await JsonOfAsync(await client.GetAsync($"/v1/categories/{PlumbingId}"));
        var fans = await JsonOfAsync(await client.GetAsync($"/v1/categories/{FansId}"));

        Assert.Equal("ಭರತನಾಟ್ಯ", bharatanatyam.GetProperty("name").GetString());
        var breadcrumb = bharatanatyam.GetProperty("ancestors").EnumerateArray().ToList();
        Assert.Equal("ನೃತ್ಯ", Assert.Single(breadcrumb).GetProperty("name").GetString());
        var profile = bharatanatyam.GetProperty("profile");
        Assert.Equal("HYBRID", profile.GetProperty("typicalLocationType").GetString()); // from Dance, its parent
        Assert.Equal(["teaching_quality", "punctuality"], StringsOf(profile.GetProperty("reviewDimensions")));
        Assert.Equal(["FIXED", "STARTING_AT", "HOURLY", "QUOTE"], StringsOf(profile.GetProperty("allowedPriceTypes")));
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("requiredCredential").ValueKind);
        Assert.False(profile.GetProperty("isStockTracked").GetBoolean());
        // ST-060, owner Q9: Dance takes class batches, so its sub-category does; fans don't (the platform default).
        Assert.True(profile.GetProperty("areBatchesAllowed").GetBoolean());
        Assert.False(fans.GetProperty("profile").GetProperty("areBatchesAllowed").GetBoolean());
        Assert.Empty(plumbing.GetProperty("ancestors").EnumerateArray()); // a root category since ST-023
        Assert.Equal("SERVICE_AREA_ONLY",
            plumbing.GetProperty("profile").GetProperty("typicalLocationType").GetString());
        Assert.True(fans.GetProperty("profile").GetProperty("isStockTracked").GetBoolean());
    }

    [Fact]
    public async Task An_unknown_category_is_404_and_not_cached()
    {
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync($"/v1/categories/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", await CodeOfAsync(response));
        Assert.Null(response.Headers.CacheControl);
    }

    [Fact]
    public async Task Stored_profiles_attributes_and_descriptions_reach_the_detail()
    {
        await CreateTestTreeAsync();
        try
        {
            await using var factory = CreateFactory();
            var client = factory.CreateClient();

            var child = await JsonOfAsync(await client.GetAsync($"/v1/categories/{TestChildId}?lang=kn"));
            var hidden = await client.GetAsync($"/v1/categories/{TestHiddenId}");
            var clusters = await ItemsOfAsync(await client.GetAsync("/v1/category-clusters"));

            Assert.Equal("ಪರೀಕ್ಷೆ ವಿವರ", child.GetProperty("description").GetString());
            Assert.Equal(TestRootId.ToString(), child.GetProperty("parentId").GetString());
            var profile = child.GetProperty("profile");
            Assert.True(profile.GetProperty("isRestricted").GetBoolean()); // from the FINANCE cluster
            Assert.Equal("RERA", profile.GetProperty("requiredCredential").GetString());
            Assert.Empty(StringsOf(profile.GetProperty("allowedPriceTypes"))); // no prices shown (08 §5 Q11)
            Assert.True(profile.GetProperty("isDirectoryOnly").GetBoolean());
            var attributes = child.GetProperty("attributes").EnumerateArray().ToList();
            // The root's definitions in key order; the child's licence_no replaces the root's in place.
            Assert.Equal(["branch_count", "licence_no"],
                attributes.Select(item => item.GetProperty("key").GetString()));
            Assert.Equal(["SMALL", "LARGE"], StringsOf(attributes[0].GetProperty("enumValues")));
            Assert.Equal("ಪರವಾನಗಿ ಸಂಖ್ಯೆ (ಶಾಖೆ)", attributes[1].GetProperty("label").GetString());
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode); // inactive
            var finance = clusters.Single(item => item.GetProperty("code").GetString() == "FINANCE");
            Assert.True(finance.GetProperty("isRestricted").GetBoolean());
        }
        finally
        {
            await DeleteTestTreeAsync();
        }
    }

    [Fact]
    public async Task The_taxonomy_is_served_from_memory_until_the_cache_expires()
    {
        // ARC-01.4: no query per request; a change shows up once the snapshot is older than CacheSeconds. A slow CI
        // machine must not stop the reload.
        var clock = new TestClock();
        await using var factory = new DatabaseApiFactory(database.ConnectionString,
            new Dictionary<string, string?> { ["Taxonomy:ReloadTimeoutMs"] = "30000" },
            new TestHostOverrides(Clock: clock));
        var client = factory.CreateClient();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var detailPath = $"/v1/categories/{PlumbingId}";

        await client.GetAsync(detailPath);
        await RenamePlumbingAsync(connection, "Plumbing (renamed)");
        try
        {
            var cached = await JsonOfAsync(await client.GetAsync(detailPath));
            clock.Advance(TimeSpan.FromSeconds(300));
            var reloaded = await JsonOfAsync(await client.GetAsync(detailPath));

            Assert.Equal("Plumbing", cached.GetProperty("name").GetString());
            Assert.Equal("Plumbing (renamed)", reloaded.GetProperty("name").GetString());
        }
        finally
        {
            await RenamePlumbingAsync(connection, "Plumbing");
        }
    }

    [Theory]
    [InlineData("{\"\"}")]
    [InlineData("{Punctuality}")]
    [InlineData("{price_fairness,a}")] // a key needs at least two characters
    [InlineData("{\"ab,cd\"}")] // one key holding a comma, not two keys
    [InlineData("{punctuality,NULL}")]
    public async Task Review_dimension_keys_are_checked_by_the_database(string dimensions)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        // Never committed: a value the CHECK wrongly let in can't leave a profile on Bharatanatyam for later tests.
        await using var transaction = await connection.BeginTransactionAsync();

        var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.ExecuteAsync(
            "INSERT INTO taxonomy.category_profiles (id, category_id, review_dimensions) " +
            "VALUES (gen_random_uuid(), @category::uuid, @dimensions::text[])",
            new { category = BharatanatyamId, dimensions }, transaction));

        Assert.Equal(Npgsql.PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("ck_category_profiles_review_dimensions", refused.ConstraintName);
    }

    [Theory]
    [InlineData("allowed_location_types", "{{STOREFRONT,HYBRID},{STOREFRONT,HYBRID}}")]
    [InlineData("allowed_price_types", "{{FIXED,QUOTE},{FIXED,QUOTE}}")]
    [InlineData("review_dimensions", "{{punctuality,price_fairness},{punctuality,price_fairness}}")]
    public async Task Two_dimensional_profile_arrays_are_refused(string column, string value)
    {
        // The snapshot reads each array as string[]: one 2-D value would fail the whole taxonomy load.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.ExecuteAsync(
            $"INSERT INTO taxonomy.category_profiles (id, category_id, {column}) " +
            "VALUES (gen_random_uuid(), @category::uuid, @value::text[])",
            new { category = BharatanatyamId, value }, transaction));

        Assert.Equal(Npgsql.PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal($"ck_category_profiles_{column}", refused.ConstraintName);
    }

    [Fact]
    public async Task Locality_search_is_cached_publicly_and_refuses_oversized_queries()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var found = await client.GetAsync("/v1/localities?q=jayanagar");
        var refused = await client.GetAsync($"/v1/localities?q={new string('a', 61)}");

        Assert.Equal(PublicCacheControl, found.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("validation_failed", await CodeOfAsync(refused));
    }

    private DatabaseApiFactory CreateFactory(TestHostOverrides? overrides = null) =>
        new(database.ConnectionString, overrides: overrides);

    private static Task SetShortcutRankAsync(System.Data.Common.DbConnection connection, string cluster, int? rank) =>
        connection.ExecuteAsync("UPDATE taxonomy.clusters SET home_shortcut_rank = @rank WHERE code = @cluster",
            new { cluster, rank });

    private static Task RenamePlumbingAsync(System.Data.Common.DbConnection connection, string name) =>
        connection.ExecuteAsync(
            "UPDATE taxonomy.category_translations SET name = @name WHERE category_id = @id::uuid AND locale = 'en'",
            new { name, id = PlumbingId });

    private async Task CreateTestTreeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO taxonomy.categories (id, parent_id, slug, kind, cluster, depth, path, sort_order, is_active)
            VALUES (@root, NULL, 'zz-test-agents', 'SERVICE', 'FINANCE', 0, '/zz-test-agents/', 9000, true),
                   (@child, @root, 'zz-test-agent-branch', 'SERVICE', 'FINANCE', 1,
                    '/zz-test-agents/zz-test-agent-branch/', 1, true),
                   (@hidden, @root, 'zz-test-hidden', 'SERVICE', 'FINANCE', 1, '/zz-test-agents/zz-test-hidden/', 2,
                    false);
            INSERT INTO taxonomy.category_translations (category_id, locale, name, description)
            VALUES (@root, 'en', 'Test agents', NULL), (@child, 'en', 'Test agent branch', 'Test detail'),
                   (@child, 'kn', 'ಪರೀಕ್ಷಾ ಶಾಖೆ', 'ಪರೀಕ್ಷೆ ವಿವರ'), (@hidden, 'en', 'Hidden', NULL);
            INSERT INTO taxonomy.category_profiles (id, category_id, required_credential, allowed_price_types,
                is_directory_only)
            VALUES (@profile, @child, 'RERA', '{}', true);
            INSERT INTO taxonomy.attribute_definitions (id, category_id, key, data_type, enum_values, label_en,
                label_kn)
            VALUES (@rootLicence, @root, 'licence_no', 'TEXT', NULL, 'Licence number', 'ಪರವಾನಗಿ ಸಂಖ್ಯೆ'),
                   (@rootSize, @root, 'branch_count', 'ENUM', '{SMALL,LARGE}', 'Size', NULL),
                   (@childLicence, @child, 'licence_no', 'TEXT', NULL, 'Branch licence number',
                    'ಪರವಾನಗಿ ಸಂಖ್ಯೆ (ಶಾಖೆ)');
            """, new
        {
            root = TestRootId,
            child = TestChildId,
            hidden = TestHiddenId,
            profile = Guid.Parse("0193f000-0000-7000-8000-000000000011"),
            rootLicence = Guid.Parse("0193f000-0000-7000-8000-000000000021"),
            rootSize = Guid.Parse("0193f000-0000-7000-8000-000000000022"),
            childLicence = Guid.Parse("0193f000-0000-7000-8000-000000000023")
        });
    }

    private async Task DeleteTestTreeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            DELETE FROM taxonomy.attribute_definitions WHERE category_id = ANY (@ids);
            DELETE FROM taxonomy.category_profiles WHERE category_id = ANY (@ids);
            DELETE FROM taxonomy.category_translations WHERE category_id = ANY (@ids);
            DELETE FROM taxonomy.categories WHERE parent_id = ANY (@ids);
            DELETE FROM taxonomy.categories WHERE id = ANY (@ids);
            """, new { ids = new[] { TestRootId, TestChildId, TestHiddenId } });
    }
}
