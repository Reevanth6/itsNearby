using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="BranchReviewDecider"/> needs besides its database (CS-13).</summary>
public sealed record BranchReviewDependencies(IStaffQueries Staff, StaffActors Actors, IClock Clock,
    BranchRecorders Recorders);

/// <summary>A staff decision: who, which branch, the version they read (If-Match), and the request.</summary>
public sealed record BranchReviewDecision(Guid Caller, Guid BranchId, int Version, BranchReviewDecisionRequest Request);

/// <summary>A flagged branch held for a decision: the locked rows, and the facts its audit row reads.</summary>
internal sealed record DecidedBranch(BranchWrite Write, LockedBranch Locked, ReviewFacts Facts);

/// <summary>How far a waiting point is from the public one, and the branch's changes in the 30-day window.</summary>
internal sealed record ReviewFacts(int? MovedMetres, int ChangesIn30Days);

/// <summary>
/// Staff decisions on flagged branches (ST-051 design §26.4, §31; security S-13 to S-16). The request is checked
/// first; then, in one transaction, the business <c>FOR SHARE</c> and the branch <c>FOR NO KEY UPDATE</c>, the order
/// every branch write uses (CS-45): a claim decision's or publish's lock on the business waits, so the business and
/// the conflict-of-interest check stay as read. Under the locks: 404 unless flagged now, 403 for a conflict of
/// interest, 412 for a stale version (architect F8). One UPDATE of the branch, then the radius that follows its anchor,
/// the audit row and the events, all committed together (CS-47).
/// </summary>
public sealed class BranchReviewDecider(IDbConnectionFactory database, BranchReviewDependencies dependencies)
{
    private const string ClearFlagColumns = """
        location_review_reason = NULL, location_review_since = NULL,
        pending_public_point = NULL, pending_public_address_text = NULL, pending_location_source = NULL,
        pending_location_accuracy_m = NULL, pending_locality_id = NULL, pending_pincode = NULL
        """;

    // UPDATE reads the row as it was, so the pending columns are copied before they are cleared. A GPS point confirms
    // the location as the owner's own GPS write would have (01 §4.4).
    private const string TakePendingSql = $"""
        UPDATE provider.branches
        SET public_point = pending_public_point, public_address_text = pending_public_address_text,
            location_source = pending_location_source, location_accuracy_m = pending_location_accuracy_m,
            location_confirmed_at = CASE WHEN pending_location_source = 'OWNER_GPS' THEN @now END,
            locality_id = pending_locality_id, pincode = pending_pincode,
            {ClearFlagColumns}
        WHERE id = @branchId
        RETURNING version
        """;

    private const string DropFlagSql = $"""
        UPDATE provider.branches SET {ClearFlagColumns} WHERE id = @branchId RETURNING version
        """;

    // A draft keeps its locality and pincode: they are the owner's address, not the point (design §26.4).
    private const string RemoveDraftPointSql = $"""
        UPDATE provider.branches
        SET public_point = NULL, public_address_text = NULL, location_source = NULL, location_accuracy_m = NULL,
            location_confirmed_at = NULL, {ClearFlagColumns}
        WHERE id = @branchId
        RETURNING version
        """;

    private const string ClearContactFlagSql = """
        UPDATE provider.branches SET contact_review_reason = NULL, contact_review_since = NULL
        WHERE id = @branchId
        RETURNING version
        """;

    /// <summary>Security S-13: the waiting point must still be in Bengaluru, and its locality still public.</summary>
    private const string IsPendingPlaceableSql = $"""
        SELECT EXISTS (
          SELECT 1 FROM provider.branches branch
          JOIN taxonomy.v_public_service_regions region
            ON region.code = @region AND ST_Covers(region.boundary, branch.pending_public_point)
          JOIN taxonomy.v_public_localities locality ON locality.locality_id = branch.pending_locality_id
          WHERE branch.id = @branchId)
        """;

