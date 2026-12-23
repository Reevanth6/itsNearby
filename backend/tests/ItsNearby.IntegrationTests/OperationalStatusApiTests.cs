using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a2: API-40.15, a business's operational status (SM-03; design §14, architect F2, F6; DEC-054 item 3;
/// security review ST-053 S-6, S-7): the owner, or an open draft's creator, closes or reopens the business at the
/// version read, with a reason code from a list; a permanent closure is one-way; a configured number of changes a
/// day; each change writes history, an audit row and one EVT-13, and locks no branch.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OperationalStatusApiTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    [Fact]
    public async Task The_owner_closes_the_business_for_a_while_and_reopens_it()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var reopensOn = TodayOf(host).AddDays(10);
        var version = await BusinessVersionAsync(ready.BusinessId);

        var response = await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version,
            new { status = "TEMPORARILY_CLOSED", reasonCode = "RENOVATION", reopensOn = $"{reopensOn:yyyy-MM-dd}" });
        var closed = await OkAsync(response);
        var reopened = await OkAsync(await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId,
            version + 1, new { status = "ACTIVE", reasonCode = "REOPENED" }));

        Assert.Equal(["businessId", "operationalStatus", "reasonCode", "reopensOn", "version"], NamesOf(closed));
        Assert.Equal((ready.BusinessId, "TEMPORARILY_CLOSED", "RENOVATION", $"{reopensOn:yyyy-MM-dd}", version + 1),
            (closed.GetProperty("businessId").GetGuid(), closed.GetProperty("operationalStatus").GetString(),
                closed.GetProperty("reasonCode").GetString(), closed.GetProperty("reopensOn").GetString(),
                closed.GetProperty("version").GetInt32()));
        Assert.Equal($"\"{version + 1}\"", response.Headers.ETag?.Tag);
        Assert.Equal((JsonValueKind.Null, version + 2), (reopened.GetProperty("reopensOn").ValueKind,
            reopened.GetProperty("version").GetInt32()));
        Assert.Equal(("ACTIVE", "REOPENED", (DateTime?)null), await BusinessStateAsync(ready.BusinessId));
        Assert.Equal([("ACTIVE", "TEMPORARILY_CLOSED", "RENOVATION"), ("TEMPORARILY_CLOSED", "ACTIVE", "REOPENED")],
            await HistoryAsync(ready.BusinessId));
        var audits = await AuditRowsAsync("BUSINESS_OPERATIONAL_STATUS_CHANGED", ready.BusinessId);
        Assert.Equal(("GENERAL", "BUSINESS", ready.BusinessId, "RENOVATION", ready.Owner.UserId),
            (audits[0].Category, audits[0].TargetType, audits[0].BusinessId, audits[0].ReasonCode, audits[0].ActorId));
        Assert.Equal("""{"to": "TEMPORARILY_CLOSED", "from": "ACTIVE"}""", audits[0].Diff);
        var events = await PayloadsAsync("BusinessOperationalStatusChanged", ready.BusinessId);
        Assert.Equal(2, events.Count);
        Assert.Equal(["businessId", "from", "reasonCode", "to"], NamesOf(events[0]));
        Assert.Equal((ready.BusinessId, "ACTIVE", "TEMPORARILY_CLOSED", "RENOVATION"),
            (events[0].GetProperty("businessId").GetGuid(), events[0].GetProperty("from").GetString(),
                events[0].GetProperty("to").GetString(), events[0].GetProperty("reasonCode").GetString()));
    }

    [Fact]
    public async Task A_closed_business_changes_its_reason_and_a_permanent_closure_is_one_way()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);

        await OkAsync(await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version,
            new { status = "TEMPORARILY_CLOSED", reasonCode = "HOLIDAY" }));
        await OkAsync(await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version + 1,
            new { status = "TEMPORARILY_CLOSED", reasonCode = "PERSONAL" }));
        await OkAsync(await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version + 2,
            new { status = "PERMANENTLY_CLOSED", reasonCode = "MOVED" }));
        var reopen = await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version + 3,
            new { status = "ACTIVE", reasonCode = "REOPENED" });

        await AssertProblemAsync(reopen, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        Assert.Equal(("PERMANENTLY_CLOSED", "MOVED", (DateTime?)null), await BusinessStateAsync(ready.BusinessId));
        Assert.Equal(3, (await HistoryAsync(ready.BusinessId)).Count);
    }

    [Theory]
    [InlineData("operational_status = 'ACTIVE'")]
    [InlineData("operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE'")]
    [InlineData("management_status = 'UNMANAGED'")]
    public async Task An_open_business_is_not_opened_again_and_staffs_states_are_refused(string businessState)
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync($"UPDATE provider.businesses SET {businessState} WHERE id = @id", ready.BusinessId);

        var response = await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { status = "ACTIVE", reasonCode = "REOPENED" });

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        Assert.Empty(await HistoryAsync(ready.BusinessId));
    }

    [Theory]
    [InlineData("{\"status\":\"SUSPENDED\",\"reasonCode\":\"OTHER\"}", "status")]
    [InlineData("{\"reasonCode\":\"OTHER\"}", "status")]
    [InlineData("{\"status\":\"ACTIVE\",\"reasonCode\":\"RENOVATION\"}", "reasonCode")]
    [InlineData("{\"status\":\"PERMANENTLY_CLOSED\"}", "reasonCode")]
    [InlineData("{\"status\":\"PERMANENTLY_CLOSED\",\"reasonCode\":\"MOVED\",\"reopensOn\":\"2099-01-01\"}",
        "reopensOn")]
    [InlineData("{\"status\":\"TEMPORARILY_CLOSED\",\"reasonCode\":\"OTHER\",\"reopensOn\":\"2020-01-01\"}",
        "reopensOn")]
    [InlineData("{\"status\":\"TEMPORARILY_CLOSED\",\"reasonCode\":\"OTHER\",\"reopensOn\":\"soon\"}", "reopensOn")]
    public async Task A_bad_request_is_refused_naming_its_field(string body, string field)
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var response = await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), JsonDocument.Parse(body).RootElement);

        Assert.Equal([(field, "invalid")], await FieldErrorsAsync(response));
    }

    [Fact]
    public async Task A_missing_or_stale_version_changes_nothing()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);
        var close = new { status = "TEMPORARILY_CLOSED", reasonCode = "HOLIDAY" };

        var missing = await host.SendAsync(HttpMethod.Post, OperationalStatusPath(ready.BusinessId),
            ready.Owner.Token, close);
        var stale = await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version - 1, close);

        await AssertProblemAsync(missing, (HttpStatusCode)428, "precondition_required");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal(version, await BusinessVersionAsync(ready.BusinessId));
    }

    [Fact]
    public async Task Past_the_changes_a_day_a_change_is_refused_with_retry_after()
    {
        // Security S-6, configured here as 2 a day.
        await using var host = Host(new Dictionary<string, string?>
        {
            ["Provider:OperationalStatus:ChangesPerDay"] = "2"
        });
        var ready = await ReadyBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);
        await OkAsync(await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version,
            new { status = "TEMPORARILY_CLOSED", reasonCode = "HOLIDAY" }));
        await OkAsync(await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version + 1,
            new { status = "ACTIVE", reasonCode = "REOPENED" }));

        var third = await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version + 2,
            new { status = "TEMPORARILY_CLOSED", reasonCode = "HOLIDAY" });

        await AssertProblemAsync(third, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal("86400", third.Headers.GetValues("Retry-After").Single());
        Assert.Equal(version + 2, await BusinessVersionAsync(ready.BusinessId));
    }

    [Fact]
    public async Task An_open_drafts_creator_may_change_it_until_an_owner_exists()
    {
        // Design §14: business.profile.edit, as the draft's other edits.
        await using var host = Host();
        var creator = await host.SignInAsync();
        var businessId = Guid.Parse(await host.CreateDraftAsync(creator));
        var close = new { status = "TEMPORARILY_CLOSED", reasonCode = "SEASONAL" };

        await OkAsync(await SetOperationalAsync(host, creator, businessId, await BusinessVersionAsync(businessId),
            close));
        var owner = await host.SignInAsUserAsync();
        await GrantAsync(owner.UserId, "OWNER", businessId.ToString(), null);

        await AssertNotFoundAsync(await SetOperationalAsync(host, creator, businessId,
            await BusinessVersionAsync(businessId), close), "No such business.");
    }

    [Fact]
    public async Task Every_outsider_and_an_unknown_business_get_the_same_404()
    {
        // Security S-2: another business's owner, a branch manager, a catalog editor, a customer.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);
        var close = new { status = "TEMPORARILY_CLOSED", reasonCode = "HOLIDAY" };

        foreach (var outsider in (await OutsidersAsync(host, ready)).Append(manager.Token).Append(ready.Creator))
        {
            await AssertNotFoundAsync(await SetOperationalAsync(host, outsider, ready.BusinessId, version, close),
                "No such business.");
            await AssertNotFoundAsync(await SetOperationalAsync(host, outsider, ready.BusinessId, version,
                new { status = "SUSPENDED" }), "No such business.");
        }
        await AssertNotFoundAsync(await SetOperationalAsync(host, ready.Owner.Token, Guid.CreateVersion7(), version,
            close), "No such business.");
        Assert.Empty(await HistoryAsync(ready.BusinessId));
    }

    [Fact]
    public async Task A_change_takes_no_branch_lock_so_a_branch_write_in_progress_does_not_hold_it()
    {
        // Architect F2 (CS-45): business only, so it can't invert the branch writes' business-then-branch order.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.branches WHERE id = @id FOR NO KEY UPDATE",
            new { id = ready.BranchId });

        var response = await SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { status = "TEMPORARILY_CLOSED", reasonCode = "OTHER" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task A_branch_write_waits_for_a_change_holding_the_business()
    {
        // A branch write takes the business FOR SHARE, which waits for FOR NO KEY UPDATE: it then sees the closure.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR NO KEY UPDATE",
            new { id = ready.BusinessId });

        var hours = PutHoursAsync(host, ready.Owner.Token, ready.BranchId,
            ready.Branch.GetProperty("version").GetInt32(), Interval("OPENING", 1, "09:00", "13:00"));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        await transaction.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await hours).StatusCode);
    }

    private async Task<(string Status, string? ReasonCode, DateTime? ReopensOn)> BusinessStateAsync(Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(string, string?, DateTime?)>("""
            SELECT operational_status, operational_reason_code, reopens_on FROM provider.businesses WHERE id = @id
            """, new { id = businessId });
    }

    private async Task<List<(string From, string To, string Reason)>> HistoryAsync(Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<(string, string, string)>("""
            SELECT from_status, to_status, reason_code FROM provider.business_status_history
            WHERE business_id = @id AND dimension = 'OPERATIONAL' ORDER BY occurred_at, id
            """, new { id = businessId })).ToList();
    }
}
