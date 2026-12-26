using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// Identity's part of a person's file (ID-05.3; ST-115 design §4): the account, what they agreed to, one entry a
/// device, their requests and their roles. Never a hash, a token, a code or an authenticator's secret.
/// </summary>
public sealed class AccountDataPart : IPersonalDataPart
{
    // A refresh makes a new row in the same family, so a device is its family's newest row.
    private const string DevicesSql = """
        SELECT * FROM (
          SELECT DISTINCT ON (refresh_family_id)
                 client_type AS clientType, device_id AS deviceId, user_agent AS browser,
                 min(created_at) OVER (PARTITION BY refresh_family_id) AS signedInAt,
                 coalesce(last_seen_at, created_at) AS lastSeenAt, revoked_at AS endedAt, revoke_reason AS endReason
          FROM identity.sessions WHERE user_id = @UserId
          ORDER BY refresh_family_id, created_at DESC, id DESC) device
        ORDER BY lastSeenAt DESC
        """;

    public string Section => "account";

    public async Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct)
    {
        var person = new { reader.UserId };
        var profile = await reader.Connection.QuerySingleAsync<AccountInFile>(new CommandDefinition("""
            SELECT id, phone_e164 AS phone, phone_verified_at AS phoneVerifiedAt, display_name AS displayName,
                   preferred_locale AS preferredLocale, status, created_at AS createdAt, last_login_at AS lastLoginAt
            FROM identity.users WHERE id = @UserId
            """, person, reader.Transaction, cancellationToken: ct));
        var consents = await reader.ListAsync<ConsentInFile>("account.consents", """
            SELECT consent_type AS type, granted, policy_version AS policyVersion, source, created_at AS recordedAt
            FROM identity.consents WHERE user_id = @UserId ORDER BY created_at DESC, id DESC
            """, person, ct);
        var devices = await reader.ListAsync<DeviceInFile>("account.devices", DevicesSql, person, ct);
        var requests = await reader.ListAsync<RequestInFile>("account.requests", """
            SELECT kind, status, created_at AS requestedAt, completed_at AS completedAt
            FROM identity.deletion_requests WHERE user_id = @UserId ORDER BY created_at DESC, id DESC
            """, person, ct);
        var roles = await reader.ListAsync<RoleInFile>("account.roles", """
            SELECT role, business_id AS businessId, branch_id AS branchId, status, created_at AS givenAt,
                   revoked_at AS endedAt, revoke_reason AS endReason
            FROM identity.role_assignments WHERE user_id = @UserId ORDER BY created_at DESC, id DESC
            """, person, ct);
        return new AccountSection(profile, consents, devices, requests, roles);
    }

    private sealed record AccountSection(AccountInFile Profile, IReadOnlyList<ConsentInFile> Consents,
        IReadOnlyList<DeviceInFile> Devices, IReadOnlyList<RequestInFile> Requests, IReadOnlyList<RoleInFile> Roles);

    // The person's own data, so the phone is complete here (unlike MeDto). Npgsql reads timestamptz as UTC DateTime.
    private sealed record AccountInFile(Guid Id, string Phone, DateTime? PhoneVerifiedAt, string? DisplayName,
        string PreferredLocale, string Status, DateTime CreatedAt, DateTime? LastLoginAt);

    private sealed record ConsentInFile(string Type, bool Granted, string PolicyVersion, string Source,
        DateTime RecordedAt);

    private sealed record DeviceInFile(string ClientType, string? DeviceId, string? Browser, DateTime SignedInAt,
        DateTime LastSeenAt, DateTime? EndedAt, string? EndReason);

    private sealed record RequestInFile(string Kind, string Status, DateTime RequestedAt, DateTime? CompletedAt);

    private sealed record RoleInFile(string Role, Guid? BusinessId, Guid? BranchId, string Status, DateTime GivenAt,
        DateTime? EndedAt, string? EndReason);
}
