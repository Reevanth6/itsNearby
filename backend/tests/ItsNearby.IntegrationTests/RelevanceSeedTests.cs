using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 design §23.14 item 9 (search-relevance SR-2): the relevance corpus's offers with a brand and a model carry
/// the identity key the catalog would give them, and perf/relevance/seed.sql writes it, so the corpus measures the
/// exact-model path.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RelevanceSeedTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private static readonly string RelevanceFolder =
        Path.Combine(PostgresFixture.MigrationsDirectory, "..", "..", "..", "perf", "relevance");

    private static List<JsonElement> Documents() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RelevanceFolder, "documents.json"))).RootElement
            .EnumerateArray().ToList();

    private static string? Text(JsonElement document, string name) =>
        document.TryGetProperty(name, out var value) ? value.GetString() : null;

    [Fact]
    public void Every_offer_with_a_brand_and_a_model_carries_the_catalogs_identity_key()
    {
        var keyed = Documents().Where(document => Text(document, "kind") == "OFFER"
            && Text(document, "brand") is not null && Text(document, "model") is not null).ToList();

        Assert.NotEmpty(keyed);
        Assert.All(keyed, document =>
        {
            var key = Text(document, "identityKey");
            Assert.NotNull(key);
            var categoryId = Guid.Parse(key.Split('|')[2]);
            Assert.Equal(ItemIdentity.KeyOf(new ItemIdentityParts(categoryId, "PRODUCT", Text(document, "title")!,
                Text(document, "brand"), Text(document, "model"), new Dictionary<string, string>())), key);
        });
        Assert.DoesNotContain(Documents(), document => Text(document, "identityKey") is not null
            && (Text(document, "brand") is null || Text(document, "model") is null));
    }

    [Fact]
    public async Task An_in_stock_query_is_judged_by_offers_whose_stock_is_still_fresh()
    {
        // BUG-041 made the stock window 1 day, and the seed's 2 days old stock left the filter's only query nothing.
        const double daysAgoWhenLeftOut = 2; // seed.sql's default
        var stockFreshDays = (await QueryAsync<double>("""
            SELECT extract(epoch FROM fresh_for)::float8 / 86400 FROM taxonomy.freshness_policies
            WHERE category_id IS NULL AND field = 'STOCK'
            """)).Single();
        var judgedKeys = File.ReadLines(Path.Combine(RelevanceFolder, "corpus.jsonl"))
            .Where(line => line.Length > 0)
            .Select(line => JsonDocument.Parse(line).RootElement)
            .Where(query => query.TryGetProperty("filters", out var filters)
                && filters.TryGetProperty("inStockOnly", out var inStockOnly) && inStockOnly.GetBoolean())
            .SelectMany(query => query.GetProperty("judgments").EnumerateArray())
            .Select(judgment => judgment.GetProperty("docKey").GetString())
            .ToHashSet();
        var judged = Documents().Where(document => judgedKeys.Contains(Text(document, "key"))).ToList();

        Assert.NotEmpty(judged);
        Assert.All(judged, document => Assert.InRange(
            document.TryGetProperty("confirmedDaysAgo", out var daysAgo) ? daysAgo.GetDouble() : daysAgoWhenLeftOut,
            0, stockFreshDays * 0.9)); // the rest is the run's own time
    }

    /// <summary>seed.sql's id of the document at this place in documents.json (1-based, as its ordinality).</summary>
    private static Guid SeededIdOf(int position) => Guid.Parse($"00000000-0000-7000-9100-{position:x12}");

    [Fact]
    public async Task The_seed_writes_the_keys_and_the_exact_model_path_reads_them()
    {
        // The ranking through the API is the corpus run's to measure: its cards need provider rows this seed doesn't
        // write. Here: the seed's keys, and the HS-1200s nearest first without the HS-12000.
        await ExecuteAsync("DELETE FROM search.search_documents; DELETE FROM search.search_index_state;");
        var seed = File.ReadAllText(Path.Combine(RelevanceFolder, "seed.sql"));
        // VACUUM can't run in the batch's transaction; the test doesn't need it.
        var load = seed[..(seed.IndexOf("COMMIT;", StringComparison.Ordinal) + "COMMIT;".Length)];
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
        {
            await connection.ExecuteAsync(
                "CREATE TEMPORARY TABLE relevance_input AS SELECT @documents::jsonb AS documents",
                new { documents = File.ReadAllText(Path.Combine(RelevanceFolder, "documents.json")) });
            await connection.ExecuteAsync(load);
        }
        var keyCount = (await QueryAsync<long>(
            "SELECT count(*) FROM search.search_documents WHERE identity_key IS NOT NULL")).Single();
        var hs1200Ids = Documents()
            .Select((document, index) => (Key: Text(document, "identityKey"), Id: SeededIdOf(index + 1)))
            .Where(document => document.Key?.StartsWith("havells|hs1200|", StringComparison.Ordinal) == true)
            .Select(document => document.Id)
            .ToList();
        var plan = PlanOfOnlyAPlace() with
        {
            OriginLat = 12.9265, // Jayanagar: its HS-1200 is under a kilometre away, the Devanahalli one ~36 km
            OriginLon = 77.584,
            ModelPrefixes = [SearchPlanner.PrefixPatternOf("havells|hs1200|")]
        };

        List<Guid> found;
        await using (var reader = await OpenReaderAsync(plan, new SearchOptions()))
        {
            found = [.. (await reader.FindExactModelsAsync(50, CancellationToken.None)).Select(model => model.Id)];
        }
        await ExecuteAsync("DELETE FROM search.search_documents");

        Assert.Equal(Documents().Count(document => Text(document, "identityKey") is not null), keyCount);
        Assert.Equal(2, hs1200Ids.Count);
        Assert.Equal(hs1200Ids.Order(), found.Order());
        var jayanagar = Documents().FindIndex(document => Text(document, "key") == "jayanagar-balaji-havells-hs1200");
        Assert.Equal(SeededIdOf(jayanagar + 1), found[0]);
    }
}
