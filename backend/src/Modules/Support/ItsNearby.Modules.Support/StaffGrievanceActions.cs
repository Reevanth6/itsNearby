using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Support.Contracts;
using ItsNearby.Modules.Trust.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Support;

/// <summary>
/// Staff actions on a grievance (API-90.21; design §4, §10): assign, acknowledge, decide. Each one, in one transaction:
/// locks the ticket's row, checks the If-Match version and the conflict-of-interest rule, changes the row and its
/// version, and writes the history row, the audit entry and the outbox event (CS-47, ARC-04.1, ARC-05). Only the
/// ticket's row is locked, so two actions never wait on each other in a cycle (CS-45).
/// </summary>
internal sealed class StaffGrievanceActions(
    IDbConnectionFactory database, GrievanceConflicts conflicts, IStaffQueries staff,
    GrievanceActionWriter writer, StaffGrievanceQueue queue, IReportCases reportCases)
{
    private const int MinNoteLength = 10;
    private const int MaxNoteLength = 2000;
    private static readonly string[] StaffRoles = [StaffAccess.Moderator, StaffAccess.PlatformAdmin];

    /// <summary>To the caller, or to a named moderator or admin. Assigning starts the work: IN_PROGRESS.</summary>
    public Task<Result<GrievanceDto>> AssignAsync(Guid caller, Guid id, int version, AssignGrievanceRequest request,
        CancellationToken ct) =>
        ActAsync(caller, id, version, async (scope, row) =>
        {
            var assignee = request.AssigneeId ?? caller;
            if (assignee != caller && await conflicts.ProblemForAsync(scope, row.Parties, assignee, ct) is { } problem)
                return problem;
            if (row.AssignedTo is { } holder && holder != caller && holder != assignee && !request.Reassign)
                return StaffGrievanceErrors.AssignedToOther;
            if (assignee != caller
                && !await staff.HoldsRoleAsync(scope.Connection, scope.Transaction, assignee, StaffRoles, ct))
                return StaffGrievanceErrors.AssigneeNotStaff;
            await writer.ChangeAsync(scope, row, new GrievanceChange(caller, GrievanceValues.InProgress,
                AuditActions.GrievanceAssigned)
            {
                AssignedTo = assignee, Diff = new { assigneeId = assignee, previousAssigneeId = row.AssignedTo }
            }, ct);
            return null;
        }, ct, isAssign: true);

    /// <summary>RECEIVED → ACKNOWLEDGED: the 24-hour promise is met (design §4, Q7).</summary>
    public Task<Result<GrievanceDto>> AcknowledgeAsync(Guid caller, Guid id, int version, CancellationToken ct) =>
        ActAsync(caller, id, version, async (scope, row) =>
        {
            if (row.Status != GrievanceValues.Received) return StaffGrievanceErrors.InvalidTransition;
            await writer.ChangeAsync(scope, row, new GrievanceChange(caller, GrievanceValues.Acknowledged,
                AuditActions.GrievanceAcknowledged)
            { Event = SupportEvents.GrievanceAcknowledged }, ct);
            return null;
        }, ct);

    /// <summary>RESOLVED or REJECTED, with a reason code and a note for the complainant (OPS-01.3).</summary>
    public Task<Result<GrievanceDto>> DecideAsync(Guid caller, Guid id, int version, DecideGrievanceRequest request,
        CancellationToken ct)
    {
        var note = request.Note?.Trim() ?? "";
        if (request.Outcome is null || !GrievanceReasons.ByOutcome.TryGetValue(request.Outcome, out var reasons))
            return Task.FromResult(Result<GrievanceDto>.Fail(
                StaffGrievanceErrors.Invalid("outcome must be RESOLVED or REJECTED.")));
        if (request.ReasonCode is null || !reasons.Contains(request.ReasonCode))
            return Task.FromResult(Result<GrievanceDto>.Fail(
                StaffGrievanceErrors.Invalid("reasonCode is not one of the outcome's reasons.")));
        if (note.Length is < MinNoteLength or > MaxNoteLength)
            return Task.FromResult(Result<GrievanceDto>.Fail(
                StaffGrievanceErrors.Invalid($"note must be {MinNoteLength}–{MaxNoteLength} characters.")));
        return ActAsync(caller, id, version, async (scope, row) =>
        {
            if (request.LinkedModerationCaseId is { } linked
                && !await reportCases.ExistsAsync(scope.Connection, scope.Transaction, linked, ct))
                return StaffGrievanceErrors.LinkedCaseUnknown;
            await writer.ChangeAsync(scope, row, new GrievanceChange(caller, request.Outcome,
                AuditActions.GrievanceDecided)
            {
                Decision = new GrievanceDecision(request.ReasonCode, note, request.LinkedModerationCaseId),
                Event = SupportEvents.GrievanceDecided, Diff = new
                {
                    from = row.Status, to = request.Outcome,
                    reasonCode = request.ReasonCode
                }
            }, ct);
            return null;
        }, ct);
    }

    /// <summary>
    /// Locks the ticket, then refuses an unknown one, a stale version, a decided one, a conflict of interest and a
    /// ticket someone else holds (but for an assignment), in that order;
    /// otherwise runs the action and answers the ticket as it now is.
    /// </summary>
    private async Task<Result<GrievanceDto>> ActAsync(Guid caller, Guid id, int version,
        Func<SupportScope, GrievanceRow, Task<Error?>> action, CancellationToken ct, bool isAssign = false)
    {
        await using (var connection = await database.OpenAsync(ct))
        {
            await using var transaction = await connection.BeginTransactionAsync(ct);
            var scope = new SupportScope(connection, transaction);
            var row = await connection.QuerySingleOrDefaultAsync<GrievanceRow>(new CommandDefinition(
                $"SELECT {GrievanceRow.Columns} FROM support.grievances WHERE id = @id FOR UPDATE", new { id },
                transaction, cancellationToken: ct));
            var problem = await ProblemOfAsync(scope, row, caller, version, isAssign, ct);
            problem ??= await action(scope, row!);
            if (problem is not null) return Result<GrievanceDto>.Fail(problem);
            await transaction.CommitAsync(ct);
        }
        return await queue.GetAsync(caller, id, ct);
    }

    /// <summary>Assigning checks the holder itself: it may take a ticket over by saying so (Reassign).</summary>
    private async Task<Error?> ProblemOfAsync(SupportScope scope, GrievanceRow? row, Guid caller, int version,
        bool isAssign, CancellationToken ct)
    {
        if (row is null) return StaffGrievanceErrors.NotFound;
        if (row.Version != version) return StaffGrievanceErrors.VersionConflict;
        if (!row.IsOpen) return StaffGrievanceErrors.InvalidTransition;
        if (await conflicts.ProblemForAsync(scope, row.Parties, caller, ct) is { } conflict) return conflict;
        return !isAssign && row.AssignedTo is { } holder && holder != caller
            ? StaffGrievanceErrors.AssignedToOther
            : null;
    }
}
