using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-032 (design §5; ST-060 S-9): the new owner of a reclaimed business reads the last owner's confirmations as old,
/// as customers do. The rule is stated twice, in <c>OfferDtos</c> and in the list's SQL filter: both agree at the very
/// moment the business changed hands, and a microsecond after it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferReclaimFreshnessTests(PostgresFixture database) : OfferApiTestBase(database)
{
    private static readonly string[] Filters = ["STALE_PRICE", "STALE_STOCK", "STALE_DETAILS", "STALE_AVAILABILITY"];

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task What_the_last_owner_confirmed_is_old_to_the_new_one(int microsecondsAfter, bool isOld)
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var fan = (await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId)))
            .GetProperty("id").GetGuid();
        var rental = await RentalAsync(host, branch);
        await ExecuteAsync("""
            WITH handover AS (SELECT date_trunc('milliseconds', @now::timestamptz) - interval '1 hour' AS at),
            handed_on AS (
              UPDATE provider.businesses SET management_changed_at = (SELECT at FROM handover)
              WHERE id = @BusinessId)
            UPDATE catalog.offers
            SET price_confirmed_at = said.at, stock_confirmed_at = said.at, service_details_confirmed_at = said.at,
                rental_status = CASE WHEN id = @rental THEN 'AVAILABLE' END,
                rental_confirmed_at = CASE WHEN id = @rental THEN said.at END
            FROM (SELECT at + make_interval(secs => @microsecondsAfter / 1000000.0) AS at FROM handover) AS said
            WHERE id IN (@fan, @rental)
            """, new { now = host.Auth.Clock.UtcNow, branch.BusinessId, microsecondsAfter, fan, rental });

        var fanNow = await OfferAsync(host, branch.Owner.Token, fan);
        var rentalNow = await OfferAsync(host, branch.Owner.Token, rental);
        var listed = new List<string>();
        foreach (var filter in Filters)
            listed.AddRange((await ListedAsync(host, branch, filter)).Select(id => $"{filter} {NameOf(id)}"));

        var freshness = isOld ? "STALE" : "FRESH";
        Assert.Equal((freshness, freshness, freshness, isOld ? "NOT_CONFIRMED" : "AVAILABLE"),
            (FreshnessOf(fanNow, "price"), FreshnessOf(fanNow, "stock"), FreshnessOf(rentalNow, "serviceDetails"),
                rentalNow.GetProperty("availability").GetProperty("state").GetString()));
        // Still said when, so the new owner sees how old it is.
        Assert.Equal(JsonValueKind.String, fanNow.GetProperty("price").GetProperty("confirmedAt").ValueKind);
        Assert.Equal(isOld
            ? ["STALE_PRICE rental", "STALE_PRICE fan", "STALE_STOCK fan", "STALE_DETAILS rental",
                "STALE_AVAILABILITY rental"]
            : [], listed);

        string NameOf(Guid id) => id == fan ? "fan" : "rental";
    }

    private async Task<Guid> RentalAsync(ProviderApiTestHost host, OfferBranch branch)
    {
        var body = await DanceClassAsync(branch.BranchId, "Honda Activa");
        ((Dictionary<string, object?>)body["newItem"]!)["categoryId"] = await CategoryAsync("self-drive-rentals");
        body["priceUnit"] = "day";
        body["priceUnitKn"] = "ದಿನ";
        return (await CreatedOfferAsync(host, branch.Owner.Token, body)).GetProperty("id").GetGuid();
    }

    private static string? FreshnessOf(JsonElement offer, string part) =>
        offer.GetProperty(part).GetProperty("freshness").GetString();

    private static async Task<IEnumerable<Guid>> ListedAsync(ProviderApiTestHost host, OfferBranch branch,
        string filter)
    {
        var response = await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/branches/{branch.BranchId}/offers?freshness={filter}", branch.Owner.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("items").EnumerateArray()
            .Select(offer => offer.GetProperty("id").GetGuid()).ToList();
    }
}
