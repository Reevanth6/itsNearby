using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The grievance status lookup and the published policies (ST-080 design §10, security S-2, S-4): the ticket number
/// and a contact given on it, or only the number for the signed-in user who raised it. Every miss is the same 404.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class GrievanceStatusTests(PostgresFixture database)
{
    [Fact]
    public async Task The_number_and_either_contact_give_the_status_however_they_are_typed()
    {
        await using var host = Host();
        var ticket = await RaiseAsync(host, Grievances.Body("Me@Example.com", "+91 98450 12345"));

        var byEmail = await Grievances.StatusAsync(host, ticket.ToLowerInvariant(), " me@example.COM ");
        var byPhone = await Grievances.StatusAsync(host, ticket, "9845012345");

        Assert.Equal(HttpStatusCode.OK, byEmail.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byPhone.StatusCode);
        Assert.Equal("no-store", byEmail.Headers.CacheControl?.ToString());
        var status = await AuthTestHost.ReadJsonAsync(byEmail);
        Assert.Equal(["acknowledgeBy", "category", "outcome", "resolveBy", "status", "ticketNumber"],
            status.EnumerateObject().Select(field => field.Name).Order());
        Assert.Equal("RECEIVED", status.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_wrong_contact_an_unknown_ticket_and_a_malformed_number_get_the_same_404()
    {
        await using var host = Host();
        var ticket = await RaiseAsync(host, Grievances.Body());

        var misses = new[]
        {
            await Grievances.StatusAsync(host, ticket, "someone@example.com"),
            await Grievances.StatusAsync(host, "GRV-ABCDEFGH", "me@example.com"),
            await Grievances.StatusAsync(host, "not a ticket", "me@example.com"),
            await Grievances.StatusAsync(host, ticket, null),
            await Grievances.StatusAsync(host, null, "me@example.com"),
            await Grievances.StatusAsync(host, ticket + "-AND-MORE-TEXT", "me@example.com"),
            await Grievances.StatusAsync(host, ticket, "not@an@email")
        };

        Assert.All(misses, miss => Assert.Equal(HttpStatusCode.NotFound, miss.StatusCode));
        var bodies = await Task.WhenAll(misses.Select(async miss =>
        {
            var problem = await AuthTestHost.ReadJsonAsync(miss);
            return (problem.GetProperty("code").GetString(), problem.GetProperty("detail").GetString());
        }));
        Assert.Single(bodies.Distinct());
    }

    [Fact]
    public async Task The_signed_in_user_who_raised_it_needs_only_the_number_and_no_one_else_does()
    {
        await using var host = Host();
        var raiser = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));
        var other = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));
        var ticket = await Grievances.TicketOfAsync(
            await Grievances.RaiseAsync(host, Grievances.Body(email: null), accessToken: raiser));

        var asRaiser = await Grievances.StatusAsync(host, ticket, null, raiser);
        var asOther = await Grievances.StatusAsync(host, ticket, null, other);

        var guestTicket = await RaiseAsync(host, Grievances.Body());
        var otherOnGuestTicket = await Grievances.StatusAsync(host, guestTicket, null, other);

        Assert.Equal(HttpStatusCode.OK, asRaiser.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asOther.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherOnGuestTicket.StatusCode);
    }

    [Fact]
    public async Task Guesses_at_a_ticket_never_hide_it_from_the_signed_in_person_who_raised_it()
    {
        // Security scan 2026-12-26: five wrong contacts an hour used to shut the complainant out of a statutory
        // grievance's status. Their own session is no guess; a contact, even theirs, still waits out the hour.
        await using var host = Host();
        var raiser = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));
        var other = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));
        var ticket = await Grievances.TicketOfAsync(
            await Grievances.RaiseAsync(host, Grievances.Body(), accessToken: raiser));
        for (var miss = 0; miss < 5; miss++)
            await Grievances.StatusAsync(host, ticket, $"guess{miss}@example.com");

        var asRaiser = await Grievances.StatusAsync(host, ticket, null, raiser);
        var byContact = await Grievances.StatusAsync(host, ticket, "me@example.com");
        var asOther = await Grievances.StatusAsync(host, ticket, "me@example.com", other);

        Assert.Equal(HttpStatusCode.OK, asRaiser.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, byContact.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asOther.StatusCode);
    }

    [Fact]
    public async Task Five_misses_on_a_ticket_in_an_hour_hide_it_even_from_the_right_contact()
    {
        await using var host = Host();
        var ticket = await RaiseAsync(host, Grievances.Body());
        for (var miss = 0; miss < 5; miss++)
            Assert.Equal(HttpStatusCode.NotFound,
                (await Grievances.StatusAsync(host, ticket, $"guess{miss}@example.com")).StatusCode);

        var blocked = await Grievances.StatusAsync(host, ticket, "me@example.com");
        host.Clock.Advance(TimeSpan.FromHours(1));
        var later = await Grievances.StatusAsync(host, ticket, "me@example.com");

        Assert.Equal(HttpStatusCode.NotFound, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);
    }

    [Fact]
    public async Task A_lookup_waits_for_the_tickets_lock_so_guesses_sent_at_once_take_turns()
    {
        // S-2, CS-46, CS-48: without the lock, a burst of guesses would all count the same misses and get past five.
        await using var host = Host();
        var ticket = await RaiseAsync(host, Grievances.Body());
        await using var holder = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@lockKey, 0))",
            new { lockKey = $"support.lookup:ticket:{ticket}" }, transaction);

        var lookup = Grievances.StatusAsync(host, ticket, "me@example.com");
        var wasHeld = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, holder.ProcessID);
        await transaction.CommitAsync();

        Assert.True(wasHeld);
        Assert.Equal(HttpStatusCode.OK, (await lookup).StatusCode);
    }

    [Fact]
    public async Task A_caller_with_no_known_address_still_gets_the_status()
    {
        await using var host = new AuthTestHost(database);
        var ticket = await RaiseAsync(host, Grievances.Body());

        Assert.Equal(HttpStatusCode.OK, (await Grievances.StatusAsync(host, ticket, "me@example.com")).StatusCode);
    }

    [Fact]
    public async Task The_policies_give_each_version_its_effective_date_the_grievance_officer_and_the_periods()
    {
        await using var host = Host();

        var response = await host.Client.GetAsync("/v1/legal/policies");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await AuthTestHost.ReadJsonAsync(response);
        var policies = body.GetProperty("policies").EnumerateArray()
            .Select(policy => (policy.GetProperty("type").GetString(), policy.GetProperty("version").GetString(),
                policy.GetProperty("effectiveDate").GetString()))
            .ToList();
        Assert.Equal([("TERMS", "draft-2026-11", "2026-11-30"), ("PRIVACY", "draft-2026-11", "2026-11-30")],
            policies);
        // BUG-098: who runs the service, and where to write to them and to the officer.
        Assert.Equal(["name", "email", "postalAddress"], GivenIn(body.GetProperty("grievanceOfficer")));
        Assert.Equal(["legalName", "registeredOffice", "companyNumber", "customerCareEmail", "customerCarePhone"],
            GivenIn(body.GetProperty("operator")));
        // BUG-097: the pages say these, so they are the ones a ticket gets.
        var periods = body.GetProperty("grievancePeriods");
        Assert.Equal((24, 7), (periods.GetProperty("acknowledgeWithinHours").GetInt32(),
            periods.GetProperty("resolveWithinDays").GetInt32()));
    }

    private static List<string> GivenIn(JsonElement details) => details.EnumerateObject()
        .Where(detail => !string.IsNullOrWhiteSpace(detail.Value.GetString())).Select(detail => detail.Name).ToList();

    private AuthTestHost Host() => new(database, new TestHostOverrides(ClientIpAddress: Grievances.NewIp()));

    private static async Task<string> RaiseAsync(AuthTestHost host, object body) =>
        await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, body, Guid.NewGuid().ToString()));
}
