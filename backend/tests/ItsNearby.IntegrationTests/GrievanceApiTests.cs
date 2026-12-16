using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Support;
using ItsNearby.Modules.Support.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// LEG-01, API-70.12 (ST-080 slice 1): a guest or a user raises a grievance; its personal data is kept only
/// encrypted, the daily limits hold across requests at once, and a retry with the same Idempotency-Key gets the same
/// ticket in the caller's own scope (design §10, security S-1, S-5, S-7).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class GrievanceApiTests(PostgresFixture database)
{
    [Fact]
    public async Task A_guest_gets_a_random_ticket_with_its_due_dates_and_the_text_is_stored_only_encrypted()
    {
        await using var host = GuestHost();

        var created = await Grievances.RaiseAsync(host, Grievances.Body(phone: "98450 12345"), NewDevice());

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("no-store", created.Headers.CacheControl?.ToString());
        var receipt = await AuthTestHost.ReadJsonAsync(created);
        var ticket = receipt.GetProperty("ticketNumber").GetString();
        Assert.Matches("^GRV-[A-HJ-NP-Z2-9]{8}$", ticket);
        Assert.Equal("RECEIVED", receipt.GetProperty("status").GetString());
        Assert.Equal(host.Clock.UtcNow.AddHours(24), receipt.GetProperty("acknowledgeBy").GetDateTimeOffset(),
            TimeSpan.FromSeconds(1));
        Assert.Equal(host.Clock.UtcNow.AddDays(15), receipt.GetProperty("resolveBy").GetDateTimeOffset(),
            TimeSpan.FromSeconds(1));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var row = await connection.QuerySingleAsync<(byte[] Description, byte[] Email, byte[] Phone, Guid Id)>("""
            SELECT description_enc, contact_email_enc, contact_phone_enc, id
            FROM support.grievances WHERE ticket_number = @ticket
            """, new { ticket });
        foreach (var stored in new[] { row.Description, row.Email, row.Phone })
        {
            var text = Encoding.UTF8.GetString(stored);
            Assert.DoesNotContain("home address", text);
            Assert.DoesNotContain("example.com", text);
            Assert.DoesNotContain("12345", text);
        }
        var payload = await connection.QuerySingleAsync<string>("""
            SELECT payload::text FROM platform.outbox_events WHERE aggregate_id = @Id AND type = @type
            """, new { row.Id, type = SupportEvents.GrievanceReceived });
        Assert.Equal(["grievanceId", "outcome", "status", "ticketNumber"],
            JsonDocument.Parse(payload).RootElement.EnumerateObject().Select(field => field.Name).Order());
        Assert.Equal(1, await connection.QuerySingleAsync<int>(
            "SELECT count(*) FROM support.grievance_history WHERE grievance_id = @Id", new { row.Id }));
    }

    [Theory]
    [InlineData(null, null, "email or a phone")]
    [InlineData("not-an-email", null, "contactEmail")]
    [InlineData(null, "12345", "contactPhone")]
    public async Task A_guest_grievance_without_a_usable_contact_is_refused_without_repeating_it(string? email,
        string? phone, string expectedWord)
    {
        await using var host = GuestHost();

        var refused = await Grievances.RaiseAsync(host, Grievances.Body(email, phone), NewDevice());

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var body = await refused.Content.ReadAsStringAsync();
        Assert.Contains(expectedWord, body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not-an-email", body);
        Assert.DoesNotContain("home address", body);
    }

    [Fact]
    public async Task A_short_description_or_half_a_target_is_refused()
    {
        await using var host = GuestHost();

        var tooShort = await Grievances.RaiseAsync(host, Grievances.Body(description: "too short"), NewDevice());
        var halfTarget = await Grievances.RaiseAsync(host, new
        {
            category = "CONTENT", targetType = "BUSINESS", description = Grievances.Description,
            contactEmail = "me@example.com"
        }, NewDevice());

        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, halfTarget.StatusCode);
    }

    [Fact]
    public async Task A_signed_in_user_may_give_no_contact_and_needs_no_consents()
    {
        await using var host = GuestHost();
        var token = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));

        var created = await Grievances.RaiseAsync(host, Grievances.Body(email: null), accessToken: token);

        await Grievances.TicketOfAsync(created);
    }

    [Fact]
    public async Task A_guest_device_gets_three_a_day_then_429_with_retry_after()
    {
        await using var host = GuestHost();
        var device = NewDevice();
        for (var raised = 0; raised < 3; raised++)
            await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), device));

        var refused = await Grievances.RaiseAsync(host, Grievances.Body(), device);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("rate_limited", await AuthTestHost.ErrorCodeOf(refused));
        Assert.InRange(AuthTestHost.RetryAfterSecondsOf(refused), 86_000, 86_400);
        host.Clock.Advance(TimeSpan.FromDays(1));
        await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), device));
    }

    [Fact]
    public async Task A_new_device_id_from_the_same_ip_does_not_reset_the_count()
    {
        await using var host = GuestHost();
        for (var raised = 0; raised < 3; raised++)
            await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), NewDevice()));

        var refused = await Grievances.RaiseAsync(host, Grievances.Body(), NewDevice());

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
    }

    [Fact]
    public async Task Two_requests_at_the_limit_at_once_let_only_one_through()
    {
        // CS-46, CS-48: the device's advisory lock makes the second wait and then count the first's row.
        await using var host = GuestHost();
        var device = NewDevice();
        for (var raised = 0; raised < 2; raised++)
            await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), device));

        var answers = await Task.WhenAll(
            Grievances.RaiseAsync(host, Grievances.Body(), device),
            Grievances.RaiseAsync(host, Grievances.Body(), device));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.TooManyRequests],
            answers.Select(answer => answer.StatusCode).Order());
    }

    [Fact]
    public async Task All_guests_together_stop_at_the_hourly_cap()
    {
        await using var host = GuestHost(("Support:Grievances:GuestPerHourTotal", "2"));
        host.Clock.Advance(TimeSpan.FromDays(30)); // past every other test's grievances
        for (var raised = 0; raised < 2; raised++)
            await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), NewDevice()));

        var refused = await Grievances.RaiseAsync(host, Grievances.Body(), NewDevice());

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.InRange(AuthTestHost.RetryAfterSecondsOf(refused), 3_500, 3_600);
    }

    [Fact]
    public async Task A_guest_retry_with_the_same_key_gets_the_same_ticket_and_another_device_its_own()
    {
        // API-03.2 guest scope: 'anon:' and the device key, so one guest's key never answers another.
        await using var host = GuestHost();
        var device = NewDevice();
        var key = Guid.NewGuid().ToString();

        var first = await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), device, key));
        var retry = await Grievances.RaiseAsync(host, Grievances.Body(), device, key);
        var otherDevice = await Grievances.RaiseAsync(host, Grievances.Body(), NewDevice(), key);

        Assert.Equal("true", retry.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(first, (await AuthTestHost.ReadJsonAsync(retry)).GetProperty("ticketNumber").GetString());
        Assert.NotEqual(first, await Grievances.TicketOfAsync(otherDevice));
    }

    [Fact]
    public async Task A_signed_in_retry_with_the_same_key_gets_the_same_ticket()
    {
        await using var host = GuestHost();
        var token = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));
        var key = Guid.NewGuid().ToString();

        var first = await Grievances.TicketOfAsync(
            await Grievances.RaiseAsync(host, Grievances.Body(), key: key, accessToken: token));
        var retry = await Grievances.RaiseAsync(host, Grievances.Body(), key: key, accessToken: token);

        Assert.Equal(first, (await AuthTestHost.ReadJsonAsync(retry)).GetProperty("ticketNumber").GetString());
    }

    [Fact]
    public async Task A_guest_without_a_device_id_is_counted_and_scoped_by_ip()
    {
        await using var host = GuestHost();
        var key = Guid.NewGuid().ToString();

        var first = await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), key: key));
        var retry = await Grievances.RaiseAsync(host, Grievances.Body(), key: key);

        Assert.Equal(first, (await AuthTestHost.ReadJsonAsync(retry)).GetProperty("ticketNumber").GetString());
    }

    [Fact]
    public async Task A_guest_with_no_known_address_is_counted_by_device_alone()
    {
        await using var host = new AuthTestHost(database);
        var device = NewDevice();
        for (var raised = 0; raised < 3; raised++)
            await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), device));

        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await Grievances.RaiseAsync(host, Grievances.Body(), device)).StatusCode);
    }

    [Fact]
    public async Task A_ticket_number_that_clashes_is_drawn_again_and_five_clashes_fail_the_request()
    {
        // Architect §9 11: the clash is retried in a savepoint, so the limit locks stay held.
        await using var host = GuestHost();
        var taken = await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host, Grievances.Body(), NewDevice()));
        var grievance = new ValidGrievance("OTHER", null, null, Grievances.Description, "me@example.com", null);
        var guest = new GrievanceCaller(null, null, null);

        var redrawn = await IntakeWith(host, new FixedTicketNumbers(taken, taken, "GRV-ZZZZ2222"))
            .RaiseAsync(grievance, guest, Guid.NewGuid(), CancellationToken.None);
        var clashes = await Assert.ThrowsAsync<PostgresException>(() =>
            IntakeWith(host, new FixedTicketNumbers(Enumerable.Repeat(taken, 5).ToArray()))
                .RaiseAsync(grievance, guest, Guid.NewGuid(), CancellationToken.None));

        Assert.Equal("GRV-ZZZZ2222", redrawn.Value?.TicketNumber);
        Assert.Equal("uq_grievance_ticket", clashes.ConstraintName);
    }

    private static GrievanceIntake IntakeWith(AuthTestHost host, TicketNumbers numbers) =>
        ActivatorUtilities.CreateInstance<GrievanceIntake>(host.Services, numbers);

    private sealed class FixedTicketNumbers(params string[] numbers) : TicketNumbers
    {
        private readonly Queue<string> _numbers = new(numbers);

        public override string New() => _numbers.Dequeue();
    }

    private AuthTestHost GuestHost(params (string Key, string Value)[] settings) =>
        new(database, new TestHostOverrides(ClientIpAddress: Grievances.NewIp()),
            settings.ToDictionary(setting => setting.Key, setting => (string?)setting.Value));

    private static string NewDevice() => Guid.NewGuid().ToString();
}
