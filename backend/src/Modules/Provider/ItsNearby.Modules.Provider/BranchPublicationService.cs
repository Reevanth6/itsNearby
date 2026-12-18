using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="BranchPublicationService"/> needs besides its stores (CS-13).</summary>
public sealed record BranchPublicationDependencies(BranchService Branches, BranchRecorders Recorders);

/// <summary>
/// Publishing, hiding and archiving a branch (ST-051 slice 4a: API-40.13, API-40.14, SM-04; design §16.2, DEC-051).
/// The owner's action (<c>business.profile.edit</c>): the caller is checked on a short unlocked read first, so anyone
/// else gets 404 and the branch's manager 403 for any body. Then the business and the branch are locked in that order
/// (CS-45), checked again, and changed in one UPDATE each, with the audit row and <c>BranchUpdated</c> in the same
/// transaction (ARC-04, ARC-05).
/// </summary>
public sealed class BranchPublicationService(IDbConnectionFactory database, BranchAccess access,
    BranchPublicationDependencies dependencies)
{
    public async Task<Result<BranchPublicationDto>> PublishAsync(BranchVersionedWrite request, CancellationToken ct)
    {
        var current = await CheckCallerAsync(request, ct);
        if (!current.IsSuccess) return Result<BranchPublicationDto>.Fail(current.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await access.LockAsync(connection, transaction, new BranchLockRequest(request,
            current.Value.BusinessId, BusinessLock.ForUpdate, ProviderPermissions.BusinessProfileEdit), ct);
        if (!locked.IsSuccess) return Result<BranchPublicationDto>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, request.BranchId, request.Caller);
        var facts = await PublishFactsAsync(write, locked.Value, ct);
        var errors = PublishCheck.ErrorsOf(facts);
        if (errors.Count > 0) return Result<BranchPublicationDto>.Fail(ProviderErrors.PublishBlocked(errors));
        // Publishing a published branch changes nothing: no new version, audit row or event.
        if (!locked.Value.Branch.IsPublished)
        {
            await PublishBusinessAsync(write, locked.Value.Business.Id, ct);
            await ChangeStatusAsync(write, locked.Value, new StatusMove(BranchStatuses.Published, null), ct);
        }
        await transaction.CommitAsync(ct);
        var branch = await dependencies.Branches.ReadDtoAsync(connection, request.BranchId, ct);
        return Result<BranchPublicationDto>.Ok(new BranchPublicationDto(branch, PublishCheck.WarningsOf(facts)));
    }

    /// <summary>API-40.14: PUBLISHED → HIDDEN (SM-04); anything else is 422.</summary>
    public async Task<Result<BranchPublicationDto>> UnpublishAsync(BranchStatusChange change, CancellationToken ct)
    {
        var current = await CheckCallerAsync(change.Write, ct);
        if (!current.IsSuccess) return Result<BranchPublicationDto>.Fail(current.Error);
        var reason = BranchReasons.Check(change.Reason, BranchReasons.Unpublish);
        if (!reason.IsSuccess) return Result<BranchPublicationDto>.Fail(reason.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await LockForStatusAsync(connection, transaction, change.Write, current.Value, ct);
        if (!locked.IsSuccess) return Result<BranchPublicationDto>.Fail(locked.Error);
        if (!locked.Value.Branch.IsPublished)
            return Result<BranchPublicationDto>.Fail(ProviderErrors.BranchNotPublished);
        var write = new BranchWrite(connection, transaction, change.Write.BranchId, change.Write.Caller);
        await ChangeStatusAsync(write, locked.Value, new StatusMove(BranchStatuses.Hidden, reason.Value), ct);
        await transaction.CommitAsync(ct);
        return Result<BranchPublicationDto>.Ok(new BranchPublicationDto(
            await dependencies.Branches.ReadDtoAsync(connection, change.Write.BranchId, ct), []));
    }

    /// <summary>
    /// API-40.14: any status → ARCHIVED (SM-04). The rows stay as history (PROV-04.3), the private address is deleted
    /// (security review ST-051 S-3), and the branch is gone from the provider API: every read of it is 404.
    /// </summary>
    public async Task<Result<bool>> ArchiveAsync(BranchStatusChange change, CancellationToken ct)
    {
        var current = await CheckCallerAsync(change.Write, ct);
        if (!current.IsSuccess) return Result<bool>.Fail(current.Error);
        var reason = BranchReasons.Check(change.Reason, BranchReasons.Archive);
        if (!reason.IsSuccess) return Result<bool>.Fail(reason.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await LockForStatusAsync(connection, transaction, change.Write, current.Value, ct);
        if (!locked.IsSuccess) return Result<bool>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, change.Write.BranchId, change.Write.Caller);
        await ChangeStatusAsync(write, locked.Value, new StatusMove(BranchStatuses.Archived, reason.Value), ct);
        await PrivateAddresses.DeleteAsync(write, ct);
        await transaction.CommitAsync(ct);
        return Result<bool>.Ok(true);
    }

    /// <summary>
    /// The first check, unlocked: 404 unless the caller may edit the branch, then 403 unless they may also act for
    /// the business (ID-03.1: its BRANCH_MANAGER knows it exists).
    /// </summary>
    private async Task<Result<BranchRow>> CheckCallerAsync(BranchVersionedWrite request, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var branch = await access.ReadAllowedAsync(connection, request.Caller, request.BranchId, ct);
        if (branch is null) return Result<BranchRow>.Fail(ProviderErrors.BranchNotFound);
        var business = await ProviderScope.BusinessAsync(connection, null, branch.BusinessId, BusinessLock.None, ct);
        return business is not null && await access.Scope.AllowsAsync(connection, null,
            new ScopeCheck(request.Caller, business, branch.Id, ProviderPermissions.BusinessProfileEdit,
                branch.Status), ct)
            ? Result<BranchRow>.Ok(branch)
            : Result<BranchRow>.Fail(ProviderErrors.BranchPublicationForbidden);
    }

    private Task<Result<LockedBranch>> LockForStatusAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        BranchVersionedWrite request, BranchRow current, CancellationToken ct) =>
        access.LockAsync(connection, transaction, new BranchLockRequest(request, current.BusinessId,
            BusinessLock.ForShare, ProviderPermissions.BusinessProfileEdit), ct);

    private static Task<PublishFacts> PublishFactsAsync(BranchWrite write, LockedBranch locked, CancellationToken ct) =>
        write.Connection.QuerySingleAsync<PublishFacts>(new CommandDefinition("""
            SELECT business.verification_status AS verificationStatus,
                   business.publication_status AS publicationStatus,
                   business.operational_status AS operationalStatus,
                   branch.status AS branchStatus, branch.location_type AS locationType,
                   branch.public_point IS NOT NULL AS hasPublicPoint,
                   branch.location_review_reason IS NOT NULL AS isLocationUnderReview,
                   (SELECT count(*)::int FROM provider.branch_contacts contact
                    WHERE contact.branch_id = branch.id AND contact.kind = 'PHONE' AND contact.is_public)
                     AS publicPhones,
                   (SELECT count(*)::int FROM provider.service_areas area
                    WHERE area.branch_id = branch.id) AS serviceAreas,
                   (SELECT count(*)::int FROM provider.branch_hours hours
                    WHERE hours.branch_id = branch.id) AS hoursRows
            FROM provider.branches branch
            JOIN provider.businesses business ON business.id = branch.business_id
            WHERE branch.id = @branchId AND business.id = @businessId
            """, new { branchId = write.BranchId, businessId = locked.Business.Id }, write.Transaction,
            cancellationToken: ct));

    /// <summary>
    /// A verified business still in DRAFT is published with its first branch, or no branch of it could ever be public
    /// (<c>v_public_branches</c> needs both). Already held <c>FOR NO KEY UPDATE</c>.
    /// </summary>
    private static Task PublishBusinessAsync(BranchWrite write, Guid businessId, CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.businesses SET publication_status = 'PUBLISHED'
            WHERE id = @businessId AND publication_status = 'DRAFT'
            """, new { businessId }, write.Transaction, cancellationToken: ct));

    /// <summary>
    /// One UPDATE of the branch (its version moves once), the audit row, and <c>BranchUpdated</c> when the branch is
    /// public before or after: a draft archived or a hidden branch archived tells Search nothing.
    /// </summary>
    private async Task ChangeStatusAsync(BranchWrite write, LockedBranch locked, StatusMove move, CancellationToken ct)
    {
        var version = await write.Connection.QuerySingleAsync<int>(new CommandDefinition(
            move.Status == BranchStatuses.Archived ? ArchiveSql : ChangeStatusSql,
            new { status = move.Status, branchId = write.BranchId }, write.Transaction, cancellationToken: ct));
        await AuditAsync(write, locked, move, ct);
        if (locked.Branch.IsPublished || move.Status == BranchStatuses.Published)
            await dependencies.Recorders.Events.WriteUpdatedAsync(write,
                new BranchChange(locked.Business.Id, [BranchChangedFields.Status], move.Status, version), ct);
    }

    private const string ChangeStatusSql = """
        UPDATE provider.branches
        SET status = @status, published_at = CASE WHEN @status = 'PUBLISHED' THEN now() ELSE published_at END
        WHERE id = @branchId
        RETURNING version
        """;

    /// <summary>
    /// An archived branch leaves the staff lists: its flags and whatever location waited are cleared with the archive
    /// (design §31, architect F3), so nobody decides a branch that answers 404 everywhere.
    /// </summary>
    private const string ArchiveSql = """
        UPDATE provider.branches
        SET status = @status, archived_at = now(),
            location_review_reason = NULL, location_review_since = NULL,
            contact_review_reason = NULL, contact_review_since = NULL,
            pending_public_point = NULL, pending_public_address_text = NULL, pending_location_source = NULL,
            pending_location_accuracy_m = NULL, pending_locality_id = NULL, pending_pincode = NULL
        WHERE id = @branchId
        RETURNING version
        """;

    private Task AuditAsync(BranchWrite write, LockedBranch locked, StatusMove move, CancellationToken ct) =>
        dependencies.Recorders.Audit.WriteAsync(write.Connection, write.Transaction, new AuditEntry(
            ActionOf(move.Status), AuditCategories.General, AuditTargets.Branch, write.BranchId,
            dependencies.Recorders.Actors.CurrentUser(write.Caller),
            dependencies.Recorders.Actors.CurrentCorrelationId())
        {
            BusinessId = locked.Business.Id,
            BranchId = write.BranchId,
            Diff = new { from = locked.Branch.Status, to = move.Status, reasonCode = move.ReasonCode }
        }, ct);

    private static string ActionOf(string status) => status switch
    {
        BranchStatuses.Published => AuditActions.BranchPublished,
        BranchStatuses.Hidden => AuditActions.BranchUnpublished,
        _ => AuditActions.BranchArchived
    };

    private sealed record StatusMove(string Status, string? ReasonCode);
}
