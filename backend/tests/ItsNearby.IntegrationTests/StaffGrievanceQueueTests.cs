using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json;
using ItsNearby.Modules.Support;
using ItsNearby.UnitTests;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-90.21, OPS-01.7 (ST-080 slice 2): the staff grievance queue and a ticket's page. Staff only; the list holds no
/// contact or text; a ticket shows its text, its contacts masked and its history; unmasking is a separate, audited and
/// limited reveal (design §10, security S-8).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffGrievanceQueueTests(PostgresFixture database)
{
    [Fact]
    public async Task Only_verified_staff_reach_the_queue()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var customer = await host.SignInAsync();
        var unverified = await steps.Staff.StaffAsync(isVerified: false);

        var guest = await host.Auth.Client.GetAsync(GrievanceStaffSteps.Queue);
        var asCustomer = await host.Auth.SendSignedInAsync(HttpMethod.Get, GrievanceStaffSteps.Queue, customer);
        var asUnverified = await host.Auth.SendSignedInAsync(HttpMethod.Get, GrievanceStaffSteps.Queue,
            unverified.Token);

        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asCustomer.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asUnverified.StatusCode);
    }

    [Fact]
    public async Task The_list_shows_due_dates_and_sla_but_no_contact_or_text_and_filters_breaches()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        var grievance = await steps.RaiseAsync();

        var fresh = await ListAsync(host, moderator.Token, "?status=RECEIVED&limit=100");
        // Overdue in the data, not by the clock: 25 hours on would also expire the moderator's staff sign-in.
        await steps.ScalarAsync<Guid>("""
            UPDATE support.grievances SET acknowledge_by = acknowledge_by - interval '25 hours'
            WHERE id = @Id RETURNING id
            """, new { grievance.Id });
        var breached = await ListAsync(host, moderator.Token, "?slaBreach=true&limit=100");

        var item = Assert.Single(ItemsOf(fresh), entry => entry.GetProperty("id").GetGuid() == grievance.Id);
        Assert.Equal(["acknowledgeBy", "acknowledgeSla", "assignedTo", "category", "createdAt", "id", "resolveBy",
            "resolveSla", "status", "ticketNumber", "version"], item.EnumerateObject().Select(field => field.Name)
            .Order());
        Assert.Equal(("ON_TRACK", "ON_TRACK"), (item.GetProperty("acknowledgeSla").GetString(),
            item.GetProperty("resolveSla").GetString()));
        var late = Assert.Single(ItemsOf(breached), entry => entry.GetProperty("id").GetGuid() == grievance.Id);
        Assert.Equal("BREACHED", late.GetProperty("acknowledgeSla").GetString());
    }

    [Fact]
    public async Task The_list_pages_with_a_cursor_and_refuses_a_bad_query()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        await steps.RaiseAsync();
        await steps.RaiseAsync();

        var first = await ListAsync(host, moderator.Token, "?limit=1");
        var cursor = first.GetProperty("nextCursor").GetString();
        var second = await ListAsync(host, moderator.Token, $"?limit=1&cursor={Uri.EscapeDataString(cursor!)}");

        Assert.NotEqual(ItemsOf(first)[0].GetProperty("id").GetGuid(), ItemsOf(second)[0].GetProperty("id").GetGuid());
        foreach (var bad in new[] { "?status=OPEN", "?limit=0", "?limit=101", "?cursor=%40%40", "?cursor=YWJj",
                     "?cursor=" + CursorOf("1:not-a-guid"), "?cursor=" + CursorOf($"-1:{Guid.NewGuid():N}"),
                     "?cursor=" + CursorOf($"{DateTime.MaxValue.Ticks + 1}:{Guid.NewGuid():N}") })
            Assert.Equal(HttpStatusCode.BadRequest, (await host.Auth.SendSignedInAsync(HttpMethod.Get,
                GrievanceStaffSteps.Queue + bad, moderator.Token)).StatusCode);
    }

    [Fact]
    public async Task A_ticket_shows_its_text_masked_contacts_and_history_but_not_to_who_raised_it()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        var raiser = await steps.Staff.StaffAsync();
        var grievance = await steps.RaiseAsync();
        var own = await steps.RaiseAsync(accessToken: raiser.Token);

        var (ticket, _) = await steps.ReadAsync(moderator.Token, grievance);
        var ownTicket = await host.Auth.SendSignedInAsync(HttpMethod.Get, GrievanceStaffSteps.PathOf(own),
            raiser.Token);
        var unknown = await host.Auth.SendSignedInAsync(HttpMethod.Get,
            $"{GrievanceStaffSteps.Queue}/{Guid.CreateVersion7()}", moderator.Token);

        Assert.Equal(Grievances.Description, ticket.GetProperty("description").GetString());
        Assert.Equal("m***@example.com", ticket.GetProperty("maskedEmail").GetString());
        Assert.Equal("+91XXXXXX2345", ticket.GetProperty("maskedPhone").GetString());
        Assert.False(ticket.GetProperty("isRaisedBySignedInUser").GetBoolean());
        Assert.Equal("RECEIVED", Assert.Single(ticket.GetProperty("history").EnumerateArray())
            .GetProperty("toStatus").GetString());
        Assert.DoesNotContain("me@example.com", ticket.GetRawText());
        Assert.Equal(HttpStatusCode.Forbidden, ownTicket.StatusCode);
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(ownTicket));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task A_reveal_needs_a_reason_and_the_ticket_is_audited_and_is_limited_an_hour()
    {
        await using var host = new ProviderApiTestHost(database,
            new Dictionary<string, string?> { ["Support:Grievances:ContactRevealsPerStaffPerHour"] = "1" });
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        var colleague = await steps.Staff.StaffAsync();
        var grievance = await steps.RaiseAsync();
        using var metrics = new MetricCapture(host.Auth.Services.GetRequiredService<IMeterFactory>());

        var notTaken = await RevealAsync(host, moderator.Token, grievance, "Need to reply about the removal.");
        Assert.Equal(HttpStatusCode.OK,
            (await steps.ActAsync(moderator.Token, grievance, "assign", new { reassign = false })).StatusCode);
        var notHolder = await RevealAsync(host, colleague.Token, grievance, "Need to reply about the removal.");
        var noReason = await RevealAsync(host, moderator.Token, grievance, "why");
        var nullReason = await RevealAsync(host, moderator.Token, grievance, null!);
        var revealed = await RevealAsync(host, moderator.Token, grievance, "Need to reply about the removal.");
        var again = await RevealAsync(host, moderator.Token, grievance, "Need to reply about the removal.");
        var unknown = await RevealAsync(host, moderator.Token,
            new RaisedGrievance(Guid.CreateVersion7(), "GRV-ZZZZZZZZ"), "Need to reply about the removal.");

        Assert.Equal(HttpStatusCode.Conflict, notTaken.StatusCode);
        Assert.Equal("grievance_not_held",
            (await AuthTestHost.ReadJsonAsync(notTaken)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, notHolder.StatusCode);
        Assert.Equal("grievance_not_held",
            (await AuthTestHost.ReadJsonAsync(notHolder)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, nullReason.StatusCode);
        Assert.Equal(HttpStatusCode.OK, revealed.StatusCode);
        var contacts = await AuthTestHost.ReadJsonAsync(revealed);
        Assert.Equal(("me@example.com", "+919845012345"),
            (contacts.GetProperty("email").GetString(), contacts.GetProperty("phone").GetString()));
        Assert.Equal(1, await steps.ScalarAsync<int>("""
            SELECT count(*)::int FROM admin.audit_events
            WHERE action = 'GRIEVANCE_CONTACT_REVEALED' AND target_id = @Id
            """, new { grievance.Id }));
        Assert.Equal(HttpStatusCode.TooManyRequests, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        // ST-082: only the refusal at the limit is counted, not the other refusals.
        Assert.Equal(1, metrics.Sum(GrievanceMetrics.ContactRevealsRefused));
    }

    [Fact]
    public async Task Two_reveals_at_once_for_the_last_slot_let_one_through_and_log_the_refusal()
    {
        // C-6 (S-8, CS-46, CS-48): the staff member's advisory lock makes the second wait and count the first's row;
        // the refusal is an Error log with the staff id and no contact.
        await using var host = new ProviderApiTestHost(database,
            new Dictionary<string, string?> { ["Support:Grievances:ContactRevealsPerStaffPerHour"] = "1" });
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        var grievance = await steps.RaiseAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await steps.ActAsync(moderator.Token, grievance, "assign", new { reassign = false })).StatusCode);
        var logs = new RecordingLogger();
        var request = new RevealContactRequest("Need to reply about the removal.");
        using var metrics = new MetricCapture(host.Auth.Services.GetRequiredService<IMeterFactory>());

        // One scope per call, as two requests would have.
        var answers = await Task.WhenAll(Task.Run(RevealInOwnScopeAsync), Task.Run(RevealInOwnScopeAsync));

        Assert.Single(answers, answer => answer.IsSuccess);
        Assert.Single(answers, answer => answer.Error == StaffGrievanceErrors.TooManyReveals);
        var alert = Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Contains(moderator.UserId.ToString(), alert.Message);
        Assert.DoesNotContain("example.com", alert.Message);
        Assert.Equal(1, metrics.Sum(GrievanceMetrics.ContactRevealsRefused));
        Assert.Equal(1, await steps.ScalarAsync<int>("""
            SELECT count(*)::int FROM admin.audit_events
            WHERE action = 'GRIEVANCE_CONTACT_REVEALED' AND target_id = @Id
            """, new { grievance.Id }));

        async Task<ItsNearby.SharedKernel.Result<GrievanceContactDto>> RevealInOwnScopeAsync()
        {
            await using var scope = host.Auth.Services.CreateAsyncScope();
            var reveal = ActivatorUtilities.CreateInstance<GrievanceContactReveal>(scope.ServiceProvider,
                logs.For<GrievanceContactReveal>());
            return await reveal.RevealAsync(moderator.UserId, grievance.Id, request, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Removed_personal_data_is_gone_from_the_ticket_and_cannot_be_revealed()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        var raiser = await steps.Staff.StaffAsync();
        var grievance = await steps.RaiseAsync();
        var own = await steps.RaiseAsync(accessToken: raiser.Token);
        await steps.ScalarAsync<int>("""
            UPDATE support.grievances SET description_enc = NULL, contact_email_enc = NULL, contact_phone_enc = NULL,
              key_version = NULL, personal_data_removed_at = now() WHERE id = @Id RETURNING 1
            """, new { grievance.Id });

        var (ticket, _) = await steps.ReadAsync(moderator.Token, grievance);
        var reveal = await RevealAsync(host, moderator.Token, grievance, "Need to reply about the removal.");
        var ownReveal = await RevealAsync(host, raiser.Token, own, "Need to reply about the removal.");

        Assert.True(ticket.GetProperty("isPersonalDataRemoved").GetBoolean());
        Assert.Equal(JsonValueKind.Null, ticket.GetProperty("description").ValueKind);
        Assert.Equal(JsonValueKind.Null, ticket.GetProperty("maskedEmail").ValueKind);
        Assert.Equal(HttpStatusCode.Gone, reveal.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, ownReveal.StatusCode);
    }

    private static async Task<JsonElement> ListAsync(ProviderApiTestHost host, string token, string query)
    {
        var response = await host.Auth.SendSignedInAsync(HttpMethod.Get, GrievanceStaffSteps.Queue + query, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await AuthTestHost.ReadJsonAsync(response);
    }

    private static string CursorOf(string position) =>
        Uri.EscapeDataString(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(position)));

    private static List<JsonElement> ItemsOf(JsonElement page) => page.GetProperty("items").EnumerateArray().ToList();

    private static Task<HttpResponseMessage> RevealAsync(ProviderApiTestHost host, string token,
        RaisedGrievance grievance, string reason) =>
        host.Auth.SendSignedInAsync(HttpMethod.Post, GrievanceStaffSteps.PathOf(grievance, "reveal-contact"), token,
            new { reason });
}
