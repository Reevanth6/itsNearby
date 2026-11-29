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

/// <summary>identity.users.status values used by sign-in (03 §3.1).</summary>
public static class UserStatus
{
    public const string Active = "ACTIVE";
}

/// <summary>identity.sessions.client_type values (03 §3.1).</summary>
public static class ClientTypes
{
    public static readonly string[] All = ["WEB", "ANDROID", "IOS"];
}

public static class IdentityClaims
{
    public const string UserId = "sub";
    public const string SessionId = "sid";
}

/// <summary>An open connection and its transaction, passed together so callers never need `Connection!`.</summary>
public sealed record DbScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction);
