using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 2: the <c>freshness</c> list filter in SQL (security code review C-7; design §9.2). Its "not FRESH"
/// must say what <c>OfferFreshness</c> says in the answer, at the window's exact end, with each category's own window
/// and the business's state.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferListTests(PostgresFixture database) : OfferApiTestBase(database)
{
    private static readonly TimeSpan OneMicrosecond = TimeSpan.FromTicks(10);

    [Fact]
    public async Task The_filter_and_the_answer_agree_at_the_window_s_end_with_each_category_s_window()
    {
        // Fans read the default 7-day price window (0081); dance classes one of their own, as any category may have.
        await using var ownWindow = await OwnWindow.OfAsync(Database,
            (await CategoryAsync("dance-classes")).ToString(), "PRICE", TimeSpan.FromDays(60));
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var atTheEnd = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var justPast = await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: "Usha fan", brand: "Usha", model: "Striker"));
        var classOfAMonth = await CreatedOfferAsync(host, branch.Owner.Token, await DanceClassAsync(branch.BranchId));
        var now = WholeMicroseconds(host);
        await ConfirmPriceAtAsync(atTheEnd, now - TimeSpan.FromDays(7));
        await ConfirmPriceAtAsync(justPast, now - TimeSpan.FromDays(7) - OneMicrosecond);
        await ConfirmPriceAtAsync(classOfAMonth, now - TimeSpan.FromDays(31));

        var listed = Ids(await ListAsync(host, branch.Owner.Token, branch.BranchId, "STALE_PRICE"));

        Assert.Equal([Id(justPast)], listed);
        Assert.Equal(("FRESH", "AGING", "FRESH"), (await PriceFreshnessAsync(host, branch, atTheEnd),
            await PriceFreshnessAsync(host, branch, justPast), await PriceFreshnessAsync(host, branch, classOfAMonth)));
    }

    [Fact]
    public async Task An_unmanaged_business_s_offers_are_all_stale_but_a_service_has_no_stock_to_list()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var fan = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var dance = await CreatedOfferAsync(host, branch.Owner.Token, await DanceClassAsync(branch.BranchId));
        var beforeUnmanaged = Ids(await ListAsync(host, branch.Owner.Token, branch.BranchId, "STALE_PRICE"));
        // A service never has stock in an answer, whatever its row holds (OfferDtos): the filter reads the kind too.
        await ExecuteAsync("""
            UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @businessId;
            UPDATE catalog.offers SET stock_status = 'IN_STOCK' WHERE id = @danceId;
            """, new { businessId = branch.BusinessId, danceId = Id(dance) });

        var stalePrices = Ids(await ListAsync(host, branch.Owner.Token, branch.BranchId, "STALE_PRICE"));
        var staleStock = Ids(await ListAsync(host, branch.Owner.Token, branch.BranchId, "STALE_STOCK"));

        Assert.Empty(beforeUnmanaged);
        Assert.Equal([Id(dance), Id(fan)], stalePrices);
        Assert.Equal([Id(fan)], staleStock);
    }

    [Fact]
    public async Task A_filtered_list_pages_by_its_cursor()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var first = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var second = await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: "Usha fan", brand: "Usha", model: "Striker"));
        var fresh = await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        var now = host.Auth.Clock.UtcNow;
        await ConfirmPriceAtAsync(first, now - TimeSpan.FromDays(40));
        await ConfirmPriceAtAsync(second, now - TimeSpan.FromDays(40));

        var page = await ListAsync(host, branch.Owner.Token, branch.BranchId, "STALE_PRICE", "&limit=1");
        var next = await ListAsync(host, branch.Owner.Token, branch.BranchId, "STALE_PRICE",
            $"&limit=1&cursor={page.GetProperty("nextCursor").GetString()}");

        Assert.Equal([Id(second)], Ids(page));
        Assert.Equal([Id(first)], Ids(next));
        Assert.Equal(JsonValueKind.Null, next.GetProperty("nextCursor").ValueKind);
        Assert.DoesNotContain(Id(fresh), Ids(page).Concat(Ids(next)));
    }

    /// <summary>The test clock on a whole microsecond, as Postgres stores a time, so a boundary stays exact.</summary>
    private static DateTimeOffset WholeMicroseconds(ProviderApiTestHost host)
    {
        var remainder = host.Auth.Clock.UtcNow.Ticks % OneMicrosecond.Ticks;
        if (remainder != 0) host.Auth.Clock.Advance(TimeSpan.FromTicks(OneMicrosecond.Ticks - remainder));
        return host.Auth.Clock.UtcNow;
    }

    private Task ConfirmPriceAtAsync(JsonElement offer, DateTimeOffset confirmedAt) => ExecuteAsync(
        "UPDATE catalog.offers SET price_confirmed_at = @confirmedAt WHERE id = @id",
        new { confirmedAt, id = Id(offer) });

    private static async Task<string> PriceFreshnessAsync(ProviderApiTestHost host, OfferBranch branch,
        JsonElement offer) =>
        (await OfferAsync(host, branch.Owner.Token, Id(offer))).GetProperty("price").GetProperty("freshness")
        .GetString()!;

    private static Guid Id(JsonElement offer) => offer.GetProperty("id").GetGuid();

    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(Id).ToList();

    private static async Task<JsonElement> ListAsync(ProviderApiTestHost host, string token, Guid branchId,
        string freshness, string more = "")
    {
        var response = await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/branches/{branchId}/offers?freshness={freshness}{more}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }
}