    private const string LocationFactsSql = """
        SELECT round(ST_Distance(branch.public_point, branch.pending_public_point))::int AS movedMetres,
               (SELECT count(*) FROM provider.branch_location_changes change
                WHERE change.branch_id = branch.id
                  AND change.occurred_at > now() - make_interval(days => @windowDays))::int AS changesIn30Days
        FROM provider.branches branch WHERE branch.id = @branchId
        """;

    private const string ContactFactsSql = """
        SELECT NULL::int AS movedMetres, count(*)::int AS changesIn30Days
        FROM provider.branch_contact_changes change
        WHERE change.branch_id = @branchId AND change.occurred_at > now() - make_interval(days => @windowDays)
        """;

    /// <summary>
    /// Security S-14 (01 "Platform staff vs business roles", J10): besides a role on the business, a claim on it that
    /// waits for a decision, or being the author of any change of this branch in the 30-day window, whatever role the
    /// caller holds now.
    /// </summary>
    private const string IsPartySql = """
        SELECT EXISTS (SELECT 1 FROM provider.claims claim
                       WHERE claim.business_id = @businessId AND claim.claimant_user_id = @caller
                         AND claim.status = ANY(@pending))
            OR EXISTS (SELECT 1 FROM provider.branch_location_changes change
                       WHERE change.branch_id = @branchId AND change.actor_user_id = @caller
                         AND change.occurred_at > now() - make_interval(days => @windowDays))
            OR EXISTS (SELECT 1 FROM provider.branch_contact_changes change
                       WHERE change.branch_id = @branchId AND change.actor_user_id = @caller
                         AND change.occurred_at > now() - make_interval(days => @windowDays))
        """;

    /// <summary>Design §26.4: CLEAR or REJECT a flagged location.</summary>
    public async Task<Result<BranchReviewDecisionDto>> DecideLocationAsync(BranchReviewDecision decision,
        CancellationToken ct)
    {
        if (BranchReviewDecisions.ProblemOf(decision.Request, BranchReviewDecisions.LocationReasons) is { } invalid)
            return Result<BranchReviewDecisionDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new BranchWrite(connection, transaction, decision.BranchId, decision.Caller);
        var held = await HoldAsync(write, decision, LocationFlag, ct);
        if (!held.IsSuccess) return Result<BranchReviewDecisionDto>.Fail(held.Error);
        var plan = BranchReviewDecisions.WriteOf(decision.Request.Decision!, held.Value.Locked.Branch);
        if (plan == LocationDecisionWrite.TakePending && !await IsPendingPlaceableAsync(write, ct))
            return Result<BranchReviewDecisionDto>.Fail(BranchReviewErrors.ProposedLocationUnusable);

        var version = await connection.QuerySingleAsync<int>(new CommandDefinition(SqlOf(plan),
            new { branchId = write.BranchId, now = dependencies.Clock.UtcNow }, transaction, cancellationToken: ct));
        // BUG-100: an address that waited was never public, so it is read for barred words as it becomes so.
        await TextHolds.CheckAsync(connection, transaction, ProviderTexts.Branches, [write.BranchId], ct);
        // Design §15.2: a radius drawn around the shop follows it once its point is public (HYBRID only).
        var areasFollowed = plan == LocationDecisionWrite.TakePending
                            && await ServiceAreaWrites.FollowAnchorAsync(write, ct) > 0;
        await RecordLocationDecisionAsync(held.Value, decision.Request, ct);
        if (held.Value.Locked.Branch.IsPublished) await WriteUpdatedAsync(held.Value, areasFollowed, version, ct);
        await transaction.CommitAsync(ct);
        return Result<BranchReviewDecisionDto>.Ok(new BranchReviewDecisionDto(decision.BranchId, version));
    }

