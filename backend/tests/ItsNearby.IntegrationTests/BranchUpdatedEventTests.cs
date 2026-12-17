namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 4a: <c>BranchUpdated</c> (EVT-09; design §16.2) on each write of a published branch, in the write's
/// transaction (ARC-04), naming the public fields it changed and never the private address (LOC-05).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchUpdatedEventTests(PostgresFixture database) : BranchPublicationTestBase(database)
{
    [Fact]
    public async Task Each_write_to_a_published_branch_names_what_it_changed_at_its_new_version()
    {
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        var token = published.Owner.Token;

        var named = await PatchedAsync(host, token, published.Branch,
            new { name = "Ravi Plumbing Works", nameKn = "ರವಿ" });
        await SetAsync(host, token, named, Areas(Radius(3)));
        await PutOkAsync(host, token, await ReadAsync(host, token, published.BranchId), "contacts",
            PhoneContacts("+919876543211"));
        var last = await ReadAsync(host, token, published.BranchId);

        var events = (await EventsAsync(published.BranchId)).Skip(1).ToList();
        Assert.Equal([["name", "nameKn"], ["serviceAreas"], ["contacts"]],
            events.Select(sent => sent.ChangedFields));
        var version = published.Branch.GetProperty("version").GetInt32();
        Assert.Equal([version + 1, version + 2, version + 3], events.Select(sent => sent.SourceVersion));
        Assert.Equal(last.GetProperty("version").GetInt32(), events[^1].SourceVersion);
        Assert.All(events, sent => Assert.Equal(("PUBLISHED", published.BusinessId),
            (sent.Status, sent.BusinessId)));
    }

    [Fact]
    public async Task Saving_the_same_contacts_again_sends_nothing()
    {
        // Architect review of 2bbfacb: Search reindexes only for a change.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);

        await PutOkAsync(host, published.Owner.Token, published.Branch, "contacts", PhoneContacts());

        Assert.Single(await EventsAsync(published.BranchId));
    }

    [Fact]
    public async Task A_change_to_the_private_address_alone_sends_nothing()
    {
        // LOC-05: Search never hears of the private address, not even that it changed.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);

        var patched = await PatchedAsync(host, published.Owner.Token, published.Branch,
            new { privateAddress = Home(12.9400, 77.6300) });

        Assert.Equal(published.Branch.GetProperty("version").GetInt32() + 1, patched.GetProperty("version").GetInt32());
        Assert.Single(await EventsAsync(published.BranchId));
    }

    [Fact]
    public async Task Writes_to_a_draft_send_nothing()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var named = await PatchedAsync(host, ready.Owner.Token, ready.Branch, new { name = "Ravi Plumbing Works" });
        await SetAsync(host, ready.Owner.Token, named, Areas(Radius(3)));
        await PutOkAsync(host, ready.Owner.Token, await ReadAsync(host, ready.Owner.Token, ready.BranchId),
            "contacts", PhoneContacts("+919876543211"));

        Assert.Empty(await EventsAsync(ready.BranchId));
    }

    [Fact]
    public async Task A_hybrids_moved_shop_names_its_location_and_the_radius_that_followed_it()
    {
        // Design §15.2: a radius around the shop moves with it, so the coverage changed too.
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var published = await PublishedBranchAsync(host, businessId => Hybrid(businessId, Gps(AtTheShop)));

        await PatchedAsync(host, published.Owner.Token, published.Branch,
            new { publicLocation = Gps((12.9357, 77.6250)) });

        Assert.Equal(["location", "serviceAreas"], (await EventsAsync(published.BranchId))[^1].ChangedFields);
    }

    [Fact]
    public async Task A_move_waiting_for_staff_tells_search_nothing()
    {
        // Security review ST-051 S-1: the public point stays until staff check the new one (slice 5).
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var published = await PublishedBranchAsync(host, businessId => Hybrid(businessId, Gps(AtTheShop)));
        Geocoder.Answer = TwoKilometresNorth;

        var moved = await PatchedAsync(host, published.Owner.Token, published.Branch,
            new { publicLocation = Gps(TwoKilometresNorth, addressText: "1, 100 Feet Road") });

        Assert.Equal("MOVED_FAR", ReviewReasonOf(moved));
        Assert.Single(await EventsAsync(published.BranchId));
    }
}
