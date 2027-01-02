using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>Who changes which branch's special hours (API-40.11): no version is named (architect §10 q5).</summary>
public sealed record SpecialHoursTarget(Guid Caller, Guid BranchId);

/// <summary>API-40.11 POST's answer: the row, and the branch's new version (the ETag).</summary>
public sealed record SpecialHoursAdded(ProviderSpecialHoursDto Row, int Version);

/// <summary>What a special-hours write did, for its audit row (<c>status</c>).</summary>
public static class SpecialHoursChanges
{
    public const string Created = "CREATED";
    public const string Ended = "ENDED";
    public const string Deleted = "DELETED";
}

/// <summary>
/// A branch's holidays, closures and special hours (API-40.11; ST-053 design §14, architect F12, F13; DEC-054 items 4
/// to 6; security review ST-053 S-2, S-5, S-6). Each write checks the permission on a short read, then the request,
/// then locks the business <c>FOR SHARE</c> and the branch <c>FOR NO KEY UPDATE</c> (CS-45) and checks again. The row
/// limit and the overlap check run under the branch lock, so two adds can't both pass them (F12). A row is found by
/// its id <em>and</em> the path's branch: another branch's row is the same 404 (S-2). A row that has started can be
/// ended early (it keeps the days before today as history), one that hasn't is deleted, one wholly past stays (409).
/// The branch is touched, a published one sends <c>BranchUpdated</c> naming <c>specialHours</c>, and the audit row
/// names the change and the kind, never the note.
/// </summary>
public sealed class SpecialHoursService(IDbConnectionFactory database, BranchAccess access,
    BranchScheduleDependencies dependencies)
{
    /// <summary>One body for every miss on the delete route: a branch, or a row of this branch (S-2).</summary>
    public static readonly Error NotFound = new(ErrorCodes.NotFound, "No such branch or special hours.",
        StatusCodes.Status404NotFound);

    public async Task<Result<SpecialHoursAdded>> AddAsync(SpecialHoursTarget target, AddSpecialHoursRequest request,
        CancellationToken ct)
    {
        var businessId = await AllowedBusinessAsync(target, ct);
        if (businessId is null) return Result<SpecialHoursAdded>.Fail(ProviderErrors.BranchNotFound);
        var today = OpeningHours.LocalDate(dependencies.Clock.UtcNow);
        var checkedRow = SpecialHoursRules.Check(request, today, dependencies.Options.SpecialHours.MaxDaysAhead);
        if (!checkedRow.IsSuccess) return Result<SpecialHoursAdded>.Fail(checkedRow.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await access.LockAnyVersionAsync(connection, transaction, LockOf(target, businessId.Value), ct);
        if (!locked.IsSuccess) return Result<SpecialHoursAdded>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, target.BranchId, target.Caller);
        var refusal = await RefusalAsync(write, checkedRow.Value, today, ct);
        if (refusal is not null) return Result<SpecialHoursAdded>.Fail(refusal);
        var row = await InsertAsync(write, checkedRow.Value, ct);
        var version = await RecordAsync(write, locked.Value, new BranchAudit(AuditActions.SpecialHoursChanged,
            locked.Value.Business.Id, new { status = SpecialHoursChanges.Created, kind = row.Kind }), ct);
        await transaction.CommitAsync(ct);
        return Result<SpecialHoursAdded>.Ok(new SpecialHoursAdded(row, version));
    }

    /// <summary>API-40.11 DELETE: the branch's new version, or the refusal.</summary>
    public async Task<Result<int>> RemoveAsync(SpecialHoursTarget target, Guid specialHoursId, CancellationToken ct)
    {
        var businessId = await AllowedBusinessAsync(target, ct);
        if (businessId is null) return Result<int>.Fail(NotFound);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await access.LockAnyVersionAsync(connection, transaction, LockOf(target, businessId.Value), ct);
        // A 404 is this endpoint's own, the same for a missing branch and missing special hours; any other refusal
        // (a suspension) is said as it came.
        if (!locked.IsSuccess)
            return Result<int>.Fail(locked.Error.Code == ErrorCodes.NotFound ? NotFound : locked.Error);
        var write = new BranchWrite(connection, transaction, target.BranchId, target.Caller);
        var row = await connection.QuerySingleOrDefaultAsync<SpecialHoursRow>(new CommandDefinition("""
            SELECT id, date_from AS dateFrom, date_to AS dateTo, kind FROM provider.branch_special_hours
            WHERE id = @specialHoursId AND branch_id = @branchId
            """, new { specialHoursId, branchId = target.BranchId }, transaction, cancellationToken: ct));
        if (row is null) return Result<int>.Fail(NotFound);
        var today = OpeningHours.LocalDate(dependencies.Clock.UtcNow);
        if (row.DateTo < today) return Result<int>.Fail(PastRow);
        var change = await EndOrDeleteAsync(write, row, today, ct);
        var version = await RecordAsync(write, locked.Value, new BranchAudit(AuditActions.SpecialHoursChanged,
            locked.Value.Business.Id, new { status = change, kind = row.Kind }), ct);
        await transaction.CommitAsync(ct);
        return Result<int>.Ok(version);
    }

    private static readonly Error PastRow = new(ErrorCodes.Conflict,
        "These special hours are over; past rows stay as the branch's history.", StatusCodes.Status409Conflict);

    /// <summary>
    /// The first check, on a short unlocked read (API-04.2): the branch's business, or null for a 404.
    /// </summary>
    private async Task<Guid?> AllowedBusinessAsync(SpecialHoursTarget target, CancellationToken ct)
    {
        await using var reading = await database.OpenAsync(ct);
        return (await access.ReadAllowedAsync(reading, target.Caller, target.BranchId,
            ProviderPermissions.BranchHoursEdit, ct))?.BusinessId;
    }

    private static BranchLockTarget LockOf(SpecialHoursTarget target, Guid businessId) =>
        BranchLockTarget.Shared(target.Caller, target.BranchId, businessId, ProviderPermissions.BranchHoursEdit);

    /// <summary>
    /// DEC-054 item 6: at most <c>MaxFutureRows</c> rows ending today or later; and no two rows of a branch share a
    /// date (F12: a holiday and a special opening on one day is ambiguous). Both under the branch lock.
    /// </summary>
    private async Task<Error?> RefusalAsync(BranchWrite write, CheckedSpecialHours row, DateOnly today,
        CancellationToken ct)
    {
        var maxFutureRows = dependencies.Options.SpecialHours.MaxFutureRows;
        await using var facts = await write.Connection.QueryMultipleAsync(new CommandDefinition("""
            SELECT count(*)::int FROM provider.branch_special_hours
            WHERE branch_id = @branchId AND date_to >= @today::date;

            SELECT date_from AS dateFrom, date_to AS dateTo FROM provider.branch_special_hours
            WHERE branch_id = @branchId AND date_from <= @dateTo::date AND date_to >= @dateFrom::date
            ORDER BY date_from, id
            LIMIT 1;
            """, new
        {
            branchId = write.BranchId,
            today = today.ToDateTime(TimeOnly.MinValue),
            dateFrom = row.DateFrom.ToDateTime(TimeOnly.MinValue),
            dateTo = row.DateTo.ToDateTime(TimeOnly.MinValue)
        }, write.Transaction, cancellationToken: ct));
        if (await facts.ReadSingleAsync<int>() >= maxFutureRows)
            return new Error("special_hours_limit_reached",
                $"A branch can have up to {maxFutureRows} current and future special-hours entries. Delete one to "
                + "add another.", StatusCodes.Status422UnprocessableEntity);
        var overlapping = await facts.ReadSingleOrDefaultAsync<DateRange>();
        return overlapping is null
            ? null
            : new Error(ErrorCodes.Conflict, "These dates overlap special hours the branch already has.",
                StatusCodes.Status409Conflict)
            {
                Errors =
                [
                    new FieldError("dateFrom", "overlap",
                        $"Overlaps {overlapping.DateFrom:yyyy-MM-dd} to {overlapping.DateTo:yyyy-MM-dd}.")
                ]
            };
    }

    private async Task<ProviderSpecialHoursDto> InsertAsync(BranchWrite write, CheckedSpecialHours row,
        CancellationToken ct)
    {
        var id = dependencies.Ids.NewId();
        await write.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.branch_special_hours (id, branch_id, date_from, date_to, kind, opens_at, closes_at,
              note)
            VALUES (@id, @branchId, @dateFrom::date, @dateTo::date, @Kind, @OpensAt::time, @ClosesAt::time, @Note)
            """, new
        {
            id,
            branchId = write.BranchId,
            dateFrom = row.DateFrom.ToDateTime(TimeOnly.MinValue),
            dateTo = row.DateTo.ToDateTime(TimeOnly.MinValue),
            row.Kind,
            row.OpensAt,
            row.ClosesAt,
            row.Note
        }, write.Transaction, cancellationToken: ct));
        await TextHolds.CheckAsync(write.Connection, write.Transaction, ProviderTexts.SpecialHours, [id], ct);
        return new ProviderSpecialHoursDto(id, row.DateFrom, row.DateTo, row.Kind, row.OpensAt, row.ClosesAt,
            row.Note);
    }

    /// <summary>
    /// Design §14 (architect F12): a row that starts today or later is deleted; one that started earlier ends
    /// yesterday, so the days that passed stay as history and the closure ends now.
    /// </summary>
    private static async Task<string> EndOrDeleteAsync(BranchWrite write, SpecialHoursRow row, DateOnly today,
        CancellationToken ct)
    {
        var isStarted = row.DateFrom < today;
        await write.Connection.ExecuteAsync(new CommandDefinition(isStarted
                ? "UPDATE provider.branch_special_hours SET date_to = @yesterday::date WHERE id = @id"
                : "DELETE FROM provider.branch_special_hours WHERE id = @id",
            new { id = row.Id, yesterday = today.AddDays(-1).ToDateTime(TimeOnly.MinValue) }, write.Transaction,
            cancellationToken: ct));
        return isStarted ? SpecialHoursChanges.Ended : SpecialHoursChanges.Deleted;
    }

    /// <summary>
    /// The branch touched (its version once, API-01.3), the event for a published one, the audit row.
    /// </summary>
    private async Task<int> RecordAsync(BranchWrite write, LockedBranch locked, BranchAudit audit,
        CancellationToken ct)
    {
        var version = await BranchRows.TouchAsync(write, null, ct);
        var recorders = dependencies.Recorders;
        if (locked.Branch.IsPublished)
            await recorders.Events.WriteUpdatedAsync(write, new BranchChange(locked.Business.Id,
                [BranchChangedFields.SpecialHours], locked.Branch.Status, version), ct);
        await BranchScheduleAudit.WriteAsync(recorders, write, audit, ct);
        return version;
    }

    private sealed record SpecialHoursRow
    {
        public Guid Id { get; init; }
        public DateOnly DateFrom { get; init; }
        public DateOnly DateTo { get; init; }
        public required string Kind { get; init; }
    }

    private sealed record DateRange
    {
        public DateOnly DateFrom { get; init; }
        public DateOnly DateTo { get; init; }
    }
}
