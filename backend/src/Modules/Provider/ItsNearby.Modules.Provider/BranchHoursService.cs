using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>An API-40.10 PUT: who, which branch, the version they read, and the whole weekly schedule.</summary>
public sealed record BranchHoursUpdate(BranchVersionedWrite Write, SetBranchHoursRequest Request);

/// <summary>What the hours, special-hours and live-status services need besides their stores (CS-13).</summary>
public sealed record BranchScheduleDependencies(IIdGenerator Ids, IClock Clock, ProviderDashboardOptions Options,
    BranchRecorders Recorders);

/// <summary>
/// A branch's weekly hours (API-40.10; ST-053 design §14, architect F1, F3, F10; DEC-054 items 4 and 6). The
/// permission is checked first on a short read (API-04.2), then the body (S-6: its size before anything else), then,
/// in one transaction, the business <c>FOR SHARE</c> and the branch <c>FOR NO KEY UPDATE</c> (CS-45), the permission
/// and version again, and every row of every kind replaced. The branch is touched, so its version and "last updated"
/// move; a published branch sends <c>BranchUpdated</c> naming <c>hours</c>, and Search rewrites its open-now row
/// from that event (architect F1: never in the request). One audit row with counts and kinds, never the times.
/// </summary>
public sealed class BranchHoursService(IDbConnectionFactory database, BranchAccess access, BranchService branches,
    BranchScheduleDependencies dependencies)
{
    public async Task<Result<ProviderBranchDto>> SetAsync(BranchHoursUpdate update, CancellationToken ct)
    {
        BranchRow? current;
        await using (var reading = await database.OpenAsync(ct))
            current = await access.ReadAllowedAsync(reading, update.Write.Caller, update.Write.BranchId,
                ProviderPermissions.BranchHoursEdit, ct);
        if (current is null) return Result<ProviderBranchDto>.Fail(ProviderErrors.BranchNotFound);
        var intervals = BranchHoursRules.Check(update.Request, dependencies.Options.Hours.MaxIntervalsPerBranch);
        if (!intervals.IsSuccess) return Result<ProviderBranchDto>.Fail(intervals.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await access.LockAsync(connection, transaction,
            BranchLockRequest.Shared(update.Write, current.BusinessId, ProviderPermissions.BranchHoursEdit), ct);
        if (!locked.IsSuccess) return Result<ProviderBranchDto>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, update.Write.BranchId, update.Write.Caller);
        var previousCount = await ReplaceAsync(write, intervals.Value, ct);
        var version = await BranchRows.TouchAsync(write, null, ct);
        var recorders = dependencies.Recorders;
        if (locked.Value.Branch.IsPublished)
            await recorders.Events.WriteUpdatedAsync(write, new BranchChange(locked.Value.Business.Id,
                [BranchChangedFields.Hours], locked.Value.Branch.Status, version), ct);
        await AuditAsync(write, locked.Value.Business.Id, new
        {
            from = previousCount,
            to = intervals.Value.Count,
            kind = intervals.Value.Select(interval => interval.ScheduleKind).Distinct().Order(StringComparer.Ordinal)
                .ToArray()
        }, ct);
        // Read in the write's transaction, so the schedule and the version are of one moment (developer notes ST-053).
        var saved = await branches.ReadDtoAsync(connection, write.BranchId, ct);
        await transaction.CommitAsync(ct);
        return Result<ProviderBranchDto>.Ok(saved);
    }

    /// <summary>
    /// Every row of the branch out, the new ones in, in one statement each; returns how many there were.
    /// </summary>
    private async Task<int> ReplaceAsync(BranchWrite write, IReadOnlyList<CheckedInterval> intervals,
        CancellationToken ct)
    {
        var previousCount = await write.Connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM provider.branch_hours WHERE branch_id = @branchId", new { branchId = write.BranchId },
            write.Transaction, cancellationToken: ct));
        await write.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.branch_hours (id, branch_id, schedule_kind, day_of_week, opens_at, closes_at)
            SELECT rows.id, @branchId, rows.kind, rows.day::smallint, rows.opens::time, rows.closes::time
            FROM unnest(@ids, @kinds, @days, @opens, @closes) AS rows(id, kind, day, opens, closes)
            """, new
        {
            branchId = write.BranchId,
            ids = intervals.Select(_ => dependencies.Ids.NewId()).ToArray(),
            kinds = intervals.Select(interval => interval.ScheduleKind).ToArray(),
            days = intervals.Select(interval => interval.DayOfWeek).ToArray(),
            opens = intervals.Select(interval => interval.OpensAt).ToArray(),
            closes = intervals.Select(interval => interval.ClosesAt).ToArray()
        }, write.Transaction, cancellationToken: ct));
        return previousCount;
    }

    private Task AuditAsync(BranchWrite write, Guid businessId, object diff, CancellationToken ct) =>
        BranchScheduleAudit.WriteAsync(dependencies.Recorders, write, new BranchAudit(AuditActions.BranchHoursChanged,
            businessId, diff), ct);
}

/// <summary>One audit row of a branch's schedule write (DEC-054 item 4): the action, the business, the diff.</summary>
public sealed record BranchAudit(string Action, Guid BusinessId, object Diff);

/// <summary>
/// The audit row of an hours or special-hours write (security review ST-053 S-8): GENERAL, about the branch, in the
/// write's transaction (ARC-05), with counts, kinds and codes only.
/// </summary>
public static class BranchScheduleAudit
{
    public static Task WriteAsync(BranchRecorders recorders, BranchWrite write, BranchAudit audit,
        CancellationToken ct) =>
        recorders.Audit.WriteAsync(write.Connection, write.Transaction, new AuditEntry(audit.Action,
            AuditCategories.General, AuditTargets.Branch, write.BranchId, recorders.Actors.CurrentUser(write.Caller),
            recorders.Actors.CurrentCorrelationId())
        {
            BusinessId = audit.BusinessId, BranchId = write.BranchId, Diff = audit.Diff
        }, ct);
}
