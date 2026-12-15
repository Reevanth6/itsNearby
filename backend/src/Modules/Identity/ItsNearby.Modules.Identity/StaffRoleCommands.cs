using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Identity;

/// <summary>A staff-role command's answer: done, or why nothing was done.</summary>
public sealed record StaffRoleCommandResult(bool IsDone, string Message);

/// <summary>
/// ST-052 design §9 Q4: the ops step that makes or ends a staff member until the admin console manages roles,
/// run as <c>ItsNearby.Worker staff-role grant|revoke &lt;userId&gt; MODERATOR|PLATFORM_ADMIN &lt;REASON_CODE&gt;
/// [--force]</c>. It replaces the SQL step, which wrote no audit: each command runs in one transaction with its
/// <c>ROLE_GRANTED</c> or <c>ROLE_REVOKED</c> row, as SYSTEM with a required reason code (01 §4.3, OPS-01.1), the
/// rules of <c>staff-factor</c>.
/// </summary>
public sealed class StaffRoleCommands(IDbConnectionFactory database, IAuditLog audit, IIdGenerator ids)
{
    public async Task<StaffRoleCommandResult> RunAsync(StaffRoleCommand command, CancellationToken ct)
    {
        if (!StaffFactorCommand.IsReasonCode(command.ReasonCode))
            return new(false, "The reason code must be an upper-case code, such as NEW_MODERATOR.");
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        // The user's row first, as staff-factor does: two commands for one user take turns (CS-46).
        var status = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT status FROM identity.users WHERE id = @UserId FOR NO KEY UPDATE", command, transaction,
            cancellationToken: ct));
        if (status is null) return new(false, "No user has that id.");
        var result = command.Verb == StaffRoleVerbs.Grant
            ? await GrantAsync(scope, command, status, ct)
            : await RevokeAsync(scope, command, ct);
        if (result.IsDone) await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<StaffRoleCommandResult> GrantAsync(DbScope scope, StaffRoleCommand command, string status,
        CancellationToken ct)
    {
        if (status != "ACTIVE") return new(false, $"The account is {status}; only an ACTIVE account is given a role.");
        var assignmentId = ids.NewId();
        var granted = await scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.role_assignments (id, user_id, role, granted_reason)
            VALUES (@assignmentId, @UserId, @Role, @ReasonCode)
            ON CONFLICT (user_id, role, coalesce(business_id, '00000000-0000-0000-0000-000000000000'::uuid),
                         coalesce(branch_id, '00000000-0000-0000-0000-000000000000'::uuid))
              WHERE status = 'ACTIVE'
            DO NOTHING
            """, new { assignmentId, command.UserId, command.Role, command.ReasonCode }, scope.Transaction,
            cancellationToken: ct));
        if (granted == 0) return new(false, $"{command.UserId} already holds {command.Role}.");
        await WriteAsync(scope, AuditActions.RoleGranted, command, new { role = command.Role }, ct);
        return new(true,
            $"{command.Role} granted to {command.UserId}. Issue them a staff-factor code to enrol with.");
    }

    private async Task<StaffRoleCommandResult> RevokeAsync(DbScope scope, StaffRoleCommand command,
        CancellationToken ct)
    {
        var isAdminRole = command.Role == StaffAccess.PlatformAdmin;
        if (isAdminRole && !command.IsForced && await IsLastAdminAsync(scope, command, ct))
            return new(false, "This is the last Platform Admin; add --force to revoke it.");
        // ck_scope keeps staff roles unscoped; the scope columns are named to match the grant's key.
        var revoked = await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.role_assignments
            SET status = 'REVOKED', revoked_at = now(), revoke_reason = @ReasonCode
            WHERE user_id = @UserId AND role = @Role AND status = 'ACTIVE' AND business_id IS NULL
              AND branch_id IS NULL
            """, command, scope.Transaction, cancellationToken: ct));
        if (revoked == 0) return new(false, $"{command.UserId} holds no active {command.Role}.");
        await WriteAsync(scope, AuditActions.RoleRevoked, command,
            new { role = command.Role, forced = command.IsForced }, ct);
        return new(true, $"{command.Role} revoked from {command.UserId}.");
    }

    /// <summary>
    /// Security review ST-091 S-5's rule for roles: the admins' role rows are locked, so two revokes at once can't
    /// both pass and leave no Platform Admin.
    /// </summary>
    private static async Task<bool> IsLastAdminAsync(DbScope scope, StaffRoleCommand command, CancellationToken ct)
    {
        var admins = (await scope.Connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT user_id FROM identity.role_assignments
            WHERE role = @admin AND status = 'ACTIVE'
            ORDER BY id
            FOR UPDATE
            """, new { admin = StaffAccess.PlatformAdmin }, scope.Transaction, cancellationToken: ct))).ToList();
        // Only this user holds an active Platform Admin row (ux_role_scoped_active allows one per user).
        return admins.Contains(command.UserId) && admins.All(adminId => adminId == command.UserId);
    }

    private Task WriteAsync(DbScope scope, string action, StaffRoleCommand command, object diff,
        CancellationToken ct) =>
        audit.WriteAsync(scope.Connection, scope.Transaction, new AuditEntry(action, AuditCategories.Security,
            AuditTargets.User, command.UserId, AuditActor.System, ids.NewId())
        {
            ReasonCode = command.ReasonCode, Diff = diff
        }, ct);
}

public static class StaffRoleVerbs
{
    public const string Grant = "grant";
    public const string Revoke = "revoke";
}

/// <summary>One parsed <c>staff-role</c> command line.</summary>
public sealed record StaffRoleCommand(string Verb, Guid UserId, string Role, string ReasonCode, bool IsForced)
{
    public const string Name = "staff-role";
    public const string Usage =
        "staff-role grant|revoke <userId> MODERATOR|PLATFORM_ADMIN <REASON_CODE> [--force]"
        + " (PLATFORM_ADMIN revoke only)";

    /// <summary>
    /// The command in <paramref name="args"/> (after the program name), or null when it isn't one. <c>--force</c>
    /// is taken only where it overrides something, a Platform Admin revoke, so the audit's <c>forced</c> never
    /// suggests an override that didn't happen (OPS-01.1).
    /// </summary>
    public static StaffRoleCommand? Parse(IReadOnlyList<string> args)
    {
        if (args.Count is < 5 or > 6 || args[0] != Name) return null;
        if (args[1] is not (StaffRoleVerbs.Grant or StaffRoleVerbs.Revoke)) return null;
        if (!Guid.TryParse(args[2], out var userId)) return null;
        if (args[3] is not (StaffAccess.Moderator or StaffAccess.PlatformAdmin)) return null;
        var isForced = args.Count == 6 && args[5] == "--force";
        if (args.Count == 6 && !isForced) return null;
        if (isForced && (args[1] != StaffRoleVerbs.Revoke || args[3] != StaffAccess.PlatformAdmin)) return null;
        return new StaffRoleCommand(args[1], userId, args[3], args[4], isForced);
    }
}

/// <summary>The worker's command line for <see cref="StaffRoleCommands"/>: prints, gives the exit code.</summary>
public static class StaffRoleCli
{
    public static bool IsCommand(IReadOnlyList<string> args) => args.Count > 0 && args[0] == StaffRoleCommand.Name;

    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output,
        CancellationToken ct)
    {
        if (StaffRoleCommand.Parse(args) is not { } command)
        {
            await output.WriteLineAsync($"Usage: {StaffRoleCommand.Usage}");
            return 2;
        }
        StaffRoleCommandResult result;
        try
        {
            result = await services.GetRequiredService<StaffRoleCommands>().RunAsync(command, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await output.WriteLineAsync("Cancelled: nothing changed.");
            return StaffFactorCli.CancelledExitCode;
        }
        await output.WriteLineAsync(result.Message);
        return result.IsDone ? 0 : 1;
    }
}
