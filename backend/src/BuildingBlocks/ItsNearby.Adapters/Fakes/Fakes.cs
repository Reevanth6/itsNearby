using System.Collections.Concurrent;
using System.Net;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Adapters.Fakes;

/// <summary>Development-only OTP inbox, exposed at GET /dev/otp-inbox (03 §1.7).</summary>
public sealed class DevOtpInbox
{
    private readonly ConcurrentDictionary<string, string> _latest = new();
    public void Put(string phone, string code) => _latest[phone] = code;
    public IReadOnlyDictionary<string, string> Snapshot() => new Dictionary<string, string>(_latest);
}

public sealed class FakeOtpSender(DevOtpInbox inbox, ILogger<FakeOtpSender> logger) : IOtpSender
{
    public Task<SendResult> SendAsync(string phoneE164, string code, string locale, OtpChannel channel, CancellationToken ct)
    {
        inbox.Put(phoneE164, code);
        // Never log the OTP value (ARC-06.4); mask the phone (ARC-09.1).
        logger.LogInformation("Fake OTP sent via {Channel} to {Phone}", channel, Mask(phoneE164));
        return Task.FromResult(new SendResult($"fake-{Guid.CreateVersion7()}", true));
    }

    private static string Mask(string phone) => phone.Length <= 4 ? "****" : $"+91XXXXXX{phone[^4..]}";
}

public sealed class FakePushSender(ILogger<FakePushSender> logger) : IPushSender
{
    public Task<SendResult> SendAsync(string deviceToken, string platform, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct)
    {
        logger.LogInformation("Fake push ({Platform}): {Title}", platform, title);
        return Task.FromResult(new SendResult($"fake-{Guid.CreateVersion7()}", true));
    }
}

/// <summary>Resolves a few Bengaluru localities in memory. The real path is Photon plus taxonomy.localities (ADR-06).</summary>
public sealed class FakeGeocoder : IGeocoder
{
    private static readonly (string Name, double Lat, double Lon)[] Known =
    [
        ("Whitefield", 12.9698, 77.7500), ("Koramangala", 12.9352, 77.6245), ("Jayanagar", 12.9250, 77.5938),
        ("Indiranagar", 12.9784, 77.6408), ("HSR Layout", 12.9116, 77.6474)
    ];

    public Task<IReadOnlyList<GeocodeResult>> GeocodeAsync(string text, string lang, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<GeocodeResult>>(Known
            .Where(k => k.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Select(k => new GeocodeResult(null, k.Name, k.Lat, k.Lon, 0.9))
            .ToList());
}

/// <summary>
/// 03 §1.7: loopback and private addresses are placed at Bengaluru's centre point, so a local run shows an
/// approximate area (Richmond Town); every other address is unknown.
/// </summary>
public sealed class FakeIpGeolocator : IIpGeolocator
{
    public static readonly GeoPoint BengaluruCentre = new(12.9716, 77.5946);

    /// <summary>A city-level answer, as DB-IP Lite gives (DbIpOptions.CityAccuracyKm).</summary>
    public const double AccuracyKm = 25;

    private static readonly IPNetwork[] LocalNetworks =
    [
        IPNetwork.Parse("127.0.0.0/8"), IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"), IPNetwork.Parse("::1/128"), IPNetwork.Parse("fc00::/7"),
        IPNetwork.Parse("fe80::/10")
    ];

    public Task<IpLocation?> LookupAsync(IPAddress ipAddress, CancellationToken ct) =>
        Task.FromResult(LocalNetworks.Any(network => network.Contains(ipAddress))
            ? new IpLocation("IN", "Bengaluru", BengaluruCentre, AccuracyKm, null)
            : null);
}

public sealed class FakeObjectStorage : IObjectStorage
{
    public Task<SignedUpload> CreateSignedUploadAsync(string key, string mime, long maxBytes, TimeSpan ttl, CancellationToken ct) =>
        Task.FromResult(new SignedUpload(key, new Uri($"http://localhost:9000/uploads/{key}"), DateTimeOffset.UtcNow.Add(ttl)));
}

/// <summary>CLEAN unless the key contains "eicar" (03 §1.7).</summary>
public sealed class FakeMalwareScanner : IMalwareScanner
{
    public Task<ScanVerdict> ScanAsync(string objectKey, CancellationToken ct) =>
        Task.FromResult(objectKey.Contains("eicar", StringComparison.OrdinalIgnoreCase) ? ScanVerdict.Infected : ScanVerdict.Clean);
}
