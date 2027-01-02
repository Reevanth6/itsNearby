using Dapper;
using ItsNearby.Modules.Provider;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-083 design §9.2 and §9.3: <c>starter-listings read</c> shows first, stores only the very file that was looked at,
/// changes nothing the second time, and ends what left the map. What happens around claims and at the same moment is in
/// <see cref="StarterListingRaceTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StarterListingReadTests(PostgresFixture database) : StarterListingTestBase(database)
{
    private static readonly TestPlace Bakes = new(1, "Tulsi Vana Bakes")
    {
        NameKn = "ತುಳಸಿ ವನ", Street = "80 Feet Road"
    };

    private static readonly TestPlace Books = new(2, "Navilu Pustaka", 12.9362) { Kind = "books" };

    private sealed record Listed(string Name, string? NameKn, string Slug, string Statuses, string Category,
        string LocationType, string Street, string Point, string Locality, string Source, bool HasCreator);

    [Fact]
    public async Task A_read_without_the_hash_shows_what_it_would_do_and_stores_nothing()
    {
        var path = MapFile(Bakes, Books with { Edited = "2023-12-31T23:59:59Z" });

        var (code, output) = await RunAsync(["starter-listings", "read", path]);

        Assert.True(code == 0, output);
        Assert.Contains("New: 1. Changed: 0.", output);
        Assert.Contains("Left out: TOO_OLD 1", output);
        Assert.Contains($"Nothing is stored. To store it: --confirm {HashOf(path)}", output);
        // A log may keep the output, so the names are in a file of their own.
        Assert.DoesNotContain("Tulsi", output);
        Assert.Equal(["NEW\tnode/1\tTulsi Vana Bakes / ತುಳಸಿ ವನ"], await File.ReadAllLinesAsync($"{path}.names.txt"));
        Assert.Equal((0, 0), (await CountAsync("provider.starter_places"), await CountAsync("provider.starter_reads")));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branches WHERE location_source = 'OSM'"));
    }

    [Fact]
    public async Task Another_file_than_the_one_looked_at_is_refused()
    {
        var path = MapFile(Bakes);

        var (code, output) = await RunAsync(["starter-listings", "read", path, "--confirm", HashOf(MapFile(Books))]);

        Assert.Equal(1, code);
        Assert.Contains($"This isn't the file you looked at: its SHA-256 is {HashOf(path)}.", output);
        Assert.Equal(0, await CountAsync("provider.starter_reads"));
    }

    [Fact]
    public async Task A_stored_place_is_a_published_shop_with_its_name_street_and_point_and_nothing_of_a_person()
    {
        var output = await StoreAsync(Bakes, Books with { Edited = "2023-01-01T00:00:00Z" });
        var business = await BusinessOfAsync(1);

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var listed = await connection.QuerySingleAsync<Listed>("""
            SELECT business.display_name AS name, business.display_name_kn AS nameKn, business.slug::text AS slug,
                   concat_ws(' ', business.source, business.verification_status, business.publication_status,
                     business.management_status, business.operational_status, branch.status) AS statuses,
                   category.slug::text AS category, branch.location_type AS locationType,
                   branch.public_address_text AS street, ST_AsText(branch.public_point) AS point,
                   locality.slug::text AS locality, branch.location_source AS source,
                   business.created_by IS NOT NULL AS hasCreator
            FROM provider.businesses business
            JOIN provider.branches branch ON branch.business_id = business.id AND branch.name = business.display_name
            JOIN provider.business_categories own ON own.business_id = business.id AND own.is_primary
            JOIN taxonomy.categories category ON category.id = own.category_id
              AND category.id = business.primary_category_id
            JOIN taxonomy.localities locality ON locality.id = branch.locality_id
            WHERE business.id = @business
            """, new { business });

        Assert.Equal(new Listed("Tulsi Vana Bakes", "ತುಳಸಿ ವನ", BusinessSlugs.Of("Tulsi Vana Bakes", business),
            "ADMIN_SEEDED UNVERIFIED PUBLISHED NEVER_MANAGED ACTIVE PUBLISHED", "bakery", "STOREFRONT",
            "80 Feet Road", "POINT(77.6245 12.9352)", "koramangala", "OSM", false), listed);
        Assert.Equal(("TAKEN", "LEFT_OUT|TOO_OLD"), (await PlaceAsync(1), await PlaceAsync(2)));
        Assert.Contains("New: 1.", output);
        Assert.DoesNotContain("Tulsi", output);
        await AssertNoContactAnywhereAsync(connection, business);
    }

    [Fact]
    public async Task A_stored_read_says_which_file_it_was_and_is_audited_with_counts_alone()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);
        var path = MapFile(Bakes, Books);

        await RunAsync(["starter-listings", "read", path, "--confirm", HashOf(path).ToUpperInvariant()]);

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var read = await connection.QuerySingleAsync<(Guid Id, string Hash, string MapDate, int Version, bool IsDone)>(
            """
            SELECT id, encode(file_sha256, 'hex'), to_char(map_date AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS'),
                   rules_version, started_at > @before AND finished_at >= started_at
            FROM provider.starter_reads
            """, new { before });
        Assert.Equal((HashOf(path), "2027-01-01 05:31:37", StarterPlaceRules.Version, true),
            (read.Hash, read.MapDate, read.Version, read.IsDone));
        Assert.Equal(["STARTER_LISTINGS_READ GENERAL SYSTEM"],
            await TestAudit.RowsAboutAsync(Database.DataSource, read.Id.ToString()));
        Assert.Equal("""{"addedCount": 2, "endedCount": 0, "changedCount": 0}|MAP_READ|STARTER_READ""",
            await connection.ExecuteScalarAsync<string>("""
                SELECT concat_ws('|', diff::text, reason_code, target_type) FROM admin.audit_events
                WHERE target_id = @Id
                """, new { read.Id }));
        Assert.Equal(2, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.starter_places WHERE read_id = @Id", new { read.Id }));
    }

    [Fact]
    public async Task The_same_file_again_changes_nothing()
    {
        await StoreAsync(Bakes, Books);
        var before = await VersionsAsync();

        var output = await StoreAsync(Bakes, Books);

        Assert.Contains("New: 0. Changed: 0. As they were: 2.", output);
        Assert.Equal(before, await VersionsAsync());
        Assert.Equal(2, await CountAsync("provider.starter_reads"));
    }

    [Fact]
    public async Task A_shop_that_changed_on_the_map_changes_and_keeps_its_address_on_our_site()
    {
        await StoreAsync(Bakes, Books);
        var business = await BusinessOfAsync(1);
        var slug = await SlugAsync(business);

        // Renamed, without the Kannada name and the street, moved to HSR Layout, and now a café too.
        var output = await StoreAsync(
            new TestPlace(1, "Tulsi Vana Cakes", 12.9116, 77.6474) { Kind = "confectionery" }, Books);

        Assert.Contains("New: 0. Changed: 1. As they were: 1.", output);
        Assert.Equal((business, slug), (await BusinessOfAsync(1), await SlugAsync(business)));
        Assert.Equal("Tulsi Vana Cakes|Tulsi Vana Cakes|sweets-snacks|sweets-snacks|POINT(77.6474 12.9116)|hsr-layout",
            await ScalarAsync<string>("""
                SELECT concat_ws('|', business.display_name, business.display_name_kn, branch.name, branch.name_kn,
                  main.slug, own.slug, branch.public_address_text, ST_AsText(branch.public_point), locality.slug)
                FROM provider.businesses business
                JOIN provider.branches branch ON branch.business_id = business.id
                JOIN taxonomy.categories main ON main.id = business.primary_category_id
                JOIN provider.business_categories filed ON filed.business_id = business.id
                JOIN taxonomy.categories own ON own.id = filed.category_id
                JOIN taxonomy.localities locality ON locality.id = branch.locality_id
                WHERE business.id = @business
                """, new { business }));
    }

    [Fact]
    public async Task A_shop_whose_kind_alone_changed_gets_a_higher_version_which_the_search_index_goes_by()
    {
        await StoreAsync(Bakes);
        var business = await BusinessOfAsync(1);
        var before = await VersionAsync();

        await StoreAsync(Bakes with { Kind = "confectionery" });

        Assert.True(await VersionAsync() > before);

        Task<int> VersionAsync() =>
            ScalarAsync<int>("SELECT version FROM provider.businesses WHERE id = @business", new { business });
    }

    [Fact]
    public async Task A_shop_that_left_the_map_ends_with_nothing_left_of_it_and_may_come_back_as_a_new_one()
    {
        await StoreAsync(Bakes, Books, new TestPlace(3, "Zeta", 12.3, 76.6)); // in Mysuru
        var business = await BusinessOfAsync(1);
        Assert.Equal("LEFT_OUT|OUTSIDE_REGION", await PlaceAsync(3));

        var output = await StoreAsync(Books);

        Assert.Contains("Ended: LEFT_THE_MAP 1", output);
        Assert.Contains("Nothing kept of: 1", output); // Mysuru's: it had no listing
        Assert.Equal(("GONE|LEFT_THE_MAP", null), (await PlaceAsync(1), await PlaceAsync(3)));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await AssertScrubbedAsync(connection, business);
        Assert.Equal("PUBLICATION PUBLISHED ARCHIVED LEFT_THE_MAP", await connection.ExecuteScalarAsync<string>("""
            SELECT concat_ws(' ', dimension, from_status, to_status, reason_code)
            FROM provider.business_status_history WHERE business_id = @business
            """, new { business }));

        // It is gone once: the next file without it says nothing more, and one with it starts again.
        Assert.Contains("Ended: none", await StoreAsync(Books));
        Assert.Null(await PlaceAsync(1));
        await StoreAsync(Bakes, Books);
        Assert.NotEqual(business, await BusinessOfAsync(1));
    }

    [Fact]
    public async Task A_shop_that_a_rule_now_bars_ends_and_keeps_that_rule()
    {
        await StoreAsync(Bakes, Books);

        var output = await StoreAsync(Bakes with { Name = "Tulsi Vana Wines" }, Books);

        Assert.Contains("Ended: BARRED_WORD 1", output);
        Assert.Equal("GONE|BARRED_WORD", await PlaceAsync(1));
        Assert.Contains("Left out: BARRED_WORD 1", await StoreAsync(Bakes with { Name = "Tulsi Vana Wines" }, Books));
        Assert.Equal("GONE|BARRED_WORD", await PlaceAsync(1));
    }

    [Fact]
    public async Task What_staff_corrected_stays_through_the_next_file()
    {
        await StoreAsync(Bakes);
        var business = await BusinessOfAsync(1);
        await ExecuteAsync("""
            UPDATE provider.businesses SET display_name = 'Tulasi Vana' WHERE id = @business;
            UPDATE provider.branches SET name = 'Tulasi Vana' WHERE business_id = @business;
            UPDATE provider.starter_places SET corrected_fields = '{NAME}' WHERE business_id = @business
            """, new { business });

        await StoreAsync(Bakes with { Street = "MG Road" });

        Assert.Equal("Tulasi Vana|MG Road|{NAME}", await ScalarAsync<string>("""
            SELECT concat_ws('|', business.display_name, branch.public_address_text, place.corrected_fields::text)
            FROM provider.businesses business
            JOIN provider.branches branch ON branch.business_id = business.id
            JOIN provider.starter_places place ON place.business_id = business.id WHERE business.id = @business
            """, new { business }));
    }

    [Theory]
    [InlineData("HIDDEN", false, "LEFT_OUT|DOUBLE")]
    [InlineData("ARCHIVED", true, "LEFT_OUT|DOUBLE")] // its owner took it off: the map must not bring it back
    [InlineData("ARCHIVED", false, "TAKEN")] // a draft that nobody ever saw says nothing about the shop
    public async Task A_shop_that_joined_isn_t_listed_a_second_time_also_when_it_isn_t_shown(string status,
        bool wasPublic, string expected)
    {
        await ExecuteAsync("""
            WITH joined AS (
              INSERT INTO provider.businesses (id, display_name, slug, source, publication_status, archived_at,
                primary_category_id)
              VALUES (gen_random_uuid(), 'Tulsi-Vana Bakes', 'st083-joined', 'FIRST_PARTY', @status,
                CASE WHEN @status = 'ARCHIVED' THEN now() END, @Plumbing::uuid) RETURNING id)
            INSERT INTO provider.branches (id, business_id, name, location_type, public_point, location_source, status,
              published_at)
            SELECT gen_random_uuid(), id, 'Main shop', 'STOREFRONT', ST_GeogFromText('POINT(77.6246 12.9353)'), 'OSM',
                   @status, CASE WHEN @wasPublic THEN now() END FROM joined
            """, new { ProfileSeed.Plumbing, status, wasPublic });

        await StoreAsync(Bakes, Books);

        Assert.Equal((expected, "TAKEN"), (await PlaceAsync(1), await PlaceAsync(2)));
    }

    [Theory]
    [InlineData("PUBLISHED", "GONE|DOUBLE")]
    [InlineData("DRAFT", "TAKEN")]
    public async Task A_shop_that_joined_without_showing_its_place_isn_t_shown_at_its_door(string status,
        string expected)
    {
        // LOC-05: who works from home and hides where must not get a listing with the map's point beside their own.
        await StoreAsync(Bakes, Books);
        await ExecuteAsync("""
            WITH joined AS (
              INSERT INTO provider.businesses (id, display_name, slug, source, publication_status,
                primary_category_id)
              VALUES (gen_random_uuid(), 'Tulsi-Vana Bakes', 'st083-joined', 'FIRST_PARTY', @status, @Plumbing::uuid)
              RETURNING id)
            INSERT INTO provider.branches (id, business_id, name, location_type, status)
            SELECT gen_random_uuid(), id, 'Navilu Pustaka', 'SERVICE_AREA_ONLY', @status FROM joined
            """, new { ProfileSeed.Plumbing, status });

        await StoreAsync(Bakes, Books);

        // What its owner calls the branch is no shop's name: another shop of that name stays.
        Assert.Equal((expected, "TAKEN"), (await PlaceAsync(1), await PlaceAsync(2)));
    }

    [Fact]
    public async Task A_shop_that_staff_removed_doesn_t_come_back_and_without_its_key_nothing_is_read()
    {
        var point = (TestPlace.KoramangalaLat, TestPlace.KoramangalaLon);
        await ExecuteAsync("""
            INSERT INTO provider.starter_removals (id, key_version, map_id_hash, name_place_hashes)
            VALUES (gen_random_uuid(), 1, @byId, @byName)
            """, new
        {
            byId = StarterRemovedPlaces.HashOf(RemovalKey, new MapPlaceId("node", 9)),
            byName = new[]
            {
                StarterRemovedPlaces.HashOf(RemovalKey, StarterNames.KeyOf("Tulsi Vana Bakes"), point.Item1,
                    point.Item2)
            }
        });
        var path = MapFile(Bakes, Books);

        var (code, output) = await RunAsync(["starter-listings", "read", path, "--confirm", HashOf(path)],
            hasRemovalKey: false);
        Assert.Equal(1, code);
        Assert.Contains("RemovalKeys:1 is missing", output);
        Assert.Equal(0, await CountAsync("provider.starter_places"));

        Assert.Contains("Nothing kept of: 2", await StoreAsync(Bakes, Books, new TestPlace(9, "Renamed", 12.95)));
        Assert.Equal((null, null, "TAKEN"), (await PlaceAsync(1), await PlaceAsync(9), await PlaceAsync(2)));
    }

    private static async Task AssertNoContactAnywhereAsync(Npgsql.NpgsqlConnection connection, Guid business)
    {
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("""
            SELECT (SELECT count(*) FROM provider.branch_contacts contact JOIN provider.branches branch
                      ON branch.id = contact.branch_id WHERE branch.business_id = @business)::int
                 + (SELECT count(*) FROM provider.branch_hours hours JOIN provider.branches branch
                      ON branch.id = hours.branch_id WHERE branch.business_id = @business)::int
            """, new { business }));
        // Whole rows as text: neither the phone nor the person who drew the place is in any column.
        var rows = string.Concat(await connection.QueryAsync<string>("""
            SELECT to_jsonb(business)::text FROM provider.businesses business WHERE business.id = @business
            UNION ALL SELECT to_jsonb(branch)::text FROM provider.branches branch WHERE branch.business_id = @business
            UNION ALL SELECT to_jsonb(place)::text FROM provider.starter_places place
            """, new { business }));
        Assert.DoesNotContain(PhoneOnTheMap[3..], rows);
        Assert.DoesNotContain("mapper-of-it", rows);
    }

    private static async Task AssertScrubbedAsync(Npgsql.NpgsqlConnection connection, Guid business)
    {
        var rows = string.Concat(await connection.QueryAsync<string>("""
            SELECT to_jsonb(business)::text FROM provider.businesses business WHERE business.id = @business
            UNION ALL SELECT to_jsonb(branch)::text FROM provider.branches branch WHERE branch.business_id = @business
            """, new { business }));
        foreach (var trace in new[] { "Tulsi", "tulsi", "ತುಳಸಿ", "80 Feet" }) Assert.DoesNotContain(trace, rows);
        Assert.Equal($"Removed listing|removed-{business:N}|ARCHIVED|Removed listing|ARCHIVED|true",
            await connection.ExecuteScalarAsync<string>("""
                SELECT concat_ws('|', business.display_name, business.slug, business.publication_status, branch.name,
                  branch.status, (business.archived_at IS NOT NULL AND branch.archived_at IS NOT NULL
                    AND branch.public_point IS NULL AND branch.locality_id IS NULL)::text)
                FROM provider.businesses business JOIN provider.branches branch ON branch.business_id = business.id
                WHERE business.id = @business
                """, new { business }));
        // The search index has a title and a point of its own, and asks again on this event.
        Assert.Equal("BranchUpdated|ARCHIVED|[\"status\", \"name\", \"location\"]",
            await connection.ExecuteScalarAsync<string>("""
                SELECT concat_ws('|', event.type, event.payload->>'status', event.payload->'changedFields')
                FROM platform.outbox_events event JOIN provider.branches branch ON branch.id = event.aggregate_id
                WHERE branch.business_id = @business
                """, new { business }));
    }

    private Task<string> SlugAsync(Guid business) =>
        ScalarAsync<string>("SELECT slug::text FROM provider.businesses WHERE id = @business", new { business });

    private Task<int> CountAsync(string table) => ScalarAsync<int>($"SELECT count(*)::int FROM {table}");

    private async Task<List<(Guid, int, int)>> VersionsAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<(Guid, int, int)>("""
            SELECT business.id, business.version, branch.version FROM provider.businesses business
            JOIN provider.branches branch ON branch.business_id = business.id
            WHERE branch.location_source = 'OSM' ORDER BY 1
            """)).ToList();
    }
}
