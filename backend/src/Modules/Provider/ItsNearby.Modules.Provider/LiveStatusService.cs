using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Who sets or clears which branch's live status (API-40.12): last writer wins, no version (architect F3), unless the
/// caller sends the live-status tag it read (ST-054 design §9.2 item 2: the phone's offline queue).
/// </summary>
public sealed record LiveStatusTarget(Guid Caller, Guid BranchId, LiveStatusPrecondition Precondition);

/// <summary>
/// A branch's live status (API-40.12; ST-053 design §14, architect F3, F4, F5, F14; DEC-054 item 2; security review
/// ST-053 S-6). The permission is checked on a short read, then the request, then, in one transaction, the business
/// <c>FOR SHARE</c> and the branch <c>FOR NO KEY UPDATE</c> (CS-45): a set and a clear of one branch take turns, and
/// each sees the other's row. Refused for a business nobody manages or that isn't ACTIVE (D037; F14: no one would see
/// it), and past <c>WritesPerHour</c> changes a branch an hour (429, counted under the branch lock). Both times come
/// from the database's clock in the statement that stores them (F4), never from the app. A row that leaves the
/// current table goes to <c>live_status_history</c> as REPLACED or PROVIDER (F5). The branch row isn't written, so
/// its version doesn't move (F3); EVT-11 <c>LiveStatusChanged</c> tells Search and the web. No audit row: the history
/// is the record (DEC-054 item 4).
/// </summary>
public sealed class LiveStatusService(IDbConnectionFactory database, BranchAccess access,
    BranchScheduleDependencies dependencies)
{
    private LiveStatusLimits Limits => dependencies.Options.LiveStatus;

    public async Task<Result<LiveStatusDto>> SetAsync(LiveStatusTarget target, SetLiveStatusRequest request,
        CancellationToken ct)
    {
        var businessId = await AllowedBusinessAsync(target, ct);
        if (businessId is null) return Result<LiveStatusDto>.Fail(ProviderErrors.BranchNotFound);
        var choice = LiveStatusRules.Check(request, Limits);
        if (!choice.IsSuccess) return Result<LiveStatusDto>.Fail(choice.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await LockAsync(new BranchWrite(connection, transaction, target.BranchId, target.Caller),
            new LockRequest(businessId.Value, target.Precondition, IsClearing: false), ct);
        if (!locked.IsSuccess) return Result<LiveStatusDto>.Fail(locked.Error);
        var write = locked.Value;
        DateTimeOffset? closesAt = null;
        if (choice.Value.IsUntilClosing)
        {
            closesAt = await LiveStatusClosing.EndOfOpenPeriodAsync(write, Limits.MaxHours, ct);
            if (closesAt is null) return Result<LiveStatusDto>.Fail(NotOpenNow);
        }
        if (!await TakeWriteAsync(write, ct)) return Result<LiveStatusDto>.Fail(TooManyWrites);
        var saved = await UpsertAsync(write, choice.Value, closesAt, ct);
        await dependencies.Recorders.Events.WriteAsync(write, ProviderEvents.LiveStatusChanged,
            new LiveStatusChangedPayload(write.BranchId, saved.Status, saved.SetAt, saved.ExpiresAt, false), ct);
        await transaction.CommitAsync(ct);
        return Result<LiveStatusDto>.Ok(saved);
    }

    /// <summary>
    /// API-40.12 DELETE: true when a status was cleared; clearing none writes nothing and isn't counted.
    /// </summary>
    public async Task<Result<bool>> ClearAsync(LiveStatusTarget target, CancellationToken ct)
    {
        var businessId = await AllowedBusinessAsync(target, ct);
        if (businessId is null) return Result<bool>.Fail(ProviderErrors.BranchNotFound);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // A clear works in any state, so a status left from before a closure or a suspension can still be taken down.
        var locked = await LockAsync(new BranchWrite(connection, transaction, target.BranchId, target.Caller),
            new LockRequest(businessId.Value, target.Precondition, IsClearing: true), ct);
        if (!locked.IsSuccess) return Result<bool>.Fail(locked.Error);
        var write = locked.Value;
        var cleared = await connection.ExecuteAsync(new CommandDefinition("""
            WITH cleared AS (DELETE FROM provider.branch_live_status WHERE branch_id = @branchId RETURNING *)
            INSERT INTO provider.live_status_history (id, branch_id, status, set_by, set_at, expires_at, cleared_reason)
            SELECT @historyId, branch_id, status, set_by, set_at, expires_at, 'PROVIDER' FROM cleared
            """, new { branchId = write.BranchId, historyId = dependencies.Ids.NewId() }, transaction,
            cancellationToken: ct)) > 0;
        if (!cleared) return Result<bool>.Ok(false);
        // Counted after the clear, so a clear that finds nothing isn't; a refusal rolls the clear back.
        if (!await TakeWriteAsync(write, ct)) return Result<bool>.Fail(TooManyWrites);
        await dependencies.Recorders.Events.WriteAsync(write, ProviderEvents.LiveStatusChanged,
            new LiveStatusChangedPayload(write.BranchId, null, null, null, true), ct);
        await transaction.CommitAsync(ct);
        return Result<bool>.Ok(true);
    }

    /// <summary>DEC-054 item 2: "until closing" while the branch isn't open now, or has no hours.</summary>
    public static readonly Error NotOpenNow = new(ErrorCodes.InvalidStateTransition,
        "The branch isn't open now, so its status can't last until closing. Choose a duration instead.",
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>D037, architect F14: a status nobody would see.</summary>
    public static readonly Error NotShown = new(ErrorCodes.InvalidStateTransition,
        "Live status can be set only while the business is open and managed.",
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>
    /// Security S-6 (DEC-054 item 6): the branch's changes this hour are used up. A property, not a static, because
    /// the limit in the message comes from configuration.
    /// </summary>
    public Error TooManyWrites => new(ErrorCodes.RateLimited,
        $"A branch's status can change {Limits.WritesPerHour} times an hour. Try again later.",
        StatusCodes.Status429TooManyRequests);

    private async Task<Guid?> AllowedBusinessAsync(LiveStatusTarget target, CancellationToken ct)
    {
        await using var reading = await database.OpenAsync(ct);
        return (await access.ReadAllowedAsync(reading, target.Caller, target.BranchId,
            ProviderPermissions.BranchStatusSet, ct))?.BusinessId;
    }

    /// <summary>
    /// The locks and the permission again (CS-45), then the caller's precondition and, unless clearing, the business's
    /// state on the locked rows. The tag is checked before the business's state, so a queued change made stale by a
    /// change since is told so whatever else would refuse it.
    /// </summary>
    private async Task<Result<BranchWrite>> LockAsync(BranchWrite write, LockRequest request, CancellationToken ct)
    {
        var locked = await access.LockAnyVersionAsync(write.Connection, write.Transaction,
            BranchLockTarget.Shared(write.Caller, write.BranchId, request.BusinessId,
                ProviderPermissions.BranchStatusSet) with
            { ChecksSuspensionItself = true }, ct);
        if (!locked.IsSuccess) return Result<BranchWrite>.Fail(locked.Error);
        if (!await MatchesAsync(write, request.Precondition, ct))
            return Result<BranchWrite>.Fail(LiveStatusTags.Changed);
        if (request.IsClearing) return Result<BranchWrite>.Ok(write);
        if (locked.Value.IsSuspended) return Result<BranchWrite>.Fail(ProviderErrors.Suspended);
        var business = locked.Value.Business;
        return business.ManagementStatus == ManagementStatuses.Managed
               && business.OperationalStatus == OperationalStatuses.Active
            ? Result<BranchWrite>.Ok(write)
            : Result<BranchWrite>.Fail(NotShown);
    }

    /// <summary>
    /// ST-054 design §9.2 item 2: true without a precondition, or when the branch's current row (or its absence) has
    /// the tag the caller read. Read under the branch lock the caller holds, which every set and clear takes first, so
    /// the row can't change between this read and the write (CS-46).
    /// </summary>
    private static async Task<bool> MatchesAsync(BranchWrite write, LiveStatusPrecondition precondition,
        CancellationToken ct)
    {
        if (precondition.ExpectedTag is not { } expected) return true;
        var setAt = await write.Connection.QuerySingleOrDefaultAsync<DateTime?>(new CommandDefinition(
            "SELECT set_at FROM provider.branch_live_status WHERE branch_id = @branchId",
            new { branchId = write.BranchId }, write.Transaction, cancellationToken: ct));
        return LiveStatusTags.Of(write.BranchId, setAt) == expected;
    }

    private sealed record LockRequest(Guid BusinessId, LiveStatusPrecondition Precondition, bool IsClearing);

    /// <summary>
    /// S-6: counts one change in the branch's current hour (a fixed window on the database's clock), under the branch
    /// lock the caller holds; false past the limit. The caller's rollback undoes the count with the refused change.
    /// </summary>
    private async Task<bool> TakeWriteAsync(BranchWrite write, CancellationToken ct) =>
        await write.Connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO provider.live_status_write_counts AS counted (branch_id, window_start, writes)
            VALUES (@branchId, date_trunc('hour', now()), 1)
            ON CONFLICT (branch_id) DO UPDATE SET
              writes = CASE WHEN counted.window_start = excluded.window_start THEN counted.writes + 1 ELSE 1 END,
              window_start = excluded.window_start
            RETURNING writes
            """, new { branchId = write.BranchId }, write.Transaction, cancellationToken: ct)) <= Limits.WritesPerHour;

    /// <summary>
    /// The old row to history as REPLACED, then the new one, both times from <c>now()</c> (architect F4): a duration
    /// is added in SQL; "until closing" is the open period's end, already capped, read with this transaction's
    /// <c>now()</c> (which stays the same for the whole transaction), so the times agree.
    /// </summary>
    private async Task<LiveStatusDto> UpsertAsync(BranchWrite write, LiveStatusChoice choice, DateTimeOffset? closesAt,
        CancellationToken ct)
    {
        var saved = await write.Connection.QuerySingleAsync<SavedStatus>(new CommandDefinition("""
            WITH replaced AS (
              INSERT INTO provider.live_status_history (id, branch_id, status, set_by, set_at, expires_at,
                cleared_reason)
              SELECT @historyId, branch_id, status, set_by, set_at, expires_at, 'REPLACED'
              FROM provider.branch_live_status WHERE branch_id = @branchId)
            INSERT INTO provider.branch_live_status (branch_id, status, set_by, set_at, expires_at, note)
            VALUES (@branchId, @status, @caller, now(),
                    CASE WHEN @closesAt::timestamptz IS NULL THEN now() + make_interval(hours => @durationHours)
                         ELSE @closesAt::timestamptz END,
                    NULL)
            ON CONFLICT (branch_id) DO UPDATE SET
              status = excluded.status, set_by = excluded.set_by, set_at = excluded.set_at,
              expires_at = excluded.expires_at, note = NULL
            RETURNING status, set_at AS setAt, expires_at AS expiresAt
            """, new
        {
            historyId = dependencies.Ids.NewId(),
            branchId = write.BranchId,
            status = choice.Status,
            caller = write.Caller,
            closesAt,
            durationHours = choice.DurationHours ?? 0
        }, write.Transaction, cancellationToken: ct));
        return new LiveStatusDto(saved.Status, Utc(saved.SetAt), Utc(saved.ExpiresAt),
            LiveStatusTags.Of(write.BranchId, saved.SetAt));
    }

    private static DateTimeOffset Utc(DateTime moment) => new(DateTime.SpecifyKind(moment, DateTimeKind.Utc));

    private sealed record SavedStatus
    {
        public required string Status { get; init; }
        public DateTime SetAt { get; init; }
        public DateTime ExpiresAt { get; init; }
    }
}
