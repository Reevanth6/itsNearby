using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-90.4a (AD-03 Escalate, DEC-045, design §27.1): a moderator hands a STANDARD case to the platform admins.
/// The case moves to HIGH_RISK, open and unassigned, with its due date kept (Q6). Nothing reaches the claimant:
/// no event and no claim field, since the queue a case sits in is a fraud signal (S-5).
/// </summary>
public sealed class CaseEscalation(IDbConnectionFactory database, DecisionDependencies dependencies)
{
    public async Task<Result<CaseDto>> EscalateAsync(StaffCaller caller, Guid caseId, int claimVersion,
        EscalateCaseRequest request, CancellationToken ct)
    {
        if (CaseActions.ProblemOf(request) is { } invalid) return Result<CaseDto>.Fail(invalid);
        await using (var connection = await database.OpenAsync(ct))
        {
            await using var transaction = await connection.BeginTransactionAsync(ct);
            var scope = new CaseActionScope(connection, transaction, caller.UserId, dependencies);
            var businessId = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
                SELECT claim.business_id FROM provider.verification_cases review
                JOIN provider.claims claim ON claim.id = review.claim_id WHERE review.id = @caseId
                """, new { caseId }, transaction, cancellationToken: ct));
            if (businessId is not { } business) return Result<CaseDto>.Fail(VerificationErrors.CaseNotFound);
            // §8: the business lock first; a decision on the same case takes it too, so the two serialise.
            await ProviderLocks.LockBusinessAsync(connection, transaction, business, ct);
            var locked = await CaseActions.LockRowsAsync(scope, caseId, ct);
            if (locked.Queue != CaseQueues.Standard || !CaseActions.IsOpen(locked))
                return Result<CaseDto>.Fail(CaseActionErrors.CaseNotEscalatable);
            if (await CaseActions.CallerProblemAsync(scope, locked, claimVersion, ct) is { } refused)
                return Result<CaseDto>.Fail(refused);
            await WriteAsync(scope, locked, request, ct);
            await transaction.CommitAsync(ct);
        }
        return await dependencies.Cases.GetAsync(caller.UserId, caseId, ct);
    }

    private static async Task WriteAsync(CaseActionScope scope, ActionCase locked, EscalateCaseRequest request,
        CancellationToken ct)
    {
        var now = scope.Dependencies.Clock.UtcNow.UtcDateTime;
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.verification_cases
            SET queue = 'HIGH_RISK', status = 'OPEN', assigned_to = NULL, assigned_at = NULL,
                escalated_at = @now, escalated_by = @caller, escalation_reason = @ReasonCode,
                updated_at = @now, version = version + 1
            WHERE id = @CaseId
            """, new { now, caller = scope.Caller, request.ReasonCode, locked.CaseId }, scope.Transaction,
            cancellationToken: ct));
        var noteId = await CaseActions.WriteNoteAsync(scope, locked.CaseId, request.Note!, now, ct);
        await CaseActions.AuditAsync(scope, (AuditActions.CaseEscalated, locked.ClaimId, locked.BusinessId),
            (request.ReasonCode,
                new { caseId = locked.CaseId, from = locked.Queue, to = CaseQueues.HighRisk, noteId }), ct);
    }
}
