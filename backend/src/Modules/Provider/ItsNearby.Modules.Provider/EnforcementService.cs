using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="EnforcementService"/> needs besides its database (CS-13).</summary>
public sealed record EnforcementDependencies(OperationalStatusRecorders Recorders, BranchEventWriter BranchEvents,
    IIdGenerator Ids, IClock Clock);

/// <summary>
/// Whether this admin may change this business now (ST-081 design §2), asked in the change's own transaction: still a
/// PLATFORM_ADMIN, then the grant spent, and, once the business is locked, no party to it. A refusal rolls back, so
/// the grant is left unspent.
/// </summary>
public sealed class EnforcementGuard(IStaffQueries staff, IStepUpGrants stepUps)
{
    /// <summary>The role and the grant; null when both hold.</summary>
    public async Task<Error?> RefusalAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        EnforcingAdmin admin, CancellationToken ct)
    {
        if (!await staff.HoldsRoleAsync(connection, transaction, admin.UserId, [StaffAccess.PlatformAdmin], ct))
            return EnforcementErrors.NotAdmin;
        return await stepUps.TryConsumeAsync(admin.SessionId, StepUpPurposes.StaffEnforcement, admin.StepUpToken,
            transaction, ct)
            ? null
            : EnforcementErrors.StepUpRequired;
    }

    /// <summary>
    /// OPS-01's conflict of interest: a role on the business, having created it, or a claim on it in any status, as a
    /// rejected claimant has a reason to see it gone.
    /// </summary>
    public async Task<bool> IsPartyAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid userId,
        Guid businessId, CancellationToken ct) =>
        await staff.HoldsBusinessRoleAsync(connection, transaction, userId, businessId, ct)
        || await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM provider.businesses WHERE id = @businessId AND created_by = @userId)
                OR EXISTS (SELECT 1 FROM provider.claims
                           WHERE business_id = @businessId AND claimant_user_id = @userId)
            """, new { businessId, userId }, transaction, cancellationToken: ct));
}

/// <summary>
/// API-90.14 (ST-081 design §4; OPS-01.3, SM-03, SM-04): an admin suspends a business or a published branch, and lifts
/// it. One transaction holds the grant, then the business <c>FOR NO KEY UPDATE</c>, then the branch, the order of every
/// Provider write (CS-45), so an owner's save runs wholly before or after it. The status under the lock is the guard
/// on a suspend, with no version asked: whoever keeps saving can't hold an admin at 412 (D-4). Lifting names the
/// version read, so an admin lifts what they looked at.
/// </summary>
public sealed class EnforcementService(IDbConnectionFactory database, EnforcementGuard guard,
    EnforcementDependencies dependencies)
{
    private const string BusinessAggregate = "Business";
    private const string OperationalDimension = "OPERATIONAL";

    private const string BusinessColumns = """
        SELECT id, operational_status AS status, archived_at IS NOT NULL AS isArchived, version
        FROM provider.businesses
        """;

    // ck_business_reopens_on and ck_business_operational_reason allow only the owner's values, so theirs are set aside.
    // UPDATE reads the row as it was, so what is set aside is what the owner had.
    private const string SuspendBusinessSql = """
        UPDATE provider.businesses
        SET suspended_from_status = operational_status, suspended_from_reason_code = operational_reason_code,
            suspended_from_reopens_on = reopens_on, operational_status = 'SUSPENDED', operational_reason_code = NULL,
            reopens_on = NULL, suspension_reason = @ReasonCode
        WHERE id = @Id
        RETURNING operational_status AS status, version
        """;

    // A reopening date that has passed isn't put back: the shop stays closed until its owner says.
    private const string ReinstateBusinessSql = """
        UPDATE provider.businesses
        SET operational_status = suspended_from_status, operational_reason_code = suspended_from_reason_code,
            reopens_on = CASE WHEN suspended_from_reopens_on >= @today::date THEN suspended_from_reopens_on END,
            suspended_from_status = NULL, suspended_from_reason_code = NULL, suspended_from_reopens_on = NULL,
            suspension_reason = NULL
        WHERE id = @Id
        RETURNING operational_status AS status, version
        """;

    public Task<Result<EnforcementDto>> SuspendBusinessAsync(EnforcementCommand command, CancellationToken ct) =>
        ChangeBusinessAsync(command, Suspension.Set, ct);

    public Task<Result<EnforcementDto>> ReinstateBusinessAsync(EnforcementCommand command, CancellationToken ct) =>
        ChangeBusinessAsync(command, Suspension.Lifted, ct);

    public Task<Result<EnforcementDto>> SuspendBranchAsync(EnforcementCommand command, CancellationToken ct) =>
        ChangeBranchAsync(command, Suspension.Set, ct);

    public Task<Result<EnforcementDto>> ReinstateBranchAsync(EnforcementCommand command, CancellationToken ct) =>
        ChangeBranchAsync(command, Suspension.Lifted, ct);

    private async Task<Result<EnforcementDto>> ChangeBusinessAsync(EnforcementCommand command, Suspension change,
        CancellationToken ct)
    {
        if (EnforcementRules.ProblemOf(command.Request, change.Reasons) is { } invalid)
            return Result<EnforcementDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        if (await guard.RefusalAsync(connection, transaction, command.Admin, ct) is { } refusal)
            return Result<EnforcementDto>.Fail(refusal);
        var business = await connection.QuerySingleOrDefaultAsync<EnforcedRow>(new CommandDefinition(
            BusinessColumns + " WHERE id = @TargetId FOR NO KEY UPDATE", command, transaction, cancellationToken: ct));
        if (business is null) return Result<EnforcementDto>.Fail(EnforcementErrors.BusinessNotFound);
        if (await guard.IsPartyAsync(connection, transaction, command.Admin.UserId, business.Id, ct))
            return Result<EnforcementDto>.Fail(EnforcementErrors.ConflictOfInterest);
        if (change.RefusalOf(business, command.Version) is { } state) return Result<EnforcementDto>.Fail(state);

        var today = OpeningHours.LocalDate(dependencies.Clock.UtcNow).ToDateTime(TimeOnly.MinValue);
        var changed = await connection.QuerySingleAsync<ChangedRow>(new CommandDefinition(
            change.IsSuspending ? SuspendBusinessSql : ReinstateBusinessSql,
            new { business.Id, command.Request.ReasonCode, today }, transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.business_status_history (id, business_id, dimension, from_status, to_status,
              reason_code, actor_user_id)
            VALUES (@historyId, @Id, @dimension, @from, @to, @ReasonCode, @UserId)
            """, new
        {
            historyId = dependencies.Ids.NewId(), business.Id, dimension = OperationalDimension,
            from = business.Status, to = changed.Status, command.Request.ReasonCode, command.Admin.UserId
        }, transaction, cancellationToken: ct));
        var move = new EnforcedMove(business.Id, null, business.Status, changed.Status);
        await AuditAsync(new BranchWrite(connection, transaction, business.Id, command.Admin.UserId), command,
            change.BusinessAction, move, ct);
        await dependencies.Recorders.Outbox.WriteAsync(connection, transaction,
            ProviderEvents.BusinessOperationalStatusChanged, BusinessAggregate, business.Id,
            new BusinessOperationalStatusChangedPayload(business.Id, business.Status, changed.Status,
                change.EventReason), dependencies.Recorders.Actors.CurrentCorrelationId(),
            actorUserId: command.Admin.UserId);
        await transaction.CommitAsync(ct);
        return Result<EnforcementDto>.Ok(new EnforcementDto(business.Id, changed.Status, changed.Version));
    }

    private async Task<Result<EnforcementDto>> ChangeBranchAsync(EnforcementCommand command, Suspension change,
        CancellationToken ct)
    {
        if (EnforcementRules.ProblemOf(command.Request, change.Reasons) is { } invalid)
            return Result<EnforcementDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        if (await guard.RefusalAsync(connection, transaction, command.Admin, ct) is { } refusal)
            return Result<EnforcementDto>.Fail(refusal);
        // A branch never changes business, so its business is found first and locked before it (CS-45).
        var business = await connection.QuerySingleOrDefaultAsync<EnforcedRow>(new CommandDefinition(
            BusinessColumns + """
                 WHERE id = (SELECT business_id FROM provider.branches WHERE id = @TargetId) FOR NO KEY UPDATE
                """, command, transaction, cancellationToken: ct));
        if (business is null) return Result<EnforcementDto>.Fail(ProviderErrors.BranchNotFound);
        if (await guard.IsPartyAsync(connection, transaction, command.Admin.UserId, business.Id, ct))
            return Result<EnforcementDto>.Fail(EnforcementErrors.ConflictOfInterest);
        var branch = await connection.QuerySingleAsync<EnforcedRow>(new CommandDefinition("""
            SELECT id, status, (archived_at IS NOT NULL OR @IsArchived) AS isArchived, version
            FROM provider.branches WHERE id = @TargetId FOR NO KEY UPDATE
            """, new { command.TargetId, business.IsArchived }, transaction, cancellationToken: ct));
        if (change.RefusalOf(branch, command.Version) is { } state) return Result<EnforcementDto>.Fail(state);
        if (change.IsSuspending && branch.Status != BranchStatuses.Published)
            return Result<EnforcementDto>.Fail(EnforcementErrors.BranchNotPublished);

        // SM-04: only a published branch is suspended, so lifting publishes it again, as first published.
        var status = change.IsSuspending ? BranchStatuses.Suspended : BranchStatuses.Published;
        var version = await connection.QuerySingleAsync<int>(new CommandDefinition(
            "UPDATE provider.branches SET status = @status WHERE id = @Id RETURNING version",
            new { status, branch.Id }, transaction, cancellationToken: ct));
        var write = new BranchWrite(connection, transaction, branch.Id, command.Admin.UserId);
        await AuditAsync(write, command, change.BranchAction,
            new EnforcedMove(business.Id, branch.Id, branch.Status, status), ct);
        await dependencies.BranchEvents.WriteUpdatedAsync(write,
            new BranchChange(business.Id, [BranchChangedFields.Status], status, version), ct);
        await transaction.CommitAsync(ct);
        return Result<EnforcementDto>.Ok(new EnforcementDto(branch.Id, status, version));
    }

    /// <summary>OPS-01.1: the staff's code and note go here alone (the note masked by the writer).</summary>
    private Task AuditAsync(BranchWrite write, EnforcementCommand command, string action, EnforcedMove move,
        CancellationToken ct)
    {
        var actor = dependencies.Recorders.Actors.CurrentUser(write.Caller) with { Role = StaffAccess.PlatformAdmin };
        return dependencies.Recorders.Audit.WriteAsync(write.Connection, write.Transaction, new AuditEntry(action,
            AuditCategories.Moderation, move.BranchId is null ? AuditTargets.Business : AuditTargets.Branch,
            move.BranchId ?? move.BusinessId, actor, dependencies.Recorders.Actors.CurrentCorrelationId())
        {
            BusinessId = move.BusinessId, BranchId = move.BranchId, ReasonCode = command.Request.ReasonCode,
            ReasonText = command.Request.Note!.Trim(), Diff = new { from = move.From, to = move.To }
        }, ct);
    }

    /// <summary>The two changes: what each accepts, refuses and records.</summary>
    private sealed record Suspension(bool IsSuspending, IReadOnlySet<string> Reasons, string BusinessAction,
        string BranchAction, string EventReason)
    {
        public static readonly Suspension Set = new(true, EnforcementRules.SuspendReasons,
            AuditActions.BusinessSuspended, AuditActions.BranchSuspended, EnforcementEventReasons.Suspended);

        public static readonly Suspension Lifted = new(false, EnforcementRules.ReinstateReasons,
            AuditActions.BusinessReinstated, AuditActions.BranchReinstated, EnforcementEventReasons.Reinstated);

        /// <summary>
        /// On the locked row. An archived one is refused either way: a deleted account's draft (ID-05.1, design §4.1)
        /// is nobody's to bring back.
        /// </summary>
        public Error? RefusalOf(EnforcedRow row, int? version)
        {
            if (row.IsArchived) return EnforcementErrors.Archived;
            var isSuspended = row.Status == OperationalStatuses.Suspended;
            if (IsSuspending) return isSuspended ? EnforcementErrors.AlreadySuspended : null;
            if (!isSuspended) return EnforcementErrors.NotSuspended;
            return row.Version == version ? null : ProviderErrors.VersionConflict;
        }
    }

    private sealed record EnforcedMove(Guid BusinessId, Guid? BranchId, string From, string To);

    private sealed record EnforcedRow(Guid Id, string Status, bool IsArchived, int Version);

    private sealed record ChangedRow(string Status, int Version);
}
