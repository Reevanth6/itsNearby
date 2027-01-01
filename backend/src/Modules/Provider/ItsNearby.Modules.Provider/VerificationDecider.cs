using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-90.4: a staff decision on a claim or its appeal (SM-02, PROV-03, OPS-01; ST-052 design §6). One
/// transaction, in the one order of design §8: the business's advisory lock, its pending claims by id, their
/// cases by id, and the business row last. State, history, events and audit commit together (CS-47).
/// </summary>
public sealed class VerificationDecider(IDbConnectionFactory database, DecisionDependencies dependencies)
{
    /// <summary>A claim still waiting for a decision; an approval rejects the others in its group (SM-02).</summary>
    public static readonly string[] Pending =
        [ClaimStatuses.Submitted, ClaimStatuses.InReview, ClaimStatuses.InfoRequested, ClaimStatuses.Appealed];

    public async Task<Result<CaseDto>> DecideAsync(StaffCaller caller, Guid caseId, int claimVersion,
        DecisionRequest request, CancellationToken ct)
    {
        if (Decisions.ProblemOf(request) is { } invalid) return Result<CaseDto>.Fail(invalid);
        var closedCategories = await dependencies.ClosedCategories.ReadAsync(ct);
        await using (var connection = await database.OpenAsync(ct))
        {
            await using var transaction = await connection.BeginTransactionAsync(ct);
            var scope = new DecisionScope(connection, transaction, caller, request, closedCategories);
            var locked = await LockAsync(scope, caseId, ct);
            if (locked is null) return Result<CaseDto>.Fail(VerificationErrors.CaseNotFound);
            if (await ProblemOfAsync(scope, locked, claimVersion, ct) is { } problem)
                return Result<CaseDto>.Fail(problem);
            if (await new DecisionWrites(scope, locked, dependencies).ApplyAsync(ct) is { } refused)
                return Result<CaseDto>.Fail(refused);
            await transaction.CommitAsync(ct);
        }
        return await dependencies.Cases.GetAsync(caller.UserId, caseId, ct);
    }

    private static async Task<LockedDecision?> LockAsync(DecisionScope scope, Guid caseId, CancellationToken ct)
    {
        var target = await scope.Connection.QuerySingleOrDefaultAsync<(Guid ClaimId, Guid BusinessId)?>(
            new CommandDefinition("""
                SELECT claim.id, claim.business_id
                FROM provider.verification_cases review
                JOIN provider.claims claim ON claim.id = review.claim_id
                WHERE review.id = @caseId
                """, new { caseId }, scope.Transaction, cancellationToken: ct));
        if (target is not { } found) return null;

        await ProviderLocks.LockBusinessAsync(scope.Connection, scope.Transaction, found.BusinessId, ct);
        var claims = (await scope.Connection.QueryAsync<LockedClaimRow>(new CommandDefinition("""
            SELECT id, status, claimant_user_id AS claimantId, decided_by AS decidedBy, version
            FROM provider.claims
            WHERE business_id = @BusinessId AND (id = @ClaimId OR status = ANY(@pending))
            ORDER BY id
            FOR UPDATE
            """, new { found.BusinessId, found.ClaimId, pending = Pending }, scope.Transaction,
            cancellationToken: ct))).ToList();
        var cases = (await scope.Connection.QueryAsync<LockedCaseRow>(new CommandDefinition("""
            SELECT id, claim_id AS claimId, queue, status, assigned_to AS assignedTo, linked_by AS linkedBy
            FROM provider.verification_cases
            WHERE claim_id = ANY(@claimIds)
            ORDER BY id
            FOR UPDATE
            """, new { claimIds = claims.Select(claim => claim.Id).ToArray() }, scope.Transaction,
            cancellationToken: ct))).ToList();
        var business = await scope.Connection.QuerySingleAsync<LockedBusinessRow>(new CommandDefinition("""
            SELECT id, verification_status AS verificationStatus, management_status AS managementStatus
            FROM provider.businesses WHERE id = @BusinessId
            FOR UPDATE
            """, new { found.BusinessId }, scope.Transaction, cancellationToken: ct));
        return new LockedDecision(claims.Single(claim => claim.Id == found.ClaimId),
            cases.Single(review => review.ClaimId == found.ClaimId), claims, cases, business);
    }

