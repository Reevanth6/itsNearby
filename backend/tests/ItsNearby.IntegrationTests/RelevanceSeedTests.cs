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
        JsonDocument.Parse(DocumentsText()).RootElement.EnumerateArray().ToList();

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

    private static string DocumentsText() => File.ReadAllText(Path.Combine(RelevanceFolder, "documents.json"));

    /// <summary>
    /// Loads documents.json, or the test's own documents, through seed.sql, as perf/relevance/run.sh does, over an
    /// empty table.
    /// </summary>
    private async Task LoadSeedAsync(string? documents = null)
    {
        await ExecuteAsync("DELETE FROM search.search_documents; DELETE FROM search.search_index_state;");
        var seed = File.ReadAllText(Path.Combine(RelevanceFolder, "seed.sql"));
        // VACUUM can't run in the batch's transaction; the tests don't need it.
        var load = seed[..(seed.IndexOf("COMMIT;", StringComparison.Ordinal) + "COMMIT;".Length)];
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("CREATE TEMPORARY TABLE relevance_input AS SELECT @documents::jsonb AS documents",
            new { documents = documents ?? DocumentsText() });
        await connection.ExecuteAsync(load);
    }

    /// <summary>The words of a document's detail text, the C weight alone.</summary>
    private async Task<IReadOnlyList<string>> DetailWordsOfAsync(string documentKey)
    {
        var position = Documents().FindIndex(document => Text(document, "key") == documentKey) + 1;
        Assert.True(position > 0, $"documents.json has no document with key {documentKey}");
        return (await QueryAsync<string[]>($$"""
            SELECT tsvector_to_array(ts_filter(tsv, '{c}')) FROM search.search_documents
            WHERE id = '{{SeededIdOf(position)}}'
            """)).Single();
    }

    [Fact]
    public async Task An_offers_detail_text_is_the_indexers_both_descriptions_and_the_attributes_it_searches()
    {
        // ST-060 design §23.10 R-4: with the description alone, the corpus couldn't see a change to how the writer
        // joins the three (OfferDocumentSource's LoadSql).
        await LoadSeedAsync();

        var sareeWords = await DetailWordsOfAsync("jayanagar-varnika-silk");
        var roomWords = await DetailWordsOfAsync("koramangala-sri-sai-shared-room");
        var describedWords = await DetailWordsOfAsync("jayanagar-lakshmi-rice");
        await ExecuteAsync("DELETE FROM search.search_documents");

        Assert.Equal(new[] { "green", "ilkal", "silk", "wedding", "ರೇಷ್ಮೆ", "ಸೀರೆ" },
            sareeWords.Order(StringComparer.Ordinal));
        // Not its food ("true") nor its deposit: every room and every rental would match those words.
        Assert.Equal(new[] { "double", "women" }, roomWords.Order(StringComparer.Ordinal));
        Assert.Contains("tap", describedWords);
    }

    /// <summary>What a seeded document gives the score besides its text and its place.</summary>
    private sealed record SeededFacts(Guid Id, Guid BranchId, string DocKind, string? StockStatus, bool HasPriceDate,
        bool HasStockDate, bool HasServiceDate, bool IsVerified, string ManagementStatus, float QualityScore);

    private async Task<Dictionary<string, SeededFacts>> SeededFactsByKeyAsync()
    {
        await LoadSeedAsync();
        var facts = (await QueryAsync<SeededFacts>("""
            SELECT id, branch_id AS branchId, doc_kind AS docKind, stock_status AS stockStatus,
              price_confirmed_at IS NOT NULL AS hasPriceDate, stock_confirmed_at IS NOT NULL AS hasStockDate,
              service_confirmed_at IS NOT NULL AS hasServiceDate, is_verified_provider AS isVerified,
              management_status AS managementStatus, quality_score AS qualityScore
            FROM search.search_documents
            """)).ToDictionary(document => document.Id);
        await ExecuteAsync("DELETE FROM search.search_documents");
        return Documents()
            .Select((document, index) => (Key: Text(document, "key")!, Facts: facts[SeededIdOf(index + 1)]))
            .ToDictionary(document => document.Key, document => document.Facts);
    }

    [Fact]
    public async Task The_facts_that_feed_the_score_are_what_the_document_sources_write()
    {
        // ST-060 design §23.18: the seed confirmed every business and verified no offer, so an order that looked right
        // here would have left a grocer's offer above the plumber in production.
        var facts = await SeededFactsByKeyAsync();
        var branches = facts.Values.Where(document => document.DocKind == "BRANCH").ToDictionary(branch => branch.Id);

        // BranchDocumentSource confirms nothing.
        Assert.All(branches.Values, branch => Assert.Equal((null, false, false, false),
            (branch.StockStatus, branch.HasPriceDate, branch.HasStockDate, branch.HasServiceDate)));
        // OfferDocumentSource: the business's badge and management, never the offer's own.
        var offers = facts.Values.Where(document => document.DocKind == "OFFER").ToList();
        Assert.All(offers, offer => Assert.Equal(
            (branches[offer.BranchId].IsVerified, branches[offer.BranchId].ManagementStatus),
            (offer.IsVerified, offer.ManagementStatus)));
        Assert.Contains(offers, offer => offer.IsVerified);
        // Every offer has a price date, and either a product's stock or a service's details.
        Assert.All(offers, offer => Assert.True(offer.HasPriceDate && offer.HasStockDate != offer.HasServiceDate));
    }

    [Fact]
    public async Task An_offer_carries_its_businesss_management_and_a_quote_fills_in_no_price()
    {
        // documents.json has no such offer yet; a starter listing's would be one.
        await LoadSeedAsync("""
            [{"key": "shop", "kind": "BRANCH", "title": "Shop", "categories": ["fans"], "locationType": "STOREFRONT",
              "lat": 12.93, "lon": 77.58, "managementStatus": "UNMANAGED"},
             {"key": "fan", "kind": "OFFER", "branchKey": "shop", "title": "Fan", "categories": ["fans"],
              "locationType": "STOREFRONT", "lat": 12.93, "lon": 77.58, "priceType": "QUOTE"}]
            """);
        var offer = (await QueryAsync<(string Management, float Quality)>("""
            SELECT management_status, quality_score FROM search.search_documents WHERE doc_kind = 'OFFER'
            """)).Single();
        await ExecuteAsync("DELETE FROM search.search_documents");

        Assert.Equal(("UNMANAGED", ListingCompleteness.OfOffer(false, false, hasPrice: false)), offer);
    }

    [Theory]
    [InlineData("jayanagar-manjunatha-tap-repair", null, false, true)] // a service: its details, no stock
    [InlineData("jayanagar-lakshmi-tap-fitting", null, false, true)] // a service of a shop
    [InlineData("jayanagar-balaji-havells-hs1200", "IN_STOCK", true, false)] // a product whose category tracks stock
    public async Task An_offer_confirms_what_the_catalog_lets_it(string key, string? stockStatus, bool hasStockDate,
        bool hasServiceDate)
    {
        var offer = (await SeededFactsByKeyAsync())[key];

        Assert.Equal((stockStatus, hasStockDate, hasServiceDate),
            (offer.StockStatus, offer.HasStockDate, offer.HasServiceDate));
    }

    [Fact]
    public async Task The_quality_score_is_the_listing_completeness_the_indexer_works_out()
    {
        var facts = await SeededFactsByKeyAsync();

        Assert.All(Documents(), document =>
        {
            var seeded = facts[Text(document, "key")!];
            var hasDescription = Text(document, "description") is not null;
            var isManaged = seeded.ManagementStatus == "MANAGED";
            var expected = seeded.DocKind == "BRANCH"
                ? ListingCompleteness.OfBranch(hasDescription, hasHours: isManaged, hasExactPlace: isManaged)
                // An offer's Kannada description counts too: its source joins the two.
                : ListingCompleteness.OfOffer(hasDescription || Text(document, "descriptionKn") is not null,
                    hasDetails: Text(document, "brand") is not null || Text(document, "model") is not null
                        || document.TryGetProperty("attributes", out _),
                    hasPrice: Text(document, "priceType") != "QUOTE");
            Assert.Equal(expected, seeded.QualityScore, 0.001f);
        });
    }

    [Fact]
    public async Task The_seed_writes_the_keys_and_the_exact_model_path_reads_them()
    {
        // The ranking through the API is the corpus run's to measure: its cards need provider rows this seed doesn't
        // write. Here: the seed's keys, and the HS-1200s nearest first without the HS-12000.
        await LoadSeedAsync();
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
