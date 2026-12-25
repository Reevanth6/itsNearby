using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-111 (RENT-03, RENT-04, DEC-086; design Docs/design/ST-111-rental-availability.md): an owner says whether a rental
/// can be had (API-50.6 AVAILABILITY), and guests read it for as long as it is current.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RentalAvailabilityApiTests(PostgresFixture database) : PublicOfferTestBase(database)
{
    private static readonly string[] Availability = ["AVAILABILITY"];

    private async Task<Guid> RentalAsync(ProviderApiTestHost host, OfferBranch branch, string name = "Honda Activa")
    {
        var body = await DanceClassAsync(branch.BranchId, name);
        ((Dictionary<string, object?>)body["newItem"]!)["categoryId"] = await CategoryAsync("self-drive-rentals");
        body["priceUnit"] = "day";
        body["priceUnitKn"] = "ದಿನ";
        body["publish"] = true;
        return (await CreatedOfferAsync(host, branch.Owner.Token, body)).GetProperty("id").GetGuid();
    }

    private static DateOnly TodayOf(ProviderApiTestHost host) =>
        DateOnly.FromDateTime(host.Auth.Clock.UtcNow.ToOffset(new TimeSpan(5, 30, 0)).DateTime);

    private static async Task<JsonElement> SayAsync(ProviderApiTestHost host, OfferBranch branch, Guid offerId,
        string availability, DateOnly? availableFrom = null)
    {
        var response = await ConfirmAsync(host, branch.Owner.Token, offerId, availableFrom is null
            ? new { fields = Availability, availability }
            : new { fields = Availability, availability, availableFrom });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("availability");
    }

    private static async Task<JsonElement> SeenAsync(ProviderApiTestHost host, Guid offerId) =>
        (await GuestJsonAsync(host, $"/v1/offers/{offerId}")).GetProperty("availability");

    private static string? StateOf(JsonElement availability) => availability.GetProperty("state").GetString();

    [Fact]
    public async Task A_new_rental_says_nothing_until_its_owner_does_and_available_lasts_five_days()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var offerId = await RentalAsync(host, branch);

        var before = await SeenAsync(host, offerId);
        var said = await SayAsync(host, branch, offerId, "AVAILABLE");
        var seen = await SeenAsync(host, offerId);
        await ExecuteAsync("""
            UPDATE catalog.offers SET rental_confirmed_at = rental_confirmed_at - interval '5 days 1 second'
            WHERE id = @offerId
            """, new { offerId });
        var old = await SeenAsync(host, offerId);

        Assert.Equal("NOT_CONFIRMED", StateOf(before));
        Assert.False(before.TryGetProperty("confirmedAt", out _));
        Assert.Equal(("AVAILABLE", "AVAILABLE"), (StateOf(said), StateOf(seen)));
        Assert.Equal(TimeSpan.FromDays(5), said.GetProperty("currentUntil").GetDateTimeOffset()
                                           - said.GetProperty("confirmedAt").GetDateTimeOffset());
        Assert.Equal("NOT_CONFIRMED", StateOf(old));
        Assert.True(old.TryGetProperty("confirmedAt", out _));
    }

    [Fact]
    public async Task Each_new_word_replaces_the_last_and_its_date()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var offerId = await RentalAsync(host, branch);
        var from = TodayOf(host).AddDays(3);

        await SayAsync(host, branch, offerId, "FROM_DATE", from);
        var later = await SeenAsync(host, offerId);
        await SayAsync(host, branch, offerId, "UNAVAILABLE");
        var never = await SeenAsync(host, offerId);

        Assert.Equal(("FROM_DATE", from.ToString("yyyy-MM-dd")),
            (StateOf(later), later.GetProperty("availableFrom").GetString()));
        Assert.Equal("UNAVAILABLE", StateOf(never));
        Assert.False(never.TryGetProperty("availableFrom", out _));
        // Search hears of each, as of every confirmation of a published offer.
        Assert.Equal(["availability", "availability"],
            (await OfferEventsAsync(offerId)).Select(sent => sent.Fields).Where(fields => fields != "status"));
    }

    [Fact]
    public async Task The_list_filter_names_exactly_the_rentals_that_read_as_not_confirmed_or_due_back()
    {
        // The rule is stated twice (RentalAvailability, OfferRows.ListAsync): both agree to a microsecond, the
        // least that Postgres keeps, on either side of the window's end.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var never = await RentalAsync(host, branch, "Never said");
        var lastMoment = await RentalAsync(host, branch, "At the window's end");
        var old = await RentalAsync(host, branch, "Just past it");
        var due = await RentalAsync(host, branch, "Due back today");
        var later = await RentalAsync(host, branch, "Back tomorrow");
        var unavailable = await RentalAsync(host, branch, "Not available");
        await PublishedFanAsync(host, branch, "Usha fan"); // no rental: never listed
        var now = host.Auth.Clock.UtcNow;
        await ExecuteAsync("""
            UPDATE catalog.offers SET rental_status = 'AVAILABLE', rental_confirmed_at = @now::timestamptz
              - CASE WHEN id = @old THEN interval '5 days 0.000001 seconds' ELSE interval '4 days 23:59:59.999999' END
            WHERE id IN (@lastMoment, @old);
            UPDATE catalog.offers SET rental_status = 'FROM_DATE', rental_confirmed_at = @now,
              rental_available_from = @today::date + CASE WHEN id = @later THEN 1 ELSE 0 END
            WHERE id IN (@due, @later);
            UPDATE catalog.offers SET rental_status = 'UNAVAILABLE', rental_confirmed_at = @now::timestamptz
              - interval '400 days' WHERE id = @unavailable;
            """, new { now, today = TodayOf(host).ToString("yyyy-MM-dd"), lastMoment, old, due, later, unavailable });

        async Task<List<JsonElement>> ListedAsync(string query) => (await ProviderApiTestHost.JsonAsync(
                await host.SendAsync(HttpMethod.Get, $"/v1/provider/branches/{branch.BranchId}/offers{query}",
                    branch.Owner.Token)))
            .GetProperty("items").EnumerateArray().ToList();
        static Guid IdOf(JsonElement offer) => offer.GetProperty("id").GetGuid();
        var listed = (await ListedAsync("?freshness=STALE_AVAILABILITY")).Select(IdOf).ToList();
        var byState = (await ListedAsync(""))
            .Where(offer => offer.GetProperty("availability") is { ValueKind: JsonValueKind.Object } said
                            && StateOf(said) is "NOT_CONFIRMED" or "DUE_BACK").Select(IdOf);

        Assert.Equal([due, old, never], listed); // newest first
        Assert.Equal(byState, listed);
    }

    [Fact]
    public async Task Only_a_rental_has_an_availability()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await PublishedFanAsync(host, branch, "Usha fan");

        var refused = await FieldErrorsAsync(await ConfirmAsync(host, branch.Owner.Token, fan,
            new { fields = Availability, availability = "AVAILABLE" }));

        Assert.Equal(new Dictionary<string, string> { ["fields"] = "not_a_rental" }, refused);
        Assert.False((await GuestJsonAsync(host, $"/v1/offers/{fan}")).TryGetProperty("availability", out _));
        Assert.Equal(JsonValueKind.Null, (await OfferAsync(host, branch.Owner.Token, fan))
            .GetProperty("availability").ValueKind);
    }

    [Fact]
    public async Task What_was_said_before_the_current_management_or_by_none_isnt_shown()
    {
        // S-9: a reclaimed business's new owner hasn't said it; an unmanaged one has nobody to say it.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var offerId = await RentalAsync(host, branch);
        await SayAsync(host, branch, offerId, "AVAILABLE");

        await ExecuteAsync("""
            UPDATE provider.businesses SET management_changed_at = now() + interval '1 day' WHERE id = @BusinessId
            """, new { branch.BusinessId });
        var reclaimed = await SeenAsync(host, offerId);
        await ExecuteAsync("""
            UPDATE provider.businesses SET management_changed_at = NULL, management_status = 'UNMANAGED'
            WHERE id = @BusinessId
            """, new { branch.BusinessId });
        var unmanaged = await SeenAsync(host, offerId);
        var owners = (await OfferAsync(host, branch.Owner.Token, offerId)).GetProperty("availability");

        Assert.Equal(("NOT_CONFIRMED", "NOT_CONFIRMED", "NOT_CONFIRMED"),
            (StateOf(reclaimed), StateOf(unmanaged), StateOf(owners)));
        Assert.False(reclaimed.TryGetProperty("confirmedAt", out _));
    }

    [Fact]
    public async Task A_stranger_cant_say_it_and_an_old_page_cant_overwrite_it()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var offerId = await RentalAsync(host, branch);
        var stranger = await host.SignInAsUserAsync();
        var body = new { fields = Availability, availability = "UNAVAILABLE" };

        await AssertProblemAsync(await ConfirmAsync(host, stranger.Token, offerId, body), HttpStatusCode.NotFound,
            "not_found");
        await AssertProblemAsync(await ConfirmAsync(host, branch.Owner.Token, offerId, body, ifMatch: "\"99\""),
            HttpStatusCode.PreconditionFailed, "version_conflict");

        Assert.Equal("NOT_CONFIRMED", StateOf(await SeenAsync(host, offerId)));
    }

    [Fact]
    public async Task The_database_refuses_half_an_availability()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var offerId = await RentalAsync(host, branch);

        foreach (var (set, constraint) in new[]
                 {
                     ("rental_status = 'AVAILABLE'", "ck_offers_rental_confirmed"),
                     ("rental_status = 'FROM_DATE', rental_confirmed_at = now()", "ck_offers_rental_date"),
                     ("rental_available_from = '2027-01-01'", "ck_offers_rental_date")
                 })
        {
            var refusal = await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
                ExecuteAsync($"UPDATE catalog.offers SET {set} WHERE id = @offerId", new { offerId }));
            Assert.Equal(constraint, refusal.ConstraintName);
        }
    }
}
