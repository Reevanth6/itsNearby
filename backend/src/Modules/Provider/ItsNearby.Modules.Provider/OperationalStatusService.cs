using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>An API-40.15 POST: who, which business, the version they read (If-Match), and the change.</summary>
public sealed record OperationalStatusUpdate(Guid Caller, Guid BusinessId, int Version,
    SetOperationalStatusRequest Request);

/// <summary>What <see cref="OperationalStatusService"/> needs besides its stores (CS-13).</summary>
public sealed record OperationalStatusDependencies(IIdGenerator Ids, IClock Clock, ProviderDashboardOptions Options,
    OperationalStatusRecorders Recorders);

/// <summary>
/// The audit log, who and which request, and the outbox: what a business change records (ARC-04, ARC-05).
/// </summary>
public sealed record OperationalStatusRecorders(IAuditLog Audit, IAuditActors Actors, OutboxWriter Outbox);

/// <summary>
/// A business's operational status (API-40.15; ST-053 design §14, architect F2, F6; DEC-054 item 3; security review
/// ST-053 S-6, S-7). <c>business.profile.edit</c>: an OWNER, or an open draft's creator while nobody owns it; anyone
/// else gets 404 (API-04.2). In one transaction the business is locked <c>FOR NO KEY UPDATE</c>, and no branch is
/// (so this can't invert the branch writes' business-then-branch order), the permission and version checked again,
/// then SM-03's moves: ACTIVE ↔ TEMPORARILY_CLOSED (a closure may change its reason or date), either →
/// PERMANENTLY_CLOSED, which the owner can't undo; a SUSPENDED or UNMANAGED business is refused. At most
/// <c>ChangesPerDay</c> changes in 24 hours, counted from the history under the lock (429). Each change writes
/// <c>business_status_history</c>, an audit row and one EVT-13; the consumers fan out to the branches.
/// </summary>
public sealed class OperationalStatusService(IDbConnectionFactory database, ProviderScope scope,
    OperationalStatusDependencies dependencies)
{
    private const string BusinessAggregate = "Business";
    private const string OperationalDimension = "OPERATIONAL";

    public static readonly Error BusinessNotFound = new(ErrorCodes.NotFound, "No such business.",
        StatusCodes.Status404NotFound);

    public async Task<Result<BusinessOperationalStatusDto>> SetAsync(OperationalStatusUpdate update,
        CancellationToken ct)
    {
        await using (var reading = await database.OpenAsync(ct))
            if (await AllowedBusinessAsync(reading, null, update, BusinessLock.None, ct) is null)
                return Result<BusinessOperationalStatusDto>.Fail(BusinessNotFound);
        var today = OpeningHours.LocalDate(dependencies.Clock.UtcNow);
        var change = OperationalStatusRules.Check(update.Request, today);
        if (!change.IsSuccess) return Result<BusinessOperationalStatusDto>.Fail(change.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var business = await AllowedBusinessAsync(connection, transaction, update, BusinessLock.ForUpdate, ct);
        if (business is null) return Result<BusinessOperationalStatusDto>.Fail(BusinessNotFound);
        if (business.IsSuspended) return Result<BusinessOperationalStatusDto>.Fail(ProviderErrors.Suspended);
        if (business.Version != update.Version)
            return Result<BusinessOperationalStatusDto>.Fail(ProviderErrors.VersionConflict);
        var refusal = RefusalOf(business, change.Value)
                      ?? await LimitRefusalAsync(connection, transaction, business.Id, ct);
        if (refusal is not null) return Result<BusinessOperationalStatusDto>.Fail(refusal);
        var version = await ApplyAsync(connection, transaction, update, business, change.Value, ct);
        await transaction.CommitAsync(ct);
        return Result<BusinessOperationalStatusDto>.Ok(new BusinessOperationalStatusDto(business.Id,
            change.Value.Status, change.Value.ReasonCode, change.Value.ReopensOn, version));
    }

    /// <summary>Security S-6: the business's changes in the last 24 hours are used up.</summary>
    public Error TooManyChanges => new(ErrorCodes.RateLimited,
        $"A business's status can change {dependencies.Options.OperationalStatus.ChangesPerDay} times a day. Try "
        + "again tomorrow.", StatusCodes.Status429TooManyRequests);

    private async Task<ScopedBusiness?> AllowedBusinessAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, OperationalStatusUpdate update, BusinessLock businessLock, CancellationToken ct)
    {
        var business = await ProviderScope.BusinessAsync(connection, transaction, update.BusinessId, businessLock, ct);
        return business is not null && await scope.AllowsAsync(connection, transaction,
            new ScopeCheck(update.Caller, business, null, ProviderPermissions.BusinessProfileEdit), ct)
            ? business
            : null;
    }

    /// <summary>
    /// SM-03 on the locked row, not SUSPENDED (refused before the version is looked at): nobody manages an
    /// UNMANAGED listing (D037), a permanent closure is one-way for the owner (DEC-054 item 3), and an open business
    /// can't be opened again.
    /// </summary>
    private static Error? RefusalOf(ScopedBusiness business, OperationalStatusChange change)
    {
        if (business.ManagementStatus == ManagementStatuses.Unmanaged)
            return Refused("This business's status can't be changed here. Contact support.");
        if (business.OperationalStatus == OperationalStatuses.PermanentlyClosed)
            return Refused("The business is marked permanently closed. Contact support to reopen it.");
        return business.OperationalStatus == OperationalStatuses.Active && change.Status == OperationalStatuses.Active
            ? Refused("The business is already open.")
            : null;
    }

    private static Error Refused(string message) =>
        new(ErrorCodes.InvalidStateTransition, message, StatusCodes.Status422UnprocessableEntity);

    /// <summary>S-6: counted from the history's rows under the business lock, so two changes can't both pass.</summary>
    private async Task<Error?> LimitRefusalAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid businessId, CancellationToken ct) =>
        await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT count(*)::int FROM provider.business_status_history
            WHERE business_id = @businessId AND dimension = @dimension AND occurred_at > now() - interval '1 day'
              -- Staff's suspensions don't use up the owner's changes (ST-081 design §4).
              AND to_status <> @suspended AND from_status IS DISTINCT FROM @suspended
            """, new { businessId, dimension = OperationalDimension, suspended = OperationalStatuses.Suspended },
            transaction, cancellationToken: ct))
        >= dependencies.Options.OperationalStatus.ChangesPerDay
            ? TooManyChanges
            : null;

    /// <summary>
    /// One UPDATE of the business (its version moves once), the history row, the audit row and EVT-13, all in the
    /// caller's transaction (CS-47). Returns the business's new version.
    /// </summary>
    private async Task<int> ApplyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        OperationalStatusUpdate update, ScopedBusiness business, OperationalStatusChange change, CancellationToken ct)
    {
        var version = await connection.QuerySingleAsync<int>(new CommandDefinition("""
            UPDATE provider.businesses
            SET operational_status = @Status, operational_reason_code = @ReasonCode, reopens_on = @reopensOn::date
            WHERE id = @businessId
            RETURNING version
            """, new
        {
            change.Status,
            change.ReasonCode,
            reopensOn = change.ReopensOn?.ToDateTime(TimeOnly.MinValue),
            businessId = business.Id
        }, transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.business_status_history (id, business_id, dimension, from_status, to_status,
              reason_code, actor_user_id)
            VALUES (@historyId, @businessId, @dimension, @from, @Status, @ReasonCode, @caller)
            """, new
        {
            historyId = dependencies.Ids.NewId(),
            businessId = business.Id,
            dimension = OperationalDimension,
            from = business.OperationalStatus,
            change.Status,
            change.ReasonCode,
            caller = update.Caller
        }, transaction, cancellationToken: ct));
        var recorders = dependencies.Recorders;
        var correlationId = recorders.Actors.CurrentCorrelationId();
        await recorders.Audit.WriteAsync(connection, transaction, new AuditEntry(
            AuditActions.BusinessOperationalStatusChanged, AuditCategories.General, AuditTargets.Business,
            business.Id, recorders.Actors.CurrentUser(update.Caller), correlationId)
        {
            BusinessId = business.Id, ReasonCode = change.ReasonCode,
            Diff = new { from = business.OperationalStatus, to = change.Status }
        }, ct);
        await recorders.Outbox.WriteAsync(connection, transaction, ProviderEvents.BusinessOperationalStatusChanged,
            BusinessAggregate, business.Id, new BusinessOperationalStatusChangedPayload(business.Id,
                business.OperationalStatus, change.Status, change.ReasonCode), correlationId,
            actorUserId: update.Caller);
        return version;
    }
}
