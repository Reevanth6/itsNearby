using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Admin;

/// <summary>
/// Admin's <see cref="IAuditLog"/>: one INSERT on the caller's transaction (ARC-05.1). <c>occurred_at</c> is the
/// database's clock, so a row's month is the one the maintenance job keeps; with no month for it the insert fails,
/// and the caller's action with it (no default partition, design ST-090 §2).
/// </summary>
public sealed partial class AuditLog(IIdGenerator ids) : IAuditLog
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
        if (!IsCode(entry.TargetType) || (entry.ReasonCode is { } reasonCode && !IsCode(reasonCode)))
            throw new ArgumentException("A target type or reason code is an upper-case code.", nameof(entry));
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
    public static string? ReasonTextOf(string? reasonText)
    {
        if (string.IsNullOrWhiteSpace(reasonText)) return null;
        // Masked whole, then cut: a cut first could leave nine digits of a number below the mask's ten.
        var masked = ContactText.Mask(reasonText.Trim());
        if (masked.Length <= MaxReasonTextLength) return masked;
        var cut = Cut(masked, MaxReasonTextLength)!;
        // A cut inside a mask token leaves its first characters ("[pho"); those, and only those, are dropped, so a
        // "[" or "[ph" the writer typed before the cut point stays unless it is exactly a token's start.
        var partialToken = MaskTokens.SelectMany(token => Enumerable.Range(1, token.Length - 1)
                .Select(length => token[..length]))
            .Where(prefix => cut.EndsWith(prefix, StringComparison.Ordinal))
            .MaxBy(prefix => prefix.Length);
        return partialToken is null ? cut : cut[..^partialToken.Length];
    }

    private static readonly string[] MaskTokens = [ContactText.PhoneToken, ContactText.EmailToken];

    /// <summary>Codes only (OPS-01.1): free text, and so contact details, goes only in the masked note.</summary>
    public static bool IsCode(string value) => CodeRegex().IsMatch(value);

    /// <summary>Cut to <paramref name="maxLength"/>, never between the halves of a surrogate pair (CS-12).</summary>
    public static string? Cut(string? text, int maxLength)
    {
        if (text is null || text.Length <= maxLength) return text;
        var end = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
        return text[..end];
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,63}$")]
    private static partial Regex CodeRegex();
}

/// <summary>
/// What a diff may name (OPS-01.1 "redacted", ARC-09.1): ids, statuses, reason codes and counts, never a phone, an
/// OTP, a GSTIN, a name, an address or evidence content. A property outside the list refuses the write, so a new one
/// is reviewed before it is stored; each value is a scalar or a list of scalars, so nothing nests past the list, and
/// a text value is a code or an id, never free text.
/// </summary>
public static class AuditDiff
{
    public static readonly IReadOnlySet<string> AllowedProperties = new HashSet<string>(StringComparer.Ordinal)
    {
        "from", "to", "status", "kind", "count", "reasonCode", "claimId", "claimType", "businessId", "branchId",
        "caseId", "evidenceId", "evidenceIds", "mediaAssetId", "requestId", "sessionId", "role", "queue", "forced",
        "reveal", "assigneeId", "previousAssigneeId", "flagReason", "movedMetres", "fields",
        "verificationFrom", "verificationTo", "contactCount", "addressCount", "phoneHistoryCount", "noteId", "proofs",
        "addedCount", "changedCount", "endedCount"
    };

    public static string Serialise(object diff, JsonSerializerOptions options)
    {
        var json = JsonSerializer.SerializeToElement(diff, options);
        if (json.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("An audit diff is an object.", nameof(diff));
        foreach (var property in json.EnumerateObject())
            if (!AllowedProperties.Contains(property.Name) || !IsAllowedValue(property.Value))
                throw new ArgumentException($"Audit diff property {property.Name} is not allowed.", nameof(diff));
        return json.GetRawText();
    }

    private static bool IsAllowedValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.EnumerateArray().All(item => item.ValueKind != JsonValueKind.Array
                                                                  && IsAllowedValue(item)),
        JsonValueKind.String => IsCodeOrId(value.GetString()!),
        JsonValueKind.Number => value.GetRawText().Count(char.IsAsciiDigit) <= MaxNumberDigits,
        JsonValueKind.Object => false,
        _ => true
    };

    // A count is written with at most nine digits; ten, however written (a sign, a point, an exponent), is shaped
    // like a phone number (OPS-01.1).
    private const int MaxNumberDigits = 9;

    private static bool IsCodeOrId(string text) => AuditLog.IsCode(text) || Guid.TryParse(text, out _);
}
