using System.Globalization;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff verification queue (API-90.1, API-90.3, AD-01; ST-052 design §3). Staff-only by the endpoint policy;
/// the queue shows no claimant phone or name (UX-AD-05).
/// </summary>
public sealed class VerificationQueue(IDbConnectionFactory database, IIdGenerator ids, IStaffQueries staff,
    ClaimAudit audit, IClock clock)
{
    public const int DefaultPageSize = 25;
    public const int MaximumPageSize = 100;

    private static readonly string[] StaffRoles = [StaffAccess.Moderator, StaffAccess.PlatformAdmin];

    /// <summary>API-90.1: oldest due date first, then id; the cursor is the last row's pair.</summary>
    public async Task<Result<Page<CaseSummaryDto>>> ListAsync(Guid caller, CaseQuery query, CancellationToken ct)
    {
        if (QueryProblem(query) is { } problem) return Result<Page<CaseSummaryDto>>.Fail(problem);
        if (!TryReadCursor(query.Cursor, out var after))
            return Result<Page<CaseSummaryDto>>.Fail(new Error(ErrorCodes.InvalidCursor, "Unknown cursor.",
                StatusCodes.Status400BadRequest));
        var pageSize = Math.Clamp(query.Limit ?? DefaultPageSize, 1, MaximumPageSize);
        var statuses = query.Status is null ? CaseStatuses.Waiting.ToArray() : [query.Status];

        await using var connection = await database.OpenAsync(ct);
        var rows = (await connection.QueryAsync<CaseRow>(new CommandDefinition(ListSql, new
        {
            queue = query.Queue, statuses, assignee = query.Assignee ?? "any", caller,
            afterDue = after?.DueAt.UtcDateTime, afterId = after?.Id, take = pageSize + 1
        }, cancellationToken: ct))).ToList();

        var now = clock.UtcNow;
        var items = rows.Take(pageSize).Select(row => row.ToDto(caller, now)).ToList();
        var next = rows.Count > pageSize ? CursorOf(items[^1]) : null;
        return Result<Page<CaseSummaryDto>>.Ok(new Page<CaseSummaryDto>(items, next));
    }

    private const string SelectCaseSql = """
        SELECT review.id AS caseId, review.claim_id AS claimId, review.queue, review.status, review.priority,
               review.sla_due_at AS slaDueAt, business.display_name AS businessName, claim.claim_type AS claimType,
               claim.submitted_at AS submittedAt, review.assigned_to AS assignedTo,
               (SELECT count(*) FROM provider.claim_evidence evidence
                WHERE evidence.claim_id = claim.id AND evidence.purged_at IS NULL)::int AS evidenceCount,
               (claim.conflict_group_id IS NOT NULL) AS hasConflict
        FROM provider.verification_cases review
        JOIN provider.claims claim ON claim.id = review.claim_id
        JOIN provider.businesses business ON business.id = claim.business_id
        """;

    private const string ListSql = SelectCaseSql + """

        WHERE review.status = ANY(@statuses)
          AND (@queue::text IS NULL OR review.queue = @queue)
          AND (@assignee = 'any' OR (@assignee = 'none' AND review.assigned_to IS NULL)
               OR (@assignee = 'me' AND review.assigned_to = @caller))
          AND (@afterId::uuid IS NULL OR (review.sla_due_at, review.id) > (@afterDue::timestamptz, @afterId))
        ORDER BY review.sla_due_at, review.id
        LIMIT @take
        """;

    /// <summary>AD-01: open cases per queue, by SLA state, and how many nobody has taken.</summary>
    public async Task<QueueSummaryDto> SummaryAsync(CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var now = clock.UtcNow;
        var rows = await connection.QueryAsync<QueueCountDto>(new CommandDefinition("""
            SELECT queue,
                   count(*) FILTER (WHERE sla_due_at > @soon)::int AS onTrack,
                   count(*) FILTER (WHERE sla_due_at <= @soon AND sla_due_at > @now)::int AS dueSoon,
                   count(*) FILTER (WHERE sla_due_at <= @now)::int AS breached,
                   count(*) FILTER (WHERE assigned_to IS NULL)::int AS unassigned
            FROM provider.verification_cases
            WHERE status = ANY(@statuses)
            GROUP BY queue
            ORDER BY queue
            """, new
        {
            now = now.UtcDateTime, soon = now.AddDays(1).UtcDateTime, statuses = CaseStatuses.Waiting.ToArray()
        }, cancellationToken: ct));
        return new QueueSummaryDto(rows.ToList());
    }

    /// <summary>
    /// API-90.3: give an open case to a staff member, the caller by default. A SUBMITTED claim moves to IN_REVIEW
    /// (SM-02 "assign"). Locks the claim row, then the case, as every claim path does (design §8).
    /// </summary>
    public async Task<Result<CaseSummaryDto>> AssignAsync(Guid caller, Guid caseId, AssignCaseRequest request,
        CancellationToken ct)
    {
        var assignee = request.AssigneeId ?? caller;
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var target = await LockCaseAsync(connection, transaction, caseId, ct);
        if (target is null) return Result<CaseSummaryDto>.Fail(VerificationErrors.CaseNotFound);
        if (await AssignProblemAsync(connection, transaction, target, (caller, assignee), request.Reassign, ct)
            is { } problem)
            return Result<CaseSummaryDto>.Fail(problem);

        // Assigning a case to the person who already has it changes nothing, so it writes nothing (no audit row).
        if (target.AssignedTo != assignee)
            await MoveToAssigneeAsync(new AssignScope(connection, transaction, caller, assignee), target, ct);
        await transaction.CommitAsync(ct);
        return Result<CaseSummaryDto>.Ok(await ReadOneAsync(connection, caller, caseId, ct));
    }

    /// <summary>
    /// The claim row, then the case row, in two statements: one <c>FOR UPDATE OF</c> over a join locks in the
    /// plan's order, and withdraw, respond and submit lock the claim before the case (design §8, CS-45).
    /// </summary>
    private static async Task<LockedCase?> LockCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid caseId, CancellationToken ct)
    {
        var claim = await connection.QuerySingleOrDefaultAsync<LockedClaim>(new CommandDefinition("""
            SELECT id AS claimId, status AS claimStatus, claimant_user_id AS claimantId,
                   conflict_group_id AS conflictGroupId, business_id AS businessId, decided_by AS decidedBy
            FROM provider.claims
            WHERE id = (SELECT claim_id FROM provider.verification_cases WHERE id = @caseId)
            FOR UPDATE
            """, new { caseId }, transaction, cancellationToken: ct));
        if (claim is null) return null;
        // The case was found by the subquery above, and cases are never deleted.
        var review = await connection.QuerySingleAsync<LockedReview>(new CommandDefinition("""
            SELECT status, assigned_to AS assignedTo, queue, linked_by AS linkedBy
            FROM provider.verification_cases WHERE id = @caseId FOR UPDATE
            """, new { caseId }, transaction, cancellationToken: ct));
        return new LockedCase(caseId, review, claim);
    }

    private async Task<Error?> AssignProblemAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        LockedCase target, (Guid Caller, Guid Assignee) people, bool isReassign, CancellationToken ct)
    {
        if (target.Review.Status is not (CaseStatuses.Open or CaseStatuses.Assigned or CaseStatuses.WaitingOnClaimant))
            return ProviderErrors.InvalidTransition;
        foreach (var person in new[] { people.Caller, people.Assignee }.Distinct())
            if (await CaseParticipants.IsPartOfCaseAsync(connection, transaction, staff, (person, target.Sides), ct))
                return VerificationErrors.ConflictOfInterest;
        // BUG-040: nobody holds a case they can't decide. Who is barred may still hand it on.
        var bar = DecisionBars.Of(people.Assignee, target.Review.Queue, target.Claim.DecidedBy, target.Review.LinkedBy);
        if (DecisionBars.ErrorOf(bar) is { } barred) return barred;
        // Design §8: its holder may hand a case on, but anyone else moves it only by saying so, so two staff taking
        // it at the same moment can't silently swap it: the second gets 409.
        if (target.AssignedTo is { } holder && holder != people.Caller && holder != people.Assignee && !isReassign)
            return DecisionErrors.CaseAssignedToOther;
        if (people.Assignee != people.Caller
            && !await staff.HoldsRoleAsync(connection, transaction, people.Assignee, StaffRoles, ct))
            return VerificationErrors.AssigneeNotStaff;
        return null;
    }

    private async Task MoveToAssigneeAsync(AssignScope scope, LockedCase target, CancellationToken ct)
    {
        var now = clock.UtcNow.UtcDateTime;
        var claimMoves = target.ClaimStatus == ClaimStatuses.Submitted;
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.verification_cases
            SET assigned_to = @assignee, assigned_at = @now, updated_at = @now, version = version + 1,
                status = CASE WHEN status = 'OPEN' THEN 'ASSIGNED' ELSE status END
            WHERE id = @caseId;
            UPDATE provider.claims SET status = 'IN_REVIEW' WHERE id = @claimId AND @claimMoves;
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, actor_user_id)
            SELECT @historyId, @claimId, 'SUBMITTED', 'IN_REVIEW', @caller WHERE @claimMoves;
            """, new
        {
            scope.Assignee, now, target.CaseId, target.ClaimId, claimMoves, historyId = ids.NewId(), scope.Caller
        }, scope.Transaction, cancellationToken: ct));
        await audit.WriteAsync(scope.Connection, scope.Transaction, scope.Caller,
            new ClaimAuditSubject(AuditActions.CaseAssigned, AuditTargets.Claim, target.ClaimId,
                target.Sides.BusinessId)
            {
                Diff = new
                {
                    caseId = target.CaseId, assigneeId = scope.Assignee, previousAssigneeId = target.AssignedTo,
                    from = target.ClaimStatus,
                    to = claimMoves ? ClaimStatuses.InReview : target.ClaimStatus
                }
            }, ct);
    }

    private async Task<CaseSummaryDto> ReadOneAsync(NpgsqlConnection connection, Guid caller, Guid caseId,
        CancellationToken ct)
    {
        var row = await connection.QuerySingleAsync<CaseRow>(new CommandDefinition(
            SelectCaseSql + " WHERE review.id = @caseId", new { caseId }, cancellationToken: ct));
        return row.ToDto(caller, clock.UtcNow);
    }

    private static Error? QueryProblem(CaseQuery query)
    {
        if (query.Queue is not null && !CaseQueues.All.Contains(query.Queue))
            return VerificationErrors.Validation("queue is not a known queue.");
        if (query.Status is not null && !CaseStatuses.All.Contains(query.Status))
            return VerificationErrors.Validation("status is not a known case status.");
        if (query.Assignee is not (null or "me" or "none" or "any"))
            return VerificationErrors.Validation("assignee must be me, none or any.");
        return null;
    }

    private static string CursorOf(CaseSummaryDto last) =>
        $"{last.SlaDueAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}_{last.CaseId}";

    private static bool TryReadCursor(string? cursor, out (DateTimeOffset DueAt, Guid Id)? after)
    {
        after = null;
        if (cursor is null) return true;
        var parts = cursor.Split('_');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture,
                out var ticks) || ticks > DateTimeOffset.MaxValue.UtcTicks || !Guid.TryParse(parts[1], out var id))
            return false;
        after = (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }

    private sealed record AssignScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid Caller,
        Guid Assignee);

    private sealed record LockedClaim(Guid ClaimId, string ClaimStatus, Guid ClaimantId, Guid? ConflictGroupId,
        Guid BusinessId, Guid? DecidedBy);

    private sealed record LockedReview(string Status, Guid? AssignedTo, string Queue, Guid? LinkedBy);

    private sealed record LockedCase(Guid CaseId, LockedReview Review, LockedClaim Claim)
    {
        public Guid ClaimId => Claim.ClaimId;
        public string ClaimStatus => Claim.ClaimStatus;
        public Guid? AssignedTo => Review.AssignedTo;
        public CaseSides Sides => new(Claim.ClaimantId, Claim.ConflictGroupId, Claim.BusinessId);
    }

    private sealed record CaseRow(Guid CaseId, Guid ClaimId, string Queue, string Status, short Priority,
        DateTime SlaDueAt, string BusinessName, string ClaimType, DateTime SubmittedAt, Guid? AssignedTo,
        int EvidenceCount, bool HasConflict)
    {
        public CaseSummaryDto ToDto(Guid caller, DateTimeOffset now)
        {
            var dueAt = new DateTimeOffset(DateTime.SpecifyKind(SlaDueAt, DateTimeKind.Utc));
            return new CaseSummaryDto(CaseId, ClaimId, Queue, Status, Priority, dueAt, SlaStates.Of(dueAt, now),
                BusinessName, ClaimType,
                new DateTimeOffset(DateTime.SpecifyKind(SubmittedAt, DateTimeKind.Utc)),
                AssignedTo is { } assignee ? new CaseAssigneeDto(assignee, assignee == caller) : null,
                EvidenceCount, HasConflict);
        }
    }
}
