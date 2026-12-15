using System.Net;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-21.6 <c>POST /v1/events/contact-click</c> (ST-041, ADR-12, ENG-04): signed-in users only; a click on a public
/// branch is one row in <c>analytics.analytics_events</c> with no user id, IP or phone (ANA rules); the body is
/// checked strictly (security review ST-041 S-2) and limited per user.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ContactClickApiTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Path = "/v1/events/contact-click";
    private static readonly Guid AnonSession = Guid.Parse("0194c041-0000-7000-8000-0000000000a1");

    public async Task InitializeAsync()
    {
        await WriteAsync(database.DataSource);
        await DeleteClicksAsync();
    }

    public async Task DisposeAsync()
    {
        await DeleteClicksAsync();
        await DeleteAsync(database.DataSource);
    }

    [Fact]
    public async Task A_signed_in_users_call_click_is_stored_with_no_user_id()
    {
        await using var host = new AuthTestHost(database);
        var token = await ConsentedTokenAsync(host);

        var response = await ClickAsync(host, token, Body(Storefront, "CALL", "EXACT_OFFER", 3));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var row = Assert.Single(await ClicksAsync());
        Assert.Equal(("CALL_CLICK", AnonSession, Guid.Parse(Storefront), Guid.Parse(MainBusiness), "EXACT_OFFER",
            (short?)3, null, "{}"), (row.EventName, row.AnonSessionId, row.BranchId, row.BusinessId, row.ResultKind,
            row.RankPosition, row.Client, row.Props));
        Assert.Equal(row.OccurredAt, row.ReceivedAt);
    }

    [Fact]
    public async Task Each_kind_is_stored_under_its_event_name()
    {
        await using var host = new AuthTestHost(database);
        var token = await ConsentedTokenAsync(host);

        await ClickAsync(host, token, Body(Storefront, "DIRECTIONS"));
        await ClickAsync(host, token, Body(ServiceAreaOnly, "WHATSAPP"));
        await ClickAsync(host, token, Body(ServiceAreaOnly, "CALL"));

        Assert.Equal(["CALL_CLICK", "DIRECTIONS_CLICK", "WHATSAPP_CLICK"],
            (await ClicksAsync()).Select(row => row.EventName).Order());
    }

    [Fact]
    public async Task A_guest_is_asked_to_sign_in_and_an_unconsented_user_to_consent()
    {
        // ADR-12, ID-01.1: the click endpoint needs a session; DEC-006: and the consents.
        await using var host = new AuthTestHost(database);
        var withoutConsents = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));

        var guest = await ClickAsync(host, null, Body(Storefront, "CALL"));
        var notConsented = await ClickAsync(host, withoutConsents, Body(Storefront, "CALL"));

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden),
            (guest.StatusCode, notConsented.StatusCode));
        Assert.Equal("consent_required", await AuthTestHost.ErrorCodeOf(notConsented));
        Assert.Empty(await ClicksAsync());
    }

    [Fact]
    public async Task A_branch_that_is_not_public_and_directions_to_a_service_area_are_not_found()
    {
        // As the profile answers (no existence oracle); LOC-05: a service-area provider has no Directions.
        await using var host = new AuthTestHost(database);
        var token = await ConsentedTokenAsync(host);

        foreach (var body in new[]
                 {
                     Body(HiddenBranch, "CALL"), Body(BranchOfSuspended, "CALL"), Body("not-a-uuid", "CALL"),
                     Body(ServiceAreaOnly, "DIRECTIONS")
                 })
        {
            var response = await ClickAsync(host, token, body);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("not_found", await AuthTestHost.ErrorCodeOf(response));
        }
        Assert.Empty(await ClicksAsync());
    }

    [Theory]
    [InlineData("call", null, null, null)]
    [InlineData("SMS", null, null, null)]
    [InlineData(null, null, null, null)]
    [InlineData("CALL", "not-a-uuid", null, null)]
    [InlineData("CALL", "", null, null)]
    [InlineData("CALL", null, "exact_offer", null)]
    [InlineData("CALL", null, null, 0)]
    [InlineData("CALL", null, null, 1001)]
    public async Task A_bad_field_is_refused_and_nothing_is_stored(string? kind, string? anonSessionId,
        string? resultKind, int? rankPosition)
    {
        // Security review ST-041 S-2.
        await using var host = new AuthTestHost(database);
        var token = await ConsentedTokenAsync(host);

        var response = await ClickAsync(host, token, new
        {
            branchId = Storefront,
            kind,
            anonSessionId = anonSessionId ?? AnonSession.ToString(),
            resultKind,
            rankPosition
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(response));
        Assert.Empty(await ClicksAsync());
    }

    [Fact]
    public async Task Fields_the_api_does_not_know_are_never_stored()
    {
        await using var host = new AuthTestHost(database);
        var token = await ConsentedTokenAsync(host);

        var response = await ClickAsync(host, token, new
        {
            branchId = Storefront,
            kind = "CALL",
            anonSessionId = AnonSession,
            phone = "+919876543210",
            userId = "someone"
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("{}", Assert.Single(await ClicksAsync()).Props);
    }

    [Fact]
    public async Task Clicks_past_the_users_limit_a_minute_are_refused()
    {
        await using var host = new AuthTestHost(database,
            settings: new Dictionary<string, string?> { ["Analytics:ContactClicks:PerUserPerMinute"] = "2" });
        var token = await ConsentedTokenAsync(host);

        var statuses = new List<HttpStatusCode>();
        for (var click = 0; click < 3; click++)
            statuses.Add((await ClickAsync(host, token, Body(Storefront, "CALL"))).StatusCode);

        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests], statuses);
        Assert.Equal(2, (await ClicksAsync()).Count);
    }

    private static object Body(string branchId, string kind, string? resultKind = null, int? rankPosition = null) =>
        new { branchId, kind, anonSessionId = AnonSession, resultKind, rankPosition };

    private static async Task<string> ConsentedTokenAsync(AuthTestHost host) =>
        AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

    private static Task<HttpResponseMessage> ClickAsync(AuthTestHost host, string? token, object body) =>
        host.SendSignedInAsync(HttpMethod.Post, Path, token, body);

    private async Task<List<ClickRow>> ClicksAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<ClickRow>("""
            SELECT event_name AS eventName, anon_session_id AS anonSessionId, branch_id AS branchId,
                   business_id AS businessId, result_kind AS resultKind, rank_position AS rankPosition, client,
                   props::text AS props, occurred_at AS occurredAt, received_at AS receivedAt
            FROM analytics.analytics_events WHERE anon_session_id = @AnonSession
            """, new { AnonSession })).ToList();
    }

    private async Task DeleteClicksAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("DELETE FROM analytics.analytics_events WHERE anon_session_id = @AnonSession",
            new { AnonSession });
    }

    private sealed record ClickRow(string EventName, Guid AnonSessionId, Guid? BranchId, Guid? BusinessId,
        string? ResultKind, short? RankPosition, string? Client, string Props, DateTime OccurredAt,
        DateTime ReceivedAt);
}
