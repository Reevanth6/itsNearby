using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice e0 (DEC-062): API-50.3's <c>categoryId</c>, <c>stockStatus</c> and <c>freshness=STALE_DETAILS</c>
/// filters in SQL. Each lists exactly the offers whose answer shows what the filter names.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferListFilterTests(PostgresFixture database) : OfferApiTestBase(database)
{
    private static readonly TimeSpan OneMicrosecond = TimeSpan.FromTicks(10);

    [Fact]
    public async Task The_category_filter_lists_one_category_and_combines_with_the_others()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var fan = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var dance = await CreatedOfferAsync(host, branch.Owner.Token, await DanceClassAsync(branch.BranchId));
        var fans = await CategoryAsync("fans");

        var byCategory = Ids(await ListAsync(host, branch, $"categoryId={fans}"));
        var byDance = Ids(await ListAsync(host, branch, $"categoryId={await CategoryAsync("dance-classes")}"));
        var withStatus = Ids(await ListAsync(host, branch, $"categoryId={fans}&status=PUBLISHED"));
        var other = Ids(await ListAsync(host, branch, $"categoryId={Guid.NewGuid()}"));

        Assert.Equal([Id(fan)], byCategory);
        Assert.Equal([Id(dance)], byDance);
        Assert.Empty(withStatus); // both are drafts
        Assert.Empty(other);
    }

    [Fact]
    public async Task The_stock_filter_lists_what_the_answer_shows_and_an_unset_stock_as_unknown()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var saidUnknown = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var unset = await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: "Usha fan", brand: "Usha", model: "Striker"));
        var untracked = await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        var inStock = await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: "Bajaj fan", brand: "Bajaj", model: "Maxima"));
        var dance = await CreatedOfferAsync(host, branch.Owner.Token, await DanceClassAsync(branch.BranchId));
        var storedUntracked = await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: "Orient fan", brand: "Orient", model: "Apex"));
        // Pharmacy tracks no stock (0015 Q3): an offer there with no stock has none in its answer, and one that keeps
        // a stored status shows it (OfferDtos), so IN_STOCK lists it too. A service never has stock in an answer,
        // whatever its row holds.
        await ExecuteAsync("""
            UPDATE catalog.offers SET stock_status = 'UNKNOWN' WHERE id IN (@saidUnknown, @dance);
            UPDATE catalog.offers SET stock_status = NULL WHERE id IN (@unset, @untracked);
            UPDATE catalog.catalog_items SET category_id = (SELECT id FROM taxonomy.categories WHERE slug = 'pharmacy')
            WHERE id IN (SELECT catalog_item_id FROM catalog.offers WHERE id IN (@untracked, @storedUntracked));
            """, new
        {
            saidUnknown = Id(saidUnknown), dance = Id(dance), unset = Id(unset), untracked = Id(untracked),
            storedUntracked = Id(storedUntracked)
        });

        var unknown = await ListAsync(host, branch, "stockStatus=UNKNOWN");
        var listedInStock = Ids(await ListAsync(host, branch, "stockStatus=IN_STOCK"));
        var outOfStock = Ids(await ListAsync(host, branch, "stockStatus=OUT_OF_STOCK"));

        Assert.Equal([Id(unset), Id(saidUnknown)], Ids(unknown));
        Assert.Equal([JsonValueKind.Null, JsonValueKind.String], unknown.GetProperty("items").EnumerateArray()
            .Select(offer => offer.GetProperty("stock").GetProperty("status").ValueKind));
        Assert.Equal([Id(storedUntracked), Id(inStock)], listedInStock);
        Assert.Empty(outOfStock);
        Assert.Equal(JsonValueKind.Null, (await OfferAsync(host, branch.Owner.Token, Id(untracked)))
            .GetProperty("stock").ValueKind);
        Assert.Equal("IN_STOCK", (await OfferAsync(host, branch.Owner.Token, Id(storedUntracked)))
            .GetProperty("stock").GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_details_filter_lists_services_whose_details_are_not_fresh_at_the_window_s_end()
    {
        // The service-details window is the default 90 days (0004); the class's stock window (72 h) and its price
        // window (90 days, 0015) don't apply. A product is never listed.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var atTheEnd = await CreatedOfferAsync(host, branch.Owner.Token, await DanceClassAsync(branch.BranchId));
        var justPast = await CreatedOfferAsync(host, branch.Owner.Token,
            await DanceClassAsync(branch.BranchId, name: "Kathak"));
        var aMonthOld = await CreatedOfferAsync(host, branch.Owner.Token,
            await DanceClassAsync(branch.BranchId, name: "Kuchipudi"));
        var never = await CreatedOfferAsync(host, branch.Owner.Token,
            await DanceClassAsync(branch.BranchId, name: "Odissi"));
        var fan = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var now = WholeMicroseconds(host);
        await ConfirmDetailsAtAsync(atTheEnd, now - TimeSpan.FromDays(90));
        await ConfirmDetailsAtAsync(justPast, now - TimeSpan.FromDays(90) - OneMicrosecond);
        await ConfirmDetailsAtAsync(aMonthOld, now - TimeSpan.FromDays(30));
        await ConfirmDetailsAtAsync(never, null);
        await ConfirmDetailsAtAsync(fan, now - TimeSpan.FromDays(400));

        var listed = Ids(await ListAsync(host, branch, "freshness=STALE_DETAILS"));

        Assert.Equal([Id(never), Id(justPast)], listed);
        Assert.Equal(("FRESH", "AGING", "UNKNOWN"), (await DetailsFreshnessAsync(host, branch, atTheEnd),
            await DetailsFreshnessAsync(host, branch, justPast), await DetailsFreshnessAsync(host, branch, never)));
    }

    [Fact]
    public async Task An_unmanaged_business_s_services_all_have_stale_details()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var dance = await CreatedOfferAsync(host, branch.Owner.Token, await DanceClassAsync(branch.BranchId));
        await ConfirmDetailsAtAsync(dance, host.Auth.Clock.UtcNow);
        var whileManaged = Ids(await ListAsync(host, branch, "freshness=STALE_DETAILS"));
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @businessId",
            new { businessId = branch.BusinessId });

        var listed = Ids(await ListAsync(host, branch, "freshness=STALE_DETAILS"));

        Assert.Empty(whileManaged);
        Assert.Equal([Id(dance)], listed);
    }

    [Fact]
    public async Task The_filters_narrow_only_the_caller_s_branch_and_a_stranger_gets_404_before_any_check()
    {
        // Security review ST-053 S-85: another business's offer of the same category and stock is never listed, and
        // the branch check runs before the filters are read, valid or not.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var other = await ManagedBranchAsync(host);
        var mine = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var theirs = await CreatedOfferAsync(host, other.Owner.Token, await FanAsync(other.BranchId));
        var filters = $"categoryId={await CategoryAsync("fans")}&stockStatus=IN_STOCK";

        var listed = Ids(await ListAsync(host, branch, filters));
        var valid = await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/branches/{branch.BranchId}/offers?{filters}", other.Owner.Token);
        var invalid = await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/branches/{branch.BranchId}/offers?categoryId=fans&stockStatus=x", other.Owner.Token);

        Assert.Equal([Id(mine)], listed);
        Assert.NotEqual(Id(mine), Id(theirs));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (valid.StatusCode, invalid.StatusCode));
    }

    [Fact]
    public async Task A_filter_value_the_list_does_not_know_is_a_field_error_never_an_empty_list()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);

        var response = await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/branches/{branch.BranchId}/offers?categoryId=fans&stockStatus=in_stock"
            + "&freshness=STALE_SERVICE", branch.Owner.Token);

        Assert.Equal(new Dictionary<string, string>
        {
            ["freshness"] = "invalid", ["categoryId"] = "invalid", ["stockStatus"] = "invalid"
        }, await FieldErrorsAsync(response));
    }

    private static DateTimeOffset WholeMicroseconds(ProviderApiTestHost host)
    {
        var remainder = host.Auth.Clock.UtcNow.Ticks % OneMicrosecond.Ticks;
        if (remainder != 0) host.Auth.Clock.Advance(TimeSpan.FromTicks(OneMicrosecond.Ticks - remainder));
        return host.Auth.Clock.UtcNow;
    }

    private Task ConfirmDetailsAtAsync(JsonElement offer, DateTimeOffset? confirmedAt) => ExecuteAsync(
        "UPDATE catalog.offers SET service_details_confirmed_at = @confirmedAt WHERE id = @id",
        new { confirmedAt, id = Id(offer) });

    private static async Task<string> DetailsFreshnessAsync(ProviderApiTestHost host, OfferBranch branch,
        JsonElement offer) =>
        (await OfferAsync(host, branch.Owner.Token, Id(offer))).GetProperty("serviceDetails")
        .GetProperty("freshness").GetString()!;

    private static Guid Id(JsonElement offer) => offer.GetProperty("id").GetGuid();

    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(Id).ToList();

    private static async Task<JsonElement> ListAsync(ProviderApiTestHost host, OfferBranch branch, string query)
    {
        var response = await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/branches/{branch.BranchId}/offers?{query}", branch.Owner.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }
}
