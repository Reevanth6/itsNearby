using Dapper;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// 07 SR-4, ST-060 design §23.14 (B-8): the exact-model path over the real SQL and index (migrations 0062–0064). An
/// offer of the query's brand and model is found by its identity key's <c>brand|model|</c> prefix, within the radius
/// and the filters, nearest first, ahead of the text's candidates.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ExactModelSearchTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private static SearchDocumentFacts ModelAt(double kilometresEast, string brand, string model,
        string title = "Havells Festiva ceiling fan") => OfferAt(kilometresEast, title) with
        {
            Brand = brand,
            Model = model,
            IdentityKey = ItemIdentity.KeyOf(new ItemIdentityParts(Guid.Parse(Fans), "PRODUCT", title, brand, model,
                new Dictionary<string, string>()))
        };

    private static SearchPlan PlanOf(params string[] keys) => PlanOfOnlyAPlace() with
    {
        Keywords = [["havells"], ["hs1200"]],
        TypedKeywords = ["havells", "hs1200"],
        ModelPrefixes = [.. keys.Select(SearchPlanner.PrefixPatternOf)]
    };

    private async Task<List<Guid>> ExactModelIdsAsync(SearchPlan plan, int radiusKm = 50, SearchOptions? options = null)
    {
        await using var reader = await OpenReaderAsync(plan, options ?? new SearchOptions());
        return [.. (await reader.FindExactModelsAsync(radiusKm, CancellationToken.None)).Select(model => model.Id)];
    }

    [Fact]
    public async Task A_model_finds_its_offers_and_not_a_longer_model_that_starts_the_same()
    {
        // B-8's near miss, both ways: the key's model part ends with "|".
        var hs1200 = ModelAt(3, "Havells", "HS-1200");
        var hs12000 = ModelAt(2, "Havells", "HS 12000");
        await SeedAsync([hs1200, hs12000]);

        Assert.Equal([hs1200.Id], await ExactModelIdsAsync(PlanOf("havells|hs1200|")));
        Assert.Equal([hs12000.Id], await ExactModelIdsAsync(PlanOf("havells|hs12000|")));
        Assert.Equal([hs12000.Id, hs1200.Id], await ExactModelIdsAsync(PlanOf("havells|hs1200|", "havells|hs12000|")));
    }

    [Fact]
    public async Task A_wildcard_in_a_key_matches_only_itself()
    {
        // B-8's escape: compaction leaves no "_" or "%" in a key today, so this keys the documents by hand. Without
        // ESCAPE '\' the "\_" of the pattern finds neither; unescaped, "_" would find both.
        var underscore = ModelAt(3, "Havells", "HS1200") with { IdentityKey = "ha_ells|hs1200|fans|product" };
        var anyLetter = ModelAt(2, "Havells", "HS1200") with { IdentityKey = "havells|hs1200|fans|product" };
        await SeedAsync([underscore, anyLetter]);

        Assert.Equal([underscore.Id], await ExactModelIdsAsync(PlanOf("ha_ells|hs1200|")));
    }

    [Fact]
    public async Task The_visitors_category_filter_applies_and_the_interpreted_categories_do_not()
    {
        // §23.14 item 5: a category the visitor chose narrows the read; one the query was read as doesn't.
        var model = ModelAt(3, "Havells", "HS1200");
        await SeedAsync([model]);
        var otherCategory = Guid.CreateVersion7();

        Assert.Empty(await ExactModelIdsAsync(PlanOf("havells|hs1200|") with { FilterCategoryIds = [otherCategory] }));
        Assert.Equal([model.Id],
            await ExactModelIdsAsync(PlanOf("havells|hs1200|") with { FilterCategoryIds = [Guid.Parse(Fans)] }));
        Assert.Equal([model.Id], await ExactModelIdsAsync(PlanOf("havells|hs1200|") with
        {
            Categories = [new PlannedCategory(otherCategory, 1.0)]
        }));
    }

    [Fact]
    public async Task Only_searchable_offers_within_the_radius_and_the_filters_of_that_brand_are_found()
    {
        var found = ModelAt(3, "Havells", "HS1200") with { PriceType = "FIXED", PriceAmount = 2500 };
        var tooFar = ModelAt(8, "Havells", "HS1200") with { PriceType = "FIXED", PriceAmount = 2500 };
        var expired = found with { Id = Guid.CreateVersion7(), ValidUntil = DateTimeOffset.UtcNow.AddDays(-1) };
        var unpublished = found with { Id = Guid.CreateVersion7(), IsPublished = false };
        var quoted = found with { Id = Guid.CreateVersion7(), PriceType = "QUOTE", PriceAmount = null };
        var otherBrand = ModelAt(1, "Crompton", "HS1200") with { PriceType = "FIXED", PriceAmount = 2500 };
        await SeedAsync([found, tooFar, expired, unpublished, quoted, otherBrand]);
        var plan = PlanOf("havells|hs1200|") with
        {
            Filters = new SearchFilters { PriceTypes = ["FIXED"] }
        };

        Assert.Equal([found.Id], await ExactModelIdsAsync(plan, radiusKm: 5));
        Assert.Equal([found.Id, tooFar.Id], await ExactModelIdsAsync(plan, radiusKm: 10));
        // Without the filter: nearest first, then by id.
        Assert.Equal([.. new[] { found.Id, quoted.Id }.Order(), tooFar.Id],
            await ExactModelIdsAsync(PlanOf("havells|hs1200|"), radiusKm: 10));
    }

    [Fact]
    public async Task At_most_the_limit_is_read_nearest_first()
    {
        var models = new[] { ModelAt(3, "Havells", "HS1200"), ModelAt(1, "Havells", "HS1200"),
            ModelAt(2, "Havells", "HS1200") };
        await SeedAsync(models);

        var ids = await ExactModelIdsAsync(PlanOf("havells|hs1200|"), options: new SearchOptions
        {
            MaxModelCandidates = 2
        });

        Assert.Equal([models[1].Id, models[2].Id], ids);
    }

    [Fact]
    public async Task A_model_the_text_misses_is_found_and_ranked_first_once()
    {
        // The title doesn't hold the model, and the model is written "HS-1200": the text search can't match "hs1200".
        // An accessory whose title holds both words, as near, ranks below it (01 §3.6, SR-5); an offer found both
        // ways is listed once.
        var item = ModelAt(3, "Havells", "HS-1200");
        var accessory = OfferAt(3, "Regulator for Havells HS1200");
        var both = ModelAt(3, "Havells", "HS1200", title: "Havells HS1200 fan");
        await SeedAsync([accessory, item, both]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("havells hs1200"));

        var ids = IdsOf(response);
        Assert.Equal(3, ids.Count);
        Assert.Equal(new[] { item.Id, both.Id }.Order(), ids.Take(2).Order());
        Assert.Equal(accessory.Id, ids[2]);
    }

    [Fact]
    public async Task A_brand_a_provider_spelt_as_the_visitor_did_is_found_too()
    {
        // AR-8, SR-6: "havels" is the brand's misspelling (0064); the provider typed it the same way.
        var misspelt = ModelAt(2, "Havels", "HS-1200", title: "Festiva");
        await SeedAsync([misspelt]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("havels hs1200"));

        Assert.Equal([misspelt.Id], IdsOf(response));
    }

    [Fact]
    public async Task Three_offers_only_this_path_finds_4_km_away_are_answered_at_5_km()
    {
        // SR-7: the exact-model offers count towards whether a ring is enough (07 SR-2's exact count).
        var models = new[] { ModelAt(4, "Havells", "HS-1200", "Festiva"), ModelAt(4, "Havells", "HS-1200", "Festiva"),
            ModelAt(4, "Havells", "HS-1200", "Festiva") };
        await SeedAsync(models);
        await using (var reader = await OpenReaderAsync(PlanOf() with { Keywords = [["havells"], ["hs1200"]] },
            new SearchOptions()))
        {
            Assert.Empty(await reader.FindCandidatesAsync(5, CancellationToken.None)); // the text alone finds none
        }
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("havells hs1200"));

        Assert.Equal(models.Select(model => model.Id).Order(), IdsOf(response).Order());
        Assert.Equal(5, response.GetProperty("location").GetProperty("radiusKm").GetInt32());
    }

    [Theory]
    [InlineData(1, "Index Cond")]
    [InlineData(2, "BitmapOr")]
    public async Task Each_key_is_a_range_of_the_prefix_index_as_the_reader_sends_it(int keyCount, string planNode)
    {
        // AR-6: through Npgsql with bound parameters, as the reader runs it, not with literal SQL.
        var model = ModelAt(3, "Havells", "HS1200");
        var plan = PlanOf([.. new[] { "havells|hs1200|", "havells|hs12000|" }.Take(keyCount)]);
        List<string> lines;
        try
        {
            await SeedAsync([model]);
            await AddOffersOfOtherModelsAsync(model.Id, OtherModelCount);
            await using var reader = (PostgresSearchDocumentReader)await OpenReaderAsync(plan, new SearchOptions());
            var command = reader.ExactModelsCommand(50, CancellationToken.None);
            await using var connection = await Database.DataSource.OpenConnectionAsync();
            await connection.ExecuteAsync("SET enable_seqscan = off"); // a table this small would be scanned

            lines = (await connection.QueryAsync<string>(new CommandDefinition(
                "EXPLAIN " + command.CommandText, command.Parameters))).ToList();
        }
        finally
        {
            // Other tests' plans must not see these rows or their statistics, whatever happened above.
            await ExecuteAsync("DELETE FROM search.search_documents; ANALYZE search.search_documents;");
        }

        var explained = string.Join('\n', lines);
        foreach (var expected in new[] { "ix_sd_identity_prefix", "~>=~", planNode })
        {
            Assert.True(explained.Contains(expected, StringComparison.Ordinal), $"No {expected} in:\n{explained}");
        }
    }

    /// <summary>
    /// With one keyed row the planner may walk the whole partial index and filter by the LIKEs, whatever the
    /// parameters (seen on a full run): the city's other models make the ranges the only cheap plan, as in production.
    /// </summary>
    private const int OtherModelCount = 5000;

    /// <summary>Copies of the seeded offer keyed by other brands, then fresh statistics.</summary>
    private async Task AddOffersOfOtherModelsAsync(Guid seededId, int count)
    {
        var columns = (await QueryAsync<string>("""
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'search' AND table_name = 'search_documents' AND is_generated = 'NEVER'
            ORDER BY ordinal_position
            """)).ToList();
        var values = columns.Select(column => column switch
        {
            "id" => "gen_random_uuid()",
            "identity_key" => "'brand' || n || '|model' || n || '|fans|product'",
            _ => "d." + column
        });
        await ExecuteAsync($"""
            INSERT INTO search.search_documents ({string.Join(", ", columns)})
            SELECT {string.Join(", ", values)}
            FROM search.search_documents d CROSS JOIN generate_series(1, {count}) AS n
            WHERE d.id = '{seededId}';
            ANALYZE search.search_documents;
            """);
    }

    [Fact]
    public async Task The_api_prepares_no_statement_so_each_prefix_is_planned_with_its_value()
    {
        // A generic plan can't turn a parameter into an index range: auto-prepare would lose it silently.
        await using var api = Api();
        var dataSource = (NpgsqlDataSource)api.Services.GetService(typeof(NpgsqlDataSource))!;

        Assert.Equal(0, new NpgsqlConnectionStringBuilder(dataSource.ConnectionString).MaxAutoPrepare);
    }

    [Fact]
    public async Task The_migrations_leave_one_identity_index_built_for_prefixes()
    {
        var indexes = await QueryAsync<string>("""
            SELECT indexdef FROM pg_indexes
            WHERE schemaname = 'search' AND tablename = 'search_documents' AND indexdef LIKE '%(identity_key%'
            """);

        var index = Assert.Single(indexes);
        Assert.Contains("ix_sd_identity_prefix", index);
        Assert.Contains("text_pattern_ops", index);
    }
}
