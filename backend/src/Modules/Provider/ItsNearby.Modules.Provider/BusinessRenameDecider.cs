using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="BusinessRenameDecider"/> needs besides its database (CS-13).</summary>
public sealed record BusinessRenameDependencies(IStaffQueries Staff, IClock Clock, OperationalStatusRecorders Recorders,
    BranchEventWriter BranchEvents);

/// <summary>A staff decision: who, which business, and the request.</summary>
public sealed record BusinessRenameDecision(Guid Caller, Guid BusinessId, RenameDecisionRequest Request);

/// <summary>
/// Staff decisions on waiting renames (ST-053 design §21.3, §22.1, §22.3, §24; DEC-055, DEC-056). The request is
/// checked first; then, in one transaction, the business row is locked <c>FOR NO KEY UPDATE</c>, as the owner's PATCH
/// locks it (design §23), so the two run one after the other and can't deadlock. Under the lock, in this order: 404
/// unless a rename waits, 403 for a conflict of interest, 409 <c>rename_dropped</c> for a business no longer VERIFIED
/// (its rename is dropped, audited and announced, and that is committed), 409 for a stale <c>requestedAt</c>. Then one
/// UPDATE, the fan-out of an APPROVE, the audit row and the event, all committed together (CS-47).
/// </summary>
public sealed class BusinessRenameDecider(IDbConnectionFactory database, BusinessRenameDependencies dependencies)
{
    private const string BusinessAggregate = "Business";

    private const string ClearPendingColumns = """
        pending_display_name = NULL, pending_display_name_kn = NULL, name_review_since = NULL,
        name_review_requested_by = NULL
        """;

    private const string LockSql = """
        SELECT id, verification_status AS verificationStatus, display_name AS displayName,
               display_name_kn AS displayNameKn, pending_display_name AS pendingDisplayName,
               pending_display_name_kn AS pendingDisplayNameKn, name_review_since AS requestedAt,
               name_review_requested_by AS requestedBy
        FROM provider.businesses
        WHERE id = @businessId AND archived_at IS NULL
        FOR NO KEY UPDATE
        """;

    // UPDATE reads the row as it was, so the public names are kept as the previous ones before they are replaced, and
    // the waiting ones copied before they are cleared. DEC-056: only the last replaced pair is kept.
    private const string ApproveSql = $"""
        UPDATE provider.businesses
        SET display_name = pending_display_name, display_name_kn = pending_display_name_kn,
            previous_display_name = display_name, previous_display_name_kn = display_name_kn,
            previous_name_replaced_at = @now, {ClearPendingColumns}
        WHERE id = @businessId
        RETURNING version
        """;

    private const string ClearSql = $"""
        UPDATE provider.businesses SET {ClearPendingColumns} WHERE id = @businessId RETURNING version
        """;

    /// <summary>Security ST-051 S-14: besides a role on the business, a claim on it waiting for a decision.</summary>
    private const string ClaimsSql = """
        SELECT EXISTS (SELECT 1 FROM provider.claims claim
                       WHERE claim.business_id = @businessId AND claim.claimant_user_id = @caller
                         AND claim.status = ANY(@pending))
        """;

    /// <summary>Design §21.3: APPROVE or REJECT a waiting rename.</summary>
    public async Task<Result<RenameDecisionDto>> DecideAsync(BusinessRenameDecision decision, CancellationToken ct)
    {
        if (BusinessRenameDecisions.ProblemOf(decision.Request) is { } invalid)
            return Result<RenameDecisionDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new RenameWrite(connection, transaction, decision);
        var renamed = await connection.QuerySingleOrDefaultAsync<RenamedBusiness>(new CommandDefinition(LockSql,
            new { businessId = decision.BusinessId }, transaction, cancellationToken: ct));
        if (renamed?.RequestedAt is not { } requestedAt)
            return Result<RenameDecisionDto>.Fail(BusinessRenameErrors.NotWaiting);
        if (await IsPartyAsync(write, renamed, ct))
            return Result<RenameDecisionDto>.Fail(BusinessRenameErrors.ConflictOfInterest);
        if (renamed.VerificationStatus != VerificationStatuses.Verified)
        {
            // Architect §22.1 A1, b0b review: a rename waits only on a VERIFIED business, so one left on any other is
            // dropped, with its audit row and event (ARC-05), so ST-070 can tell the owner.
            await UpdateAsync(write, ClearSql, ct);
            await RecordAsync(write, renamed, RenameOutcome.Dropped, ct);
            await transaction.CommitAsync(ct);
            return Result<RenameDecisionDto>.Fail(BusinessRenameErrors.NotVerified);
        }
        // ProblemOf refused a request without requestedAt.
        if (Utc(requestedAt) != decision.Request.RequestedAt.GetValueOrDefault())
            return Result<RenameDecisionDto>.Fail(BusinessRenameErrors.Changed);

        var isApprove = decision.Request.Decision == BusinessRenameDecisions.Approve;
        var version = await UpdateAsync(write, isApprove ? ApproveSql : ClearSql, ct);
        // Design §21.3, architect §22.1 A2: the one fan-out the owner's PATCH uses.
        if (isApprove)
            await dependencies.BranchEvents.WritePublishedBranchesAsync(connection, transaction, decision.BusinessId,
                decision.Caller, ct);
        await RecordAsync(write, renamed, RenameOutcome.Decided(decision.Request), ct);
        await transaction.CommitAsync(ct);
        return Result<RenameDecisionDto>.Ok(new RenameDecisionDto(decision.BusinessId, version));
    }

