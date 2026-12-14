using System.Security.Cryptography;
using System.Text;

namespace ItsNearby.Infrastructure;

/// <summary>
/// The one way an IP address is stored (03 §3.1, OPS-01.1): HMAC-SHA256 under the server pepper
/// (<c>Security:OtpPepper</c>), never the address. Identity's sessions and OTP limits and Admin's audit log use it,
/// so one client's rows match across them.
/// </summary>
public static class IpHashes
{
    public static byte[] Of(byte[] pepper, string ipAddress) =>
        HMACSHA256.HashData(pepper, Encoding.UTF8.GetBytes($"ip:{ipAddress}"));
}
