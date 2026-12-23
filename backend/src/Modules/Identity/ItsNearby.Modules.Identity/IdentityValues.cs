using System.Security.Claims;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Identity;

/// <summary>identity.otp_challenges.status values (03 §3.1; state machine 01 §1.2).</summary>
public static class OtpStatus
{
    public const string Pending = "PENDING";
    public const string Verified = "VERIFIED";
    public const string Expired = "EXPIRED";
    public const string Locked = "LOCKED";
    public const string SendFailed = "SEND_FAILED";
}

/// <summary>identity.otp_challenges.purpose values used so far (03 §3.1).</summary>
public static class OtpPurpose
{
    public const string Login = "LOGIN";
    public const string StepUp = "STEP_UP";
}

/// <summary>identity.otp_challenges.channel values (03 §3.1).</summary>
public static class OtpChannels
{
    public const string Sms = "SMS";
    public const string WhatsApp = "WHATSAPP";
    public static readonly string[] All = [Sms, WhatsApp];
}

/// <summary>identity.users.status values in use (03 §3.1).</summary>
public static class UserStatus
{
    public const string Active = StaffUserSummary.ActiveStatus;

    /// <summary>ST-081 (API-90.15): staff locked it; it can't sign in until they unlock it.</summary>
    public const string Locked = "LOCKED";

    /// <summary>DB-01.4: a deleted account; the phone is an `anon:` marker and the row is no longer a login.</summary>
    public const string Anonymised = "ANONYMISED";
}

/// <summary>identity.deletion_requests.status values (03 §3.1).</summary>
public static class DeletionStatuses
{
    public const string Requested = "REQUESTED";
    public const string Blocked = "BLOCKED";
    public const string Processing = "PROCESSING";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";

    /// <summary>Open requests, as ux_deletion_open defines them.</summary>
    public static readonly string[] Open = [Requested, Blocked, Processing];

    /// <summary>
    /// Stored in blocked_reason when a request is cancelled because the account was deleted first (ST-015; the
    /// column also holding cancel reasons is listed for ST-086).
    /// </summary>
    public const string AccountDeletedReason = "ACCOUNT_DELETED";
}

/// <summary>identity.sessions.client_type values (03 §3.1).</summary>
public static class ClientTypes
{
    public const string Web = "WEB";
    public const string Android = "ANDROID";
    public const string Ios = "IOS";

    public static readonly string[] All = [Web, Android, Ios];
}

public static class IdentityClaims
{
    public const string UserId = SignedInUsers.UserIdClaim;
    public const string SessionId = SignedInUsers.SessionIdClaim;
}

/// <summary>The caller behind an access token. The bearer handler rejects tokens without both claims.</summary>
public static class Callers
{
    /// <summary>The caller, or null for a guest or a token without both claims (checked once per request).</summary>
    public static SignedInSession? Read(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(IdentityClaims.UserId)?.Value, out var userId)
        && Guid.TryParse(user.FindFirst(IdentityClaims.SessionId)?.Value, out var sessionId)
            ? new SignedInSession(userId, sessionId)
            : null;

    /// <summary>
    /// The caller of a signed-in endpoint. Its token passed OnTokenValidated (IdentityModule), which already
    /// refused tokens without both claims, so both are here and parse.
    /// </summary>
    public static SignedInSession Of(ClaimsPrincipal user) =>
        new(Guid.Parse(user.FindFirst(IdentityClaims.UserId)!.Value),
            Guid.Parse(user.FindFirst(IdentityClaims.SessionId)!.Value));
}

/// <summary>identity.consents.consent_type values (03 §3.1) and the ones an account needs (ID-02.0).</summary>
public static class ConsentTypes
{
    public const string Terms = "TERMS";
    public const string Privacy = "PRIVACY";
    public const string Age18Plus = "AGE_18_PLUS";

    public static readonly string[] All =
    [
        Terms, Privacy, Age18Plus, "MARKETING", "ALERTS_PUSH", "ALERTS_SMS", "ALERTS_WHATSAPP", "PROVIDER_WHATSAPP",
        "PROVIDER_SMS", "AI_PROCESSING"
    ];

    /// <summary>ID-02.0, LEG-02, LEG-04: 18+, Terms and Privacy Notice, granted for the current versions.</summary>
    public static readonly string[] Required = [Terms, Privacy, Age18Plus];
}

/// <summary>identity.deletion_requests.kind values (API-10.10) and the step-up purpose each needs.</summary>
public static class DeletionKinds
{
    public const string AccountDeletion = "ACCOUNT_DELETION";
    public const string DataExport = "DATA_EXPORT";

    public static readonly IReadOnlyDictionary<string, string> StepUpPurposeByKind = new Dictionary<string, string>
    {
        [AccountDeletion] = StepUpPurposes.AccountDeletion,
        [DataExport] = StepUpPurposes.DataExport
    };
}

/// <summary>An open connection and its transaction, passed together so callers never need `Connection!`.</summary>
public sealed record DbScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction);
