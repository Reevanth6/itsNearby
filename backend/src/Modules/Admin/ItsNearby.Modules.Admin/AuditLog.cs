using System.Data.Common;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Admin;

/// <summary>
/// Admin's <see cref="IAuditLog"/>: one INSERT on the caller's transaction (ARC-05.1). <c>occurred_at</c> is the
/// database's clock, so a row's month is the one the maintenance job keeps; with no month for it the insert fails,
/// and the caller's action with it (no default partition, design ST-090 §2).
/// </summary>
public sealed class AuditLog(IIdGenerator ids) : IAuditLog
{
    public const int MaxUserAgentLength = 256;
    public const int MaxReasonTextLength = 1000;

    private static readonly JsonSerializerOptions DiffJson = new(JsonSerializerDefaults.Web);

    public async Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry,
        CancellationToken ct)
    {
        if (!AuditActions.All.Contains(entry.Action))
            throw new ArgumentException($"Unknown audit action {entry.Action}.", nameof(entry));
        if (!AuditCategories.All.Contains(entry.Category))
            throw new ArgumentException($"Unknown audit category {entry.Category}.", nameof(entry));
        var diff = entry.Diff is null ? null : AuditDiff.Serialise(entry.Diff, DiffJson);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO admin.audit_events (id, actor_type, actor_id, actor_role, action, target_type, target_id,
              business_id, branch_id, reason_code, reason_text, diff, ip_hash, user_agent, correlation_id, category)
            VALUES (@id, @actorType, @actorId, @actorRole, @action, @targetType, @targetId, @businessId, @branchId,
              @reasonCode, @reasonText, @diff::jsonb, @ipHash, @userAgent, @correlationId, @category)
            """, new
        {
            id = ids.NewId(), actorType = entry.Actor.Type, actorId = entry.Actor.Id, actorRole = entry.Actor.Role,
            action = entry.Action, targetType = entry.TargetType, targetId = entry.TargetId,
            businessId = entry.BusinessId, branchId = entry.BranchId, reasonCode = entry.ReasonCode,
            reasonText = ReasonTextOf(entry.ReasonText), diff, ipHash = entry.Actor.IpHash,
            userAgent = Cut(entry.Actor.UserAgent, MaxUserAgentLength), correlationId = entry.CorrelationId,
            category = entry.Category
        }, transaction, cancellationToken: ct));
    }

    /// <summary>Contact details masked (security review ST-090 S-1), then cut to its limit.</summary>
    public static string? ReasonTextOf(string? reasonText) =>
        string.IsNullOrWhiteSpace(reasonText) ? null : Cut(ContactText.Mask(reasonText.Trim()), MaxReasonTextLength);

    private static string? Cut(string? text, int maxLength) =>
        text is null || text.Length <= maxLength ? text : text[..maxLength];
}

/// <summary>
/// What a diff may name (OPS-01.1 "redacted", ARC-09.1): ids, statuses, reason codes and counts, never a phone, an
/// OTP, a GSTIN, a name, an address or evidence content. A property outside the list refuses the write, so a new one
/// is reviewed before it is stored.
/// </summary>
public static class AuditDiff
{
    public static readonly IReadOnlySet<string> AllowedProperties = new HashSet<string>(StringComparer.Ordinal)
    {
        "from", "to", "status", "kind", "count", "reasonCode", "claimId", "claimType", "businessId", "branchId",
        "caseId", "evidenceId", "evidenceIds", "mediaAssetId", "requestId", "sessionId", "role", "queue"
    };

    public static string Serialise(object diff, JsonSerializerOptions options)
    {
        var json = JsonSerializer.SerializeToElement(diff, options);
        if (json.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("An audit diff is an object.", nameof(diff));
        foreach (var property in json.EnumerateObject())
            if (!AllowedProperties.Contains(property.Name))
                throw new ArgumentException($"Audit diff property {property.Name} is not allowed.", nameof(diff));
        return json.GetRawText();
    }
}
