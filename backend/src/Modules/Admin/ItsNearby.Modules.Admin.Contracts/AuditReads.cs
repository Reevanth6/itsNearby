using System.Data.Common;

namespace ItsNearby.Modules.Admin.Contracts;

/// <summary>Why and when staff last did something to a target: their code and their note, masked as stored.</summary>
public sealed record StaffReason(Guid TargetId, string? ReasonCode, string? Note, DateTimeOffset At);

/// <summary>
/// Reads the audit log for another module's staff pages (ST-081 design §3; ARC-02.1), on the caller's connection and
/// transaction. For staff alone: never for an owner's or a customer's answer (D-12).
/// </summary>
public interface IAuditReads
{
    /// <summary>The latest row of <paramref name="action"/> for each target; one without any is left out.</summary>
    Task<IReadOnlyList<StaffReason>> LatestAsync(DbConnection connection, DbTransaction? transaction, string action,
        IReadOnlyCollection<Guid> targetIds, CancellationToken ct);
}
