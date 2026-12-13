using System.Text.RegularExpressions;
using Dapper;
using ItsNearby.Modules.Taxonomy;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-021 (LOC-01.5, LOC-01.6, OD-02, DEC-014): the BLR service region and the OpenStreetMap locality gazetteer that
/// migration 0016 builds, against the migrated database.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LocalityGazetteerTests(PostgresFixture database)
{
    [Fact]
    public async Task The_gazetteer_holds_the_cleaned_osm_places_of_the_region()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var gazetteer = await connection.QuerySingleAsync<(long Localities, long Kannada, long Suburbs, long Towns,
            long Outside, long Unversioned)>("""
            SELECT count(*), count(l.name_kn), count(*) FILTER (WHERE l.kind = 'SUBURB'),
                   count(*) FILTER (WHERE l.kind = 'TOWN'),
                   count(*) FILTER (WHERE NOT ST_Covers(region.boundary, l.centroid)),
                   count(*) FILTER (WHERE l.version <> 1)
            FROM taxonomy.localities l, taxonomy.service_regions region
            WHERE region.code = 'BLR'
            """);

        // 1,732 named OSM places in the region, less 57 generic names and 44 duplicates: 1,631 places, six of them
        // merged into 0004's rows. With Majestic (curated), 1,632.
        Assert.Equal((1632L, 1207L, 103L, 4L, 0L, 0L), gazetteer);
    }

    [Theory]
    [InlineData(12.9716, 77.5946, true)]   // the Bengaluru centre (LOC-01.3)
    [InlineData(12.8436, 77.6687, true)]   // Electronic City, inside the 10 km buffer
    [InlineData(13.1007, 77.3910, false)]  // Nelamangala
    [InlineData(13.1989, 77.7064, false)]  // Kempegowda International Airport
    [InlineData(12.2958, 76.6394, false)]  // Mysuru
    public async Task The_service_region_is_the_city_plus_ten_kilometres(double lat, double lon, bool isInside)
    {
        // OD-02 "Bengaluru boundary polygon plus buffer"; DEC-014 chose 10 km.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var covers = await connection.QuerySingleAsync<bool>("""
            SELECT ST_Covers(boundary, ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography)
            FROM taxonomy.service_regions WHERE code = 'BLR'
            """, new { lat, lon });

        Assert.Equal(isInside, covers);
    }

    [Theory]
    [InlineData("1", "Whitefield", "SUBURB", "osm:node/377219489", "vaitfild")]
    [InlineData("2", "Koramangala", "SUBURB", "osm:node/429918282", "kormangala")]
    [InlineData("3", "Jayanagar", "SUBURB", "osm:node/429853334", "jaynagar")]
    [InlineData("4", "Indiranagar", "SUBURB", "osm:node/448991617", "indira nagar")]
    [InlineData("5", "HSR Layout", "SUBURB", "osm:node/456016994", "hosur-sarjapur road layout")]
    [InlineData("6", "Malleshwaram", "SUBURB", "osm:node/427595936", "malleswaram")]
    [InlineData("7", "Majestic", "LOCALITY", null, "kempegowda bus station")]
    public async Task The_seeded_localities_keep_their_ids_and_names_and_gain_osm_details(string number,
        string name, string kind, string? sourceRef, string alias)
    {
        // DEC-014: 0004's curated rows keep id, names and point; OSM adds kind, other names and postal codes.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var locality = await connection.QuerySingleAsync<(string Name, string Kind, string? SourceRef,
            string[] Aliases, bool IsPriority)>("""
            SELECT name_en, kind, source_ref, aliases, is_priority_neighborhood
            FROM taxonomy.localities WHERE id = @id::uuid
            """, new { id = $"0193a000-0000-7000-8000-00000000000{number}" });

        Assert.Equal((name, kind, sourceRef), (locality.Name, locality.Kind, locality.SourceRef));
        Assert.Contains(alias, locality.Aliases);
        Assert.Equal(number is not ("6" or "7"), locality.IsPriority);
    }

    [Fact]
    public async Task Generic_names_are_left_out_and_each_place_is_listed_once()
    {
        // DEC-014: "Sector 1" is four places; a node and an area with one name within 1 km are one place.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var (generic, repeated) = await connection.QuerySingleAsync<(long, long)>("""
            SELECT count(*) FILTER (WHERE name_en ~* '^(sector|block|phase|stage) *[0-9a-z]{1,3}$'
                                       OR name_en ~* '^[0-9]+ *(st|nd|rd|th)? +(block|phase|stage|sector|cross|main)$'),
                   (SELECT count(*) FROM taxonomy.localities one JOIN taxonomy.localities other
                      ON lower(other.name_en) = lower(one.name_en) AND other.id > one.id
                     AND ST_DWithin(other.centroid, one.centroid, 1000))
            FROM taxonomy.localities
            """);

        Assert.Equal((0L, 0L), (generic, repeated));
    }

    [Fact]
    public async Task Same_named_localities_are_told_apart_by_their_area()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var areas = (await connection.QueryAsync<string>("""
            SELECT area.name_en FROM taxonomy.localities l
            JOIN taxonomy.localities area ON area.id = l.area_id
            WHERE l.name_en = 'Vinayaka Layout' ORDER BY 1
            """)).ToList();

        Assert.Equal(["Marathahalli", "Nagarabhavi", "Vijaya Nagar", "Whitefield", "Yelahanka"], areas);
    }

    [Theory]
    [InlineData("Jayanagar 1st Block", null)]      // names its suburb, though Basavanagudi's point is nearer
    [InlineData("Koramangala 5th Block", null)]
    [InlineData("12th Block Nagarbhavi", "Nagarabhavi")]  // another spelling, so the name doesn't say it
    [InlineData("Majestic", "Chikkapete")]
    [InlineData("Electronic City", null)]          // a town has no area
    public async Task A_locality_names_its_area_unless_its_name_already_does(string name, string? expectedArea)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var area = await connection.QuerySingleAsync<string?>("""
            SELECT area.name_en FROM taxonomy.localities l
            LEFT JOIN taxonomy.localities area ON area.id = l.area_id
            WHERE l.name_en = @name
            """, new { name });

        Assert.Equal(expectedArea, area);
    }

    [Fact]
    public async Task A_kannada_name_whose_numbers_differ_from_the_english_one_is_dropped()
    {
        // OSM has "Jayanagar 1st Block" as ಜಯನಗರ ೩ನೇ ಬ್ಲಾಕ್ (3rd block); the 4th block's Kannada name matches.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var names = (await connection.QueryAsync<(string English, string? Kannada)>("""
            SELECT name_en, name_kn FROM taxonomy.localities
            WHERE name_en IN ('Jayanagar 1st Block', 'Jayanagar 4th Block') ORDER BY 1
            """)).ToList();

        Assert.Equal([("Jayanagar 1st Block", null), ("Jayanagar 4th Block", "ಜಯನಗರ ೪ನೇ ಬಡಾವಣೆ")], names);
    }

    [Fact]
    public async Task Every_kind_the_schema_allows_is_one_locality_search_can_rank()
    {
        // ck_localities_kind and LocalityIndex's kind order change together: a kind the index lacks fails every
        // taxonomy reload (CS-17, ST-024), so drift fails here, not in production.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var definition = await connection.QuerySingleAsync<string>("""
            SELECT pg_get_constraintdef(oid) FROM pg_constraint
            WHERE conname = 'ck_localities_kind' AND conrelid = 'taxonomy.localities'::regclass
            """);
        // The kinds are the only quoted literals in the definition, whatever their spelling.
        var kinds = Regex.Matches(definition, "'([^']+)'").Select(match => match.Groups[1].Value).ToList();

        var failures = kinds.Select(LoadFailureOf).OfType<string>().ToList();

        Assert.NotEmpty(kinds);
        // A message, not Assert.Empty: xUnit prints a message whole, but cuts a listed collection short and each
        // item to 50 characters.
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public async Task An_edit_moves_the_version_and_updated_at()
    {
        // DB-00.14: the touch trigger, for admin edits (LOC-01.5). Rolled back.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var (before, after, wasTouched) = await connection.QuerySingleAsync<(int, int, bool)>("""
            WITH before AS (SELECT version, updated_at FROM taxonomy.localities
                            WHERE id = '0193a000-0000-7000-8000-000000000001'),
                 edited AS (UPDATE taxonomy.localities SET name_kn = name_kn
                            WHERE id = '0193a000-0000-7000-8000-000000000001' RETURNING version, updated_at)
            SELECT before.version, edited.version, edited.updated_at > before.updated_at FROM before, edited
            """, transaction: transaction);

        Assert.Equal((1, 2, true), (before, after, wasTouched));
    }

    /// <summary>
    /// One index per kind, so a failure lists every kind that fails, each with its reason. The kind is named first
    /// because not every load error names it.
    /// </summary>
    private static string? LoadFailureOf(string kind) => Record.Exception(() => new LocalityIndex(
            [new LocalityRow { Id = Guid.NewGuid(), NameEn = kind, Slug = kind.ToLowerInvariant(), Kind = kind }],
            misspellingThreshold: 0.3))
        is { } failure ? $"{kind}: {failure.Message}" : null;
}
