using System.Security.Cryptography;
using System.Text;

namespace ItsNearby.Infrastructure;

/// <summary>
/// The one way an IP address is stored (03 §3.1, OPS-01.1): HMAC-SHA256 under the server pepper
/// (<c>Security:OtpPepper</c>), never the address. Identity's sessions and Admin's audit log hash the whole address, so
/// one client's rows match across them. The OTP limit hashes <see cref="IpPrefixes"/>' form, which is the same only for
/// a plain IPv4 address (ST-094).
/// </summary>
public static class IpHashes
{
    public static byte[] Of(byte[] pepper, string ipAddress) =>
        HMACSHA256.HashData(pepper, Encoding.UTF8.GetBytes($"ip:{ipAddress}"));
}
