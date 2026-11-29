using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Identity;

/// <summary>Phone rules for V1 sign-in: Indian mobile numbers only (API-10.1: "+91 required V1").</summary>
public static partial class PhoneNumbers
{
    [GeneratedRegex(@"^\+91[6-9][0-9]{9}$")]
    private static partial Regex IndianMobilePattern();

    public static bool IsIndianMobile(string? phoneE164) =>
        phoneE164 is not null && IndianMobilePattern().IsMatch(phoneE164);

    /// <summary>Last 4 digits only, for responses and logs (ARC-09.1).</summary>
    public static string Mask(string phoneE164) => $"+91XXXXXX{phoneE164[^4..]}";
}

/// <summary>
/// One-way secrets for sign-in: OTP codes, client IPs and session tokens are stored only as hashes
/// (03 §3.1, ADR-08). OTP and IP hashes are keyed with the server pepper, so a database leak alone cannot
/// brute-force the 6-digit codes.
/// </summary>
public sealed class SecretHasher(SecurityOptions securityOptions)
{
    public const int OtpCodeLength = 6;
    private const int OtpCodeSpace = 1_000_000;
    private const int OpaqueTokenBytes = 32;

    private readonly byte[] _pepper = Encoding.UTF8.GetBytes(securityOptions.OtpPepper);

    /// <summary>Uniform 6-digit code from a cryptographic RNG.</summary>
    public static string NewOtpCode() =>
        RandomNumberGenerator.GetInt32(OtpCodeSpace).ToString($"D{OtpCodeLength}");

    /// <summary>Bound to the challenge id, so one code's hash says nothing about another challenge.</summary>
    public byte[] HashOtpCode(Guid challengeId, string code) => Keyed($"otp:{challengeId:N}:{code}");

    public bool OtpCodeMatches(byte[] storedHash, Guid challengeId, string code) =>
        CryptographicOperations.FixedTimeEquals(storedHash, HashOtpCode(challengeId, code));

    public byte[] HashIp(string ipAddress) => Keyed($"ip:{ipAddress}");

    /// <summary>Opaque refresh token: 256 random bits, URL-safe.</summary>
    public static string NewOpaqueToken() => Base64Url(RandomNumberGenerator.GetBytes(OpaqueTokenBytes));

    /// <summary>Session tokens are already high-entropy, so a plain SHA-256 is enough (03 §3.1).</summary>
    public static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private byte[] Keyed(string value) => HMACSHA256.HashData(_pepper, Encoding.UTF8.GetBytes(value));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
