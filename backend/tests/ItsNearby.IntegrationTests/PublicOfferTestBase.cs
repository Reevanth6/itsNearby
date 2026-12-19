using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 4: what the guest offer reads' tests share (API-21.1's <c>offersPreview</c>, API-21.2, API-21.3;
/// design §12). Offers are published through the provider API, then their confirmations and their business's
/// management are set in SQL, so each test says exactly what a guest should see.
/// </summary>
public abstract class PublicOfferTestBase(PostgresFixture database) : OfferApiTestBase(database)
{
    /// <summary>A published fan of the branch, with a title and its Kannada name when given.</summary>
    private protected async Task<Guid> PublishedFanAsync(ProviderApiTestHost host, OfferBranch branch, string name,
        string? nameKn = null, Action<Dictionary<string, object?>>? change = null)
    {
        var body = await FanAsync(branch.BranchId, name: name, brand: "Havells", model: name);
        ((Dictionary<string, object?>)body["newItem"]!)["nameKn"] = nameKn;
        body["publish"] = true;
        change?.Invoke(body);
        return (await CreatedOfferAsync(host, branch.Owner.Token, body)).GetProperty("id").GetGuid();
    }

    /// <summary>A published dance class of the branch: a service with batches.</summary>
    private protected async Task<Guid> PublishedClassAsync(ProviderApiTestHost host, OfferBranch branch)
    {
        var body = await DanceClassAsync(branch.BranchId);
        body["batches"] = new[]
        {
            new { days = new[] { "SAT" }, startTime = "17:00", endTime = "18:00", level = "BEGINNER" }
        };
        body["publish"] = true;
        return (await CreatedOfferAsync(host, branch.Owner.Token, body)).GetProperty("id").GetGuid();
    }

    /// <summary>When the offer's price was last confirmed.</summary>
    protected Task PriceConfirmedAsync(Guid offerId, DateTimeOffset at) => ExecuteAsync(
        "UPDATE catalog.offers SET price_confirmed_at = @at, stock_confirmed_at = NULL WHERE id = @offerId",
        new { offerId, at });

    /// <summary>The business's management as a claim or a reclaim leaves it (S-9).</summary>
    protected Task ManagementAsync(Guid businessId, string status, DateTimeOffset changedAt) => ExecuteAsync("""
        UPDATE provider.businesses SET management_status = @status, management_changed_at = @changedAt
        WHERE id = @businessId
        """, new { businessId, status, changedAt });

    /// <summary>A guest's GET that must answer 200 with JSON.</summary>
    private protected static async Task<JsonElement> GuestJsonAsync(ProviderApiTestHost host, string path)
    {
        var response = await host.Auth.Client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    protected static List<Guid> IdsOf(JsonElement cards) =>
        cards.EnumerateArray().Select(card => card.GetProperty("id").GetGuid()).ToList();

    protected static List<string> TitlesOf(JsonElement cards) =>
        cards.EnumerateArray().Select(card => card.GetProperty("title").GetString()!).ToList();

    protected static List<string> NamesOf(JsonElement element) =>
        element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToList();
}
