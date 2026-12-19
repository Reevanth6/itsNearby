using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>What the copy tests share (ST-060 slice 5, API-50.11): ids, answers and counts.</summary>
public abstract class OfferCopyTestBase(PostgresFixture database) : OfferApiTestBase(database)
{
    private protected static Guid IdOf(JsonElement offer) => offer.GetProperty("id").GetGuid();

    private protected static Guid ItemOf(JsonElement offer) => offer.GetProperty("catalogItemId").GetGuid();

    private protected static async Task<JsonElement> SingleCopyAsync(HttpResponseMessage response) =>
        Assert.Single((await CreatedAsync(response)).GetProperty("items").EnumerateArray());

    private protected static Task AssertNotFoundAsync(HttpResponseMessage response) =>
        AssertProblemAsync(response, HttpStatusCode.NotFound, "not_found");

    private protected static async Task<Dictionary<string, string>> ProblemErrorsAsync(HttpResponseMessage response,
        HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        return problem.GetProperty("errors").EnumerateArray().ToDictionary(
            error => error.GetProperty("field").GetString()!, error => error.GetProperty("code").GetString()!);
    }

    private protected Task<int> OfferCountAsync(Guid branchId) =>
        ScalarAsync<int>("SELECT count(*)::int FROM catalog.offers WHERE branch_id = @branchId", new { branchId });

    private protected Task<int> ItemCountAsync(Guid businessId) => ScalarAsync<int>(
        "SELECT count(*)::int FROM catalog.catalog_items WHERE owner_business_id = @businessId", new { businessId });

    /// <summary>The copies have no history row and no event, and were written by the caller (S-6, Q15).</summary>
    private protected async Task AssertNothingRecordedAsync(Guid[] copies, Guid caller)
    {
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT ((SELECT count(*) FROM catalog.offer_price_history WHERE offer_id = ANY(@copies))
                 + (SELECT count(*) FROM catalog.offer_stock_confirmations WHERE offer_id = ANY(@copies))
                 + (SELECT count(*) FROM catalog.offer_service_confirmations WHERE offer_id = ANY(@copies))
                 + (SELECT count(*) FROM platform.outbox_events WHERE aggregate_id = ANY(@copies))
                 + (SELECT count(*) FROM admin.audit_events WHERE target_id = ANY(@copies)))::int
            """, new { copies }));
        Assert.Equal(copies.Length, await ScalarAsync<int>("""
            SELECT count(*)::int FROM catalog.offers
            WHERE id = ANY(@copies) AND created_by = @caller AND updated_by = @caller
            """, new { copies, caller }));
    }
}
