using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.JsonResponses;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-023 (DEC-010 §1, DEC-011 §5, DEC-012, ReqSec/08): the 08 §3 launch catalog in the 08 §1.3 hierarchy, the 08 §5
/// category rules in its behaviour profiles, and the 08 §2 attribute and freshness examples, against the migrated
/// database (migration 0015).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LaunchCatalogTests(PostgresFixture database)
{
    private const int Plumbing = 11, Electrician = 12, Fans = 21, AcRepair = 31, Kirana = 41;
    private const int Dance = 5001, Bharatanatyam = 5002, HomeTutors = 5048, SilkSarees = 6002, SareeDraping = 6005;

    /// <summary>The four roots 0004 seeded, which were clusters (DEC-010 §1, DEC-012 §3).</summary>
    private static readonly IReadOnlyList<int> OldRootNumbers = [1, 2, 3, 4];

    public static TheoryData<int> OldRootNumberCases => new(OldRootNumbers);

    [Fact]
    public async Task Every_active_category_has_english_and_kannada_names_under_its_roots_cluster()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var catalog = await connection.QuerySingleAsync<(long Categories, long Roots, long Clusters, long Unnamed,
            long Misplaced, long Deepest)>("""
            SELECT count(*), count(*) FILTER (WHERE category.parent_id IS NULL), count(DISTINCT category.cluster),
              count(*) FILTER (WHERE (SELECT count(*) FROM taxonomy.category_translations name
                WHERE name.category_id = category.id AND name.locale IN ('en', 'kn')) <> 2),
              count(*) FILTER (WHERE category.cluster IS NULL
                OR category.cluster IS DISTINCT FROM coalesce(parent.cluster, category.cluster)
                OR category.depth <> coalesce(parent.depth + 1, 0)
                OR category.path <> coalesce(parent.path, '/') || category.slug || '/'),
              max(category.depth)
            FROM taxonomy.categories category
            LEFT JOIN taxonomy.categories parent ON parent.id = category.parent_id
            WHERE category.is_active
            """);

        // 08 §3.1–3.25 less the duplicates and exclusions of DEC-011 §5: every cluster but OTHER, two levels.
        Assert.Equal((375L, 263L, 25L, 0L, 0L, 1L), catalog);
    }

    [Theory]
    [InlineData(Plumbing, "plumbing", "HOME_SERVICES")]
    [InlineData(Electrician, "electrician", "HOME_SERVICES")]
    [InlineData(Fans, "fans", "ELECTRICAL_HARDWARE")]
    [InlineData(AcRepair, "ac-repair", "APPLIANCE_REPAIR")]
    [InlineData(Kirana, "kirana-general-store", "EVERYDAY_RETAIL")]
    public async Task The_categories_seeded_by_0004_keep_their_ids_as_root_categories(int number, string slug,
        string cluster)
    {
        // DEC-010 §1: the old roots were clusters, so their children move up and keep their ids.
        await using var factory = CreateFactory();

        var category = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/categories/{IdOf(number)}"));

        Assert.Equal(slug, category.GetProperty("slug").GetString());
        Assert.Equal(cluster, category.GetProperty("cluster").GetString());
        Assert.Equal(JsonValueKind.Null, category.GetProperty("parentId").ValueKind);
    }

    [Theory]
    [MemberData(nameof(OldRootNumberCases))]
    public async Task The_old_cluster_like_roots_are_hidden(int number)
    {
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync($"/v1/categories/{IdOf(number)}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_old_cluster_like_roots_keep_no_profile_rows()
    {
        // DEC-012 §3: their 0013 build defaults go, so reactivating one would not bring an outdated profile back.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Guid[] oldRootIds = [.. OldRootNumbers.Select(number => Guid.Parse(IdOf(number)))];

        var profileRows = await connection.ExecuteScalarAsync<long>(
            "SELECT count(*) FROM taxonomy.category_profiles WHERE category_id = ANY (@oldRootIds)",
            new { oldRootIds });

        Assert.Equal(0L, profileRows);
    }

    [Theory]
    [InlineData("barathnatyam", Bharatanatyam)] // 08 §1.4 misspelling
    [InlineData("reshme seere", SilkSarees)] // 08 §1.4 transliteration
    [InlineData("ಭರತನಾಟ್ಯ", Bharatanatyam)] // Kannada name
    [InlineData("ದಿನಸಿ", Kirana)] // Kannada alias
    [InlineData("groceries", Kirana)] // the name 0004 gave it, kept as an alias
    [InlineData("plumber", Plumbing)] // English alias
    [InlineData("bharatnatyam", Bharatanatyam)] // misspelling no alias holds
    public async Task Catalog_categories_are_found_by_names_aliases_and_misspellings(string query, int number)
    {
        await using var factory = CreateFactory();

        var items = await ItemsOfAsync(await factory.CreateClient()
            .GetAsync($"/v1/categories?q={Uri.EscapeDataString(query)}"));

        Assert.Equal(IdOf(number), items.First().GetProperty("id").GetString());
    }

    [Theory]
    [InlineData(16003)] // lawyers & advocates (08 §5 Q4)
    [InlineData(16004)] // notary (Q4)
    [InlineData(25001)] // banks & ATMs (Q11)
    [InlineData(25003)] // gold loan (Q11)
    public async Task Directory_categories_show_no_prices_reviews_or_promotions(int number)
    {
        var profile = await ProfileOfAsync(number);

        Assert.True(profile.GetProperty("isDirectoryOnly").GetBoolean());
        Assert.Empty(StringsOf(profile.GetProperty("allowedPriceTypes")));
        Assert.False(profile.GetProperty("areReviewsEnabled").GetBoolean());
        Assert.Empty(StringsOf(profile.GetProperty("reviewDimensions")));
        Assert.False(profile.GetProperty("arePromotionsAllowed").GetBoolean());
        Assert.True(profile.GetProperty("isRestricted").GetBoolean());
    }

    [Theory]
    [InlineData(9003, "MEDICAL_REGISTRATION")] // general physician, from Clinics & doctors (08 §5 Q2)
    [InlineData(9009, "MEDICAL_REGISTRATION")] // hospitals (Q2)
    [InlineData(9013, "MEDICAL_REGISTRATION")] // AYUSH (Q2)
    [InlineData(16005, "RERA_REGISTRATION")] // real-estate agents (Q5)
    [InlineData(8007, "TRADE_LICENCE")] // spa & massage (Q8)
    [InlineData(7008, "FSSAI_REGISTRATION")] // home-made food (Q9)
    [InlineData(25002, "RBI_REGISTRATION")] // money exchange (Q11)
    [InlineData(21001, null)] // day care & crèche: a licence is optional (Q7)
    [InlineData(5113, null)] // pre-schools: the same (Q7)
    [InlineData(Plumbing, null)]
    public async Task Categories_require_the_credential_their_08_section_5_rule_names(int number, string? credential)
    {
        var profile = await ProfileOfAsync(number);

        Assert.Equal(credential, profile.GetProperty("requiredCredential").GetString());
    }

    [Theory]
    [InlineData(16001, false)] // CA & tax: not marked in a cluster restricted in part (08 §3.16)
    [InlineData(16008, true)] // insurance agents: marked, no rule yet, so the cluster's restriction
    [InlineData(21004, true)] // maids: the restricted CARE_DOMESTIC cluster (Q6)
    [InlineData(HomeTutors, true)] // individuals wait for R1 (Q6)
    [InlineData(5041, false)] // tuition centres list at R0
    [InlineData(9001, true)] // pharmacy (Q3)
    [InlineData(15002, true)] // astrology: no outcome claims (Q10)
    [InlineData(10012, true)] // RTO agents: "Not a government office" (Q13)
    [InlineData(18002, false)] // vets are allowed (Q12)
    [InlineData(21001, false)] // day care & crèche: allowed, licence optional, in a restricted cluster (Q7)
    [InlineData(5113, false)] // pre-schools: the same rule, whatever their cluster's restriction becomes (Q7)
    public async Task A_category_is_restricted_by_its_rule_else_by_its_cluster(int number, bool isRestricted)
    {
        var profile = await ProfileOfAsync(number);

        Assert.Equal(isRestricted, profile.GetProperty("isRestricted").GetBoolean());
    }

    [Fact]
    public async Task Doctors_take_starting_at_fees_and_service_review_dimensions()
    {
        // 08 §5 Q2, inherited by every speciality under Clinics & doctors.
        var profile = await ProfileOfAsync(9004); // dentist

        Assert.Equal(["STARTING_AT"], StringsOf(profile.GetProperty("allowedPriceTypes")));
        Assert.Equal(["waiting_time", "staff_behaviour", "cleanliness"],
            StringsOf(profile.GetProperty("reviewDimensions")));
    }

    [Fact]
    public async Task Spas_are_storefront_only_and_funeral_services_take_no_promotions()
    {
        var spa = await ProfileOfAsync(8007); // 08 §5 Q8
        var funeral = await ProfileOfAsync(15004); // Q14

        Assert.Equal(["STOREFRONT"], StringsOf(spa.GetProperty("allowedLocationTypes")));
        Assert.False(funeral.GetProperty("arePromotionsAllowed").GetBoolean());
        Assert.False(funeral.GetProperty("isRestricted").GetBoolean());
    }

    [Theory]
    [InlineData(Plumbing, "SERVICE_AREA_ONLY", false)] // 08 §3.1 SA
    [InlineData(Fans, "STOREFRONT", true)] // 3.3 SF, P
    [InlineData(Dance, "HYBRID", false)] // 08 §2: a dance school is hybrid
    [InlineData(SareeDraping, "HYBRID", false)] // a service under the Sarees products
    [InlineData(HomeTutors, "SERVICE_AREA_ONLY", false)]
    public async Task Location_type_and_stock_follow_the_08_section_3_legend(int number, string locationType,
        bool isStockTracked)
    {
        var profile = await ProfileOfAsync(number);

        Assert.Equal(locationType, profile.GetProperty("typicalLocationType").GetString());
        Assert.Equal(isStockTracked, profile.GetProperty("isStockTracked").GetBoolean());
    }

    [Theory]
    [InlineData(SilkSarees, new[] { "colour", "fabric", "occasion", "origin", "weave" })] // in key order
    [InlineData(Bharatanatyam, new[] { "age_group", "level", "mode" })] // inherited from Dance
    [InlineData(SareeDraping, new string[] { })] // a service: no saree attributes
    [InlineData(Plumbing, new string[] { })]
    public async Task Sarees_and_classes_carry_the_08_section_2_attributes(int number, string[] keys)
    {
        await using var factory = CreateFactory();

        var category = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/categories/{IdOf(number)}"));

        Assert.Equal(keys, category.GetProperty("attributes").EnumerateArray()
            .Select(attribute => attribute.GetProperty("key").GetString()));
    }

    [Fact]
    public async Task Every_seeded_code_has_an_english_and_a_kannada_label_shown_in_its_language()
    {
        // DEC-062 (migration 0065): no ENUM attribute of the launch catalog is left without labels.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var unlabelled = await connection.ExecuteScalarAsync<long>("""
            SELECT count(*) FROM taxonomy.attribute_definitions
            WHERE data_type = 'ENUM' AND (enum_labels_en IS NULL OR enum_labels_kn IS NULL
                  OR '' = ANY(enum_labels_en) OR '' = ANY(enum_labels_kn))
            """);
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var english = await JsonOfAsync(await client.GetAsync($"/v1/categories/{IdOf(SilkSarees)}"));
        var kannada = await JsonOfAsync(await client.GetAsync($"/v1/categories/{IdOf(Bharatanatyam)}?lang=kn"));

        Assert.Equal(0L, unlabelled);
        Assert.Equal(("COTTON_SILK", "Cotton silk"), OptionOf(english, "fabric", 2));
        Assert.Equal(("ONE_TO_ONE", "ವೈಯಕ್ತಿಕ"), OptionOf(kannada, "mode", 1));
    }

    [Fact]
    public async Task An_attribute_s_labels_are_one_per_code()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var refusal = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.ExecuteAsync("""
            UPDATE taxonomy.attribute_definitions SET enum_labels_kn = '{ಗುಂಪು}' WHERE key = 'mode'
            """, transaction: transaction));

        Assert.Equal((Npgsql.PostgresErrorCodes.CheckViolation, "ck_attribute_enum_labels_kn"),
            (refusal.SqlState, refusal.ConstraintName));
    }

    [Fact]
    public async Task An_attribute_without_codes_takes_no_labels()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var refusal = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.ExecuteAsync("""
            UPDATE taxonomy.attribute_definitions SET enum_labels_en = '{Silk}' WHERE key = 'weave'
            """, transaction: transaction));

        Assert.Equal((Npgsql.PostgresErrorCodes.CheckViolation, "ck_attribute_enum_labels_en"),
            (refusal.SqlState, refusal.ConstraintName));
    }

    private static (string?, string?) OptionOf(JsonElement category, string key, int position)
    {
        var option = category.GetProperty("attributes").EnumerateArray()
            .Single(attribute => attribute.GetProperty("key").GetString() == key)
            .GetProperty("enumOptions")[position];
        return (option.GetProperty("value").GetString(), option.GetProperty("label").GetString());
    }

    [Fact]
    public async Task Groceries_stock_and_class_fees_have_the_08_section_2_freshness_windows()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var windows = (await connection.QueryAsync<(string Cluster, string Field, TimeSpan FreshFor, long Categories)>(
            """
            SELECT category.cluster, policy.field, policy.fresh_for, count(*)
            FROM taxonomy.freshness_policies policy
            JOIN taxonomy.categories category ON category.id = policy.category_id
            GROUP BY 1, 2, 3 ORDER BY 1
            """)).ToList();

        // Every product category of 08 §3.4 (not the delivery agents), and every class group of 3.5, whose
        // sub-categories inherit the window.
        Assert.Equal([("CLASSES_LEARNING", "PRICE", TimeSpan.FromDays(90), 13L),
            ("EVERYDAY_RETAIL", "STOCK", TimeSpan.FromDays(2), 16L)], windows);
    }

    private async Task<JsonElement> ProfileOfAsync(int number)
    {
        await using var factory = CreateFactory();
        var category = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/categories/{IdOf(number)}"));
        return category.GetProperty("profile");
    }

    private DatabaseApiFactory CreateFactory() => new(database.ConnectionString);

    /// <summary>Catalog ids follow the seed's pattern: a fixed prefix and the row number (0004, 0015).</summary>
    private static string IdOf(int number) => $"0193b000-0000-7000-8000-{number:D12}";
}
