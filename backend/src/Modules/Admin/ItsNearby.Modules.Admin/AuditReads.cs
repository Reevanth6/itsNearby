using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Admin.Contracts;

namespace ItsNearby.Modules.Admin;

/// <summary>Admin's answer to <see cref="IAuditReads"/>.</summary>
public sealed class AuditReads : IAuditReads
{
    public async Task<IReadOnlyList<StaffReason>> LatestAsync(DbConnection connection, DbTransaction? transaction,
        string action, IReadOnlyCollection<Guid> targetIds, CancellationToken ct) =>
        targetIds.Count == 0
            ? []
            : (await connection.QueryAsync<(Guid TargetId, string? Code, string? Note, DateTime At)>(
                new CommandDefinition("""
                    SELECT DISTINCT ON (target_id) target_id, reason_code, reason_text, occurred_at
                    FROM admin.audit_events
                    WHERE action = @action AND target_id = ANY(@targetIds)
                      AND target_type IN ('BUSINESS', 'BRANCH', 'USER')
                    ORDER BY target_id, occurred_at DESC, id DESC
                    """, new { action, targetIds = targetIds.ToArray() }, transaction, cancellationToken: ct)))
            .Select(row => new StaffReason(row.TargetId, row.Code, row.Note,
                new DateTimeOffset(DateTime.SpecifyKind(row.At, DateTimeKind.Utc)))).ToList();
}
