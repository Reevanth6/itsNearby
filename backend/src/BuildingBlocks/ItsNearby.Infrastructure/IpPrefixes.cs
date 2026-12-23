using System.Net;
using System.Net.Sockets;

namespace ItsNearby.Infrastructure;

/// <summary>
/// The address a client is counted by in a limit: an IPv4 address as it is (also when it arrives mapped to IPv6), an
/// IPv6 address by its /64, which one subscriber usually holds whole and could change at will (security ST-080 S-1,
/// ST-094 D-1).
/// </summary>
public static class IpPrefixes
{
    private const int Ipv6PrefixBytes = 8;

    /// <summary>The key of an in-memory rate limit; one for all callers without an address (only in tests).</summary>
    public static string KeyOf(IPAddress? address) => address is null ? "unknown" : Of(address);

    public static string Of(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, Ipv6PrefixBytes, bytes.Length - Ipv6PrefixBytes);
        return $"{new IPAddress(bytes)}/64";
    }
}
