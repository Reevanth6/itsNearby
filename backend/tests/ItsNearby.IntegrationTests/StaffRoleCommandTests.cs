using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.StaffFactorSteps;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 slice 2b (design §9 Q4): the worker's <c>staff-role</c> command grants and revokes MODERATOR and
/// PLATFORM_ADMIN with an audit row, as SYSTEM with a reason code, and won't revoke the last Platform Admin
/// without --force.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffRoleCommandTests(PostgresFixture database)
{
    [Fact]
    public async Task A_grant_and_a_revoke_are_audited_as_system()
    {
        await using var host = new AuthTestHost(database);
        var userId = UserIdOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));
        await using var services = Services();
        var output = new StringWriter();

        var granted = await RunAsync(services, output, "grant", userId, "MODERATOR", "NEW_MODERATOR");
        var again = await RunAsync(services, output, "grant", userId, "MODERATOR", "NEW_MODERATOR");
        var revoked = await RunAsync(services, output, "revoke", userId, "MODERATOR", "LEFT_TEAM");
        var revokedAgain = await RunAsync(services, output, "revoke", userId, "MODERATOR", "LEFT_TEAM");

        Assert.Equal((0, 1, 0, 1), (granted, again, revoked, revokedAgain));
        Assert.Contains("already holds MODERATOR", output.ToString());
        Assert.Contains("holds no active MODERATOR", output.ToString());
        Assert.Equal(["ROLE_GRANTED SECURITY SYSTEM", "ROLE_REVOKED SECURITY SYSTEM"],
            await TestAudit.RowsAboutAsync(database.DataSource, userId.ToString()));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal("REVOKED|LEFT_TEAM", await connection.ExecuteScalarAsync<string>(
            "SELECT status || '|' || revoke_reason FROM identity.role_assignments WHERE user_id = @userId",
            new { userId }));
    }

    [Fact]
    public async Task Bad_input_and_accounts_that_cant_hold_a_role_change_nothing()
    {
        await using var host = new AuthTestHost(database);
        var closing = UserIdOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE identity.users SET status = 'DELETION_PENDING' WHERE id = @closing",
                new { closing });
        await using var services = Services();
        var output = new StringWriter();

        var codes = new[]
        {
            await RunAsync(services, output, "grant", closing, "MODERATOR", "NEW_MODERATOR"),
            await RunAsync(services, output, "grant", Guid.CreateVersion7(), "MODERATOR", "NEW_MODERATOR"),
            await RunAsync(services, output, "grant", closing, "MODERATOR", "new moderator"),
            await StaffRoleCli.RunAsync(services, ["staff-role", "grant", closing.ToString(), "OWNER", "X"], output,
                CancellationToken.None),
            await StaffRoleCli.RunAsync(services, ["staff-role", "promote", closing.ToString(), "MODERATOR", "X"],
                output, CancellationToken.None),
            await StaffRoleCli.RunAsync(services, ["staff-role", "grant", "me", "MODERATOR", "X"], output,
                CancellationToken.None),
            await StaffRoleCli.RunAsync(services, ["staff-role", "grant", closing.ToString(), "MODERATOR", "X", "-f"],
                output, CancellationToken.None),
            await StaffRoleCli.RunAsync(services, ["staff-role"], output, CancellationToken.None),
            await RunAsync(services, output, "revoke", closing, "PLATFORM_ADMIN", "LEFT_TEAM")
        };

        Assert.Equal([1, 1, 1, 2, 2, 2, 2, 2, 1], codes);
        Assert.Null(StaffRoleCommand.Parse(["staff-factor", "grant", closing.ToString(), "MODERATOR", "X"]));
        Assert.Null(StaffRoleCommand.Parse(["staff-role", "grant", "a", "b", "c", "d", "e"]));
        Assert.Contains("The account is DELETION_PENDING", output.ToString());
        Assert.Contains("No user has that id.", output.ToString());
        Assert.Contains("Usage: " + StaffRoleCommand.Usage, output.ToString());
        Assert.Empty(await TestAudit.RowsAboutAsync(database.DataSource, closing.ToString()));
        Assert.True(StaffRoleCli.IsCommand(["staff-role"]));
        Assert.False(StaffRoleCli.IsCommand([]));
    }

    [Fact]
    public async Task The_last_platform_admin_is_revoked_only_with_force()
    {
        await using var host = new AuthTestHost(database);
        var adminId = UserIdOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));
        await using var services = Services();
        var output = new StringWriter();
        await RunAsync(services, output, "grant", adminId, "PLATFORM_ADMIN", "FIRST_ADMIN");
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                UPDATE identity.role_assignments SET status = 'REVOKED'
                WHERE role = 'PLATFORM_ADMIN' AND status = 'ACTIVE' AND user_id <> @adminId
                """, new { adminId });

        var refused = await RunAsync(services, output, "revoke", adminId, "PLATFORM_ADMIN", "LEFT_TEAM");
        var forced = await StaffRoleCli.RunAsync(services,
            ["staff-role", "revoke", adminId.ToString(), "PLATFORM_ADMIN", "LEFT_TEAM", "--force"], output,
            CancellationToken.None);

        Assert.Equal((1, 0), (refused, forced));
        Assert.Contains("add --force", output.ToString());
    }

    [Fact]
    public async Task A_cancelled_command_changes_nothing()
    {
        await using var host = new AuthTestHost(database);
        var userId = UserIdOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));
        await using var services = Services();
        var output = new StringWriter();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var exitCode = await StaffRoleCli.RunAsync(services,
            ["staff-role", "grant", userId.ToString(), "MODERATOR", "NEW_MODERATOR"], output, cancelled.Token);

        Assert.Equal(StaffFactorCli.CancelledExitCode, exitCode);
        Assert.Empty(await TestAudit.RowsAboutAsync(database.DataSource, userId.ToString()));
    }

    private static Task<int> RunAsync(IServiceProvider services, TextWriter output, string verb, Guid userId,
        string role, string reasonCode) =>
        StaffRoleCli.RunAsync(services, ["staff-role", verb, userId.ToString(), role, reasonCode], output,
            CancellationToken.None);

    /// <summary>The worker's services for the command, as Program registers them.</summary>
    private ServiceProvider Services() => new ServiceCollection()
        .AddSingleton<IDbConnectionFactory>(new NpgsqlConnectionFactory(database.DataSource))
        .AddSingleton<IIdGenerator, UuidV7Generator>()
        .AddSingleton(TestAudit.Log)
        .AddSingleton<StaffRoleCommands>()
        .BuildServiceProvider();
}
