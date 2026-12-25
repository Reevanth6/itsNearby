using System.Net;
using Dapper;
using ItsNearby.Modules.Identity;
using Npgsql;
using static ItsNearby.IntegrationTests.StaffFactorSteps;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-091 follow-up (architect review of the merge into ST-043, 2026-12-15; CS-46, CS-48): one open enrolment code per
/// staff member holds when two ops commands run at the same moment, and two enrolments at the same moment make one
/// factor. Each test holds a lock from a third connection until both calls wait on the database, then lets them go,
/// so the calls interleave every run.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffFactorRaceTests(PostgresFixture database)
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task Two_issues_at_the_same_moment_leave_one_open_enrolment_code()
    {
        await using var host = Host();
        var (userId, _, _) = await StaffAsync(host);
        await RunCommandAsync(host, StaffFactorVerbs.Issue, userId);

        StaffFactorCommandResult[] issued;
        await using (var gate = await HoldOpenCodeAsync(userId))
        {
            var issuing = Task.WhenAll(RunCommandAsync(host, StaffFactorVerbs.Issue, userId),
                RunCommandAsync(host, StaffFactorVerbs.Issue, userId));
            await WaitUntilBlockedAsync(2);
            await gate.CommitAsync();
            issued = await issuing;
        }

        Assert.All(issued, result => Assert.True(result.IsDone, result.Message));
        Assert.Equal(1, await OpenCodeCountAsync(userId));
    }

    [Fact]
    public async Task A_second_open_enrolment_code_is_refused_by_the_database()
    {
        // The backstop under the commands' lock: ux_staff_enrolment_codes_open (migration 0045).
        await using var host = Host();
        var (userId, _, _) = await StaffAsync(host);
        await RunCommandAsync(host, StaffFactorVerbs.Issue, userId);
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync("""
            INSERT INTO identity.staff_enrolment_codes (id, user_id, code_hash, expires_at)
            VALUES (@id, @userId, @hash, now() + interval '1 hour')
            """, new { id = Guid.CreateVersion7(), userId, hash = Guid.NewGuid().ToByteArray() }));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
        Assert.Equal("ux_staff_enrolment_codes_open", refused.ConstraintName);
    }

    [Fact]
    public async Task Two_enrolments_at_the_same_moment_make_one_factor()
    {
        // The one open code is what makes enrolments take turns: its row is locked as it is used, so the second
        // finds it used. With one open code per staff member, the factor's unique index is never what refuses.
        await using var host = Host();
        var (userId, phone, token) = await StaffAsync(host);
        var otherToken = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(phone));
        var code = (await RunCommandAsync(host, StaffFactorVerbs.Issue, userId)).EnrolmentCode!;
        // Each session's step-up first, one after the other: only the enrolments race.
        var stepUps = new[]
        {
            await host.GrantStepUpAsync(phone, token, "ADMIN_ACTION"),
            await host.GrantStepUpAsync(phone, otherToken, "ADMIN_ACTION")
        };

        HttpResponseMessage[] answers;
        await using (var gate = await HoldOpenCodeAsync(userId))
        {
            var enrolling = Task.WhenAll(EnrolWithAsync(host, token, stepUps[0], code),
                EnrolWithAsync(host, otherToken, stepUps[1], code));
            await WaitUntilBlockedAsync(2);
            await gate.CommitAsync();
            answers = await enrolling;
        }

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Created);
        var refused = Assert.Single(answers, answer => answer.StatusCode != HttpStatusCode.Created);
        Assert.Equal("enrolment_code_invalid", await AuthTestHost.ErrorCodeOf(refused));
        Assert.Equal(1, await LiveFactorCountAsync(userId));
    }

    [Fact]
    public async Task An_issue_and_an_enrolment_at_the_same_moment_both_finish()
    {
        // The only pair across processes (the worker's command, the API's enrolment), with no deadlock (CS-45). The
        // gate holds the user's row so the command waits for it first; the enrolment then takes the code's row and
        // its factor's foreign-key check waits on the user's row behind the command. A command that locked the user's
        // row FOR UPDATE would then wait on the code's row while the enrolment waits on it: a deadlock (40P01).
        await using var host = Host();
        var (userId, phone, token) = await StaffAsync(host);
        var code = (await RunCommandAsync(host, StaffFactorVerbs.Issue, userId)).EnrolmentCode!;
        var stepUp = await host.GrantStepUpAsync(phone, token, "ADMIN_ACTION");

        StaffFactorCommandResult issued;
        HttpResponseMessage enrolled;
        await using (var gate = await HoldUserAsync(userId))
        {
            var issuing = RunCommandAsync(host, StaffFactorVerbs.Issue, userId);
            await WaitUntilBlockedAsync(1);
            var enrolling = EnrolWithAsync(host, token, stepUp, code);
            await WaitUntilBlockedAsync(2);
            await gate.CommitAsync();
            (issued, enrolled) = (await issuing, await enrolling);
        }

        Assert.True(issued.IsDone, issued.Message);
        Assert.Equal(HttpStatusCode.Created, enrolled.StatusCode);
        Assert.Equal(1, await OpenCodeCountAsync(userId));
        Assert.Equal(1, await LiveFactorCountAsync(userId));
    }

    [Fact]
    public async Task A_reset_and_an_enrolment_at_the_same_moment_both_finish()
    {
        // Both take the user's factor rows before the code rows (CS-45): the staff member has a set-up waiting and a
        // new code, and replaces the set-up while ops reset them. The gate makes the reset wait on the user's row
        // first, as above.
        await using var host = Host();
        var (userId, phone, token) = await StaffAsync(host);
        var first = (await RunCommandAsync(host, StaffFactorVerbs.Issue, userId)).EnrolmentCode!;
        await StartEnrolmentAsync(host, phone, token, first);
        var second = (await RunCommandAsync(host, StaffFactorVerbs.Issue, userId)).EnrolmentCode!;
        var stepUp = await host.GrantStepUpAsync(phone, token, "ADMIN_ACTION");
        var firstSetUp = Assert.Single(await LiveFactorIdsAsync(userId));

        StaffFactorCommandResult reset;
        HttpResponseMessage enrolled;
        await using (var gate = await HoldUserAsync(userId))
        {
            var resetting = RunCommandAsync(host, StaffFactorVerbs.Reset, userId);
            await WaitUntilBlockedAsync(1);
            var enrolling = EnrolWithAsync(host, token, stepUp, second);
            await WaitUntilBlockedAsync(2);
            await gate.CommitAsync();
            (reset, enrolled) = (await resetting, await enrolling);
        }

        Assert.True(reset.IsDone, reset.Message);
        // The enrolment took its code's row before it waited, so it always gets the set-up. Whether the reset's
        // revoke then sees the new set-up depends on which statement starts first; either way at most one is live,
        // and never the first set-up.
        Assert.Equal(HttpStatusCode.Created, enrolled.StatusCode);
        var liveSetUps = await LiveFactorIdsAsync(userId);
        Assert.InRange(liveSetUps.Count, 0, 1);
        Assert.DoesNotContain(firstSetUp, liveSetUps);
        Assert.Equal(1, await OpenCodeCountAsync(userId));
    }

    [Fact]
    public async Task A_refused_command_lets_the_next_one_for_the_user_run()
    {
        // CS-48: a command that returns early (no staff role) has taken the user's lock; it is released with its
        // transaction, so the next command for the user isn't left waiting.
        await using var host = Host();
        var signedIn = await host.SignInWithConsentsAsync(AuthTestHost.NewPhone());
        var userId = UserIdOf(signedIn);

        var refused = await RunCommandAsync(host, StaffFactorVerbs.Revoke, userId);
        Assert.False(refused.IsDone);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, 'MODERATOR')",
                new { id = Guid.CreateVersion7(), userId });
        var issued = await RunCommandAsync(host, StaffFactorVerbs.Issue, userId).WaitAsync(WaitLimit);

        Assert.True(issued.IsDone, issued.Message);
    }

    private static Task<HttpResponseMessage> EnrolWithAsync(AuthTestHost host, string token, string stepUp,
        string enrolmentCode) =>
        host.SendSignedInAsync(HttpMethod.Post, Enrol, token, new { enrolmentCode },
            new Dictionary<string, string> { [MeEndpoints.StepUpTokenHeader] = stepUp });

    private AuthTestHost Host() => new(database, settings: new Dictionary<string, string?>
    {
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500", ["Identity:Otp:VerifyRequestsPerIpPerMinute"] = "500"
    });

    private async Task<(Guid UserId, string Phone, string Token)> StaffAsync(AuthTestHost host)
    {
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInWithConsentsAsync(phone);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, 'MODERATOR')",
            new { id = Guid.CreateVersion7(), userId = UserIdOf(signedIn) });
        return (UserIdOf(signedIn), phone, AuthTestHost.AccessTokenOf(signedIn));
    }

    /// <summary>A transaction holding the user's open code row; commit it to let the waiting calls go.</summary>
    private async Task<LockGate> HoldOpenCodeAsync(Guid userId)
    {
        var connection = await database.DataSource.OpenConnectionAsync();
        var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("""
            SELECT id FROM identity.staff_enrolment_codes WHERE user_id = @userId AND used_at IS NULL FOR UPDATE
            """, new { userId }, transaction);
        return new LockGate(connection, transaction);
    }

    /// <summary>A transaction holding the user's row as the deletion job does; commit it to let the calls go.</summary>
    private async Task<LockGate> HoldUserAsync(Guid userId)
    {
        var connection = await database.DataSource.OpenConnectionAsync();
        var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("SELECT id FROM identity.users WHERE id = @userId FOR UPDATE", new { userId },
            transaction);
        return new LockGate(connection, transaction);
    }

    /// <summary>A held lock and the connection it lives on; disposing releases both, on every path.</summary>
    private sealed class LockGate(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        public Task CommitAsync() => transaction.CommitAsync();

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    /// <summary>Waits until [count] sessions of this database wait on a lock (tests here run one at a time).</summary>
    private async Task WaitUntilBlockedAsync(int count)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var deadline = DateTime.UtcNow + WaitLimit;
        while (await connection.ExecuteScalarAsync<int>("""
                   SELECT count(*) FROM pg_stat_activity
                   WHERE datname = current_database() AND wait_event_type = 'Lock'
                   """) < count)
        {
            Assert.True(DateTime.UtcNow < deadline, $"Fewer than {count} calls waited on a lock.");
            await Task.Delay(20);
        }
    }

    private async Task<int> OpenCodeCountAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM identity.staff_enrolment_codes WHERE user_id = @userId AND used_at IS NULL",
            new { userId });
    }

    private async Task<int> LiveFactorCountAsync(Guid userId) => (await LiveFactorIdsAsync(userId)).Count;

    private async Task<List<Guid>> LiveFactorIdsAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<Guid>("""
            SELECT id FROM identity.staff_factors WHERE user_id = @userId AND status IN ('PENDING', 'ACTIVE')
            """, new { userId })).ToList();
    }
}
