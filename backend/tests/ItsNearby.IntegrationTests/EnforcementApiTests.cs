using System.Net;
using Dapper;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Provider;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-081 slice 2 (API-90.14; design §2, §4, §8; DEC-076): an admin suspends a business or a branch and lifts it, once
/// for each grant, with the audit row, the history and the event, and without the staff's reason reaching the owner.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EnforcementApiTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    private const string Note = "Two callers say it takes money and never delivers.";

    [Fact]
    public async Task A_suspended_business_is_gone_and_comes_back_as_it_was()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var admin = await AdminAsync(host);
        var reopensOn = TodayOf(host).AddDays(9);
        await CloseAsync(ready.BusinessId, reopensOn);

        var suspended = await OkAsync(await ChangeAsync(host, admin, "businesses", ready.BusinessId, "suspend",
            "FRAUD"));

        Assert.Equal("SUSPENDED", suspended.GetProperty("status").GetString());
        Assert.False(await IsPublicAsync(ready.BranchId));
        Assert.Equal(("SUSPENDED", null, null, "FRAUD"), await StateAsync(ready.BusinessId));
        var reinstated = await OkAsync(await ChangeAsync(host, admin, "businesses", ready.BusinessId, "reinstate",
            "RESOLVED", suspended.GetProperty("version").GetInt32()));
        Assert.Equal("TEMPORARILY_CLOSED", reinstated.GetProperty("status").GetString());
        Assert.Equal(("TEMPORARILY_CLOSED", "RENOVATION", reopensOn, null), await StateAsync(ready.BusinessId));
        Assert.True(await IsPublicAsync(ready.BranchId));

        Assert.Equal(["FRAUD", "RESOLVED"], await HistoryReasonsAsync(ready.BusinessId));
        var audit = Assert.Single(await AuditRowsAsync("BUSINESS_SUSPENDED", ready.BusinessId));
        Assert.Equal(("MODERATION", "FRAUD", (Guid?)admin.UserId),
            (audit.Category, audit.ReasonCode, audit.ActorId));
        Assert.Single(await AuditRowsAsync("BUSINESS_REINSTATED", ready.BusinessId));
        Assert.Equal(["STAFF_SUSPENDED", "STAFF_REINSTATED"],
            (await PayloadsAsync("BusinessOperationalStatusChanged", ready.BusinessId))
            .Select(payload => payload.GetProperty("reasonCode").GetString()));
    }

    [Fact]
    public async Task A_reopening_date_that_passed_during_the_suspension_is_left_out()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var admin = await AdminAsync(host);
        await CloseAsync(ready.BusinessId, TodayOf(host).AddDays(-1));
        var suspended = await OkAsync(await ChangeAsync(host, admin, "businesses", ready.BusinessId, "suspend",
            "SAFETY"));

        await OkAsync(await ChangeAsync(host, admin, "businesses", ready.BusinessId, "reinstate", "MISTAKE",
            suspended.GetProperty("version").GetInt32()));

        Assert.Equal(("TEMPORARILY_CLOSED", "RENOVATION", null, null), await StateAsync(ready.BusinessId));
    }

    [Fact]
    public async Task A_suspended_branch_is_gone_and_is_published_again_at_its_first_date()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var admin = await AdminAsync(host);
        var publishedAt = await PublishedAtAsync(ready.BranchId);

        var suspended = await OkAsync(await ChangeAsync(host, admin, "branches", ready.BranchId, "suspend",
            "IMPERSONATION"));

        Assert.False(await IsPublicAsync(ready.BranchId));
        var reinstated = await OkAsync(await ChangeAsync(host, admin, "branches", ready.BranchId, "reinstate",
            "OTHER", suspended.GetProperty("version").GetInt32()));
        Assert.Equal(("SUSPENDED", "PUBLISHED"), (suspended.GetProperty("status").GetString(),
            reinstated.GetProperty("status").GetString()));
        Assert.True(await IsPublicAsync(ready.BranchId));
        Assert.Equal(publishedAt, await PublishedAtAsync(ready.BranchId));
        Assert.Equal(["PUBLISHED", "SUSPENDED", "PUBLISHED"],
            (await EventsAsync(ready.BranchId)).TakeLast(3).Select(sent => sent.Status));
        var audit = Assert.Single(await AuditRowsAsync("BRANCH_SUSPENDED", ready.BranchId));
        Assert.Equal((ready.BusinessId, (Guid?)ready.BranchId, "IMPERSONATION"),
            (audit.BusinessId, audit.BranchId, audit.ReasonCode));
        Assert.Single(await AuditRowsAsync("BRANCH_REINSTATED", ready.BranchId));
    }

    [Theory]
    [InlineData("businesses")]
    [InlineData("branches")]
    public async Task A_change_the_state_refuses_says_so_and_leaves_the_grant_unspent(string kind)
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var admin = await AdminAsync(host);
        var id = kind == "businesses" ? ready.BusinessId : ready.BranchId;
        var grant = await GrantAsync(host, admin);

        var notSuspended = await SendAsync(host, admin, kind, id, "reinstate", "MISTAKE", grant, version: 1);
        var suspended = await OkAsync(await SendAsync(host, admin, kind, id, "suspend", "FRAUD", grant));
        var next = await GrantAsync(host, admin);
        var again = await SendAsync(host, admin, kind, id, "suspend", "FRAUD", next);
        var stale = await SendAsync(host, admin, kind, id, "reinstate", "MISTAKE", next,
            suspended.GetProperty("version").GetInt32() - 1);
        var unversioned = await SendAsync(host, admin, kind, id, "reinstate", "MISTAKE", next);
        var lifted = await SendAsync(host, admin, kind, id, "reinstate", "MISTAKE", next,
            suspended.GetProperty("version").GetInt32());

        await AssertRefusedAsync(notSuspended, "It isn't suspended.");
        await AssertRefusedAsync(again, "It is already suspended.");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        await AssertProblemAsync(unversioned, HttpStatusCode.PreconditionRequired, "precondition_required");
        Assert.Equal(HttpStatusCode.OK, lifted.StatusCode);
    }

    [Fact]
    public async Task A_draft_branch_an_archived_one_and_an_archived_business_are_refused()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var admin = await AdminAsync(host);

        var draft = await ChangeAsync(host, admin, "branches", ready.BranchId, "suspend", "FRAUD");
        await ExecuteAsync("UPDATE provider.branches SET status = 'ARCHIVED', archived_at = now() WHERE id = @id",
            ready.BranchId);
        var archived = await ChangeAsync(host, admin, "branches", ready.BranchId, "suspend", "FRAUD");
        // ID-05.1: a deleted account's suspended draft is archived, and nobody brings it back (design §4.1).
        await ExecuteAsync(Suspensions.OfBusiness, ready.BusinessId);
        await ExecuteAsync("""
            UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = now() WHERE id = @id
            """, ready.BusinessId);
        var archivedBusiness = await ChangeAsync(host, admin, "businesses", ready.BusinessId, "reinstate", "MISTAKE",
            await BusinessVersionAsync(ready.BusinessId));

        await AssertRefusedAsync(draft, "Only a published branch can be suspended. Suspend the business instead.");
        await AssertRefusedAsync(archived, "It is archived, so it isn't shown to anyone.");
        await AssertRefusedAsync(archivedBusiness, "It is archived, so it isn't shown to anyone.");
    }

    [Fact]
    public async Task Missing_ones_a_bad_request_a_bad_grant_and_a_moderator_are_refused()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var admin = await AdminAsync(host);
        var otherAdmin = await AdminAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var othersGrant = await GrantAsync(host, otherAdmin);

        var noBusiness = await ChangeAsync(host, admin, "businesses", Guid.NewGuid(), "suspend", "FRAUD");
        var noBranch = await ChangeAsync(host, admin, "branches", Guid.NewGuid(), "suspend", "FRAUD");
        foreach (var (kind, id) in new[] { ("businesses", ready.BusinessId), ("branches", ready.BranchId) })
        {
            Assert.Equal([("reasonCode", "invalid")],
                await FieldErrorsAsync(await ChangeAsync(host, admin, kind, id, "suspend", "BORED")));
            await AssertProblemAsync(await SendAsync(host, admin, kind, id, "suspend", "FRAUD", null),
                HttpStatusCode.Forbidden, "step_up_required");
            await AssertProblemAsync(await SendAsync(host, admin, kind, id, "suspend", "FRAUD", othersGrant),
                HttpStatusCode.Forbidden, "step_up_required");
            await AssertProblemAsync(await SendAsync(host, new Admin(moderator.UserId, moderator.Token), kind, id,
                "suspend", "FRAUD", null), HttpStatusCode.Forbidden, "forbidden");
        }

        await AssertNotFoundAsync(noBusiness, "No such business.");
        await AssertNotFoundAsync(noBranch, "No such branch.");
        Assert.True(await IsPublicAsync(ready.BranchId));
    }

    [Theory]
    [InlineData("role")]
    [InlineData("creator")]
    [InlineData("claim")]
    public async Task An_admin_with_a_part_in_the_business_is_refused(string part)
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var admin = await AdminAsync(host);
        if (part == "role")
            await GrantAsync(admin.UserId, "CATALOG_EDITOR", ready.BusinessId.ToString(), ready.BranchId);
        else await PartAsync(part, admin.UserId, ready.BusinessId);

        var business = await ChangeAsync(host, admin, "businesses", ready.BusinessId, "suspend", "FRAUD");
        var branch = await ChangeAsync(host, admin, "branches", ready.BranchId, "suspend", "FRAUD");

        await AssertProblemAsync(business, HttpStatusCode.Forbidden, "conflict_of_interest");
        await AssertProblemAsync(branch, HttpStatusCode.Forbidden, "conflict_of_interest");
    }

    [Fact]
    public async Task Two_admins_at_once_suspend_it_once_and_the_other_keeps_the_grant()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var admins = new[] { await AdminAsync(host), await AdminAsync(host) };
        var grants = new[] { await GrantAsync(host, admins[0]), await GrantAsync(host, admins[1]) };
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR UPDATE",
            new { id = ready.BusinessId }, holding);

        var sending = Task.WhenAll(admins.Zip(grants, (admin, grant) =>
            SendAsync(host, admin, "businesses", ready.BusinessId, "suspend", "FRAUD", grant)));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        await holding.CommitAsync();
        var answers = await sending;

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity],
            answers.Select(answer => answer.StatusCode).Order());
        var loser = answers[0].StatusCode == HttpStatusCode.OK ? 1 : 0;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(host, admins[loser], "businesses", ready.BusinessId,
            "reinstate", "MISTAKE", grants[loser], await BusinessVersionAsync(ready.BusinessId))).StatusCode);
        Assert.Equal(["FRAUD", "MISTAKE"], await HistoryReasonsAsync(ready.BusinessId));
    }

    [Fact]
    public async Task An_admin_whose_role_ended_after_the_policys_check_is_refused()
    {
        // The policy read the role before; the change reads it again in its own transaction (design §2).
        await using var host = Host();
        var admin = await AdminAsync(host);
        await ExecuteAsync("UPDATE identity.role_assignments SET status = 'REVOKED' WHERE user_id = @id",
            admin.UserId);

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var refusal = await host.Auth.Services.GetRequiredService<EnforcementGuard>().RefusalAsync(connection,
            transaction, new EnforcingAdmin(admin.UserId, Guid.NewGuid(), null), CancellationToken.None);

        Assert.Equal("forbidden", refusal?.Code);
    }

    [Fact]
    public async Task The_owner_is_never_told_the_staffs_reason_and_keeps_their_own_changes()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        await SetManagementAsync(ready.BusinessId, "MANAGED");
        var admin = await AdminAsync(host);
        var token = ready.Owner.Token;
        for (var round = 0; round < 5; round++)
        {
            var suspended = await OkAsync(await ChangeAsync(host, admin, "businesses", ready.BusinessId, "suspend",
                "IMPERSONATION"));
            if (round == 0)
                foreach (var path in new[]
                         {
                             "/v1/provider/businesses", $"/v1/provider/businesses/{ready.BusinessId}",
                             ListPath(ready.BusinessId), $"{Branches}/{ready.BranchId}",
                             $"{Branches}/{ready.BranchId}/schedule", PreviewPath(ready.BranchId)
                         })
                {
                    var body = await (await host.SendAsync(HttpMethod.Get, path, token)).Content.ReadAsStringAsync();
                    Assert.DoesNotContain("IMPERSONATION", body);
                    Assert.DoesNotContain(Note, body);
                    Assert.DoesNotContain("suspendedFrom", body, StringComparison.OrdinalIgnoreCase);
                }
            await OkAsync(await ChangeAsync(host, admin, "businesses", ready.BusinessId, "reinstate", "RESOLVED",
                suspended.GetProperty("version").GetInt32()));
        }

        // Ten staff changes in a day, the owner's whole limit, leave the owner's own count at none.
        await OkAsync(await SetOperationalAsync(host, token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId),
            new { status = "TEMPORARILY_CLOSED", reasonCode = "HOLIDAY" }));
    }

    private sealed record Admin(Guid UserId, string Token);

    private async Task<Admin> AdminAsync(ProviderApiTestHost host)
    {
        var admin = await new VerificationSteps(host, Database).AdminAsync();
        return new Admin(admin.UserId, admin.Token);
    }

    /// <summary>A grant as API-90.25 leaves it (StaffFactorStepUpTests), on the admin's one session.</summary>
    private async Task<string> GrantAsync(ProviderApiTestHost host, Admin admin)
    {
        var token = SecretHasher.NewOpaqueToken();
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO identity.step_up_grants (id, session_id, purpose, expires_at, token_hash)
            SELECT @id, id, 'STAFF_ENFORCEMENT', @expiresAt, @hash FROM identity.sessions WHERE user_id = @UserId
            """, new
        {
            id = Guid.CreateVersion7(), expiresAt = host.Auth.Clock.UtcNow.AddMinutes(5),
            hash = SecretHasher.HashToken(token), admin.UserId
        });
        return token;
    }

    /// <summary>A change with a grant of its own.</summary>
    private async Task<HttpResponseMessage> ChangeAsync(ProviderApiTestHost host, Admin admin, string kind, Guid id,
        string action, string reasonCode, int? version = null) =>
        await SendAsync(host, admin, kind, id, action, reasonCode, await GrantAsync(host, admin), version);

    private static Task<HttpResponseMessage> SendAsync(ProviderApiTestHost host, Admin admin, string kind, Guid id,
        string action, string reasonCode, string? grant, int? version = null)
    {
        var headers = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };
        if (grant is not null) headers["X-Step-Up-Token"] = grant;
        if (version is not null) headers["If-Match"] = $"\"{version}\"";
        return host.SendAsync(HttpMethod.Post, $"/v1/admin/{kind}/{id}/{action}", admin.Token,
            new { reasonCode, note = Note }, headers);
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response, string detail)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal(("invalid_state_transition", detail),
            (problem.GetProperty("code").GetString(), problem.GetProperty("detail").GetString()));
    }

    private async Task PartAsync(string part, Guid userId, Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(part == "creator"
            ? "UPDATE provider.businesses SET created_by = @userId WHERE id = @businessId"
            : """
              INSERT INTO provider.claims (id, claim_type, business_id, claimant_user_id, relationship, status)
              VALUES (@id, 'CLAIM_EXISTING', @businessId, @userId, 'OWNER', 'REJECTED')
              """, new { id = Guid.CreateVersion7(), userId, businessId });
    }

    private async Task CloseAsync(Guid businessId, DateOnly reopensOn)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.businesses SET operational_status = 'TEMPORARILY_CLOSED',
              operational_reason_code = 'RENOVATION', reopens_on = @reopensOn::date
            WHERE id = @businessId
            """, new { businessId, reopensOn = reopensOn.ToString("yyyy-MM-dd") });
    }

    private async Task<(string Status, string? OwnersReason, DateOnly? ReopensOn, string? StaffReason)> StateAsync(
        Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var row = await connection.QuerySingleAsync<(string, string?, string?, string?)>("""
            SELECT operational_status, operational_reason_code, reopens_on::text, suspension_reason
            FROM provider.businesses WHERE id = @businessId
            """, new { businessId });
        return (row.Item1, row.Item2, row.Item3 is null ? null : DateOnly.Parse(row.Item3), row.Item4);
    }

    private async Task<bool> IsPublicAsync(Guid branchId) => await ScalarAsync<bool>(
        "SELECT EXISTS (SELECT 1 FROM provider.v_public_branches WHERE branch_id = @id)", branchId);

    private async Task<DateTime> PublishedAtAsync(Guid branchId) => await ScalarAsync<DateTime>(
        "SELECT published_at FROM provider.branches WHERE id = @id", branchId);

    private async Task<List<string>> HistoryReasonsAsync(Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<string>("""
            SELECT reason_code FROM provider.business_status_history
            WHERE business_id = @businessId AND dimension = 'OPERATIONAL' ORDER BY occurred_at, id
            """, new { businessId })).ToList();
    }
}
