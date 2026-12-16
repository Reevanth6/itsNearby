using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Support.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Support;

/// <summary>A decision's reason, note (for the complainant) and the moderation case it led to, if any.</summary>
internal sealed record GrievanceDecision(string ReasonCode, string Note, Guid? LinkedModerationCaseId);

/// <summary>One staff change to a ticket: the new status, the audit action and what goes with them.</summary>
internal sealed record GrievanceChange(Guid Actor, string ToStatus, string AuditAction)
{
    public Guid? AssignedTo { get; init; }
    public GrievanceDecision? Decision { get; init; }
    public string? Event { get; init; }
    public object? Diff { get; init; }
}

/// <summary>
/// Writes a staff change in the caller's transaction, on a row the caller has locked (design §10):
/// - the row: status, version + 1, the acknowledgement time when the ticket leaves RECEIVED (any action meets the
///   24-hour promise), the assignee, and the decision with its note encrypted (DB-00.9);
/// - a history row when the status changes: statuses and the actor only (S-7);
/// - the audit entry: the note is its reason text, masked by the audit writer (ST-052 S-14);
/// - the outbox event, when the change has one: ids, number, status and outcome only (S-7).
/// </summary>
internal sealed class GrievanceActionWriter(
    IIdGenerator ids, IClock clock, FieldEncryptor encryptor, IAuditLog audit, IAuditActors actors,
    OutboxWriter outbox)
{
    private const string GrievanceAggregate = "Grievance";

    public async Task ChangeAsync(SupportScope scope, GrievanceRow row, GrievanceChange change, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var note = change.Decision is { } decision
            ? encryptor.Encrypt(decision.Note, GrievanceIntake.AssociatedData(row.Id, "outcome_note"))
            : null;
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE support.grievances SET
              status = @ToStatus,
              acknowledged_at = CASE WHEN @ToStatus <> 'RECEIVED' THEN COALESCE(acknowledged_at, @now)
                                     ELSE acknowledged_at END,
              assigned_to = COALESCE(@AssignedTo, assigned_to),
              decided_at = CASE WHEN @isDecision THEN @now ELSE decided_at END,
              reason_code = COALESCE(@reasonCode, reason_code),
              outcome_note_enc = COALESCE(@noteEnc, outcome_note_enc),
              outcome_note_key_version = COALESCE(@noteKeyVersion, outcome_note_key_version),
              linked_moderation_case_id = COALESCE(@linkedCase, linked_moderation_case_id),
              version = version + 1
            WHERE id = @Id
            """, new
        {
            change.ToStatus, change.AssignedTo, row.Id, now, isDecision = change.Decision is not null,
            reasonCode = change.Decision?.ReasonCode, noteEnc = note?.Ciphertext, noteKeyVersion = note?.KeyVersion,
            linkedCase = change.Decision?.LinkedModerationCaseId
        }, scope.Transaction, cancellationToken: ct));
        if (change.ToStatus != row.Status) await WriteHistoryAsync(scope, row, change, now, ct);
        await audit.WriteAsync(scope.Connection, scope.Transaction, new AuditEntry(change.AuditAction,
            AuditCategories.Moderation, AuditTargets.Grievance, row.Id, actors.CurrentUser(change.Actor),
            actors.CurrentCorrelationId())
        {
            ReasonCode = change.Decision?.ReasonCode, ReasonText = change.Decision?.Note,
            Diff = change.Diff ?? new { from = row.Status, to = change.ToStatus }
        }, ct);
        if (change.Event is { } eventType)
            await outbox.WriteAsync(scope.Connection, scope.Transaction, eventType, GrievanceAggregate, row.Id,
                new GrievanceEventPayload(row.Id, row.TicketNumber, change.ToStatus, change.Decision?.ReasonCode),
                actors.CurrentCorrelationId(), change.Actor);
    }

    private Task WriteHistoryAsync(SupportScope scope, GrievanceRow row, GrievanceChange change, DateTimeOffset now,
        CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO support.grievance_history (id, grievance_id, from_status, to_status, actor_user_id, created_at)
            VALUES (@historyId, @Id, @Status, @ToStatus, @Actor, @now)
            """, new { historyId = ids.NewId(), row.Id, row.Status, change.ToStatus, change.Actor, now },
            scope.Transaction, cancellationToken: ct));
}
