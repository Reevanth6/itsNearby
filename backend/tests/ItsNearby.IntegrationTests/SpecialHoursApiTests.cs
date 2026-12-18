using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a2: API-40.11, a branch's holidays, closures and special hours (01 §4.6; design §14, architect F12,
/// F13; DEC-054 items 4 to 6; security review ST-053 S-2, S-5, S-6): one row a POST (idempotent), no two rows on one
/// date and at most a configured number still to come, both checked under the branch lock; a DELETE ends a started
/// row, deletes a future one and keeps a past one; each write touches the branch, tells Search, and is audited.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SpecialHoursApiTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    [Fact]
    public async Task The_owner_adds_special_hours_and_reads_them_on_the_branch()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var today = TodayOf(host);
        var version = ready.Branch.GetProperty("version").GetInt32();

        var response = await AddSpecialAsync(host, ready.Owner.Token, ready.BranchId, new
        {
            dateFrom = $"{today.AddDays(3):yyyy-MM-dd}", dateTo = $"{today.AddDays(4):yyyy-MM-dd}",
            kind = "SPECIAL_HOURS", opensAt = "10:00", closesAt = "24:00", note = "  Festival hours  "
        });
        var added = await CreatedAsync(response);

        var id = added.GetProperty("id").GetGuid();
        Assert.Equal($"/v1/provider/branches/{ready.BranchId}/special-hours/{id}",
            response.Headers.Location?.ToString());
        Assert.Equal(($"\"{version + 1}\"", "no-store"),
            (response.Headers.ETag?.Tag, response.Headers.CacheControl?.ToString()));
        Assert.Equal(["closesAt", "dateFrom", "dateTo", "id", "kind", "note", "opensAt"], NamesOf(added));
        Assert.Equal(("Festival hours", "10:00", "24:00"), (added.GetProperty("note").GetString(),
            added.GetProperty("opensAt").GetString(), added.GetProperty("closesAt").GetString()));
        var branch = await ReadAsync(host, ready.Owner.Token, ready.BranchId);
        Assert.Equal(added.GetRawText(), Assert.Single(branch.GetProperty("specialHours").EnumerateArray())
            .GetRawText());
        var updated = (await EventsAsync(ready.BranchId))[^1];
        Assert.Equal(["specialHours"], updated.ChangedFields);
        Assert.Equal(version + 1, updated.SourceVersion);
        var audit = Assert.Single(await AuditRowsAsync("SPECIAL_HOURS_CHANGED", ready.BranchId));
        Assert.Equal(("GENERAL", "BRANCH", ready.BusinessId, """{"kind": "SPECIAL_HOURS", "status": "CREATED"}"""),
            (audit.Category, audit.TargetType, audit.BusinessId, audit.Diff));
    }

    [Fact]
    public async Task A_retry_with_the_same_key_adds_one_row()
    {
        // API-03: Idempotency-Key.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);
        var key = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };
        var body = Closed(today, today);

        var first = await host.SendAsync(HttpMethod.Post, SpecialHoursPath(ready.BranchId), ready.Owner.Token, body,
            key);
        var retry = await host.SendAsync(HttpMethod.Post, SpecialHoursPath(ready.BranchId), ready.Owner.Token, body,
            key);
        var withoutKey = await host.SendAsync(HttpMethod.Post, SpecialHoursPath(ready.BranchId), ready.Owner.Token,
            body);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.StatusCode, retry.StatusCode));
        Assert.Equal((await ProviderApiTestHost.JsonAsync(first)).GetProperty("id").GetGuid(),
            (await ProviderApiTestHost.JsonAsync(retry)).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, withoutKey.StatusCode);
        Assert.Equal(1, await RowCountAsync(ready.BranchId));
    }

    [Theory]
    [InlineData("2026-02-30", "dateFrom")]
    [InlineData("yesterday", "dateFrom")]
    [InlineData("far", "dateTo")]
    [InlineData("before", "dateTo")]
    [InlineData("kind", "kind")]
    [InlineData("closed-with-times", "opensAt")]
    [InlineData("no-times", "opensAt")]
    [InlineData("same-times", "closesAt")]
    [InlineData("long-note", "note")]
    public async Task A_bad_row_is_refused_naming_its_field(string mistake, string field)
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);
        var date = $"{today:yyyy-MM-dd}";
        object body = mistake switch
        {
            "2026-02-30" => new { dateFrom = mistake, dateTo = date, kind = "CLOSED" },
            "yesterday" => Closed(today.AddDays(-1), today),
            "far" => Closed(today, today.AddDays(366)),
            "before" => Closed(today.AddDays(2), today.AddDays(1)),
            "kind" => new { dateFrom = date, dateTo = date, kind = "HOLIDAY" },
            "closed-with-times" => new { dateFrom = date, dateTo = date, kind = "CLOSED", opensAt = "10:00" },
            "no-times" => new { dateFrom = date, dateTo = date, kind = "EMERGENCY_ONLY", opensAt = "10:00" },
            "same-times" => new
            {
                dateFrom = date, dateTo = date, kind = "SPECIAL_HOURS", opensAt = "10:00",
                closesAt = "10:00"
            },
            _ => Closed(today, today, new string('a', 201))
        };

        var errors = await FieldErrorsAsync(await AddSpecialAsync(host, ready.Owner.Token, ready.BranchId, body));

        Assert.Equal([(field, "invalid")], errors);
        Assert.Equal(0, await RowCountAsync(ready.BranchId));
    }

    [Theory]
    [InlineData("Call 98450 12345")]
    [InlineData("mail us at shop@example.com")]
    [InlineData("Closed for Diwali\n")]
    public async Task A_note_with_contact_details_or_a_line_break_is_refused(string note)
    {
        // Security S-5 (ST-040 S-3): the note is public.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);

        var response = await AddSpecialAsync(host, ready.Owner.Token, ready.BranchId, Closed(today, today, note));

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "contact_details_not_allowed");
        Assert.Equal(0, await RowCountAsync(ready.BranchId));
    }

    [Fact]
    public async Task A_row_on_a_date_the_branch_already_has_is_refused_with_the_date_it_overlaps()
    {
        // Architect F12: a closure and special hours on one date would be ambiguous.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);
        await AddSpecialHoursAsync(ready.BranchId, today.AddDays(2), today.AddDays(5), "CLOSED");

        var response = await AddSpecialAsync(host, ready.Owner.Token, ready.BranchId,
            Closed(today.AddDays(5), today.AddDays(6)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        var error = Assert.Single(problem.GetProperty("errors").EnumerateArray());
        Assert.Equal(("conflict", "dateFrom", "overlap"), (problem.GetProperty("code").GetString(),
            error.GetProperty("field").GetString(), error.GetProperty("code").GetString()));
        Assert.Contains($"{today.AddDays(2):yyyy-MM-dd} to {today.AddDays(5):yyyy-MM-dd}",
            error.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(1, await RowCountAsync(ready.BranchId));
    }

    [Fact]
    public async Task Past_the_limit_of_rows_still_to_come_a_row_is_refused_and_past_rows_do_not_count()
    {
        // DEC-054 item 6, configured here as 2.
        await using var host = Host(new Dictionary<string, string?> { ["Provider:SpecialHours:MaxFutureRows"] = "2" });
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);
        await AddSpecialHoursAsync(ready.BranchId, today.AddDays(-9), today.AddDays(-8), "CLOSED");
        await AddSpecialHoursAsync(ready.BranchId, today.AddDays(-1), today, "CLOSED");

        var second = await AddSpecialAsync(host, ready.Owner.Token, ready.BranchId, Closed(today.AddDays(2),
            today.AddDays(2)));
        var third = await AddSpecialAsync(host, ready.Owner.Token, ready.BranchId, Closed(today.AddDays(4),
            today.AddDays(4)));

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        await AssertProblemAsync(third, HttpStatusCode.UnprocessableEntity, "special_hours_limit_reached");
        Assert.Equal(3, await RowCountAsync(ready.BranchId));
    }

    [Fact]
    public async Task A_future_row_is_deleted_a_started_one_ends_yesterday_and_a_past_one_stays()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var today = TodayOf(host);
        var future = await AddSpecialHoursAsync(ready.BranchId, today, today.AddDays(1), "CLOSED");
        var started = await AddSpecialHoursAsync(ready.BranchId, today.AddDays(-2), today.AddDays(-1).AddDays(3),
            "SPECIAL_HOURS");
        var past = await AddSpecialHoursAsync(ready.BranchId, today.AddDays(-5), today.AddDays(-4), "CLOSED");
        var version = await BranchVersionAsync(ready.BranchId);

        var deleted = await RemoveAsync(host, ready.Owner.Token, ready.BranchId, future);
        var ended = await RemoveAsync(host, ready.Owner.Token, ready.BranchId, started);
        var kept = await RemoveAsync(host, ready.Owner.Token, ready.BranchId, past);

        Assert.Equal((HttpStatusCode.NoContent, $"\"{version + 1}\""), (deleted.StatusCode, deleted.Headers.ETag?.Tag));
        Assert.Equal((HttpStatusCode.NoContent, $"\"{version + 2}\""), (ended.StatusCode, ended.Headers.ETag?.Tag));
        await AssertProblemAsync(kept, HttpStatusCode.Conflict, "conflict");
        Assert.Equal([$"{today.AddDays(-5):yyyy-MM-dd}..{today.AddDays(-4):yyyy-MM-dd}",
            $"{today.AddDays(-2):yyyy-MM-dd}..{today.AddDays(-1):yyyy-MM-dd}"], await RangesAsync(ready.BranchId));
        Assert.Equal(
            ["""{"kind": "CLOSED", "status": "DELETED"}""", """{"kind": "SPECIAL_HOURS", "status": "ENDED"}"""],
            (await AuditRowsAsync("SPECIAL_HOURS_CHANGED", ready.BranchId)).Select(audit => audit.Diff));
        Assert.Equal([version + 1, version + 2], (await EventsAsync(ready.BranchId))
            .Where(change => change.ChangedFields.SequenceEqual(["specialHours"]))
            .Select(change => change.SourceVersion));
    }

    [Fact]
    public async Task Every_outsider_a_sibling_branchs_row_and_an_unknown_row_get_the_same_404()
    {
        // Security S-2: a row is found by its id and the path's branch.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);
        var row = await AddSpecialHoursAsync(ready.BranchId, today.AddDays(1), today.AddDays(1), "CLOSED");
        var siblingId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId, "Meera Tailoring West");
        var siblingRow = await AddSpecialHoursAsync(siblingId, today.AddDays(1), today.AddDays(1), "CLOSED");
        const string Detail = "No such branch or special hours.";

        foreach (var outsider in await OutsidersAsync(host, ready))
        {
            await AssertNotFoundAsync(await AddSpecialAsync(host, outsider, ready.BranchId,
                Closed(today.AddDays(9), today.AddDays(9))), "No such branch.");
            await AssertNotFoundAsync(await RemoveAsync(host, outsider, ready.BranchId, row), Detail);
        }
        await AssertNotFoundAsync(await RemoveAsync(host, ready.Owner.Token, ready.BranchId, siblingRow), Detail);
        await AssertNotFoundAsync(await RemoveAsync(host, ready.Owner.Token, ready.BranchId, Guid.CreateVersion7()),
            Detail);
        await AssertNotFoundAsync(await RemoveAsync(host, ready.Owner.Token, Guid.CreateVersion7(), row), Detail);
        Assert.Equal(1, await RowCountAsync(ready.BranchId));
        Assert.Equal(1, await RowCountAsync(siblingId));
    }

    [Fact]
    public async Task Of_two_overlapping_adds_the_second_waits_for_the_first_and_gets_409()
    {
        // F12, CS-48: the overlap check runs under the branch lock, so both can't pass it.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("""
            SELECT 1 FROM provider.branches WHERE id = @id FOR NO KEY UPDATE;
            INSERT INTO provider.branch_special_hours (id, branch_id, date_from, date_to, kind)
            VALUES (gen_random_uuid(), @id, @day::date, @day::date, 'CLOSED');
            """, new { id = ready.BranchId, day = $"{today.AddDays(3):yyyy-MM-dd}" });

        var waiting = AddSpecialAsync(host, ready.Owner.Token, ready.BranchId,
            Closed(today.AddDays(2), today.AddDays(3)));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        await transaction.CommitAsync();

        await AssertProblemAsync(await waiting, HttpStatusCode.Conflict, "conflict");
        Assert.Equal(1, await RowCountAsync(ready.BranchId));
    }

    private static Task<HttpResponseMessage> RemoveAsync(ProviderApiTestHost host, string token, Guid branchId,
        Guid rowId) => host.SendAsync(HttpMethod.Delete, $"{SpecialHoursPath(branchId)}/{rowId}", token);

    private Task<int> RowCountAsync(Guid branchId) => ScalarAsync<int>(
        "SELECT count(*)::int FROM provider.branch_special_hours WHERE branch_id = @id", branchId);

    private async Task<List<string>> RangesAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<string>("""
            SELECT date_from::text || '..' || date_to::text FROM provider.branch_special_hours
            WHERE branch_id = @branchId ORDER BY date_from
            """, new { branchId })).ToList();
    }
}
