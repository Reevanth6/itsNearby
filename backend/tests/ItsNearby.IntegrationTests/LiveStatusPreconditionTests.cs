using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-054 design §9.2 items 1 and 2 (architect Q5, security S-2): API-40.12's PUT is Idem, and the PUT and the DELETE
/// take an optional <c>If-Match</c> with the live-status tag, checked under the branch lock. A queued change from the
/// phone is refused with 412 when anyone changed the status since it was read; without the header, the last tap wins.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LiveStatusPreconditionTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    private static readonly object Busy = new { status = "BUSY", durationHours = 1 };

    [Fact]
    public async Task A_set_needs_an_idempotency_key_and_a_retry_with_it_replays_the_first_answer()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var key = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };
        var path = LiveStatusPath(ready.BranchId);

        var keyless = await host.SendAsync(HttpMethod.Put, path, ready.Owner.Token, Busy);
        var first = await host.SendAsync(HttpMethod.Put, path, ready.Owner.Token, Busy, key);
        var retry = await host.SendAsync(HttpMethod.Put, path, ready.Owner.Token, Busy, key);
        var reused = await host.SendAsync(HttpMethod.Put, path, ready.Owner.Token,
            new { status = "AVAILABLE", durationHours = 1 }, key);

        await AssertProblemAsync(keyless, HttpStatusCode.BadRequest, "validation_failed");
        var (saved, replayed) = (await OkAsync(first), await OkAsync(retry));
        Assert.All(["status", "setAt", "expiresAt", "tag"], name => Assert.Equal(saved.GetProperty(name).GetString(),
            replayed.GetProperty(name).GetString()));
        Assert.Equal("true", retry.Headers.GetValues("Idempotent-Replayed").Single());
        await AssertProblemAsync(reused, HttpStatusCode.Conflict, "idempotency_key_reused");
        Assert.Single(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
    }

    [Fact]
    public async Task Every_read_gives_the_tag_of_the_current_status_and_none_once_it_is_cleared()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        Assert.Equal(["none", "none", "none"], await TagsReadAsync(host, ready));

        var set = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy));
        var tag = set.GetProperty("tag").GetString()!;
        Assert.Matches("^s[A-Za-z0-9_-]{16}$", tag);
        Assert.Equal([tag, tag, tag], await TagsReadAsync(host, ready));

        await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy));
        Assert.DoesNotContain(tag, await TagsReadAsync(host, ready));
        await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token);
        Assert.Equal(["none", "none", "none"], await TagsReadAsync(host, ready));
    }

    [Fact]
    public async Task A_set_with_the_tag_read_is_saved_and_with_an_older_tag_is_refused_and_writes_nothing()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var read = (await TagsReadAsync(host, ready))[0];

        var saved = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy, IfMatchTag(read));
        var stale = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "AVAILABLE", durationHours = 2 }, IfMatchTag(read));

        Assert.Equal("BUSY", (await OkAsync(saved)).GetProperty("status").GetString());
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Single(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
        // The refusal rolls back with its count (S-6), so a stale queue can't use up the branch's changes.
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT writes FROM provider.live_status_write_counts WHERE branch_id = @id", ready.BranchId));
    }

    [Fact]
    public async Task A_clear_with_an_older_tag_is_refused_and_the_status_stays()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var before = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy));
        var current = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy));

        var stale = await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token,
            headers: IfMatchTag(before.GetProperty("tag").GetString()!));
        var matching = await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token,
            headers: IfMatchTag(current.GetProperty("tag").GetString()!));

        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal(HttpStatusCode.NoContent, matching.StatusCode);
        Assert.Equal(3, (await PayloadsAsync("LiveStatusChanged", ready.BranchId)).Count);
    }

    [Fact]
    public async Task A_status_set_and_cleared_since_the_read_passes_as_the_state_read()
    {
        // Architect Q5: ABA is accepted, the branch is as the user saw it.
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy));
        await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token);

        var queued = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy, IfMatchTag("none"));

        Assert.Equal(HttpStatusCode.OK, queued.StatusCode);
    }

    [Fact]
    public async Task A_stale_tag_is_told_before_a_closed_business_would_refuse_the_change()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy));
        await ExecuteAsync("UPDATE provider.businesses SET operational_status = 'TEMPORARILY_CLOSED' WHERE id = @id",
            ready.BusinessId);

        var stale = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy, IfMatchTag("none"));
        var current = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy,
            IfMatchTag((await TagsReadAsync(host, ready))[0]));

        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        await AssertProblemAsync(current, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
    }

    [Theory]
    [InlineData("none")]
    [InlineData("W/\"none\"")]
    [InlineData("*")]
    [InlineData("\"\"")]
    [InlineData("\"s\"")]
    [InlineData("\"s12a\"")]
    [InlineData("\"none\", \"s1\"")]
    [InlineData("\"7\"")]
    public async Task An_if_match_that_is_not_one_tag_in_quotes_is_refused_by_set_and_clear(string ifMatch)
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var header = new Dictionary<string, string> { ["If-Match"] = ifMatch };

        var set = await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy, header);
        var clear = await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token,
            headers: header);

        await AssertProblemAsync(set, HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(clear, HttpStatusCode.BadRequest, "validation_failed");
        Assert.Empty(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
    }

    [Fact]
    public async Task Two_queued_changes_from_one_read_sent_at_once_save_one_and_refuse_the_other()
    {
        // CS-48: the check runs under the branch lock, so the second sees the first's row.
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await Dapper.SqlMapper.ExecuteAsync(holder,
            "SELECT 1 FROM provider.branches WHERE id = @id FOR NO KEY UPDATE", new { id = ready.BranchId });

        var first = SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy, IfMatchTag("none"));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        var second = SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "AVAILABLE", durationHours = 1 }, IfMatchTag("none"));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, waiting: 2));
        await transaction.CommitAsync();

        var statuses = new[] { (await first).StatusCode, (await second).StatusCode };
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed], statuses.Order());
        Assert.Single(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
    }

    [Fact]
    public async Task A_listing_nobody_manages_shows_no_status_but_its_tag_is_the_rows()
    {
        // D037 hides the status; the tag still names the row, so a precondition can't pass over it.
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var set = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy));
        await SetManagementAsync(ready.BusinessId, "NEVER_MANAGED");

        var branch = await ReadAsync(host, ready.Owner.Token, ready.BranchId);
        var tags = await TagsReadAsync(host, ready);

        Assert.Equal(JsonValueKind.Null, branch.GetProperty("liveStatus").ValueKind);
        var tag = set.GetProperty("tag").GetString()!;
        Assert.Equal([tag, tag, tag], tags);
    }

    [Fact]
    public async Task An_outsiders_tag_stale_or_current_gets_the_404_never_the_412()
    {
        // Security S-12: the permission is checked before the tag, so a 412 can't tell an outsider that the branch
        // exists or that its status changed since a tag it holds.
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var stale = (await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy)))
            .GetProperty("tag").GetString()!;
        var current = (await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId, Busy)))
            .GetProperty("tag").GetString()!;

        foreach (var outsider in await OutsidersAsync(host, ready))
        {
            foreach (var tag in new[] { stale, current })
            {
                await AssertNotFoundAsync(await SetLiveAsync(host, outsider, ready.BranchId, Busy, IfMatchTag(tag)),
                    "No such branch.");
                await AssertNotFoundAsync(await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId),
                    outsider, headers: IfMatchTag(tag)), "No such branch.");
            }
        }
        await AssertNotFoundAsync(await SetLiveAsync(host, ready.Owner.Token, Guid.CreateVersion7(), Busy,
            IfMatchTag("none")), "No such branch.");
        await AssertNotFoundAsync(await host.SendAsync(HttpMethod.Delete, LiveStatusPath(Guid.CreateVersion7()),
            ready.Owner.Token, headers: IfMatchTag("none")), "No such branch.");
        Assert.Equal(2, (await PayloadsAsync("LiveStatusChanged", ready.BranchId)).Count);
        Assert.Equal(current, (await TagsReadAsync(host, ready))[0]);
    }

    private static Dictionary<string, string> IfMatchTag(string tag) => new() { ["If-Match"] = $"\"{tag}\"" };

    /// <summary>The tag as API-40.7, API-40.6b and the phone's schedule read give it.</summary>
    private static async Task<List<string>> TagsReadAsync(ProviderApiTestHost host, ReadyBranch ready)
    {
        var branch = await ReadAsync(host, ready.Owner.Token, ready.BranchId);
        var list = await OkAsync(await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/businesses/{ready.BusinessId}/branches", ready.Owner.Token));
        var schedule = await OkAsync(await host.SendAsync(HttpMethod.Get, $"{Branches}/{ready.BranchId}/schedule",
            ready.Owner.Token));
        var listed = list.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetGuid() == ready.BranchId);
        return [branch.GetProperty("liveStatusTag").GetString()!, listed.GetProperty("liveStatusTag").GetString()!,
            schedule.GetProperty("liveStatusTag").GetString()!];
    }
}