    /// <summary>The rules of design §2, in the order a caller can fix them: what, who, then when.</summary>
    private async Task<Error?> ProblemOfAsync(DecisionScope scope, LockedDecision locked, int claimVersion,
        CancellationToken ct)
    {
        var caller = scope.Caller.UserId;
        var isOnAppeal = Decisions.OnAppeal.Contains(scope.Request.Decision!);
        if (locked.Case.Status is not (CaseStatuses.Open or CaseStatuses.Assigned))
            return ProviderErrors.InvalidTransition;
        if (isOnAppeal != (locked.Claim.Status == ClaimStatuses.Appealed)) return ProviderErrors.InvalidTransition;
        if (locked.Claims.Any(claim => claim.ClaimantId == caller)
            || await dependencies.Staff.HoldsBusinessRoleAsync(scope.Connection, scope.Transaction, caller,
                locked.Business.Id, ct))
            return VerificationErrors.ConflictOfInterest;
        if (locked.Case.Queue != CaseQueues.Standard && !await dependencies.Staff.HoldsRoleAsync(scope.Connection,
                scope.Transaction, caller, [StaffAccess.PlatformAdmin], ct))
            return DecisionErrors.AdminOnly;
        var bar = DecisionBars.Of(caller, locked.Case.Queue, locked.Claim.DecidedBy, locked.Case.LinkedBy);
        if (DecisionBars.ErrorOf(bar) is { } barred) return barred;
        // D038, after the who-may-decide checks, which win: a verified business changes hands only by a transfer,
        // so an appeal that raced its approval can't win.
        if (scope.Request.Decision == Decisions.Approve
            && locked.Business.VerificationStatus == BusinessStatuses.Verified)
            return ProviderErrors.TransferRequired;
        // ST-081 design §6: OwnerRoleGrant gives an account that isn't ACTIVE no role, so the approval would leave the
        // business verified with nobody owning it. A lock between this and the grant is ROLE_GRANT_SKIPPED.
        if (scope.Request.Decision == Decisions.Approve
            && !(await dependencies.Staff.SummariesAsync(scope.Connection, scope.Transaction,
                [locked.Claim.ClaimantId], ct)).Any(claimant => claimant.IsActive))
            return DecisionErrors.ClaimantNotActive;
        // ST-064: read under the business's lock, so it covers an old draft, a reclaimed or linked listing and a
        // category added while the claim waited.
        if (scope.Request.Decision == Decisions.Approve && await scope.ClosedCategories.RefusalOfBusinessAsync(
                scope.Connection, scope.Transaction, locked.Business.Id, ct) is { } closed)
            return closed;
        // DEC-128: under the claim's lock, which a deletion takes too (API-90.2b).
        if (scope.Request.Decision == Decisions.Approve && await StaffEvidenceDeletion.LeftAGapAsync(
                scope.Connection, scope.Transaction, locked.Claim.Id, ct))
            return EvidenceDeletionErrors.EvidenceDeleted;
        if (locked.Case.AssignedTo is { } assignee && assignee != caller) return DecisionErrors.CaseAssignedToOther;
        return locked.Claim.Version == claimVersion ? null : DecisionErrors.VersionConflict;
    }
}

/// <summary>What <see cref="VerificationDecider"/> needs besides its database (CS-13).</summary>
public sealed record DecisionDependencies(IIdGenerator Ids, IClock Clock, OutboxWriter Outbox, IAuditLog Audit,
    IAuditActors Actors, IStaffQueries Staff, VerificationCaseReader Cases, ClosedCategories ClosedCategories);

internal sealed record DecisionScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction, StaffCaller Caller,
    DecisionRequest Request, ClosedCategoryCheck ClosedCategories);

internal sealed record LockedClaimRow(Guid Id, string Status, Guid ClaimantId, Guid? DecidedBy, int Version);

internal sealed record LockedCaseRow(Guid Id, Guid ClaimId, string Queue, string Status, Guid? AssignedTo,
    Guid? LinkedBy);

internal sealed record LockedBusinessRow(Guid Id, string VerificationStatus, string ManagementStatus);

/// <summary>The rows a decision holds: its claim and case, and the business's pending claims and cases.</summary>
internal sealed record LockedDecision(LockedClaimRow Claim, LockedCaseRow Case, IReadOnlyList<LockedClaimRow> Claims,
    IReadOnlyList<LockedCaseRow> Cases, LockedBusinessRow Business);
