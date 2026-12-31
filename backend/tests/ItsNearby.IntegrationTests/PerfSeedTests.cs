using Dapper;
using ItsNearby.Modules.Catalog.Contracts;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 design §23.16: the perf harness's stocked shops (perf/data/stocked-shops.sql) and their owners
/// (perf/data/provider-owners.sql) are what the load scripts ask for: the shops at the numbers
/// perf/k6/lib/stocked-shops.js counts, offers with the catalog's own identity keys, and owners who have one public
/// offer each. Both load in a transaction that is rolled back, so no other test meets their rows.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PerfSeedTests(PostgresFixture database)
{
    private const int DocumentCount = 10_000; // one block, the shape's smallest
    private const int OwnerCount = 100;
    private const int LoadTimeoutSeconds = 300;

    /// <summary>A block's shops, in order: how many, and how many offers each lists.</summary>
    private static readonly (int ShopCount, int OfferCount)[] ShopSizes =
        [(4, 999), (16, 189), (30, 67), (30, 19), (20, 5), (200, 0)];

    /// <summary>The file's statements between its BEGIN and its COMMIT.</summary>
    private static string TransactionOf(string fileName)
    {
        var sql = File.ReadAllText(
            Path.Combine(PostgresFixture.MigrationsDirectory, "..", "..", "..", "perf", "data", fileName));
        var begin = sql.IndexOf("\nBEGIN", StringComparison.Ordinal);
        var start = sql.IndexOf(';', begin) + 1;
        return sql[start..sql.IndexOf("\nCOMMIT;", start, StringComparison.Ordinal)]
            .Replace(":document_count", $"{DocumentCount}", StringComparison.Ordinal);
    }

    private static Guid DocumentIdOf(int documentNumber) => Guid.Parse($"00000000-0000-7000-9000-{documentNumber:x12}");

    [Fact]
    public async Task The_stocked_shops_and_their_owners_are_what_the_load_scripts_ask_for()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(TransactionOf("stocked-shops.sql"), commandTimeout: LoadTimeoutSeconds);
        await connection.ExecuteAsync(TransactionOf("provider-owners.sql"), commandTimeout: LoadTimeoutSeconds);

        await ShopsStandWhereTheScriptsLookAsync(connection);
        await OffersAreTheCatalogsAsync(connection);
        await ModelsSearchedForAreOnSaleAsync(connection);
        await OwnersHaveOnePublicOfferEachAsync(connection);
        await transaction.RollbackAsync();
    }

    private static async Task ShopsStandWhereTheScriptsLookAsync(NpgsqlConnection connection)
    {
        var offerCounts = (await connection.QueryAsync<(Guid BranchId, int OfferCount)>("""
            SELECT shop.id AS branch_id, count(offer.id)::int AS offer_count
            FROM search.search_documents shop
            LEFT JOIN search.search_documents offer ON offer.branch_id = shop.id AND offer.doc_kind = 'OFFER'
            WHERE shop.doc_kind = 'BRANCH' AND shop.id BETWEEN @first AND @last
            GROUP BY shop.id ORDER BY shop.id
            """, new { first = DocumentIdOf(1), last = DocumentIdOf(DocumentCount) })).ToList();

        var expected = new List<(Guid, int)>();
        var documentNumber = 1;
        foreach (var (shopCount, offerCount) in ShopSizes)
            for (var shop = 0; shop < shopCount; shop++, documentNumber += offerCount + 1)
                expected.Add((DocumentIdOf(documentNumber), offerCount));
        Assert.Equal(expected, offerCounts);
        Assert.Equal(DocumentCount + 1, documentNumber);
    }

    /// <summary>
    /// Each offer's document agrees with the catalog row behind it, whose key is the catalog's own; the document has it
    /// only with a brand and a model, as OfferDocumentSource writes it (ST-060 design §13.2, A-2).
    /// </summary>
    private static async Task OffersAreTheCatalogsAsync(NpgsqlConnection connection)
    {
        var items = (await connection.QueryAsync<SeededItem>("""
            SELECT item.category_id AS categoryId, item.kind, item.canonical_name AS name, item.brand, item.model,
              item.identity_key AS identityKey, document.identity_key AS documentKey
            FROM search.search_documents document
            JOIN catalog.offers offer ON offer.id = document.id AND offer.branch_id = document.branch_id
            JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
            WHERE document.doc_kind = 'OFFER' AND document.id BETWEEN @first AND @last
            """, new { first = DocumentIdOf(1), last = DocumentIdOf(DocumentCount) })).ToList();

        Assert.Equal(DocumentCount - ShopSizes.Sum(size => size.ShopCount), items.Count);
        Assert.All(items, item => Assert.Equal(
            ItemIdentity.KeyOf(new ItemIdentityParts(item.CategoryId, item.Kind, item.Name, item.Brand, item.Model,
                new Dictionary<string, string>())),
            item.IdentityKey));
        Assert.All(items, item => Assert.Equal(
            item.Brand is not null && item.Model is not null ? item.IdentityKey : null, item.DocumentKey));
        Assert.Contains(items, item => item.DocumentKey is null);
    }

    /// <summary>What search-models.js asks for: the popular fan in several shops, the rare model in few.</summary>
    private static async Task ModelsSearchedForAreOnSaleAsync(NpgsqlConnection connection)
    {
        var shopCounts = (await connection.QueryAsync<(string Prefix, int ShopCount)>("""
            SELECT split_part(identity_key, '|', 1) || '|' || split_part(identity_key, '|', 2) AS prefix,
              count(DISTINCT branch_id)::int AS shop_count
            FROM catalog.offers offer
            JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
            WHERE offer.id BETWEEN @first AND @last
              AND (identity_key LIKE 'havells|hs1200|%' OR identity_key LIKE 'crompton|mx704|%')
            GROUP BY 1
            """, new { first = DocumentIdOf(1), last = DocumentIdOf(DocumentCount) }))
            .ToDictionary(model => model.Prefix, model => model.ShopCount);

        Assert.InRange(shopCounts["crompton|mx704"], 1, 4);
        Assert.InRange(shopCounts["havells|hs1200"], 10, 40);
    }

    private static async Task OwnersHaveOnePublicOfferEachAsync(NpgsqlConnection connection)
    {
        var offerIds = (await connection.QueryAsync<Guid>("""
            SELECT offer.offer_id
            FROM generate_series(0, @lastOwner) AS owner_number
            JOIN identity.users person ON person.phone_e164 = '+9199999000' || lpad(owner_number::text, 2, '0')
            JOIN identity.role_assignments role ON role.user_id = person.id AND role.role = 'OWNER'
              AND role.id BETWEEN '00000000-0000-7000-9002-000000000000' AND '00000000-0000-7000-9002-ffffffffffff'
            JOIN catalog.v_public_offers offer ON offer.business_id = role.business_id
            ORDER BY owner_number
            """, new { lastOwner = OwnerCount - 1 })).ToList();

        Assert.Equal(
            Enumerable.Range(0, OwnerCount).Select(owner => Guid.Parse($"00000000-0000-7000-9002-{owner:x12}")),
            offerIds);
    }

    private sealed record SeededItem(Guid CategoryId, string Kind, string Name, string? Brand, string? Model,
        string IdentityKey, string? DocumentKey);
}
