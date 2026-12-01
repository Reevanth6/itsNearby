using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.10 account deletion and data export requests (ID-05.1, ID-05.3, 05 §4 rights handling). Each needs a
/// fresh step-up grant for its own purpose, spent in the same transaction as the request (01 §1.3). A user has at
/// most one open request per kind (ux_deletion_open): asking again returns the open one. This records the request
/// and, for a deletion, publishes AccountDeletionRequested (EVT-04) for the modules that hold the user's data.
/// Carrying it out by the due date (purge or anonymise, the export file; AC-ID-05.a, ID-05.2) is ST-015.
/// </summary>
public sealed class DeletionRequestService(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    IStepUpGrants stepUpGrants, OutboxWriter outbox, PrivacyOptions privacy)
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
        if (createdId is { } requestId && kind == DeletionKinds.AccountDeletion)
            await outbox.WriteAsync(connection, transaction, IdentityEvents.AccountDeletionRequested, UserAggregate,
                caller.UserId, new AccountDeletionRequestedPayload(caller.UserId, requestId), correlationId,
                actorUserId: caller.UserId);

        var open = await connection.QuerySingleAsync<OpenRequest>(new CommandDefinition("""
            SELECT id, kind, status, created_at AS requestedAtUtc, scheduled_for AS dueByUtc
            FROM identity.deletion_requests
            WHERE user_id = @userId AND kind = @kind AND status IN ('REQUESTED','BLOCKED','PROCESSING')
            """, new { userId = caller.UserId, kind }, transaction, cancellationToken: ct));
        // TODO(R0, ST-082): write the ACCOUNT_DELETION_REQUESTED / DATA_EXPORT_REQUESTED audit event in this
        // transaction once admin.audit_events exists (ARC-05.1).
        await transaction.CommitAsync(ct);
        // TODO(ST-050): blockers from role assignments, e.g. SOLE_OWNER (ID-05.2: allowed, business becomes
        // unmanaged; the client shows the warning and offers a transfer first, 02 ID-05.1).
        return Outcome<DeletionRequestDto>.Ok(new DeletionRequestDto(open.Id, open.Kind, open.Status,
            open.RequestedAt, open.DueBy, Blockers: []));
    }

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record OpenRequest(Guid Id, string Kind, string Status, DateTime RequestedAtUtc, DateTime DueByUtc)
    {
        public DateTimeOffset RequestedAt => new(RequestedAtUtc, TimeSpan.Zero);
        public DateTimeOffset DueBy => new(DueByUtc, TimeSpan.Zero);
    }
}
