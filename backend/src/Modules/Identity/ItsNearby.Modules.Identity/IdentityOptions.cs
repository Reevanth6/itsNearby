using System.Text;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// OTP rules (01 §1.2, DB-01.1, 03 §4.3). Every value is a provisional build default (OD-05), so it lives in
/// config ("Identity:Otp") and is checked at startup.
/// </summary>
public sealed class OtpOptions
{
    public const string Section = "Identity:Otp";

    public int CodeTtlSeconds { get; set; } = 300;
    public int MaxVerifyAttempts { get; set; } = 5;
    public int MaxResends { get; set; } = 3;
    public int ResendIntervalSeconds { get; set; } = 30;

    /// <summary>Sends (a challenge and each of its resends) per phone, IP and device (DB-01.1, T-01).</summary>
    public int SendsPerPhonePerHour { get; set; } = 5;
    public int SendsPerPhonePerDay { get; set; } = 10;
    public int SendsPerIpPerHour { get; set; } = 20;
    public int SendsPerDevicePerHour { get; set; } = 10;

    /// <summary>01 §1.2 phone lockout: this many locked challenges in 24 h block the phone.</summary>
    public int LockedChallengesBeforeBlock { get; set; } = 3;
    public int PhoneBlockMinutes { get; set; } = 60;

    /// <summary>03 §4.3: OTP verify requests per IP per minute.</summary>
    public int VerifyRequestsPerIpPerMinute { get; set; } = 10;

    /// <summary>ARC-06.1: an OTP provider call gives up after this long and counts as a failed send.</summary>
    public int SendTimeoutSeconds { get; set; } = 5;

    /// <summary>
    /// DEC-005: when this many of a phone's latest challenges failed to send in a row, sending to that number
    /// pauses (the user is told to try later instead of burning more requests).
    /// </summary>
    public int SendFailuresBeforePause { get; set; } = 2;
    public int SendFailurePauseMinutes { get; set; } = 15;

    /// <summary>Fails at startup, not on the first sign-in, when a limit is unusable.</summary>
    public void EnsureValid()
    {
        var values = new Dictionary<string, int>
        {
            [nameof(CodeTtlSeconds)] = CodeTtlSeconds,
            [nameof(MaxVerifyAttempts)] = MaxVerifyAttempts,
            [nameof(MaxResends)] = MaxResends,
            [nameof(ResendIntervalSeconds)] = ResendIntervalSeconds,
            [nameof(SendsPerPhonePerHour)] = SendsPerPhonePerHour,
            [nameof(SendsPerPhonePerDay)] = SendsPerPhonePerDay,
            [nameof(SendsPerIpPerHour)] = SendsPerIpPerHour,
            [nameof(SendsPerDevicePerHour)] = SendsPerDevicePerHour,
            [nameof(LockedChallengesBeforeBlock)] = LockedChallengesBeforeBlock,
            [nameof(PhoneBlockMinutes)] = PhoneBlockMinutes,
            [nameof(VerifyRequestsPerIpPerMinute)] = VerifyRequestsPerIpPerMinute,
            [nameof(SendTimeoutSeconds)] = SendTimeoutSeconds,
            [nameof(SendFailuresBeforePause)] = SendFailuresBeforePause,
            [nameof(SendFailurePauseMinutes)] = SendFailurePauseMinutes
        };
        foreach (var (name, value) in values.Where(entry => entry.Value <= 0))
            throw new InvalidOperationException($"{Section}:{name} must be greater than 0 (was {value}).");
    }
}

/// <summary>
/// Session rules (ID-X1, ADR-08): 15-minute JWT access token, rotating opaque refresh token, 30 days
/// sliding and 90 days absolute. Provisional, so configurable ("Identity:Sessions").
/// </summary>
public sealed class SessionOptions
{
    public const string Section = "Identity:Sessions";
    public const int MinimumSigningKeyBytes = 32;

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshSlidingDays { get; set; } = 30;
    public int RefreshAbsoluteDays { get; set; } = 90;

    /// <summary>Allowed clock difference between the API replicas and token validation.</summary>
    public int ClockSkewSeconds { get; set; } = 30;
    public string Issuer { get; set; } = "https://api.itsnearby.app";
    public string Audience { get; set; } = "itsnearby-clients";

    /// <summary>HMAC-SHA256 key for access tokens. From the secret store; never committed (ARC-08.2).</summary>
    public string SigningKey { get; set; } = "";

