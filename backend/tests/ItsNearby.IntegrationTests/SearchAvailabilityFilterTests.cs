using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040 slice 2: the <c>openNow</c> and <c>liveStatus=AVAILABLE</c> filters of <c>GET /v1/search</c> (01 §3.5,
/// API-20.1) read each document's branch row in <c>search.branch_availability</c>, inside the probe and the ranked
/// read, so the radius widens past shut branches and every page sees the same set. A branch with no row is never
/// open (fails closed).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchAvailabilityFilterTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task Open_now_keeps_the_branches_open_at_this_moment()
    {
        // 01 §4.6: open now from the hours; a branch whose periods ended, or with no row, is closed.
        var open = OfferAt(1);
        var closed = OfferAt(2);
        var noRow = OfferAt(3);
        var openBranch = BranchAt(4, "Ceiling fan repairs", Fans);
        await SeedAsync([open, closed, noRow], [openBranch]);
        await WriteAvailabilityAsync(open.BranchId, (Now.AddHours(-1), Now.AddHours(1)));
        await WriteAvailabilityAsync(closed.BranchId, (Now.AddDays(-1), Now.AddHours(-1)));
        await WriteAvailabilityAsync(openBranch.BranchId, (Now.AddMinutes(-5), Now.AddMinutes(5)));
        await using var api = Api();
        var client = api.CreateClient();

        var unfiltered = await SearchAsync(client, Near("ceiling fan"));
        var openNow = await SearchAsync(client, Near("ceiling fan", "&openNow=true"));

        Assert.Equal(4, IdsOf(unfiltered).Count);
        Assert.Equal(new[] { open.Id, openBranch.Id }.Order(), IdsOf(openNow).Order());
    }

    [Fact]
    public async Task Available_now_keeps_the_live_statuses_that_havent_expired()
    {
        // 01 §3.5 "Available now (recently confirmed)", PROV-06.1: an expired AVAILABLE is not current.
        var current = OfferAt(1);
        var expired = OfferAt(2);
        var none = OfferAt(3);
        await SeedAsync([current, expired, none]);
        await WriteAvailabilityAsync(current.BranchId, liveAvailableUntil: Now.AddHours(2));
        await WriteAvailabilityAsync(expired.BranchId, liveAvailableUntil: Now.AddMinutes(-1));
        await WriteAvailabilityAsync(none.BranchId);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", "&liveStatus=AVAILABLE"));

        Assert.Equal([current.Id], IdsOf(response));
    }

    [Fact]
    public async Task Both_filters_keep_only_branches_that_pass_each()
    {
        var both = OfferAt(1);
        var onlyOpen = OfferAt(2);
        var onlyAvailable = OfferAt(3);
        await SeedAsync([both, onlyOpen, onlyAvailable]);
        await WriteAvailabilityAsync(both.BranchId, (Now.AddHours(-1), Now.AddHours(1)), Now.AddHours(1));
        await WriteAvailabilityAsync(onlyOpen.BranchId, (Now.AddHours(-1), Now.AddHours(1)));
        await WriteAvailabilityAsync(onlyAvailable.BranchId, liveAvailableUntil: Now.AddHours(1));
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(),
            Near("ceiling fan", "&openNow=true&liveStatus=AVAILABLE"));

        Assert.Equal([both.Id], IdsOf(response));
    }

    [Fact]
    public async Task The_radius_widens_past_shut_branches_when_only_open_ones_are_asked_for()
    {
        // 01 §3.4 sufficient(results) counts what the filters let through (search-relevance review §9): 3 exact offers
        // within 5 km are enough unfiltered; with open now only the one at 15 km counts, so the ladder reaches 50.
        var shut = new[] { 1.0, 2, 3 }.Select(kilometres => OfferAt(kilometres)).ToList();
        var open = OfferAt(15);
        await SeedAsync([.. shut, open]);
        await WriteAvailabilityAsync(open.BranchId, (Now.AddHours(-1), Now.AddHours(1)));
        // Shut, not unknown: their rows hold hours that start later, so the open periods decide, not a missing row.
        foreach (var offer in shut) await WriteAvailabilityAsync(offer.BranchId, LaterToday);
        await using var api = Api();
        var client = api.CreateClient();

        var unfiltered = await SearchAsync(client, Near("ceiling fan"));
        var openNow = await SearchAsync(client, Near("ceiling fan", "&openNow=true"));

        Assert.Equal(5, unfiltered.GetProperty("location").GetProperty("radiusKm").GetInt32());
        Assert.Equal(50, openNow.GetProperty("location").GetProperty("radiusKm").GetInt32());
        Assert.Equal([open.Id], IdsOf(openNow));
    }

    [Fact]
    public async Task A_query_of_only_a_place_filters_by_open_now_too()
    {
        // The place probe reads documents through its own column list (PlaceSearchSql): it must carry the branch.
        var whitefield = await WhitefieldCentreAsync();
        var open = OfferAt(0) with { PublicPoint = East(1, whitefield) };
        var shut = OfferAt(0) with { PublicPoint = East(2, whitefield) };
        await SeedAsync([open, shut]);
        await WriteAvailabilityAsync(open.BranchId, (Now.AddHours(-1), Now.AddHours(1)));
        await WriteAvailabilityAsync(shut.BranchId, LaterToday);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("whitefield", "&openNow=true"));

        Assert.Equal([open.Id], IdsOf(response));
    }

    [Fact]
    public async Task The_next_page_of_a_filtered_search_continues_the_same_set_when_no_hours_changed_between()
    {
        // 07 SR-5: the filter is part of the cursor's search, so page 2 continues page 1's set. Each page filters at
        // its own request's moment (as inStockOnly does), so a branch that closes between the two pages leaves page
        // 2: the pages agree only while nothing has opened or closed in between (architect review).
        var offers = Enumerable.Range(1, 6).Select(index => OfferAt(index * 0.5)).ToList();
        await SeedAsync(offers);
        foreach (var (offer, index) in offers.Select((offer, index) => (offer, index)))
            await WriteAvailabilityAsync(offer.BranchId,
                index % 2 == 0 ? (Now.AddHours(-1), Now.AddHours(1)) : LaterToday);
        await using var api = Api();
        var client = api.CreateClient();

        var first = await SearchAsync(client, Near("ceiling fan", "&openNow=true&limit=2"));
        var cursor = Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!);
        var second = await SearchAsync(client, Near("ceiling fan", $"&openNow=true&limit=2&cursor={cursor}"));

        Assert.Equal(offers.Where((_, index) => index % 2 == 0).Select(offer => offer.Id),
            IdsOf(first).Concat(IdsOf(second)));
    }

    /// <summary>Hours that open after the request's moment: a shut branch with a row.</summary>
    private static (DateTimeOffset Start, DateTimeOffset End) LaterToday => (Now.AddHours(2), Now.AddHours(3));

    /// <summary>
    /// A branch's row: these open periods and live-status expiry, written as the refresh job writes them.
    /// </summary>
    private Task WriteAvailabilityAsync(Guid branchId, (DateTimeOffset Start, DateTimeOffset End)? period = null,
        DateTimeOffset? liveAvailableUntil = null) =>
        ExecuteAsync("""
            INSERT INTO search.branch_availability
              (branch_id, open_periods, periods_until, live_available_until, computed_at)
            VALUES (@branchId, @periods::tstzmultirange, @until, @liveAvailableUntil, @computedAt)
            """, new
        {
            branchId,
            periods = period is { } open
                ? BranchAvailabilityWriter.MultirangeText([new(open.Start, open.End)])
                : "{}",
            until = Now.AddDays(8),
            liveAvailableUntil,
            computedAt = Now.AddDays(-1)
        });
}
