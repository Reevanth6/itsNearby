using System.Security.Cryptography;
using System.Text;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Identity;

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

    /// <summary>ST-091 S-1: a staff enrolment code is kept only as this HMAC.</summary>
    public byte[] HashEnrolmentCode(string code) => Keyed($"staff-enrolment:{code}");

    public byte[] HashIp(string ipAddress) => IpHashes.Of(_pepper, ipAddress);

    /// <summary>Opaque refresh token: 256 random bits, URL-safe.</summary>
    public static string NewOpaqueToken() => Base64Url(RandomNumberGenerator.GetBytes(OpaqueTokenBytes));

    /// <summary>Session tokens are already high-entropy, so a plain SHA-256 is enough (03 §3.1).</summary>
    public static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private byte[] Keyed(string value) => HMACSHA256.HashData(_pepper, Encoding.UTF8.GetBytes(value));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
