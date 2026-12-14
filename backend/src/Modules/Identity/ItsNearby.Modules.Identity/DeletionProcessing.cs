using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>Job payload: the deletion or export request (identity.deletion_requests, either kind) to act on.</summary>
public sealed record DeletionRequestJobPayload(Guid RequestId);

/// <summary>
/// ST-015 (DEC-008): carries out one deletion or export request right away, in the job's transaction, so the
/// request is COMPLETED exactly when its effects commit (ID-05.1, ID-05.3, DB-01.4, AC-ID-05.a).
/// </summary>
public sealed class DeletionRequestProcessor(IClock clock, DataExportOptions exportOptions, JobScheduler jobs,
    OutboxWriter outbox, IAuditLog audit) : IJobHandler
{
    private const string UserAggregate = "User";

    public const string JobTypeName = "identity.process-deletion-request";

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var requestId = job.PayloadAs<DeletionRequestJobPayload>().RequestId;
        var connection = job.Connection;
        // Every request of a user locks the user's row first, so a deletion and an export of the same user take
        // turns even on two workers: a finished export can't outlive the anonymisation. Then the request is re-read
        // under that lock.
        await connection.ExecuteAsync(new CommandDefinition("""
            SELECT u.id FROM identity.users u JOIN identity.deletion_requests r ON r.user_id = u.id
            WHERE r.id = @requestId
            FOR UPDATE OF u
            """, new { requestId }, job.Transaction, cancellationToken: ct));
        var request = await connection.QuerySingleOrDefaultAsync<OpenRequest>(new CommandDefinition("""
            SELECT id, user_id AS userId, kind FROM identity.deletion_requests
            WHERE id = @requestId AND status = @requested
            FOR UPDATE
            """, new { requestId, requested = DeletionStatuses.Requested }, job.Transaction, cancellationToken: ct));
        // Already completed by an earlier run, or cancelled because the account was deleted first: nothing to do.
        if (request is null) return;

        var now = clock.UtcNow;
        if (request.Kind == DeletionKinds.AccountDeletion)
        {
            await AnonymiseAsync(job, request, now, ct);
            // EVT-04: published with the anonymisation, once the sessions are gone (security review ST-050 S-10).
            await outbox.WriteAsync(connection, job.Transaction, IdentityEvents.AccountClosed, UserAggregate,
                request.UserId, new AccountClosedPayload(request.UserId, request.Id),
                job.CorrelationId.GetValueOrDefault(job.Id));
        }
        else
            await ExportAsync(job, request, now, ct);
        // TODO(R0, ST-070/ST-072): stay PROCESSING until every EVT-04 consumer confirms its purge (ID-05.1). Today
        // Identity's own work completes the request; Engagement deletes the search history on the same event
        // (ST-033), within the outbox's delivery time.
        // ARC-05.1, security review ST-090 S-2/S-3: the worker acts for the user who asked (their id, now
        // pseudonymous); the row stays after the anonymisation, as a security record (3 years, LEG-04).
        var action = request.Kind == DeletionKinds.AccountDeletion
            ? AuditActions.AccountDeleted
            : AuditActions.DataExportCreated;
        await audit.WriteAsync(connection, job.Transaction, new AuditEntry(action,
            AuditCategories.Privacy, AuditTargets.DeletionRequest, request.Id, AuditActor.Service(request.UserId),
            job.CorrelationId.GetValueOrDefault(job.Id)), ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE identity.deletion_requests SET status = @completed, completed_at = @now WHERE id = @Id",
            new { request.Id, now, completed = DeletionStatuses.Completed }, job.Transaction,
            cancellationToken: ct));
    }

    /// <summary>
    /// DB-01.4 and AC-ID-05.a. Deleted: sessions and their step-up grants, export files, stored idempotent answers.
    /// Anonymised: the user row (phone replaced by an `anon:` marker, name and sign-in times removed). Revoked: the
    /// user's active role assignments, so no staff or business list shows a deleted account (CS-47). The user's
    /// other open requests are cancelled first, so no export is written after this. Kept as documented retention
    /// records: consents (what was agreed, keyed by the now pseudonymous id), the requests themselves, and the
    /// sign-in codes sent to the phone, which are security records for 24 h (05 §4) that the abuse limits count
    /// (DB-01.1, T-01): deleting them would let delete-and-sign-up-again reset the SMS limits. The hourly purge
    /// removes them (ARC-04.8). Other modules purge their own data on AccountDeletionRequested (EVT-04).
    /// </summary>
    private static async Task AnonymiseAsync(JobExecution job, OpenRequest request, DateTimeOffset now,
        CancellationToken ct)
    {
        await job.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM identity.step_up_grants g USING identity.sessions s
              WHERE g.session_id = s.id AND s.user_id = @UserId;
            DELETE FROM identity.sessions WHERE user_id = @UserId;
            UPDATE identity.deletion_requests SET status = @cancelled, blocked_reason = @accountDeleted
              WHERE user_id = @UserId AND id <> @Id AND status = ANY(@open);
            DELETE FROM identity.data_exports WHERE user_id = @UserId;
            UPDATE identity.role_assignments
              SET status = @revoked, revoked_at = @now, revoke_reason = @accountDeleted
              WHERE user_id = @UserId AND status = @active;
            UPDATE identity.users
              SET phone_e164 = 'anon:' || encode(sha256(convert_to(id::text, 'UTF8')), 'hex'),
                  display_name = NULL, phone_verified_at = NULL, last_login_at = NULL,
                  status = @anonymised, closed_at = @now
              WHERE id = @UserId;
            """, new
        {
            request.UserId, request.Id, now, cancelled = DeletionStatuses.Cancelled,
            accountDeleted = DeletionStatuses.AccountDeletedReason, open = DeletionStatuses.Open,
            anonymised = UserStatus.Anonymised, revoked = RoleAssignmentStatus.Revoked,
            active = RoleAssignmentStatus.Active
        }, job.Transaction, cancellationToken: ct));
        await Idempotency.DeleteForUserAsync(job.Connection, job.Transaction, request.UserId, ct);
    }

    /// <summary>
    /// ID-05.3: the user's own data as one JSON file, downloadable in the app for ExportDownloadDays (DEC-008), then
    /// deleted by <see cref="DataExportCleanup"/>. Covers Identity's data; other modules add their part when they
    /// hold personal data (saved locations ST-072, reviews ST-070).
    /// TODO(R0, ST-072): add Engagement's search history (ST-033) with the saved locations, through
    /// Engagement.Contracts (ID-05.3).
    /// </summary>
    private async Task ExportAsync(JobExecution job, OpenRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var content = await BuildExportAsync(job, request.UserId, now, ct);
        var expiresAt = now.AddDays(exportOptions.ExportDownloadDays);
        await job.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.data_exports (request_id, user_id, content, created_at, expires_at)
            VALUES (@Id, @UserId, @content::jsonb, @now, @expiresAt)
            """, new { request.Id, request.UserId, content, now, expiresAt }, job.Transaction,
            cancellationToken: ct));
        await jobs.EnqueueAsync(job.Connection, job.Transaction, new NewJob(DataExportCleanup.JobTypeName,
            new DeletionRequestJobPayload(request.Id), RunAt: expiresAt,
            DedupKey: $"{DataExportCleanup.JobTypeName}:{request.Id}", CorrelationId: job.CorrelationId), ct);
    }

    private static async Task<string> BuildExportAsync(JobExecution job, Guid userId, DateTimeOffset now,
        CancellationToken ct)
    {
        var connection = job.Connection;
        var parameters = new { userId };
        var account = await connection.QuerySingleAsync<ExportedAccount>(new CommandDefinition("""
            SELECT id, phone_e164 AS phone, display_name AS displayName, preferred_locale AS preferredLocale,
                   created_at AS createdAt, last_login_at AS lastLoginAt
            FROM identity.users WHERE id = @userId
            """, parameters, job.Transaction, cancellationToken: ct));
        var consents = await connection.QueryAsync<ExportedConsent>(new CommandDefinition("""
            SELECT consent_type AS type, granted, policy_version AS policyVersion, source, created_at AS recordedAt
            FROM identity.consents WHERE user_id = @userId ORDER BY created_at, id
            """, parameters, job.Transaction, cancellationToken: ct));
        var sessions = await connection.QueryAsync<ExportedSession>(new CommandDefinition("""
            SELECT client_type AS clientType, device_id AS deviceId, user_agent AS userAgent,
                   created_at AS createdAt, last_seen_at AS lastSeenAt, revoked_at AS revokedAt,
                   revoke_reason AS revokeReason
            FROM identity.sessions WHERE user_id = @userId ORDER BY created_at, id
            """, parameters, job.Transaction, cancellationToken: ct));
        var requests = await connection.QueryAsync<ExportedRequest>(new CommandDefinition("""
            SELECT kind, status, created_at AS requestedAt, completed_at AS completedAt
            FROM identity.deletion_requests WHERE user_id = @userId ORDER BY created_at, id
            """, parameters, job.Transaction, cancellationToken: ct));
        return JsonSerializer.Serialize(new DataExport(DataExport.CurrentFormat, now, account, consents.ToList(),
            sessions.ToList(), requests.ToList()), ExportJson);
    }

    private static readonly JsonSerializerOptions ExportJson = new(JsonSerializerDefaults.Web);

    private sealed record OpenRequest(Guid Id, Guid UserId, string Kind);
}

