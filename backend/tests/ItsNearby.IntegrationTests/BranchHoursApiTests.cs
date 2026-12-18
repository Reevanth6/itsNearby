using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a2: API-40.10, a branch's whole weekly schedule (01 §4.6; design §14, architect F1, F3, F10; DEC-054
/// items 4 and 6): every kind replaced at the version read, the branch touched, a public branch's
/// <c>BranchUpdated</c> naming <c>hours</c>, one audit row with counts and kinds, and the same 404 for every outsider.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchHoursApiTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    [Fact]
    public async Task The_owner_replaces_every_kind_and_reads_the_schedule_back_at_the_new_version()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        await AddHoursAsync(ready.BranchId, "EMERGENCY", 3, "00:00", "06:00");
        var version = ready.Branch.GetProperty("version").GetInt32();

        var response = await PutHoursAsync(host, ready.Owner.Token, ready.BranchId, version,
            Interval("OPENING", 1, "09:00", "13:00"), Interval("OPENING", 1, "14:00", "21:00"),
            Interval("SERVICE", 7, "22:00", "02:00"), Interval("OPENING", 2, "00:00", "24:00"));
        var saved = await OkAsync(response);

        Assert.Equal((version + 1, $"\"{version + 1}\""),
            (saved.GetProperty("version").GetInt32(), response.Headers.ETag?.Tag));
        Assert.Equal(["OPENING 1 09:00-13:00", "OPENING 1 14:00-21:00", "OPENING 2 00:00-24:00",
            "SERVICE 7 22:00-02:00"], HoursOf(saved));
        Assert.Equal(saved.GetRawText(),
            (await ReadAsync(host, ready.Owner.Token, ready.BranchId)).GetRawText());
        var updated = (await EventsAsync(ready.BranchId))[^1];
        Assert.Equal(["hours"], updated.ChangedFields);
        Assert.Equal(("PUBLISHED", version + 1), (updated.Status, updated.SourceVersion));
        var audit = Assert.Single(await AuditRowsAsync("BRANCH_HOURS_CHANGED", ready.BranchId));
        Assert.Equal(("GENERAL", "BRANCH", ready.BusinessId, ready.BranchId, ready.Owner.UserId),
            (audit.Category, audit.TargetType, audit.BusinessId, audit.BranchId, audit.ActorId));
        Assert.Equal("""{"to": 4, "from": 1, "kind": ["OPENING", "SERVICE"]}""", audit.Diff);
    }

    [Fact]
    public async Task An_empty_schedule_clears_the_hours_and_a_draft_branch_sends_no_event()
    {
        // 01 §4.6: hours not provided are never open; a draft branch has no public profile to change.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await AddHoursAsync(ready.BranchId, "SERVICE", 1, "09:00", "18:00");
        var eventsBefore = (await EventsAsync(ready.BranchId)).Count;

        var saved = await OkAsync(await PutHoursAsync(host, ready.Owner.Token, ready.BranchId,
            ready.Branch.GetProperty("version").GetInt32()));

        Assert.Empty(HoursOf(saved));
        Assert.Equal(eventsBefore, (await EventsAsync(ready.BranchId)).Count);
        Assert.Equal("""{"to": 0, "from": 1, "kind": []}""",
            Assert.Single(await AuditRowsAsync("BRANCH_HOURS_CHANGED", ready.BranchId)).Diff);
    }

    [Fact]
    public async Task Every_bad_interval_is_listed_and_nothing_changes()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = ready.Branch.GetProperty("version").GetInt32();

        var errors = await FieldErrorsAsync(await PutHoursAsync(host, ready.Owner.Token, ready.BranchId, version,
            Interval("OPENING", 1, "09:00", "13:00"), Interval("LUNCH", 1, "09:00", "13:00"),
            Interval("OPENING", 8, "09:00", "13:00"), Interval("OPENING", 2, "24:00", "13:00"),
            Interval("OPENING", 2, "10:00", "10:00"), Interval("OPENING", 1, "12:00", "15:00"),
            Interval("SERVICE", 7, "22:00", "03:00"), Interval("SERVICE", 1, "02:00", "04:00")));

        Assert.Equal([("regular[1]", "invalid_kind"), ("regular[2]", "invalid_day"), ("regular[3]", "invalid_time"),
            ("regular[4]", "empty_interval"), ("regular[5]", "overlap"), ("regular[7]", "overlap")], errors);
        Assert.Equal(version, await BranchVersionAsync(ready.BranchId));
        Assert.Empty(await AuditRowsAsync("BRANCH_HOURS_CHANGED", ready.BranchId));
    }

    [Fact]
    public async Task More_intervals_than_the_limit_are_refused_before_any_is_checked()
    {
        // Security S-6: a configured limit, here 2, read from "Provider:Hours".
        await using var host = Host(new Dictionary<string, string?> { ["Provider:Hours:MaxIntervalsPerBranch"] = "2" });
        var ready = await ReadyBranchAsync(host);

        var errors = await FieldErrorsAsync(await PutHoursAsync(host, ready.Owner.Token, ready.BranchId,
            ready.Branch.GetProperty("version").GetInt32(), Interval("OPENING", 1, "09:00", "10:00"),
            Interval("OPENING", 2, "09:00", "10:00"), Interval("LUNCH", 3, "09:00", "10:00")));

        Assert.Equal([("regular", "too_many_intervals")], errors);
    }

    [Fact]
    public async Task A_missing_list_is_refused()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var response = await host.SendAsync(HttpMethod.Put, HoursPath(ready.BranchId), ready.Owner.Token, new { },
            IfMatch(ready.Branch.GetProperty("version").GetInt32()));

        Assert.Equal([("regular", "required")], await FieldErrorsAsync(response));
    }

    [Fact]
    public async Task A_missing_or_stale_version_changes_nothing()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = ready.Branch.GetProperty("version").GetInt32();
        var monday = Interval("OPENING", 1, "09:00", "13:00");

        var missing = await host.SendAsync(HttpMethod.Put, HoursPath(ready.BranchId), ready.Owner.Token,
            new { regular = new[] { monday } });
        var stale = await PutHoursAsync(host, ready.Owner.Token, ready.BranchId, version - 1, monday);

        await AssertProblemAsync(missing, (HttpStatusCode)428, "precondition_required");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal(version, await BranchVersionAsync(ready.BranchId));
    }

    [Fact]
    public async Task A_branch_manager_sets_its_own_branchs_hours()
    {
        // 03 §4.5: branch.hours.edit on its branch.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);

        var saved = await OkAsync(await PutHoursAsync(host, manager.Token, ready.BranchId,
            ready.Branch.GetProperty("version").GetInt32(), Interval("OPENING", 1, "09:00", "13:00")));

        Assert.Equal(["OPENING 1 09:00-13:00"], HoursOf(saved));
    }

    [Fact]
    public async Task Every_outsider_and_an_unknown_branch_get_the_same_404_and_nothing_changes()
    {
        // Security S-2: another business's owner, a sibling's manager, the catalog editor, a customer.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = ready.Branch.GetProperty("version").GetInt32();
        var monday = Interval("OPENING", 1, "09:00", "13:00");

        foreach (var outsider in await OutsidersAsync(host, ready))
        {
            await AssertNotFoundAsync(await PutHoursAsync(host, outsider, ready.BranchId, version, monday),
                "No such branch.");
            // The permission comes before the body: a bad body still answers 404.
            await AssertNotFoundAsync(await PutHoursAsync(host, outsider, ready.BranchId, version,
                Interval("LUNCH", 9, "x", "y")), "No such branch.");
        }
        await AssertNotFoundAsync(await PutHoursAsync(host, ready.Owner.Token, Guid.CreateVersion7(), version,
            monday), "No such branch.");
        Assert.Equal(version, await BranchVersionAsync(ready.BranchId));
    }

    [Fact]
    public async Task Of_two_saves_at_one_version_the_second_waits_for_the_first_and_gets_412()
    {
        // CS-48: the first save holds the branch (FOR NO KEY UPDATE); the second waits, then sees the new version.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = ready.Branch.GetProperty("version").GetInt32();
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("""
            SELECT 1 FROM provider.branches WHERE id = @id FOR NO KEY UPDATE;
            UPDATE provider.branches SET name = name WHERE id = @id;
            """, new { id = ready.BranchId });

        var waiting = PutHoursAsync(host, ready.Owner.Token, ready.BranchId, version,
            Interval("OPENING", 1, "09:00", "13:00"));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        await transaction.CommitAsync();

        await AssertProblemAsync(await waiting, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branch_hours WHERE branch_id = @id", ready.BranchId));
    }

    [Fact]
    public async Task Two_saves_by_the_api_at_one_version_leave_one_schedule()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = ready.Branch.GetProperty("version").GetInt32();

        var answers = await Task.WhenAll(
            PutHoursAsync(host, ready.Owner.Token, ready.BranchId, version, Interval("OPENING", 1, "09:00", "13:00")),
            PutHoursAsync(host, ready.Owner.Token, ready.BranchId, version, Interval("OPENING", 2, "09:00", "13:00"),
                Interval("OPENING", 3, "09:00", "13:00")));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed],
            answers.Select(answer => answer.StatusCode).Order());
        var winner = await ProviderApiTestHost.JsonAsync(answers.Single(answer => answer.IsSuccessStatusCode));
        Assert.Equal(HoursOf(winner), HoursOf(await ReadAsync(host, ready.Owner.Token, ready.BranchId)));
    }

    private static List<string> HoursOf(JsonElement branch) =>
        branch.GetProperty("regularHours").EnumerateArray().Select(hours =>
            $"{hours.GetProperty("scheduleKind").GetString()} {hours.GetProperty("dayOfWeek").GetInt32()} "
            + $"{hours.GetProperty("opensAt").GetString()}-{hours.GetProperty("closesAt").GetString()}").ToList();
}