    public void EnsureValid()
    {
        if (AccessTokenMinutes <= 0 || RefreshSlidingDays <= 0 || RefreshAbsoluteDays < RefreshSlidingDays)
            throw new InvalidOperationException(
                $"{Section}: AccessTokenMinutes and RefreshSlidingDays must be > 0 "
                + "and RefreshAbsoluteDays >= RefreshSlidingDays.");
        SecretRules.EnsureStrong($"{Section}:SigningKey", SigningKey);
    }
}

/// <summary>
/// Privacy rules ("Identity:Privacy"). The current Terms and Privacy Notice versions come from legal (LEG-04); a
/// new version makes the required consents missing again, so clients ask for re-consent at the next sign-in.
/// 18+ (LEG-02) is a condition of the Terms, so it follows the Terms version; every other consent is a purpose
/// described in the Privacy Notice. Requests are due within RequestDueDays (ID-05.1, OD-11, provisional 30).
/// </summary>
public sealed class PrivacyOptions
{
    public const string Section = "Identity:Privacy";
    public const int MaxVersionLength = 32;

    public string TermsVersion { get; set; } = "";
    public string PrivacyVersion { get; set; } = "";
    public int RequestDueDays { get; set; } = 30;

    /// <summary>The policy version a consent of this type is given for.</summary>
    public string CurrentVersionOf(string consentType) =>
        consentType is ConsentTypes.Terms or ConsentTypes.Age18Plus ? TermsVersion : PrivacyVersion;

    public void EnsureValid()
    {
        var versions = new[] { (nameof(TermsVersion), TermsVersion), (nameof(PrivacyVersion), PrivacyVersion) };
        foreach (var (name, value) in versions)
            if (value.Length is 0 or > MaxVersionLength || value.Trim() != value)
                throw new InvalidOperationException(
                    $"{Section}:{name} must be 1–{MaxVersionLength} characters with no surrounding spaces.");
        if (RequestDueDays <= 0)
            throw new InvalidOperationException($"{Section}:RequestDueDays must be greater than 0.");
    }
}

/// <summary>
/// DEC-008: how long the owner can download a data export before it is deleted (same "Identity:Privacy" section).
/// Its own type, so the worker holds only settings it has fully checked: its jobs never read the policy versions.
/// </summary>
public sealed class DataExportOptions
{
    public const string Section = PrivacyOptions.Section;

    public int ExportDownloadDays { get; set; } = 7;

    public void EnsureValid()
    {
        if (ExportDownloadDays <= 0)
            throw new InvalidOperationException(
                $"{Section}:ExportDownloadDays must be greater than 0.");
    }
}

/// <summary>Server-side secret mixed into OTP and IP hashes (03 §3.1: HMAC-SHA256 with a server pepper).</summary>
public sealed class SecurityOptions
{
    public const string Section = "Security";

    public string OtpPepper { get; set; } = "";

    public void EnsureValid() => SecretRules.EnsureStrong($"{Section}:OtpPepper", OtpPepper);
}

/// <summary>Secrets must be long, never the .env.example placeholder, and dev values only in Development.</summary>
public static class SecretRules
{
    public const int MinimumBytes = 32;

    /// <summary>appsettings.Development.json values start with this, so they can be refused elsewhere.</summary>
    public const string LocalDevelopmentMarker = "local-dev-";

    private const string PlaceholderMarker = "change-me";

    public static void EnsureStrong(string name, string value)
    {
        if (Encoding.UTF8.GetByteCount(value) < MinimumBytes)
            throw new InvalidOperationException(
                $"{name} must be at least {MinimumBytes} bytes (set it from the secret store).");
        if (value.StartsWith(PlaceholderMarker, StringComparison.Ordinal))
            throw new InvalidOperationException($"{name} is still the .env.example placeholder.");
    }

    /// <summary>Checked once the environment is known: local dev secrets never run anywhere else (ARC-08.2).</summary>
    public static void EnsureNotLocalDevelopment(IHostEnvironment environment, params string[] values)
    {
        if (environment.IsDevelopment()) return;
        if (values.Any(value => value.StartsWith(LocalDevelopmentMarker, StringComparison.Ordinal)))
            throw new InvalidOperationException(
                $"Local development secrets are not allowed in {environment.EnvironmentName} (ARC-08.2).");
    }
}
