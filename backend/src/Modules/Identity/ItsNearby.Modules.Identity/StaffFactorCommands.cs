using System.Text.RegularExpressions;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Identity;

/// <summary>A command's answer: the enrolment code to hand over (shown once), or why nothing was done.</summary>
public sealed record StaffFactorCommandResult(bool IsDone, string Message, string? EnrolmentCode = null);

/// <summary>
/// The ops step for staff factors until API-90.15 exists (design ST-091 §5 and §10, DEC-040, security review S-1 and
/// S-5), run as <c>ItsNearby.Worker staff-factor issue|revoke|reset &lt;userId&gt; &lt;reasonCode&gt; [--force]</c>.
/// Issue makes a one-time enrolment code for a staff member; revoke ends their factor (and so their staff access);
/// reset does both. Each runs in one transaction with its audit row, as SYSTEM with a required reason code.
/// </summary>
public sealed class StaffFactorCommands(IDbConnectionFactory database, SecretHasher hasher, IAuditLog audit,
    StaffFactorCommandDependencies dependencies)
{
    public async Task<StaffFactorCommandResult> RunAsync(StaffFactorCommand command, CancellationToken ct)
    {
        if (!StaffFactorCommand.IsReasonCode(command.ReasonCode))
            return new(false, "The reason code must be an upper-case code, such as LOST_DEVICE.");
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        // Every command for a user takes the user's row lock first, so two run at the same moment take turns: "one
        // open code per staff member" and the revoke checks can't interleave (CS-46). NO KEY UPDATE, weaker than
        // the deletion job's FOR UPDATE on purpose: it still conflicts with itself and with that job, but not with
        // the KEY SHARE lock a foreign-key check takes, so an enrolment inserting its factor isn't blocked (CS-45).
        await LockUserAsync(scope, command.UserId, ct);
        if (!await HoldsStaffRoleAsync(scope, command.UserId, ct))
            return new(false, "That user holds no active MODERATOR or PLATFORM_ADMIN role.");

        var isRevoking = command.Verb is StaffFactorVerbs.Revoke or StaffFactorVerbs.Reset;
        if (isRevoking && !command.IsForced && await IsLastAdminFactorAsync(scope, command.UserId, ct))
            return new(false, "This is the last Platform Admin with an authenticator; add --force to revoke it.");
        // One operator action is one event in the audit log (OPS-01.1): its rows share a correlation id.
        var correlationId = dependencies.Ids.NewId();
        if (isRevoking) await RevokeAsync(scope, command, correlationId, ct);
        string? code = null;
        if (command.Verb is StaffFactorVerbs.Issue or StaffFactorVerbs.Reset)
            code = await IssueAsync(scope, command, correlationId, ct);
        await transaction.CommitAsync(ct);
        return new(true, $"{command.Verb} done for {command.UserId}.", code);
    }

    private async Task RevokeAsync(DbScope scope, StaffFactorCommand command, Guid correlationId,
        CancellationToken ct)
    {
        var revoked = await scope.Connection.QueryAsync<Guid>(new CommandDefinition("""
            UPDATE identity.staff_factors SET status = 'REVOKED', revoked_at = @now
            WHERE user_id = @UserId AND status IN ('PENDING', 'ACTIVE')
            RETURNING id
            """, new { command.UserId, now = dependencies.Clock.UtcNow }, scope.Transaction, cancellationToken: ct));
        // Staff access ends now on every session, not only once the 12 hours run out.
        await scope.Connection.ExecuteAsync(new CommandDefinition(
            "UPDATE identity.sessions SET staff_verified_at = NULL WHERE user_id = @UserId",
            new { command.UserId }, scope.Transaction, cancellationToken: ct));
        // What its codes bought and nobody spent yet ends with it (ST-081 security review R-5).
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM identity.step_up_grants grants USING identity.sessions session
            WHERE grants.session_id = session.id AND session.user_id = @UserId AND grants.purpose = @purpose
            """, new { command.UserId, purpose = StepUpPurposes.StaffEnforcement }, scope.Transaction,
            cancellationToken: ct));
        foreach (var factorId in revoked)
            await WriteAsync(scope, new AuditEntry(AuditActions.StaffFactorRevoked, AuditCategories.Security,
                AuditTargets.StaffFactor, factorId, AuditActor.System, correlationId)
            {
                ReasonCode = command.ReasonCode,
                Diff = new { kind = StaffFactorAudit.TotpKind, forced = command.IsForced }
            }, ct);
    }

    private async Task<string> IssueAsync(DbScope scope, StaffFactorCommand command, Guid correlationId,
        CancellationToken ct)
    {
        var code = StaffEnrolmentCodes.New();
        var codeId = dependencies.Ids.NewId();
        var now = dependencies.Clock.UtcNow;
        // One open code per staff member: issuing again ends the earlier one.
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.staff_enrolment_codes SET used_at = @now WHERE user_id = @UserId AND used_at IS NULL;
            INSERT INTO identity.staff_enrolment_codes (id, user_id, code_hash, expires_at)
            VALUES (@codeId, @UserId, @hash, @expiresAt);
            """, new
        {
            now, command.UserId, codeId, hash = hasher.HashEnrolmentCode(code),
            expiresAt = now.AddHours(dependencies.Options.EnrolmentCodeHours)
        }, scope.Transaction, cancellationToken: ct));
        await WriteAsync(scope, new AuditEntry(AuditActions.StaffEnrolmentCodeIssued, AuditCategories.Security,
            AuditTargets.User, command.UserId, AuditActor.System, correlationId)
        {
            ReasonCode = command.ReasonCode
        }, ct);
        return code;
    }

    private static Task LockUserAsync(DbScope scope, Guid userId, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition(
            "SELECT id FROM identity.users WHERE id = @userId FOR NO KEY UPDATE",
            new { userId }, scope.Transaction, cancellationToken: ct));

    private static Task<bool> HoldsStaffRoleAsync(DbScope scope, Guid userId, CancellationToken ct) =>
        scope.Connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM identity.role_assignments
                           WHERE user_id = @userId AND status = 'ACTIVE' AND role = ANY(@roles))
            """, new { userId, roles = new[] { StaffAccess.Moderator, StaffAccess.PlatformAdmin } },
            scope.Transaction, cancellationToken: ct));

    /// <summary>
    /// S-5: true when the user is a Platform Admin with an ACTIVE factor and no other Platform Admin has one. The
    /// admins' factor rows are locked, so two revokes at once can't both pass.
    /// </summary>
    private static async Task<bool> IsLastAdminFactorAsync(DbScope scope, Guid userId, CancellationToken ct)
    {
        var admins = (await scope.Connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT factor.user_id FROM identity.staff_factors factor
            JOIN identity.role_assignments assignment
              ON assignment.user_id = factor.user_id AND assignment.status = 'ACTIVE' AND assignment.role = @admin
            WHERE factor.status = 'ACTIVE'
            ORDER BY factor.id
            FOR UPDATE OF factor
            """, new { admin = StaffAccess.PlatformAdmin }, scope.Transaction, cancellationToken: ct))).ToList();
        return admins.Contains(userId) && admins.Distinct().Count() == 1;
    }

    private Task WriteAsync(DbScope scope, AuditEntry entry, CancellationToken ct) =>
        audit.WriteAsync(scope.Connection, scope.Transaction, entry, ct);
}

