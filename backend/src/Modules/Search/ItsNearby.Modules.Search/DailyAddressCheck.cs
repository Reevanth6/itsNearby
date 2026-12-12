using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace ItsNearby.Modules.Search;

/// <summary>
/// ST-037, design note option B: whether an address has already counted a name in a locality today. It keeps, for
/// the current Indian day only, 8-byte keyed hashes (HMAC-SHA256) of (address, name, locality) under a random key made
/// fresh each day; neither the key nor the hashes are ever written, logged or shared, and both go when the day
/// changes (security review ST-037). Each API replica has its own, so an address can count once per replica, and a
/// restart starts the day afresh: a few extra counts, never a lost one (architect review, finding 4).
/// </summary>
internal sealed class DailyAddressCheck(int maxAddressesPerDay)
{
    private const int HashBytes = 8;

    /// <summary>
    /// An IPv6 address counts by its /64, which one household or phone owns (architect review, finding 2).
    /// </summary>
    private const int Ipv6PrefixBytes = 8;

    private Today? current;

    /// <summary>
    /// True when this address hasn't counted this name in this locality on <paramref name="day"/>, and marks it. Past
    /// the day's cap, or for a day older than today's (a search that began before midnight), every search counts.
    /// A search with no address counts too. The mark stays even if the count then fails (finding 5). The cap is
    /// approximate: searches checking it at the same moment can pass it by as many as are running (CS-42).
    /// </summary>
    public bool IsFirstToday(DateOnly day, IPAddress? address, string nameKey)
    {
        if (address is null) return true;
        var today = TodayFor(day);
        if (today.Day != day) return true;
        if (Volatile.Read(ref today.MarkedCount) >= maxAddressesPerDay) return true;
        if (!today.Marks.TryAdd(HashOf(today.Key, address, nameKey), 0)) return false;
        Interlocked.Increment(ref today.MarkedCount);
        return true;
    }

    /// <summary>
    /// The holder for <paramref name="day"/>, made and swapped in once when the day is newer than the current one; two
    /// searches crossing midnight together agree on one (CS-43). An older day leaves the current holder in place.
    /// </summary>
    private Today TodayFor(DateOnly day)
    {
        while (true)
        {
            var seen = Volatile.Read(ref current);
            if (seen is not null && seen.Day >= day) return seen;
            var fresh = new Today(day, RandomNumberGenerator.GetBytes(32));
            if (Interlocked.CompareExchange(ref current, fresh, seen) == seen) return fresh;
        }
    }

    internal static ulong HashOf(byte[] key, IPAddress address, string nameKey)
    {
        var addressBytes = Normalised(address);
        var nameBytes = Encoding.UTF8.GetBytes(nameKey);
        var message = new byte[addressBytes.Length + 1 + nameBytes.Length];
        addressBytes.CopyTo(message, 0);
        message[addressBytes.Length] = 0; // keeps "address|name" from reading as another split of the same bytes
        nameBytes.CopyTo(message, addressBytes.Length + 1);
        var hash = HMACSHA256.HashData(key, message);
        return BinaryPrimitives.ReadUInt64BigEndian(hash.AsSpan(0, HashBytes));
    }

    /// <summary>
    /// One spelling per address (security-privacy lesson on other spellings): an IPv4 address written as IPv6
    /// (<c>::ffff:1.2.3.4</c>) is the IPv4 address, and an IPv6 address is its /64.
    /// </summary>
    internal static byte[] Normalised(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var bytes = address.GetAddressBytes();
        return address.AddressFamily == AddressFamily.InterNetworkV6 ? bytes[..Ipv6PrefixBytes] : bytes;
    }

    /// <summary>One Indian day: its key and marks. Replaced whole, never changed but for its marks (CS-43).</summary>
    private sealed class Today(DateOnly day, byte[] key)
    {
        public DateOnly Day { get; } = day;
        public byte[] Key { get; } = key;
        public ConcurrentDictionary<ulong, byte> Marks { get; } = new();

        /// <summary>Counted apart: ConcurrentDictionary.Count takes every lock of the dictionary.</summary>
        public int MarkedCount;
    }
}
