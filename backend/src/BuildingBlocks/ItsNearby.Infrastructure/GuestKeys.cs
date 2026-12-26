using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ItsNearby.Infrastructure;

/// <summary>
/// The keys a guest is counted and scoped by (ST-080 design §10, security ST-080 S-1), defined once:
/// - the device: the <c>X-Device-Id</c> header, a UUID the web and the app keep. Only an HMAC of its normalised form is
///   stored, so differently spelt copies of one id (case, braces, spaces) are one device. A missing or malformed
///   header is no device;
/// - the IP: the client address as the trusted proxies resolve it (<c>TrustedProxies</c>), with an IPv6 address
///   counted by its /64, which one subscriber usually holds whole. Hashed the same way.
/// The pepper is the server's (<c>Security:OtpPepper</c>), as for the IP hashes of sessions and the audit.
/// </summary>
public sealed class GuestKeys
{
    public const string DeviceIdHeader = "X-Device-Id";
    public const string PepperKey = "Security:OtpPepper";

    private readonly byte[] _pepper;

    public GuestKeys(string pepper)
    {
        SecretRules.EnsureStrong(PepperKey, pepper);
        _pepper = Encoding.UTF8.GetBytes(pepper);
    }

    /// <summary>The caller's device key, or null when the header is missing or not a UUID.</summary>
    public byte[]? DeviceKeyOf(HttpContext context) =>
        Guid.TryParse(context.Request.Headers[DeviceIdHeader].ToString().Trim(), out var deviceId)
            ? Hash($"device:{deviceId:D}")
            : null;

    /// <summary>The caller's IP key, or null when the connection has no address (only in tests).</summary>
    public byte[]? IpKeyOf(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } address ? Hash($"ipkey:{IpPrefixes.Of(address)}") : null;

    /// <summary>
    /// The key a contact given on a ticket is found by (ST-080 design §10): bound to the ticket number, so one contact
    /// matches nothing across tickets. The contact must already be normalised.
    /// </summary>
    public byte[] ContactKeyOf(string ticketNumber, string normalisedContact) =>
        Hash($"contact:{ticketNumber}:{normalisedContact}");

    /// <summary>
    /// The keys a report is counted by (ST-071 design §3): labelled apart, so they equal no key that grievances or
    /// sessions keep, and the device's comes from an id the clients make for reports alone. The same header.
    /// </summary>
    public (byte[]? Device, byte[]? Network) ReportKeysOf(HttpContext context) =>
        (DeviceKeyOf(context) is { } device ? Within("report-device", device) : null,
            IpKeyOf(context) is { } network ? Within("report-network", network) : null);

    /// <summary>A key as one scope knows it, such as one report case: it matches nothing in another.</summary>
    public byte[] Within(string scope, byte[] key) => Hash($"{scope}:{Convert.ToHexString(key)}");

    private byte[] Hash(string value) => HMACSHA256.HashData(_pepper, Encoding.UTF8.GetBytes(value));
}

public static class GuestKeysRegistration
{
    /// <summary>One <see cref="GuestKeys"/> per host; checked at startup like the other secrets (ARC-08.2).</summary>
    public static IServiceCollection AddGuestKeys(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(new GuestKeys(configuration.GetValue(GuestKeys.PepperKey, "")));
        return services;
    }
}