    /// <summary>
    /// Design §26.4, DEC-053 item 1: mark a phone flag as checked. The phones were public already, so nothing else
    /// changes and no event is sent.
    /// </summary>
    public async Task<Result<BranchReviewDecisionDto>> DecideContactAsync(BranchReviewDecision decision,
        CancellationToken ct)
    {
        if (BranchReviewDecisions.ProblemOf(decision.Request, BranchReviewDecisions.ContactReasons) is { } invalid)
            return Result<BranchReviewDecisionDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new BranchWrite(connection, transaction, decision.BranchId, decision.Caller);
        var held = await HoldAsync(write, decision, ContactFlag, ct);
        if (!held.IsSuccess) return Result<BranchReviewDecisionDto>.Fail(held.Error);

        var version = await connection.QuerySingleAsync<int>(new CommandDefinition(ClearContactFlagSql,
            new { branchId = write.BranchId }, transaction, cancellationToken: ct));
        await AuditAsync(held.Value, new DecisionAudit(AuditActions.BranchContactReviewCleared,
            AuditCategories.Ownership, held.Value.Locked.Branch.ContactReviewReason!, decision.Request), ct);
        await transaction.CommitAsync(ct);
        return Result<BranchReviewDecisionDto>.Ok(new BranchReviewDecisionDto(decision.BranchId, version));
    }

    private static readonly FlagKind LocationFlag = new(branch => branch.LocationReviewReason, LocationFactsSql);
    private static readonly FlagKind ContactFlag = new(branch => branch.ContactReviewReason, ContactFactsSql);

    /// <summary>Which flag a decision ends, and how its audit facts are read.</summary>
    private sealed record FlagKind(Func<BranchRow, string?> ReasonOf, string FactsSql);

    /// <summary>
    /// The business, then the branch, locked (CS-45), and the refusals in architect F8's order. The branch's business
    /// is read first without a lock; it never changes.
    /// </summary>
    private async Task<Result<DecidedBranch>> HoldAsync(BranchWrite write, BranchReviewDecision decision,
        FlagKind flag, CancellationToken ct)
    {
        var businessId = await write.Connection.ExecuteScalarAsync<Guid?>(new CommandDefinition(
            "SELECT business_id FROM provider.branches WHERE id = @branchId AND archived_at IS NULL", new { branchId = write.BranchId },
            write.Transaction, cancellationToken: ct));
        var business = businessId is { } id
            ? await ProviderScope.BusinessAsync(write.Connection, write.Transaction, id, BusinessLock.ForShare, ct)
            : null;
        var branch = business is null
            ? null
            : await BranchRows.ReadAsync(write.Connection, write.Transaction, write.BranchId, ct);
        if (branch is null || flag.ReasonOf(branch) is null)
            return Result<DecidedBranch>.Fail(BranchReviewErrors.NotFlagged);
        if (await IsPartyAsync(write, business!.Id, ct))
            return Result<DecidedBranch>.Fail(BranchReviewErrors.ConflictOfInterest);
        if (branch.Version != decision.Version)
            return Result<DecidedBranch>.Fail(ProviderErrors.BranchVersionConflict);
        var facts = await write.Connection.QuerySingleAsync<ReviewFacts>(new CommandDefinition(flag.FactsSql,
            new { branchId = write.BranchId, windowDays = BranchReviewQueue.ChangeWindowDays }, write.Transaction,
            cancellationToken: ct));
        return Result<DecidedBranch>.Ok(new DecidedBranch(write, new LockedBranch(branch, business), facts));
    }

    private async Task<bool> IsPartyAsync(BranchWrite write, Guid businessId, CancellationToken ct) =>
        await dependencies.Staff.HoldsBusinessRoleAsync(write.Connection, write.Transaction, write.Caller,
            businessId, ct)
        || await write.Connection.ExecuteScalarAsync<bool>(new CommandDefinition(IsPartySql, new
        {
            businessId,
            caller = write.Caller,
            branchId = write.BranchId,
            pending = VerificationDecider.Pending,
            windowDays = BranchReviewQueue.ChangeWindowDays
        }, write.Transaction, cancellationToken: ct));