public sealed record StaffFactorCommandDependencies(IClock Clock, IIdGenerator Ids, StaffFactorOptions Options);

public static class StaffFactorVerbs
{
    public const string Issue = "issue";
    public const string Revoke = "revoke";
    public const string Reset = "reset";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.Ordinal) { Issue, Revoke, Reset };
}

/// <summary>One parsed command line.</summary>
public sealed partial record StaffFactorCommand(string Verb, Guid UserId, string ReasonCode, bool IsForced)
{
    public const string Name = "staff-factor";
    public const string Usage = "staff-factor issue|revoke|reset <userId> <REASON_CODE> [--force]";

    /// <summary>The audit writer's code rule (OPS-01.1), checked here so a bad code fails before any change.</summary>
    public static bool IsReasonCode(string value) => ReasonCodeRegex().IsMatch(value);

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,63}$")]
    private static partial Regex ReasonCodeRegex();

    /// <summary>The command in <paramref name="args"/> (after the program name), or null when it isn't one.</summary>
    public static StaffFactorCommand? Parse(IReadOnlyList<string> args)
    {
        if (args.Count is < 4 or > 5 || args[0] != Name || !StaffFactorVerbs.All.Contains(args[1])) return null;
        if (!Guid.TryParse(args[2], out var userId)) return null;
        var isForced = args.Count == 5 && args[4] == "--force";
        if (args.Count == 5 && !isForced) return null;
        return new StaffFactorCommand(args[1], userId, args[3], isForced);
    }
}

/// <summary>The worker's command line for <see cref="StaffFactorCommands"/>: prints, gives the exit code.</summary>
public static class StaffFactorCli
{
    public static bool IsCommand(IReadOnlyList<string> args) => args.Count > 0 && args[0] == StaffFactorCommand.Name;

    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output,
        CancellationToken ct)
    {
        var command = StaffFactorCommand.Parse(args);
        if (command is null)
        {
            await output.WriteLineAsync($"Usage: {StaffFactorCommand.Usage}");
            return 2;
        }
        StaffFactorCommandResult result;
        try
        {
            result = await services.GetRequiredService<StaffFactorCommands>().RunAsync(command, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The transaction rolled back with the cancellation; 130 is a shell's exit code for Ctrl+C.
            await output.WriteLineAsync("Cancelled: nothing changed.");
            return CancelledExitCode;
        }
        await output.WriteLineAsync(result.Message);
        // S-3: the code is shown once, here, for the operator to hand over out of band; it is stored only hashed.
        if (result.EnrolmentCode is { } code) await output.WriteLineAsync($"Enrolment code (valid once): {code}");
        return result.IsDone ? 0 : 1;
    }

    public const int CancelledExitCode = 130;
}
