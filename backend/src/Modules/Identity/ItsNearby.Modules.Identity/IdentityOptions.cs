namespace ItsNearby.Modules.Identity;

/// <summary>
/// OTP rules (DB-01.1, ID-02). Every value is a provisional build default (OD-05), so it lives in config
/// ("Identity:Otp") and is checked at startup.
/// </summary>
public sealed class OtpOptions
{
    public const string Section = "Identity:Otp";

    public int CodeTtlSeconds { get; set; } = 300;
    public int MaxVerifyAttempts { get; set; } = 5;
    public int MaxResends { get; set; } = 3;
    public int ResendIntervalSeconds { get; set; } = 30;
    public int ChallengesPerPhonePerHour { get; set; } = 5;
    public int ChallengesPerPhonePerDay { get; set; } = 10;
    public int ChallengesPerIpPerHour { get; set; } = 20;
    public int ChallengesPerDevicePerHour { get; set; } = 10;

    /// <summary>Fails at startup, not on the first sign-in, when a limit is unusable.</summary>
    public void EnsureValid()
    {
        var values = new Dictionary<string, int>
        {
            [nameof(CodeTtlSeconds)] = CodeTtlSeconds,
            [nameof(MaxVerifyAttempts)] = MaxVerifyAttempts,
            [nameof(MaxResends)] = MaxResends,
            [nameof(ResendIntervalSeconds)] = ResendIntervalSeconds,
            [nameof(ChallengesPerPhonePerHour)] = ChallengesPerPhonePerHour,
            [nameof(ChallengesPerPhonePerDay)] = ChallengesPerPhonePerDay,
            [nameof(ChallengesPerIpPerHour)] = ChallengesPerIpPerHour,
            [nameof(ChallengesPerDevicePerHour)] = ChallengesPerDevicePerHour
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
        if (System.Text.Encoding.UTF8.GetByteCount(SigningKey) < MinimumSigningKeyBytes)
            throw new InvalidOperationException(
                $"{Section}:SigningKey must be at least {MinimumSigningKeyBytes} bytes "
                + "(set it from the secret store).");
    }
}

/// <summary>Server-side secret mixed into OTP and IP hashes (03 §3.1: HMAC-SHA256 with a server pepper).</summary>
public sealed class SecurityOptions
{
    public const string Section = "Security";
    public const int MinimumPepperBytes = 32;

    public string OtpPepper { get; set; } = "";

    public void EnsureValid()
    {
        if (System.Text.Encoding.UTF8.GetByteCount(OtpPepper) < MinimumPepperBytes)
            throw new InvalidOperationException(
                $"{Section}:OtpPepper must be at least {MinimumPepperBytes} bytes (set it from the secret store).");
    }
}
