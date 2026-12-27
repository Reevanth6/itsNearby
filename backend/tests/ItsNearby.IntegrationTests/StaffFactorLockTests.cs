using System.Net;
using Dapper;
using ItsNearby.Modules.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.StaffFactorSteps;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-091 security review S-2 and S-5: five wrong codes lock the factor for 15 minutes, counted across all the staff
/// member's sessions; the third lock in 24 hours stays until a reset. The ops command issues, revokes and resets,
/// and won't revoke the last Platform Admin's factor without --force.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffFactorLockTests(PostgresFixture database)
{
    private const string Refused = "STAFF_FACTOR_CODE_REFUSED SECURITY USER";

    [Fact]
    public async Task Five_wrong_codes_from_any_sessions_lock_the_factor_and_the_count_survives_each_refusal()
    {
        await using var host = Host();
        var (userId, phone, token) = await StaffAsync(host, "MODERATOR");
        var secret = await EnrolAsync(host, phone, token, userId);
        var otherSession = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(phone));

        var answers = new List<HttpResponseMessage>();
        foreach (var session in new[] { token, otherSession, token, otherSession })
            answers.Add(await VerifyAsync(host, session, WrongCode(host, secret)));
        var counted = await FailedAttemptsAsync(userId);
        var locking = await VerifyAsync(host, otherSession, WrongCode(host, secret));
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        var rightButLocked = await VerifyAsync(host, otherSession, CodeNow(host, secret));
        host.Clock.Advance(TimeSpan.FromMinutes(15));
        var afterLock = await VerifyAsync(host, otherSession, CodeNow(host, secret));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode));
        Assert.Equal(4, counted);
        Assert.Equal(HttpStatusCode.TooManyRequests, locking.StatusCode);
        Assert.Equal("totp_locked", await AuthTestHost.ErrorCodeOf(rightButLocked));
        Assert.Equal(HttpStatusCode.NoContent, afterLock.StatusCode);
        // Each wrong code short of the lock leaves its own row (security scan 2026-12-26), the fifth the lock's.
        Assert.Equal(["STAFF_FACTOR_ENROLLED SECURITY USER", .. Enumerable.Repeat(Refused, 4),
                "STAFF_FACTOR_LOCKED SECURITY USER"],
            await TestAudit.RowsAboutAsync(database.DataSource, (await FactorIdAsync(userId)).ToString()));
    }

    [Fact]
    public async Task Two_wrong_codes_at_the_same_moment_both_count()
    {
        // CS-48: the factor row lock makes the two requests take turns, so neither count is lost.
        await using var host = Host();
        var (userId, phone, token) = await StaffAsync(host, "MODERATOR");
        var secret = await EnrolAsync(host, phone, token, userId);
        var otherSession = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(phone));
        var wrong = WrongCode(host, secret);

        var answers = await Task.WhenAll(VerifyAsync(host, token, wrong), VerifyAsync(host, otherSession, wrong));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode));
        Assert.Equal(2, await FailedAttemptsAsync(userId));
    }

    [Fact]
    public async Task The_lock_that_holds_until_a_reset_raises_an_alert()
    {
        // S-2: the third lock in 24 hours is an Error log event (the alert until ST-082); the first two are not.
        await using var host = Host();
        var (userId, phone, token) = await StaffAsync(host, "MODERATOR");
        await EnrolAsync(host, phone, token, userId);
        var factorId = await FactorIdAsync(userId);
        var logs = new RecordingLogger();
        var audit = new StaffFactorAudit(TestAudit.Log, new SystemActors(), new StaffFactorOptions(), host.Clock,
            logs.For<StaffFactorAudit>());
        var now = host.Clock.UtcNow.UtcDateTime;

        foreach (var locksBefore in new[] { 1, 2 })
        {
            var factor = new LiveFactor(factorId, "ACTIVE", [], 1, null, FailedAttempts: 4, LockCount: locksBefore,
                LocksCountedFrom: now.AddHours(-1), LockedUntil: null, CreatedAt: now);
            await using var connection = await database.DataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            Assert.True(await audit.RecordFailureAsync(new DbScope(connection, transaction),
                new SignedInSession(userId, Guid.CreateVersion7()), factor, CancellationToken.None));
            await transaction.CommitAsync();
        }

        var alert = Assert.Single(logs.Entries, entry => entry.Level == Microsoft.Extensions.Logging.LogLevel.Error);
        Assert.Contains(factorId.ToString(), alert.Message);
    }

    /// <summary>An actor source outside a request, for calling the lock rules directly.</summary>
    private sealed class SystemActors : ItsNearby.Modules.Admin.Contracts.IAuditActors
    {
        public ItsNearby.Modules.Admin.Contracts.AuditActor CurrentUser(Guid userId) =>
            ItsNearby.Modules.Admin.Contracts.AuditActor.Service(userId);

        public Guid CurrentCorrelationId() => Guid.CreateVersion7();
    }

    [Fact]
    public async Task A_cancelled_command_changes_nothing_and_says_so()
    {
        await using var host = Host();
        var (staffId, _, _) = await StaffAsync(host, "MODERATOR");
        await using var commands = WorkerCommandServices(host);
        var output = new StringWriter();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var exitCode = await StaffFactorCli.RunAsync(commands,
            ["staff-factor", "issue", staffId.ToString(), "NEW_STAFF"], output, cancelled.Token);

        Assert.Equal(StaffFactorCli.CancelledExitCode, exitCode);
        Assert.Contains("Cancelled: nothing changed.", output.ToString());
        Assert.Empty(await TestAudit.RowsAboutAsync(database.DataSource, staffId.ToString()));
    }

    [Fact]
    public async Task The_third_lock_in_24_hours_stays_until_a_reset()
    {
        await using var host = Host();
        var (userId, phone, token) = await StaffAsync(host, "MODERATOR");
        var secret = await EnrolAsync(host, phone, token, userId);

        for (var lockNumber = 1; lockNumber <= 3; lockNumber++)
        {
            for (var attempt = 0; attempt < 5; attempt++) await VerifyAsync(host, token, WrongCode(host, secret));
            host.Clock.Advance(TimeSpan.FromMinutes(16));
        }
        var stillLocked = await VerifyAsync(host, token, CodeNow(host, secret));
        var lockedFactor = await FactorIdAsync(userId);
        var reset = await RunCommandAsync(host, StaffFactorVerbs.Reset, userId);
        var newSecret = await StartEnrolmentAsync(host, phone, token, reset.EnrolmentCode!);
        var confirmed = await host.SendSignedInAsync(HttpMethod.Post, Confirm, token,
            new { code = CodeNow(host, newSecret) });

        Assert.Equal("totp_locked", await AuthTestHost.ErrorCodeOf(stillLocked));
        Assert.True(reset.IsDone);
        // One reset is one event: its revoke and its new code share a correlation id (OPS-01.1).
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.True(await connection.ExecuteScalarAsync<bool>("""
            SELECT (SELECT correlation_id FROM admin.audit_events
                    WHERE target_id = @lockedFactor AND action = 'STAFF_FACTOR_REVOKED')
                 = (SELECT correlation_id FROM admin.audit_events
                    WHERE target_id = @userId AND action = 'STAFF_ENROLMENT_CODE_ISSUED'
                    ORDER BY occurred_at DESC, id DESC LIMIT 1)
            """, new { lockedFactor, userId }));
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
    }

    [Fact]
    public async Task The_last_platform_admins_factor_is_revoked_only_with_force()
    {
        await using var host = Host();
        var (adminId, phone, token) = await StaffAsync(host, "PLATFORM_ADMIN");
        await EnrolAsync(host, phone, token, adminId);
        await RevokeOtherAdminFactorsAsync(adminId);

        var refused = await RunCommandAsync(host, StaffFactorVerbs.Revoke, adminId);
        var forced = await RunCommandAsync(host, StaffFactorVerbs.Revoke, adminId, isForced: true);

        Assert.False(refused.IsDone);
        Assert.Contains("--force", refused.Message);
        Assert.True(forced.IsDone);
        Assert.Equal(["STAFF_FACTOR_ENROLLED SECURITY USER", "STAFF_FACTOR_REVOKED SECURITY SYSTEM"],
            await TestAudit.RowsAboutAsync(database.DataSource, (await FactorIdAsync(adminId)).ToString()));
    }

    [Fact]
    public async Task The_command_refuses_a_user_without_a_staff_role_and_a_reason_that_is_not_a_code()
    {
        await using var host = Host();
        var member = UserIdOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));
        var (staffId, _, _) = await StaffAsync(host, "MODERATOR");
        await using var commands = WorkerCommandServices(host);
        var output = new StringWriter();

        var notStaff = await RunCommandAsync(host, StaffFactorVerbs.Issue, member);
        var badReason = await StaffFactorCli.RunAsync(commands,
            ["staff-factor", "issue", staffId.ToString(), "lost device"], output, CancellationToken.None);
        var issued = await StaffFactorCli.RunAsync(commands,
            ["staff-factor", "issue", staffId.ToString(), "NEW_STAFF"], output, CancellationToken.None);
        var usage = await StaffFactorCli.RunAsync(commands, ["staff-factor", "issue"], output, CancellationToken.None);

        Assert.False(notStaff.IsDone);
        Assert.Equal((1, 0, 2), (badReason, issued, usage));
        Assert.Contains("Enrolment code (valid once): ", output.ToString());
        Assert.Contains("Usage: " + StaffFactorCommand.Usage, output.ToString());
    }

    [Fact]
    public async Task The_hourly_purge_removes_used_and_expired_enrolment_codes_only()
    {
        // ARC-04.8: a code that can no longer be used has no reason to be kept; its issue stays in the audit log.
        await using var host = Host();
        var (usedBy, phone, token) = await StaffAsync(host, "MODERATOR");
        await EnrolAsync(host, phone, token, usedBy);
        var (expiredFor, _, _) = await StaffAsync(host, "MODERATOR");
        var (openFor, _, _) = await StaffAsync(host, "MODERATOR");
        await RunCommandAsync(host, StaffFactorVerbs.Issue, expiredFor);
        host.Clock.Advance(TimeSpan.FromHours(25));
        await RunCommandAsync(host, StaffFactorVerbs.Issue, openFor);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await new IdentityRetentionCleanup(host.Clock, new IdentityRetentionOptions()).HandleAsync(
                new ItsNearby.Infrastructure.JobExecution(Guid.CreateVersion7(), IdentityRetentionCleanup.JobTypeName,
                    "{}", 1, null, connection, transaction), CancellationToken.None);
            await transaction.CommitAsync();
        }
        var left = (await connection.QueryAsync<Guid>(
            "SELECT user_id FROM identity.staff_enrolment_codes WHERE user_id = ANY(@users)",
            new { users = new[] { usedBy, expiredFor, openFor } })).ToList();

        Assert.Equal([openFor], left);
    }

    private AuthTestHost Host() => new(database, settings: new Dictionary<string, string?>
    {
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500", ["Identity:Otp:VerifyRequestsPerIpPerMinute"] = "500"
    });

    /// <summary>The worker's services for the command, registered as Program does when it runs one.</summary>
    private static ServiceProvider WorkerCommandServices(AuthTestHost host)
    {
        var services = new ServiceCollection()
            .AddSingleton(host.Services.GetRequiredService<ItsNearby.Infrastructure.IDbConnectionFactory>())
            .AddSingleton<ItsNearby.SharedKernel.IClock>(host.Clock)
            .AddSingleton<ItsNearby.SharedKernel.IIdGenerator, ItsNearby.SharedKernel.UuidV7Generator>()
            .AddSingleton(TestAudit.Log);
        IdentityModule.RegisterStaffFactorCommands(services, new ConfigurationBuilder()
            .AddInMemoryCollection([new("Security:OtpPepper", DatabaseApiFactory.TestOtpPepper)]).Build());
        return services.BuildServiceProvider();
    }

    /// <summary>A code that matches none of the steps the check accepts (now and one either side).</summary>
    private static string WrongCode(AuthTestHost host, string secret)
    {
        var key = FromBase32(secret);
        var step = Totp.StepAt(host.Clock.UtcNow);
        var taken = new[] { step - 1, step, step + 1 }.Select(near => Totp.CodeAt(key, near)).ToHashSet();
        return Enumerable.Range(0, 4).Select(index => index.ToString("D6")).First(code => !taken.Contains(code));
    }

    private async Task<(Guid UserId, string Phone, string Token)> StaffAsync(AuthTestHost host, string role)
    {
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInWithConsentsAsync(phone);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, @role)",
            new { id = Guid.CreateVersion7(), userId = UserIdOf(signedIn), role });
        return (UserIdOf(signedIn), phone, AuthTestHost.AccessTokenOf(signedIn));
    }

    /// <summary>Tests in this collection run one at a time, so this admin can be the only one with a factor.</summary>
    private async Task RevokeOtherAdminFactorsAsync(Guid adminId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE identity.staff_factors SET status = 'REVOKED', revoked_at = now()
            WHERE status = 'ACTIVE' AND user_id <> @adminId
            """, new { adminId });
    }

    private async Task<int> FailedAttemptsAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT failed_attempts FROM identity.staff_factors WHERE user_id = @userId AND status = 'ACTIVE'",
            new { userId });
    }

    private async Task<Guid> FactorIdAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM identity.staff_factors WHERE user_id = @userId ORDER BY created_at DESC LIMIT 1",
            new { userId });
    }
}
