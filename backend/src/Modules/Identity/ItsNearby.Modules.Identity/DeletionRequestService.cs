using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.10 account deletion and data export requests (ID-05.1, ID-05.3, 05 §4 rights handling). Each needs a
/// fresh step-up grant for its own purpose, spent in the same transaction as the request (01 §1.3). A user has at
/// most one open request per kind (ux_deletion_open): asking again returns the open one, and starts its job again when
/// that failed for good (BUG-036). This records the request, enqueues the worker job that carries it out right away
/// (DeletionRequestProcessor, DEC-008) and, for a deletion, publishes AccountDeletionRequested (EVT-04) for the modules
/// that hold the user's data.
/// </summary>
public sealed class DeletionRequestService(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    IStepUpGrants stepUpGrants, OutboxWriter outbox, JobScheduler jobs, PrivacyOptions privacy, IAuditLog audit,
    IAuditActors actors, IAccountClosurePreview closure)
{
    private const string UserAggregate = "User";

    public async Task<Outcome<DeletionRequestDto>> RequestAsync(SignedInSession caller, DeletionRequestInput input,
        string? stepUpToken, Guid correlationId, CancellationToken ct)
    {
        if (input.Kind is not { } kind || !DeletionKinds.StepUpPurposeByKind.TryGetValue(kind, out var purpose))
            return Outcome<DeletionRequestDto>.Fail(IdentityErrors.Validation(
                $"kind must be {DeletionKinds.AccountDeletion} or {DeletionKinds.DataExport}."));

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // Also checks that the session is live and the user active (IStepUpGrants).
        if (!await stepUpGrants.TryConsumeAsync(caller.SessionId, purpose, stepUpToken, transaction, ct))
            return Outcome<DeletionRequestDto>.Fail(IdentityErrors.StepUpRequired);
        var isDeletion = kind == DeletionKinds.AccountDeletion;
        if (isDeletion && await IsLastAdminAsync(connection, transaction, caller.UserId, ct))
            return Outcome<DeletionRequestDto>.Fail(IdentityErrors.LastPlatformAdmin);

        var now = clock.UtcNow;
        // The WHERE matches the partial unique index ux_deletion_open, so a second open request is not created.
        var createdId = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            INSERT INTO identity.deletion_requests (id, user_id, kind, scheduled_for, created_at, updated_at)
            VALUES (@id, @userId, @kind, @dueBy, @now, @now)
            ON CONFLICT (user_id, kind) WHERE status IN ('REQUESTED','BLOCKED','PROCESSING') DO NOTHING
            RETURNING id
            """, new
        {
            id = ids.NewId(), userId = caller.UserId, kind, dueBy = now.AddDays(privacy.RequestDueDays), now
        }, transaction, cancellationToken: ct));
        if (createdId is { } requestId)
        {
            if (isDeletion)
                await outbox.WriteAsync(connection, transaction, IdentityEvents.AccountDeletionRequested,
                    UserAggregate, caller.UserId, new AccountDeletionRequestedPayload(caller.UserId, requestId),
                    correlationId, actorUserId: caller.UserId);
            // ARC-05.1: a new request only; a repeat writes no second row or event.
            await audit.WriteAsync(connection, transaction, new AuditEntry(
                isDeletion
                    ? AuditActions.AccountDeletionRequested
                    : AuditActions.DataExportRequested,
                AuditCategories.Privacy, AuditTargets.DeletionRequest, requestId, actors.CurrentUser(caller.UserId),
                correlationId), ct);
        }

        var open = await connection.QuerySingleAsync<OpenRequest>(new CommandDefinition("""
            SELECT id, kind, status, created_at AS requestedAtUtc, scheduled_for AS dueByUtc
            FROM identity.deletion_requests
            WHERE user_id = @userId AND kind = @kind AND status IN ('REQUESTED','BLOCKED','PROCESSING')
            """, new { userId = caller.UserId, kind }, transaction, cancellationToken: ct));
        // DEC-008: carried out right away by the worker (DeletionRequestProcessor), in its own transaction. A repeat
        // enqueues too: the dedup key keeps one active job, so it does something only when the request's job failed for
        // good, which would else leave the person without their file or their deletion (BUG-036).
        await jobs.EnqueueAsync(connection, transaction, new NewJob(DeletionRequestProcessor.JobTypeName,
            new DeletionRequestJobPayload(open.Id), DedupKey: $"{DeletionRequestProcessor.JobTypeName}:{open.Id}",
            CorrelationId: correlationId), ct);
        // S-2: confirmed with a code, a new request or a repeat, so the file is this browser's to download now.
        await ConfirmAsync(connection, transaction, open.Id, caller.SessionId, ct);
        // ID-05.2: named, never refused. The page has told the person before the code (AccountRequestReader).
        var blockers = isDeletion
            ? (await closure.BusinessesOfAsync(connection, transaction, caller.UserId, ct))
                .Where(business => business.Outcome != ClosureOutcomes.StaysWithCoOwner)
                .Select(business => new DeletionBlocker(DeletionBlocker.SoleOwner, business.Id, business.Name,
                    business.Outcome)).ToList()
            : [];
        await transaction.CommitAsync(ct);
        return Outcome<DeletionRequestDto>.Ok(new DeletionRequestDto(open.Id, open.Kind, open.Status,
            open.RequestedAt, open.DueBy, blockers));
    }

    /// <summary>
    /// Whether no other platform admin stays: one who has asked for their own deletion doesn't count. The admins' role
    /// rows are locked, as <see cref="StaffRoleCommands"/> does, so of two who ask at once the second is refused.
    /// </summary>
    private static async Task<bool> IsLastAdminAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken ct)
    {
        var admins = (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT user_id FROM identity.role_assignments
            WHERE role = @admin AND status = 'ACTIVE' ORDER BY id FOR UPDATE
            """, new { admin = StaffAccess.PlatformAdmin }, transaction, cancellationToken: ct))).ToList();
        if (!admins.Contains(userId)) return false;
        // Read after the locks, so a request that committed while this one waited is seen.
        var leaving = await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT user_id FROM identity.deletion_requests
            WHERE user_id = ANY(@admins) AND kind = @deletion AND status IN ('REQUESTED','BLOCKED','PROCESSING')
            """, new { admins = admins.ToArray(), deletion = DeletionKinds.AccountDeletion }, transaction,
            cancellationToken: ct));
        return admins.Except(leaving).All(adminId => adminId == userId);
    }

    /// <summary>
    /// DEC-008: the signed-in owner downloads their export (JSON) until it expires. 409 while it is still being
    /// prepared; 404 for another user's id, an unknown id, a deletion request or an expired export (API-04.2).
    /// ST-115, S-2: the browser that confirmed it with a code needs no other for a while. Any other session, or that
    /// one later, spends a new DATA_EXPORT grant, else 403: an open browser alone doesn't give the file away.
    /// </summary>
    public async Task<Outcome<string>> DownloadExportAsync(SignedInSession caller, Guid requestId,
        string? stepUpToken, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        if (await UserAccounts.LiveSessionAsync(new DbScope(connection, transaction), caller, ct) is null)
            return Outcome<string>.Fail(IdentityErrors.SessionInvalid);
        var export = await connection.QuerySingleOrDefaultAsync<ExportState>(new CommandDefinition("""
            SELECT r.status, e.content::text AS content,
                   coalesce(r.confirmed_at > @freeSince AND r.confirmed_family_id =
                     (SELECT refresh_family_id FROM identity.sessions WHERE id = @sessionId), false) AS isConfirmed
            FROM identity.deletion_requests r
            LEFT JOIN identity.data_exports e ON e.request_id = r.id AND e.expires_at > @now
            WHERE r.id = @requestId AND r.user_id = @userId AND r.kind = @dataExport
            """, new
        {
            requestId, userId = caller.UserId, sessionId = caller.SessionId, now = clock.UtcNow,
            freeSince = clock.UtcNow.AddMinutes(-privacy.DownloadWithoutCodeMinutes),
            dataExport = DeletionKinds.DataExport
        }, transaction, cancellationToken: ct));
        // Processing runs in one transaction (DeletionRequestProcessor), so PROCESSING is never visible here.
        if (export?.Content is not { } content)
            return Outcome<string>.Fail(export?.Status == DeletionStatuses.Requested
                ? IdentityErrors.ExportNotReady
                : IdentityErrors.ExportNotFound);
        if (!export.IsConfirmed)
        {
            if (!await stepUpGrants.TryConsumeAsync(caller.SessionId, StepUpPurposes.DataExport, stepUpToken,
                    transaction, ct))
                return Outcome<string>.Fail(IdentityErrors.StepUpRequired);
            await ConfirmAsync(connection, transaction, requestId, caller.SessionId, ct);
        }
        await audit.WriteAsync(connection, transaction, new AuditEntry(AuditActions.DataExportDownloaded,
            AuditCategories.Privacy, AuditTargets.DeletionRequest, requestId, actors.CurrentUser(caller.UserId),
            actors.CurrentCorrelationId()), ct);
        await transaction.CommitAsync(ct);
        return Outcome<string>.Ok(content);
    }

    /// <summary>The caller's session family has just confirmed the request with a code.</summary>
    private Task ConfirmAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid requestId,
        Guid sessionId, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.deletion_requests
            SET confirmed_at = @now,
                confirmed_family_id = (SELECT refresh_family_id FROM identity.sessions WHERE id = @sessionId)
            WHERE id = @requestId
            """, new { requestId, sessionId, now = clock.UtcNow }, transaction, cancellationToken: ct));

    private sealed record ExportState(string Status, string? Content, bool IsConfirmed);

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record OpenRequest(Guid Id, string Kind, string Status, DateTime RequestedAtUtc, DateTime DueByUtc)
    {
        public DateTimeOffset RequestedAt => new(RequestedAtUtc, TimeSpan.Zero);
        public DateTimeOffset DueBy => new(DueByUtc, TimeSpan.Zero);
    }
}
