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
        logger.LogInformation("Fake OTP sent via {Channel} to {MaskedPhone}", channel, Mask(phoneE164));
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

/// <summary>
/// Storage in memory, for local runs and tests (03 §1.7). Nothing listens at the upload URL: tests store bytes with
/// <see cref="Put"/>. It holds what a run uploads, so it is for short-lived processes only (refused in Production).
/// </summary>
public sealed class FakeObjectStorage : IObjectStorage
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (byte[] Bytes, string ContentType)>
        _objects = new();

    public Task<SignedUpload> CreateSignedUploadAsync(string key, string contentType, TimeSpan validFor,
        CancellationToken ct) =>
        Task.FromResult(new SignedUpload(key, new Uri($"http://localhost:9000/uploads/{key}"),
            new Dictionary<string, string> { ["Content-Type"] = contentType }, DateTimeOffset.UtcNow.Add(validFor)));

    public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct)
    {
        _objects[destinationKey] = _objects[sourceKey];
        return Task.CompletedTask;
    }

    /// <summary>What a client's upload would store.</summary>
    public void Put(string key, byte[] bytes, string contentType) => _objects[key] = (bytes, contentType);

    public Task PutAsync(string key, byte[] content, string contentType, CancellationToken ct)
    {
        Put(key, content, contentType);
        return Task.CompletedTask;
    }

    public bool Contains(string key) => _objects.ContainsKey(key);

    public Task<StoredObject?> GetInfoAsync(string key, CancellationToken ct) =>
        Task.FromResult(_objects.TryGetValue(key, out var stored)
            ? new StoredObject(stored.Bytes.Length, stored.ContentType)
            : null);

    /// <summary>A missing key throws KeyNotFoundException, as a missing object fails in real storage.</summary>
    public Task<Stream> OpenReadAsync(string key, CancellationToken ct) =>
        Task.FromResult<Stream>(new MemoryStream(_objects[key].Bytes, writable: false));

    public Task<Stream?> TryOpenReadAsync(string key, CancellationToken ct) =>
        Task.FromResult<Stream?>(_objects.TryGetValue(key, out var stored)
            ? new MemoryStream(stored.Bytes, writable: false)
            : null);

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        _objects.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

/// <summary>Infected when the bytes hold the EICAR test string, else clean (03 §1.7).</summary>
public sealed class FakeMalwareScanner : IMalwareScanner
{
    /// <summary>The industry's harmless test file, which every scanner reports.</summary>
    public const string EicarTestString =
        @"X5O!P%@AP[4\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*";

    public async Task<ScanVerdict> ScanAsync(Stream content, CancellationToken ct)
    {
        using var reader = new StreamReader(content, System.Text.Encoding.Latin1, leaveOpen: true);
        var text = await reader.ReadToEndAsync(ct);
        return text.Contains(EicarTestString, StringComparison.Ordinal) ? ScanVerdict.Infected : ScanVerdict.Clean;
    }
}

/// <summary>
/// For local runs without a web (ST-051 design §22.5): the refresh is skipped and the web's 300 s cache catches up.
/// It keeps nothing, so a long local run doesn't grow (CS-42); tests use their own recording double.
/// </summary>
public sealed class FakeWebRevalidator : IWebRevalidator
{
    public Task RevalidateBranchAsync(Guid branchId, CancellationToken ct) => Task.CompletedTask;
}