    private async Task<bool> IsPartyAsync(RenameWrite write, RenamedBusiness renamed, CancellationToken ct) =>
        // ck_business_name_review_together sets the requester whenever a rename waits.
        renamed.RequestedBy.GetValueOrDefault() == write.Decision.Caller
        || await dependencies.Staff.HoldsBusinessRoleAsync(write.Connection, write.Transaction, write.Decision.Caller,
            renamed.Id, ct)
        || await write.Connection.ExecuteScalarAsync<bool>(new CommandDefinition(ClaimsSql, new
        {
            businessId = renamed.Id,
            caller = write.Decision.Caller,
            pending = VerificationDecider.Pending
        }, write.Transaction, cancellationToken: ct));

    private Task<int> UpdateAsync(RenameWrite write, string sql, CancellationToken ct) =>
        write.Connection.QuerySingleAsync<int>(new CommandDefinition(sql,
            new { businessId = write.Decision.BusinessId, now = dependencies.Clock.UtcNow }, write.Transaction,
            cancellationToken: ct));

    /// <summary>
    /// ARC-05, OPS-01.1/01.3: the audit row (MODERATION) with the reason code and the staff member's role, the note
    /// through the masking writer, and the names' field codes (design §22.4: never a name); then
    /// <c>BusinessRenameDecided</c> for ST-070's message to the owner, with one correlation id.
    /// </summary>
    private async Task RecordAsync(RenameWrite write, RenamedBusiness renamed, RenameOutcome outcome,
        CancellationToken ct)
    {
        var recorders = dependencies.Recorders;
        var isAdmin = await dependencies.Staff.HoldsRoleAsync(write.Connection, write.Transaction,
            write.Decision.Caller, [StaffAccess.PlatformAdmin], ct);
        var actor = recorders.Actors.CurrentUser(write.Decision.Caller) with
        {
            Role = isAdmin ? StaffAccess.PlatformAdmin : StaffAccess.Moderator
        };
        var correlationId = recorders.Actors.CurrentCorrelationId();
        await recorders.Audit.WriteAsync(write.Connection, write.Transaction, new AuditEntry(
            outcome.Action, AuditCategories.Moderation, AuditTargets.Business, renamed.Id, actor, correlationId)
        {
            BusinessId = renamed.Id,
            ReasonCode = outcome.ReasonCode,
            ReasonText = outcome.Note,
            Diff = new { fields = renamed.RenamedFields() }
        }, ct);
        await recorders.Outbox.WriteAsync(write.Connection, write.Transaction, ProviderEvents.BusinessRenameDecided,
            BusinessAggregate, renamed.Id,
            new BusinessRenameDecidedPayload(renamed.Id, outcome.Decision, outcome.ReasonCode), correlationId,
            actorUserId: write.Decision.Caller);
    }

    private static DateTimeOffset Utc(DateTime time) => new(DateTime.SpecifyKind(time, DateTimeKind.Utc));

    /// <summary>What is recorded: the audit action, the event's decision, the reason code and the staff note.</summary>
    private sealed record RenameOutcome(string Action, string Decision, string ReasonCode, string? Note)
    {
        /// <summary>A business no longer VERIFIED: no staff reason and no note, only why it was dropped.</summary>
        public static readonly RenameOutcome Dropped = new(AuditActions.BusinessRenameDropped,
            BusinessRenameDecisions.Drop, BusinessRenameDecisions.NotVerifiedReason, null);

        /// <summary>A checked request (ProblemOf): its decision and reason code are set.</summary>
        public static RenameOutcome Decided(RenameDecisionRequest request) => new(
            request.Decision == BusinessRenameDecisions.Approve
                ? AuditActions.BusinessRenameApproved
                : AuditActions.BusinessRenameRejected,
            request.Decision!, request.ReasonCode!, request.Note);
    }

    private sealed record RenameWrite(NpgsqlConnection Connection, NpgsqlTransaction Transaction,
        BusinessRenameDecision Decision);

    /// <summary>The locked business: its names, the waiting ones, and who asked when.</summary>
    private sealed record RenamedBusiness(Guid Id, string VerificationStatus, string DisplayName,
        string? DisplayNameKn, string? PendingDisplayName, string? PendingDisplayNameKn, DateTime? RequestedAt,
        Guid? RequestedBy)
    {
        /// <summary>The field codes of the names the rename changes (design §22.4).</summary>
        public IReadOnlyList<string> RenamedFields()
        {
            var fields = new List<string>();
            if (PendingDisplayName != DisplayName) fields.Add(BusinessFieldCodes.DisplayName);
            if (PendingDisplayNameKn != DisplayNameKn) fields.Add(BusinessFieldCodes.DisplayNameKn);
            return fields;
        }
    }
}
