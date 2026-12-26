using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-90.21 actions (ST-080 slice 2; design §4, §10): acknowledge, assign and decide. Each needs If-Match, changes
/// the version, and writes history, audit and (acknowledge, decide) an outbox event in one transaction.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffGrievanceActionTests(PostgresFixture database)
{
    [Fact]
    public async Task Acknowledging_needs_the_version_read_and_happens_once()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        var grievance = await steps.RaiseAsync();

        var noIfMatch = await host.Auth.SendSignedInAsync(HttpMethod.Post,
            GrievanceStaffSteps.PathOf(grievance, "acknowledge"), moderator.Token, new { });
        var stale = await steps.ActAsync(moderator.Token, grievance, "acknowledge", version: 7);
        var acknowledged = await steps.ActAsync(moderator.Token, grievance, "acknowledge");
        var again = await steps.ActAsync(moderator.Token, grievance, "acknowledge");

        Assert.Equal(HttpStatusCode.PreconditionRequired, noIfMatch.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal(HttpStatusCode.OK, acknowledged.StatusCode);
        var summary = (await AuthTestHost.ReadJsonAsync(acknowledged)).GetProperty("summary");
        Assert.Equal(("ACKNOWLEDGED", 2), (summary.GetProperty("status").GetString(),
            summary.GetProperty("version").GetInt32()));
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("acknowledgeSla").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(1, await steps.ScalarAsync<int>("""
            SELECT count(*)::int FROM platform.outbox_events WHERE aggregate_id = @Id AND type = 'GrievanceAcknowledged'
            """, new { grievance.Id }));
    }

    [Fact]
    public async Task Assigning_starts_the_work_and_a_held_ticket_moves_only_by_saying_so()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var holder = await steps.Staff.StaffAsync();
        var other = await steps.Staff.StaffAsync();
        var customer = await steps.Staff.NewUserIdAsync();
        var grievance = await steps.RaiseAsync();

        var taken = await steps.ActAsync(holder.Token, grievance, "assign", new { });
        var toCustomer = await steps.ActAsync(holder.Token, grievance, "assign", new { assigneeId = customer });
        var grabbed = await steps.ActAsync(other.Token, grievance, "assign", new { });
        var acknowledgeByOther = await steps.ActAsync(other.Token, grievance, "acknowledge");
        var reassigned = await steps.ActAsync(other.Token, grievance, "assign", new { reassign = true });

        var summary = (await AuthTestHost.ReadJsonAsync(taken)).GetProperty("summary");
        Assert.Equal(("IN_PROGRESS", holder.UserId), (summary.GetProperty("status").GetString(),
            summary.GetProperty("assignedTo").GetGuid()));
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("acknowledgeSla").ValueKind); // assigning acknowledges
        Assert.Equal(HttpStatusCode.UnprocessableEntity, toCustomer.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, grabbed.StatusCode);
        Assert.Equal("grievance_assigned_to_other", await AuthTestHost.ErrorCodeOf(grabbed));
        Assert.Equal(HttpStatusCode.Conflict, acknowledgeByOther.StatusCode);
        Assert.Equal(other.UserId, (await AuthTestHost.ReadJsonAsync(reassigned)).GetProperty("summary")
            .GetProperty("assignedTo").GetGuid());
        Assert.Equal(2, await steps.ScalarAsync<int>("""
            SELECT count(*)::int FROM admin.audit_events WHERE action = 'GRIEVANCE_ASSIGNED' AND target_id = @Id
            """, new { grievance.Id }));
    }

    /// <summary>Decisions refused for their outcome, their reason or a note outside 10–2000 characters.</summary>
    public static TheoryData<string?, string?, string?> RefusedDecisions => new()
    {
        { "CLOSED", "CONTENT_REMOVED", "We removed the listing's photo." },
        { "REJECTED", "CONTENT_REMOVED", "We removed the listing's photo." },
        { "RESOLVED", "CONTENT_REMOVED", "Done." },
        { "RESOLVED", "CONTENT_REMOVED", new string('x', 2001) },
        { "RESOLVED", null, "We removed the listing's photo." },
        { null, null, null }
    };

    [Theory]
    [MemberData(nameof(RefusedDecisions))]
    public async Task A_decision_needs_an_outcome_its_reason_and_a_note(string? outcome, string? reasonCode,
        string? note)
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        var grievance = await steps.RaiseAsync();

        var refused = await steps.ActAsync(moderator.Token, grievance, "decision", new { outcome, reasonCode, note });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task A_decision_closes_the_ticket_with_its_note_encrypted_audited_and_told_to_the_complainant()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();
        var grievance = await steps.RaiseAsync();
        const string note = "We removed the photo that showed the home address.";
        var linkedCase = Guid.CreateVersion7(); // a real one: anything else is refused (DEC-048, StaffReportTests)
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO trust.report_cases (id, business_id, branch_id, reason, people, last_reported_at, staff_from,
                staff_due_at, created_at)
            VALUES (@linkedCase, @linkedCase, @linkedCase, 'OTHER', 1, now(), now(), now(), now())
            """, new { linkedCase });

        var decided = await steps.ActAsync(moderator.Token, grievance, "decision",
            new { outcome = "RESOLVED", reasonCode = "CONTENT_REMOVED", note, linkedModerationCaseId = linkedCase });
        var afterwards = await steps.ActAsync(moderator.Token, grievance, "acknowledge");
        var status = await Grievances.StatusAsync(host.Auth, grievance.TicketNumber, "me@example.com");

        var ticket = await AuthTestHost.ReadJsonAsync(decided);
        Assert.Equal(("RESOLVED", "MET", note, linkedCase), (ticket.GetProperty("summary").GetProperty("status")
            .GetString(), ticket.GetProperty("summary").GetProperty("resolveSla").GetString(),
            ticket.GetProperty("outcomeNote").GetString(), ticket.GetProperty("linkedModerationCaseId").GetGuid()));
        Assert.Equal(["RECEIVED", "RESOLVED"], ticket.GetProperty("history").EnumerateArray()
            .Select(entry => entry.GetProperty("toStatus").GetString()));
        Assert.Equal(HttpStatusCode.Conflict, afterwards.StatusCode);
        Assert.Equal("CONTENT_REMOVED", (await AuthTestHost.ReadJsonAsync(status)).GetProperty("outcome").GetString());
        var stored = await connection.QuerySingleAsync<byte[]>(
            "SELECT outcome_note_enc FROM support.grievances WHERE id = @Id", new { grievance.Id });
        Assert.DoesNotContain("home address", Encoding.UTF8.GetString(stored));
        Assert.Equal("CONTENT_REMOVED", await connection.QuerySingleAsync<string>("""
            SELECT reason_code FROM admin.audit_events WHERE action = 'GRIEVANCE_DECIDED' AND target_id = @Id
            """, new { grievance.Id }));
        var payload = await connection.QuerySingleAsync<string>("""
            SELECT payload::text FROM platform.outbox_events WHERE aggregate_id = @Id AND type = 'GrievanceDecided'
            """, new { grievance.Id });
        Assert.DoesNotContain("home address", payload);
        Assert.Contains("CONTENT_REMOVED", payload);
    }

    [Fact]
    public async Task Unknown_tickets_are_404_for_every_action()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var moderator = await steps.Staff.StaffAsync();

        var missing = await steps.ActAsync(moderator.Token,
            new RaisedGrievance(Guid.CreateVersion7(), "GRV-ZZZZZZZZ"), "acknowledge", version: 1);

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