    private static Task<bool> IsPendingPlaceableAsync(BranchWrite write, CancellationToken ct) =>
        write.Connection.ExecuteScalarAsync<bool>(new CommandDefinition(IsPendingPlaceableSql,
            new { branchId = write.BranchId, region = LocationChecks.ServiceRegion }, write.Transaction,
            cancellationToken: ct));

    private static string SqlOf(LocationDecisionWrite plan) => plan switch
    {
        LocationDecisionWrite.TakePending => TakePendingSql,
        LocationDecisionWrite.DropFlag => DropFlagSql,
        _ => RemoveDraftPointSql
    };

    /// <summary>
    /// The audit row (MODERATION) and <c>BranchLocationReviewDecided</c> for ST-070's message to the owner (DEC-053
    /// item 2): codes and ids only, never the point, the address or the note.
    /// </summary>
    private async Task RecordLocationDecisionAsync(DecidedBranch held, BranchReviewDecisionRequest request,
        CancellationToken ct)
    {
        var isClear = request.Decision == BranchReviewDecisions.Clear;
        var flagReason = held.Locked.Branch.LocationReviewReason!;
        await AuditAsync(held, new DecisionAudit(
            isClear ? AuditActions.BranchLocationCleared : AuditActions.BranchLocationRejected,
            AuditCategories.Moderation, flagReason, request), ct);
        await dependencies.Recorders.Events.WriteAsync(held.Write, ProviderEvents.BranchLocationReviewDecided,
            new BranchLocationReviewDecidedPayload(held.Write.BranchId, held.Locked.Business.Id, request.Decision!,
                request.ReasonCode!, flagReason), ct);
    }

    /// <summary>
    /// <c>BranchUpdated</c> for a published branch (EVT-09, architect F5): the public fields the decision changed,
    /// compared on the row as it now is, so a REJECT, which changes nothing public, sends none.
    /// </summary>
    private async Task WriteUpdatedAsync(DecidedBranch held, bool areasFollowed, int version, CancellationToken ct)
    {
        var write = held.Write;
        var after = (await BranchRows.ReadAsync(write.Connection, write.Transaction, write.BranchId, ct))!;
        var changed = BranchEventWriter.ChangedByPatch(held.Locked.Branch, after, areasFollowed);
        await dependencies.Recorders.Events.WriteUpdatedAsync(write,
            new BranchChange(held.Locked.Business.Id, changed, after.Status, version), ct);
    }

    private sealed record DecisionAudit(string Action, string Category, string FlagReason,
        BranchReviewDecisionRequest Request);

    /// <summary>
    /// ARC-05, OPS-01.1/01.3: the staff member's reason code and role, the note through the masking writer, and a
    /// diff of codes and counts only (no point, address or phone; security S-16).
    /// </summary>
    private async Task AuditAsync(DecidedBranch held, DecisionAudit audit, CancellationToken ct)
    {
        var write = held.Write;
        var recorders = dependencies.Recorders;
        var actor = await dependencies.Actors.CurrentAsync(write.Connection, write.Transaction, write.Caller, ct);
        await recorders.Audit.WriteAsync(write.Connection, write.Transaction, new AuditEntry(audit.Action,
            audit.Category, AuditTargets.Branch, write.BranchId, actor, recorders.Actors.CurrentCorrelationId())
        {
            BusinessId = held.Locked.Business.Id,
            BranchId = write.BranchId,
            ReasonCode = audit.Request.ReasonCode,
            ReasonText = audit.Request.Note,
            Diff = new
            {
                flagReason = audit.FlagReason,
                status = held.Locked.Branch.Status,
                movedMetres = held.Facts.MovedMetres,
                count = held.Facts.ChangesIn30Days
            }
        }, ct);
    }
}
