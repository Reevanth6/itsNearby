using ItsNearby.Modules.Admin.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What a claimant's request changed, for its audit row.</summary>
public sealed record ClaimAuditSubject(string Action, string TargetType, Guid TargetId, Guid BusinessId)
{
    /// <summary>Only listed properties (AuditDiff): codes, ids and counts, never a note or a reference.</summary>
    public object? Diff { get; init; }
}

/// <summary>
/// ST-090 slice 2b: a claimant's claim move or evidence, audited in the request's transaction (ARC-05.1, OPS-01.1).
/// Claims, and the evidence attached to prove one, decide who controls a listing, so they are OWNERSHIP rows. The
/// retention's removal of that evidence is PRIVACY: it records personal data deleted (OD-11), and the admin
/// console's privacy filter is where it is looked for. Work no request started (expiry, purge, account deletion)
/// writes through <see cref="IAuditLog"/> itself, with its own actor.
/// </summary>
public sealed class ClaimAudit(IAuditLog audit, IAuditActors actors)
{
    public Task WriteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid caller,
        ClaimAuditSubject subject, CancellationToken ct) =>
        audit.WriteAsync(connection, transaction, new AuditEntry(subject.Action, AuditCategories.Ownership,
            subject.TargetType, subject.TargetId, actors.CurrentUser(caller), actors.CurrentCorrelationId())
        {
            BusinessId = subject.BusinessId, Diff = subject.Diff
        }, ct);
}