/// <summary>
/// Deletes an export file once its download window has passed (DEC-008). Scheduled for the expiry time; it deletes by
/// request id, so a run that comes early (a clock step, a manual requeue) still leaves nothing behind.
/// </summary>
public sealed class DataExportCleanup : IJobHandler
{
    public const string JobTypeName = "identity.delete-data-export";

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM identity.data_exports WHERE request_id = @RequestId",
            new { job.PayloadAs<DeletionRequestJobPayload>().RequestId }, job.Transaction, cancellationToken: ct));
}

/// <summary>ID-05.3 export file. Format is versioned so clients and support can read old files.</summary>
public sealed record DataExport(int Format, DateTimeOffset ExportedAt, ExportedAccount Account,
    IReadOnlyList<ExportedConsent> Consents, IReadOnlyList<ExportedSession> Sessions,
    IReadOnlyList<ExportedRequest> Requests)
{
    public const int CurrentFormat = 1;
}

// The user's own data, so the phone is complete here (unlike MeDto). Npgsql reads timestamptz as UTC DateTime.
public sealed record ExportedAccount(Guid Id, string Phone, string? DisplayName, string PreferredLocale,
    DateTime CreatedAt, DateTime? LastLoginAt);

public sealed record ExportedConsent(string Type, bool Granted, string PolicyVersion, string Source,
    DateTime RecordedAt);

public sealed record ExportedSession(string ClientType, string? DeviceId, string? UserAgent, DateTime CreatedAt,
    DateTime? LastSeenAt, DateTime? RevokedAt, string? RevokeReason);

public sealed record ExportedRequest(string Kind, string Status, DateTime RequestedAt, DateTime? CompletedAt);
