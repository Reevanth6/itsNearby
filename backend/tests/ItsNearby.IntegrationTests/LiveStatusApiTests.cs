using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a2: API-40.12, a branch's live status (01 §4.7; design §14, architect F3, F4, F5, F14; DEC-054 item 2;
/// security review ST-053 S-6): a set lasts a configured duration or until the open period ends, capped; both times
/// come from the database's clock; the row it replaces, or a clear, goes to history; the branch's version stays; one
/// EVT-11 each; refused for a business nobody manages or that isn't open; a configured number of changes an hour.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LiveStatusApiTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

    [Fact]
    public async Task The_owner_sets_a_status_for_hours_on_the_servers_clock_and_the_next_replaces_it()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var version = await BranchVersionAsync(ready.BranchId);

        var first = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "AVAILABLE", durationHours = 2 }));
        var second = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "BUSY", durationHours = 1 }));

        Assert.Equal(["expiresAt", "setAt", "status"], NamesOf(first));
        var setAt = first.GetProperty("setAt").GetDateTimeOffset();
        Assert.InRange(setAt, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal(TimeSpan.FromHours(2), first.GetProperty("expiresAt").GetDateTimeOffset() - setAt);
        Assert.Equal(("BUSY", TimeSpan.FromHours(1)), (second.GetProperty("status").GetString(),
            second.GetProperty("expiresAt").GetDateTimeOffset() - second.GetProperty("setAt").GetDateTimeOffset()));
        Assert.Equal(version, await BranchVersionAsync(ready.BranchId));
        Assert.Equal([("AVAILABLE", "REPLACED", ready.Owner.UserId)], await HistoryAsync(ready.BranchId));
        var events = await PayloadsAsync("LiveStatusChanged", ready.BranchId);
        Assert.Equal(2, events.Count);
        Assert.Equal(["branchId", "expiresAt", "isCleared", "setAt", "status"], NamesOf(events[1]));
        Assert.Equal((ready.BranchId, "BUSY", false), (events[1].GetProperty("branchId").GetGuid(),
            events[1].GetProperty("status").GetString(), events[1].GetProperty("isCleared").GetBoolean()));
        Assert.Equal((second.GetProperty("setAt").GetDateTimeOffset(),
                second.GetProperty("expiresAt").GetDateTimeOffset()),
            (events[1].GetProperty("setAt").GetDateTimeOffset(),
                events[1].GetProperty("expiresAt").GetDateTimeOffset()));
    }

    [Fact]
    public async Task Until_closing_lasts_to_the_end_of_todays_open_period()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, India);
        var closes = now.Hour >= 21 ? "24:00" : $"{now.Hour + 2:D2}:00";
        await AddHoursAsync(ready.BranchId, "OPENING", IsoDay(now.DayOfWeek), "00:00", closes);

        var saved = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "AVAILABLE", until = "CLOSING" }));

        var closingHour = closes == "24:00" ? 24 : now.Hour + 2;
        var expected = new DateTimeOffset(now.Date, now.Offset).AddHours(closingHour);
        Assert.Equal(expected, saved.GetProperty("expiresAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Until_closing_is_capped_at_the_longest_status()
    {
        // 01 §4.7: no status lasts more than MaxHours (12), "until closing" included.
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        for (var day = 1; day <= 7; day++) await AddHoursAsync(ready.BranchId, "OPENING", day, "00:00", "24:00");

        var saved = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "BUSY", until = "CLOSING" }));

        Assert.Equal(TimeSpan.FromHours(12),
            saved.GetProperty("expiresAt").GetDateTimeOffset() - saved.GetProperty("setAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Until_closing_is_refused_while_the_branch_is_closed_or_has_no_hours()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var untilClosing = new { status = "AVAILABLE", until = "CLOSING" };

        var noHours = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, untilClosing);
        var threeDaysOn = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, India).AddDays(3).DayOfWeek;
        await AddHoursAsync(ready.BranchId, "OPENING", IsoDay(threeDaysOn), "09:00", "10:00");
        var closedNow = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, untilClosing);

        await AssertProblemAsync(noHours, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        await AssertProblemAsync(closedNow, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        Assert.Empty(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
    }

    [Theory]
    [InlineData("{\"status\":\"OPEN\",\"durationHours\":1}", "status")]
    [InlineData("{\"status\":\"BUSY\"}", "durationHours")]
    [InlineData("{\"status\":\"BUSY\",\"durationHours\":1,\"until\":\"CLOSING\"}", "durationHours")]
    [InlineData("{\"status\":\"BUSY\",\"durationHours\":24}", "durationHours")]
    [InlineData("{\"status\":\"BUSY\",\"until\":\"MIDNIGHT\"}", "until")]
    public async Task A_bad_request_is_refused_naming_its_field(string body, string field)
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);

        var response = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            JsonDocument.Parse(body).RootElement);

        Assert.Equal([(field, "invalid")], await FieldErrorsAsync(response));
    }

    [Theory]
    [InlineData("management_status = 'NEVER_MANAGED'")]
    [InlineData("operational_status = 'TEMPORARILY_CLOSED'")]
    public async Task A_business_nobody_manages_or_that_is_closed_cannot_set_but_can_clear(string businessState)
    {
        // D037, architect F14: no one would see a new status; a status left from before can still be taken down.
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        await SetLiveStatusAsync(ready.BranchId, "BUSY", setMinutesAgo: 1, endsInMinutes: 30);
        await ExecuteAsync($"UPDATE provider.businesses SET {businessState} WHERE id = @id", ready.BusinessId);

        var set = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "BUSY", durationHours = 1 });
        var clear = await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token);

        await AssertProblemAsync(set, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        Assert.Equal(HttpStatusCode.NoContent, clear.StatusCode);
        Assert.Equal([("BUSY", "PROVIDER", ready.BranchId)], await HistoryAsync(ready.BranchId));
        // EVT-11 still goes out, so the open-now row drops the old status.
        var cleared = Assert.Single(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
        Assert.True(cleared.GetProperty("isCleared").GetBoolean());
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("status").ValueKind);
    }

    [Fact]
    public async Task A_clear_moves_the_status_to_history_and_a_second_clear_does_nothing()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "UNAVAILABLE", durationHours = 4 }));

        var cleared = await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token);
        var again = await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (cleared.StatusCode, again.StatusCode));
        Assert.Equal("no-store", cleared.Headers.CacheControl?.ToString());
        Assert.Equal([("UNAVAILABLE", "PROVIDER", ready.Owner.UserId)], await HistoryAsync(ready.BranchId));
        var events = await PayloadsAsync("LiveStatusChanged", ready.BranchId);
        Assert.Equal(2, events.Count);
        Assert.Equal(["branchId", "expiresAt", "isCleared", "setAt", "status"], NamesOf(events[1]));
        Assert.Equal((ready.BranchId, true), (events[1].GetProperty("branchId").GetGuid(),
            events[1].GetProperty("isCleared").GetBoolean()));
        Assert.All(["status", "setAt", "expiresAt"], name =>
            Assert.Equal(JsonValueKind.Null, events[1].GetProperty(name).ValueKind));
        Assert.True((await ReadAsync(host, ready.Owner.Token, ready.BranchId)).GetProperty("liveStatus").ValueKind
            == JsonValueKind.Null);
    }

    [Fact]
    public async Task Past_the_changes_an_hour_a_set_or_clear_is_refused_with_retry_after()
    {
        // Security S-6, configured here as 2 an hour; the refused change rolls back with its count.
        await using var host = Host(new Dictionary<string, string?> { ["Provider:LiveStatus:WritesPerHour"] = "2" });
        var ready = await ManagedBranchAsync(host);
        var busy = new { status = "BUSY", durationHours = 1 };
        await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, busy));
        await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, busy));

        var set = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, busy);
        var clear = await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token);

        await AssertProblemAsync(set, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal("3600", set.Headers.GetValues("Retry-After").Single());
        await AssertProblemAsync(clear, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(2, (await PayloadsAsync("LiveStatusChanged", ready.BranchId)).Count);
        Assert.Equal(2, await ScalarAsync<int>(
            "SELECT writes FROM provider.live_status_write_counts WHERE branch_id = @id", ready.BranchId));
    }

    [Fact]
    public async Task A_new_hour_starts_a_new_count()
    {
        await using var host = Host(new Dictionary<string, string?> { ["Provider:LiveStatus:WritesPerHour"] = "1" });
        var ready = await ManagedBranchAsync(host);
        await ExecuteAsync("""
            INSERT INTO provider.live_status_write_counts (branch_id, window_start, writes)
            VALUES (@id, date_trunc('hour', now()) - interval '1 hour', 1)
            """, ready.BranchId);

        await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "BUSY", durationHours = 1 }));

        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT writes FROM provider.live_status_write_counts WHERE branch_id = @id", ready.BranchId));
    }

    [Fact]
    public async Task A_branch_manager_sets_its_branchs_status_and_every_outsider_gets_the_same_404()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);
        var busy = new { status = "BUSY", durationHours = 1 };

        await OkAsync(await SetLiveAsync(host, manager.Token, ready.BranchId, busy));
        foreach (var outsider in await OutsidersAsync(host, ready))
        {
            await AssertNotFoundAsync(await SetLiveAsync(host, outsider, ready.BranchId, busy), "No such branch.");
            await AssertNotFoundAsync(await SetLiveAsync(host, outsider, ready.BranchId, new { status = "x" }),
                "No such branch.");
            await AssertNotFoundAsync(await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId),
                outsider), "No such branch.");
        }
        await AssertNotFoundAsync(await SetLiveAsync(host, ready.Owner.Token, Guid.CreateVersion7(), busy),
            "No such branch.");
        Assert.Single(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
    }

    [Fact]
    public async Task A_set_and_a_clear_waiting_on_the_branch_take_turns_and_history_keeps_both()
    {
        // Architect F5, CS-48: each sees the row the other left; nothing is lost from history.
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        await SetLiveStatusAsync(ready.BranchId, "AVAILABLE", setMinutesAgo: 5, endsInMinutes: 30);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.branches WHERE id = @id FOR NO KEY UPDATE",
            new { id = ready.BranchId });

        var set = SetLiveAsync(host, ready.Owner.Token, ready.BranchId, new { status = "BUSY", durationHours = 1 });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        var clear = host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, waiting: 2));
        await transaction.CommitAsync();

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NoContent), ((await set).StatusCode, (await clear).StatusCode));
        Assert.Equal([("AVAILABLE", "REPLACED", ready.BranchId), ("BUSY", "PROVIDER", ready.Owner.UserId)],
            await HistoryAsync(ready.BranchId));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branch_live_status WHERE branch_id = @id", ready.BranchId));
    }

    /// <summary>03 §3.2's ISO day: 1 is Monday, 7 Sunday.</summary>
    private static int IsoDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;

    /// <summary>A ready branch of a business someone manages (D037), as a claim approval leaves it.</summary>
    private async Task<ReadyBranch> ManagedBranchAsync(ProviderApiTestHost host)
    {
        var ready = await ReadyBranchAsync(host);
        await SetManagementAsync(ready.BusinessId, "MANAGED");
        return ready;
    }

    private async Task<List<(string Status, string Reason, Guid SetBy)>> HistoryAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<(string, string, Guid)>("""
            SELECT status, cleared_reason, set_by FROM provider.live_status_history
            WHERE branch_id = @branchId ORDER BY set_at
            """, new { branchId })).ToList();
    }
}
