using System.Net;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-081 slice 2 (API-90.15; design §2, §3, §5, §6, §8; DEC-076): an admin finds a person by phone, reads their page,
/// and locks and unlocks them.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffUserApiTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    private const string Search = "/v1/admin/users/search";

    [Fact]
    public async Task A_person_is_found_by_their_whole_number_masked_with_their_businesses()
    {
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var ready = await ReadyBranchAsync(host);
        var phone = await PhoneOfAsync(ready.Owner.UserId);

        // As staff type it: with spaces and no country code.
        var response = await FindAsync(host, admin, $"{phone[3..8]} {phone[8..]}");

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await ProviderApiTestHost.JsonAsync(response);
        var user = body.GetProperty("user");
        Assert.Equal((ready.Owner.UserId, $"+91XXXXXX{phone[^4..]}", "ACTIVE", false),
            (user.GetProperty("id").GetGuid(), user.GetProperty("maskedPhone").GetString(),
                user.GetProperty("status").GetString(), user.GetProperty("isStaff").GetBoolean()));
        var business = Assert.Single(user.GetProperty("businesses").EnumerateArray());
        Assert.Equal((ready.BusinessId, "OWNER", false, false), (business.GetProperty("id").GetGuid(),
            Assert.Single(business.GetProperty("roles").EnumerateArray()).GetString(),
            business.GetProperty("isCreator").GetBoolean(),
            business.GetProperty("isOwnerRoleMissing").GetBoolean()));
        Assert.DoesNotContain(phone[3..], body.GetRawText());
        Assert.Equal(user.GetRawText(), (await OkJsonAsync(host, admin.Token,
            $"/v1/admin/users/{ready.Owner.UserId}")).GetRawText());
    }

    [Fact]
    public async Task Each_look_up_is_recorded_without_the_number_also_when_nobody_is_found()
    {
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var person = await host.SignInAsUserAsync();

        await FindAsync(host, admin, await PhoneOfAsync(person.UserId));
        var nobody = await FindAsync(host, admin, "+919000000001");
        var invalid = await FindAsync(host, admin, "12345");
        var missing = await FindAsync(host, admin, null);

        Assert.Equal(JsonValueKind.Null, (await ProviderApiTestHost.JsonAsync(nobody)).GetProperty("user").ValueKind);
        Assert.Equal([("phone", "invalid")], await FieldErrorsAsync(invalid));
        Assert.Equal([("phone", "invalid")], await FieldErrorsAsync(missing));
        Assert.Equal([person.UserId, null], await LookedUpAsync(admin.UserId));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var audits = (await connection.QueryAsync<(string Category, Guid? Target, string Diff)>("""
            SELECT category, target_id, diff::text FROM admin.audit_events
            WHERE action = 'USER_LOOKED_UP' AND actor_id = @UserId ORDER BY occurred_at, id
            """, new { admin.UserId })).ToList();
        Assert.Equal([("PRIVACY", person.UserId, "{\"count\": 1}"), ("PRIVACY", null, "{\"count\": 0}")], audits);
    }

    [Fact]
    public async Task Look_ups_stop_at_the_hours_limit_for_that_admin_alone()
    {
        await using var host = Host(new Dictionary<string, string?> { ["Identity:StaffUserLookup:PerHour"] = "2" });
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var otherAdmin = await steps.AdminAsync();
        await FindAsync(host, admin, "+919000000001");
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(10));

        // CS-48: two at once for the one place left. The test holds the admin's turn until both wait for it.
        HttpResponseMessage[] racing;
        await using (var holder = await Database.DataSource.OpenConnectionAsync())
        await using (var holding = await holder.BeginTransactionAsync())
        {
            await holder.ExecuteAsync(
                "SELECT pg_advisory_xact_lock(hashtextextended('identity.staff-user-lookup:' || @UserId::text, 0))",
                new { admin.UserId }, holding);
            var finding = Task.WhenAll(FindAsync(host, admin, "+919000000001"),
                FindAsync(host, admin, "+919000000002"));
            Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
            await holding.CommitAsync();
            racing = await finding;
        }
        var other = await FindAsync(host, otherAdmin, "+919000000001");
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(50));
        // The staff factor ends after 30 idle minutes (ST-091).
        await StaffFactorSteps.VerifiedAsync(Database.DataSource, admin.UserId, host.Auth.Clock.UtcNow);
        var later = await FindAsync(host, admin, "+919000000001");

        var refused = Assert.Single(racing, answer => answer.StatusCode == HttpStatusCode.TooManyRequests);
        Assert.Equal(TimeSpan.FromMinutes(50), refused.Headers.RetryAfter?.Delta);
        Assert.Single(racing, answer => answer.StatusCode == HttpStatusCode.OK);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (other.StatusCode, later.StatusCode));
    }

    [Fact]
    public void A_limit_of_none_is_refused_at_start()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:StaffUserLookup:PerHour"] = "0"
        }).Build();

        Assert.Throws<InvalidOperationException>(() =>
            Modules.Identity.StaffUserLookupOptions.From(configuration));
    }

    [Theory]
    [InlineData("self")]
    [InlineData("admin")]
    [InlineData("role")]
    [InlineData("former role")]
    [InlineData("claim")]
    [InlineData("created")]
    public async Task Nobody_reaches_themself_an_admin_or_someone_they_share_a_business_with(string tie)
    {
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var ready = await ReadyBranchAsync(host);
        var target = tie switch
        {
            "self" => admin.UserId,
            "admin" => (await steps.AdminAsync()).UserId,
            _ => ready.Owner.UserId
        };
        await TieAsync(tie, admin.UserId, ready.BusinessId);

        var answers = new[]
        {
            await FindAsync(host, admin, await PhoneOfAsync(target)),
            await host.SendAsync(HttpMethod.Get, $"/v1/admin/users/{target}", admin.Token),
            await steps.ChangeAsync(admin, "users", target, "lock", "FRAUD")
        };

        foreach (var answer in answers)
            await AssertProblemAsync(answer, HttpStatusCode.Forbidden, "conflict_of_interest");
        Assert.Equal([target], await LookedUpAsync(admin.UserId));
        Assert.Equal("ACTIVE", await StatusAsync(target));
    }

    [Fact]
    public async Task A_locked_person_is_signed_out_and_stays_out_until_unlocked()
    {
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.Auth.SignInWithConsentsAsync(phone);
        var (userId, token) = (StaffFactorSteps.UserIdOf(signedIn), AuthTestHost.AccessTokenOf(signedIn));

        var locked = await OkAsync(await steps.ChangeAsync(admin, "users", userId, "lock", "ACCOUNT_COMPROMISED"));

        Assert.Equal("LOCKED", locked.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.SendAsync(HttpMethod.Get, "/v1/me", token)).StatusCode);
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(1));
        var challengeId = await host.Auth.StartChallengeAsync(phone);
        var refused = await host.Auth.VerifyAsync(challengeId, host.Auth.LatestCodeFor(phone));
        await AssertProblemAsync(refused, HttpStatusCode.Forbidden, "forbidden");

        // D-3: a session a refresh committed beside the lock is dead now, and must not come back with the unlock.
        await AddSessionAsync(userId);
        await OkAsync(await steps.ChangeAsync(admin, "users", userId, "unlock", "RESOLVED"));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM identity.sessions WHERE user_id = @id AND revoked_at IS NULL", userId));
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(1));
        await host.Auth.SignInAsync(phone);

        var audits = await AuditRowsAsync("USER_LOCKED", userId);
        Assert.Equal(("SECURITY", "ACCOUNT_COMPROMISED"),
            (Assert.Single(audits).Category, audits[0].ReasonCode));
        Assert.Equal("RESOLVED", Assert.Single(await AuditRowsAsync("USER_UNLOCKED", userId)).ReasonCode);
    }

    [Fact]
    public async Task A_lock_the_state_or_the_request_refuses_changes_nothing()
    {
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var person = await host.SignInAsUserAsync();

        var notLocked = await steps.ChangeAsync(admin, "users", person.UserId, "unlock", "MISTAKE");
        var noReason = await steps.ChangeAsync(admin, "users", person.UserId, "lock", "MISTAKE");
        var noGrant = await steps.SendAsync(admin, $"users/{person.UserId}/lock", "FRAUD", grant: null);
        var nobody = await steps.ChangeAsync(admin, "users", Guid.NewGuid(), "lock", "FRAUD");
        var noPage = await host.SendAsync(HttpMethod.Get, $"/v1/admin/users/{Guid.NewGuid()}", admin.Token);
        var grant = await steps.GrantAsync(admin);
        await OkAsync(await steps.SendAsync(admin, $"users/{person.UserId}/lock", "FRAUD", grant));
        var again = await steps.ChangeAsync(admin, "users", person.UserId, "lock", "FRAUD");

        await AssertProblemAsync(notLocked, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        Assert.Equal([("reasonCode", "invalid")], await FieldErrorsAsync(noReason));
        await AssertProblemAsync(noGrant, HttpStatusCode.Forbidden, "step_up_required");
        await AssertProblemAsync(nobody, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(noPage, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(again, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
    }

    [Fact]
    public async Task A_sign_in_that_came_first_is_ended_by_the_lock_that_waited_for_it()
    {
        // Design §8: the sign-in holds the user row while it adds its session; the lock then sees that session.
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var person = await host.SignInAsUserAsync();
        await using var signingIn = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await signingIn.BeginTransactionAsync();
        await signingIn.ExecuteAsync("UPDATE identity.users SET last_login_at = now() WHERE id = @UserId",
            new { person.UserId }, transaction);

        var locking = steps.ChangeAsync(admin, "users", person.UserId, "lock", "FRAUD");
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, signingIn.ProcessID, 1));
        await signingIn.ExecuteAsync(NewSessionSql, SessionOf(person.UserId), transaction);
        await transaction.CommitAsync();

        await OkAsync(await locking);
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM identity.sessions WHERE user_id = @id AND revoked_at IS NULL", person.UserId));
    }

    [Fact]
    public async Task A_refresh_under_way_and_a_lock_both_finish()
    {
        // D-3: the refresh holds its session and then needs KEY SHARE on the user for the new one; a lock that took
        // the user FOR UPDATE would wait for the session while the refresh waited for the user: a deadlock.
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var person = await host.SignInAsUserAsync();
        await using var refreshing = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await refreshing.BeginTransactionAsync();
        await refreshing.ExecuteAsync("SELECT 1 FROM identity.sessions WHERE user_id = @UserId FOR UPDATE",
            new { person.UserId }, transaction);

        var locking = steps.ChangeAsync(admin, "users", person.UserId, "lock", "FRAUD");
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, refreshing.ProcessID, 1));
        await refreshing.ExecuteAsync(NewSessionSql, SessionOf(person.UserId), transaction);
        await transaction.CommitAsync();

        await OkAsync(await locking);
        Assert.Equal("LOCKED", await StatusAsync(person.UserId));
    }

    [Fact]
    public async Task A_locked_persons_claim_is_not_approved_until_they_are_unlocked()
    {
        // Design §6: the approval would leave the business verified with nobody owning it.
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var verification = new VerificationSteps(host, Database);
        var claim = await verification.SubmittedOwnPublishedClaimAsync();
        var admin = await steps.AdminAsync();
        object approve = new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" };
        await OkAsync(await steps.ChangeAsync(admin, "users", claim.ClaimantId, "lock", "FRAUD"));

        var refused = await verification.DecideAsync(admin.Token, claim, approve);
        await OkAsync(await steps.ChangeAsync(admin, "users", claim.ClaimantId, "unlock", "MISTAKE"));
        var approved = await verification.DecideAsync(admin.Token, claim, approve);

        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "claimant_not_active");
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        // The role follows by an event; until it does the page says it is missing.
        var page = await OkJsonAsync(host, admin.Token, $"/v1/admin/users/{claim.ClaimantId}");
        var business = Assert.Single(page.GetProperty("businesses").EnumerateArray());
        Assert.Equal(("APPROVED", true, true), (business.GetProperty("claimStatus").GetString(),
            business.GetProperty("isCreator").GetBoolean(),
            business.GetProperty("isOwnerRoleMissing").GetBoolean()));
    }

    [Fact]
    public async Task Unlocking_gives_an_approved_owner_the_role_the_lock_made_them_miss()
    {
        // Design §6, security review R-3: approved, then locked before OwnerRoleGrant ran, which skips them.
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var verification = new VerificationSteps(host, Database);
        var claim = await verification.SubmittedOwnPublishedClaimAsync();
        var admin = await steps.AdminAsync();
        Assert.Equal(HttpStatusCode.OK, (await verification.DecideAsync(admin.Token, claim,
            new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" })).StatusCode);
        await OkAsync(await steps.ChangeAsync(admin, "users", claim.ClaimantId, "lock", "FRAUD"));
        var locked = await OkJsonAsync(host, admin.Token, $"/v1/admin/users/{claim.ClaimantId}");

        await OkAsync(await steps.ChangeAsync(admin, "users", claim.ClaimantId, "unlock", "MISTAKE"));

        Assert.Equal(("FRAUD", EnforcementSteps.Note), (locked.GetProperty("lock").GetProperty("reasonCode")
            .GetString(), locked.GetProperty("lock").GetProperty("note").GetString()));
        Assert.True(BusinessOf(locked).GetProperty("isOwnerRoleMissing").GetBoolean());
        var unlocked = await OkJsonAsync(host, admin.Token, $"/v1/admin/users/{claim.ClaimantId}");
        Assert.Equal(JsonValueKind.Null, unlocked.GetProperty("lock").ValueKind);
        Assert.Equal((false, "OWNER"), (BusinessOf(unlocked).GetProperty("isOwnerRoleMissing").GetBoolean(),
            Assert.Single(BusinessOf(unlocked).GetProperty("roles").EnumerateArray()).GetString()));
        Assert.Single(await AuditRowsAsync("ROLE_GRANTED", claim.ClaimantId));

        // An owner whose role was taken away since isn't given it back.
        await ExecuteAsync("UPDATE identity.role_assignments SET status = 'REVOKED' WHERE user_id = @id",
            claim.ClaimantId);
        await OkAsync(await steps.ChangeAsync(admin, "users", claim.ClaimantId, "lock", "FRAUD"));
        await OkAsync(await steps.ChangeAsync(admin, "users", claim.ClaimantId, "unlock", "MISTAKE"));
        Assert.Single(await AuditRowsAsync("ROLE_GRANTED", claim.ClaimantId));
    }

    [Fact]
    public async Task The_number_and_the_staffs_code_and_note_reach_no_log()
    {
        // ARC-09.1, design §10: every line of the calls, down to Trace (the framework's, to Information).
        var logs = new RecordingLogger();
        var loud = new Dictionary<string, string?>
        {
            ["Logging:LogLevel:Default"] = "Trace", ["Logging:LogLevel:Microsoft.AspNetCore"] = "Information"
        };
        await using var host = new ProviderApiTestHost(Database, loud, new TestHostOverrides(
            Services: services => services.AddSingleton<ILoggerProvider>(new RecordingProvider(logs))));
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var person = await host.SignInAsUserAsync();
        var phone = await PhoneOfAsync(person.UserId);

        await FindAsync(host, admin, phone);
        await FindAsync(host, admin, "12345");
        await OkAsync(await steps.ChangeAsync(admin, "users", person.UserId, "lock", "ACCOUNT_COMPROMISED"));

        var written = string.Join('\n', logs.Entries.Select(entry => entry.Message));
        Assert.Contains("/v1/admin/users", written); // the recorder hears the requests
        Assert.DoesNotContain(phone[3..], written);
        Assert.DoesNotContain("ACCOUNT_COMPROMISED", written);
        Assert.DoesNotContain(EnforcementSteps.Note, written);
    }

    private sealed class RecordingProvider(RecordingLogger logs) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => logs;

        public void Dispose()
        {
        }
    }

    private static JsonElement BusinessOf(JsonElement person) =>
        Assert.Single(person.GetProperty("businesses").EnumerateArray());

    private static Task<HttpResponseMessage> FindAsync(ProviderApiTestHost host, StaffMember admin, string? phone) =>
        host.SendAsync(HttpMethod.Post, Search, admin.Token, new { phone });

    private const string NewSessionSql = """
        INSERT INTO identity.sessions (id, user_id, access_token_hash, refresh_token_hash, refresh_family_id,
          client_type, access_expires_at, refresh_expires_at)
        VALUES (@id, @userId, @hash, @hash, @id, 'WEB', now() + interval '1 hour', now() + interval '1 day')
        """;

    private static object SessionOf(Guid userId) =>
        new { id = Guid.CreateVersion7(), userId, hash = Guid.NewGuid().ToByteArray() };

    private async Task AddSessionAsync(Guid userId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(NewSessionSql, SessionOf(userId));
    }

    private async Task TieAsync(string tie, Guid adminId, Guid businessId)
    {
        if (tie.EndsWith("role", StringComparison.Ordinal))
            await GrantAsync(adminId, "OWNER", businessId.ToString(), null);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        if (tie == "former role")
            await connection.ExecuteAsync("""
                UPDATE identity.role_assignments SET status = 'REVOKED' WHERE user_id = @adminId AND role = 'OWNER'
                """, new { adminId });
        if (tie == "created")
            await connection.ExecuteAsync("UPDATE provider.businesses SET created_by = @adminId WHERE id = @businessId",
                new { adminId, businessId });
        if (tie == "claim")
            await connection.ExecuteAsync("""
                INSERT INTO provider.claims (id, claim_type, business_id, claimant_user_id, relationship, status)
                VALUES (@id, 'CLAIM_EXISTING', @businessId, @adminId, 'OWNER', 'REJECTED')
                """, new { id = Guid.CreateVersion7(), businessId, adminId });
    }

    private async Task<List<Guid?>> LookedUpAsync(Guid adminId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<Guid?>("""
            SELECT found_user_id FROM identity.staff_user_lookups WHERE staff_user_id = @adminId ORDER BY id
            """, new { adminId })).ToList();
    }

    private Task<string> PhoneOfAsync(Guid userId) =>
        ScalarAsync<string>("SELECT phone_e164 FROM identity.users WHERE id = @id", userId);

    private Task<string> StatusAsync(Guid userId) =>
        ScalarAsync<string>("SELECT status FROM identity.users WHERE id = @id", userId);
}
