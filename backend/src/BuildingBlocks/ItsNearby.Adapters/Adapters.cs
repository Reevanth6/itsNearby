using System.Net;
using ItsNearby.Adapters.DbIp;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Adapters.Photon;
using ItsNearby.Adapters.Scanning;
using ItsNearby.Adapters.Storage;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Adapters;

// Every external dependency sits behind an interface with a local fake (ARC-01.8, 03 §1.7, ADR-06/07).
// Vendors are still open (OD-04, OD-05, OD-10, V2-OI-03), so only fakes exist today, except IP geolocation:
// DB-IP Lite (DEC-013), storage and malware scanning: S3 and ClamAV (DEC-032), and geocoding: Photon (DEC-046).

public enum OtpChannel { WhatsApp, Sms }

public sealed record SendResult(string ProviderMessageId, bool Accepted);

public interface IOtpSender
{
    Task<SendResult> SendAsync(string phoneE164, string code, string locale, OtpChannel channel, CancellationToken ct);
}

public interface IPushSender
{
    Task<SendResult> SendAsync(string deviceToken, string platform, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct);
}

public sealed record GeocodeResult(Guid? LocalityId, string Name, double Lat, double Lon, double Confidence);

public interface IGeocoder
{
    Task<IReadOnlyList<GeocodeResult>> GeocodeAsync(string text, string lang, CancellationToken ct);
}

/// <summary>
/// Where an IP address is, at city level (03 §1.7). <see cref="Point"/> is null when only the country is known.
/// <see cref="Attribution"/> is the credit the data's licence asks for wherever a result is used (DEC-013).
/// </summary>
public sealed record IpLocation(string CountryCode, string? City, GeoPoint? Point, double AccuracyKm,
    string? Attribution);

/// <summary>
/// LOC-01.7 approximate-area hint, for the web and the phone (DEC-016). Answers from an offline database, never with
/// an external call per request.
/// The address and the answer are used for the request only: callers never store or log them.
/// </summary>
public interface IIpGeolocator
{
    /// <summary>The address's location, or null when it is unknown.</summary>
    Task<IpLocation?> LookupAsync(IPAddress ipAddress, CancellationToken ct);
}

/// <summary>
/// A presigned upload: the client PUTs the bytes to <see cref="UploadUrl"/> with <see cref="Headers"/> before
/// <see cref="ExpiresAt"/>. The size isn't part of the signature, so the server checks it once the upload is done.
/// </summary>
public sealed record SignedUpload(string ObjectKey, Uri UploadUrl, IReadOnlyDictionary<string, string> Headers,
    DateTimeOffset ExpiresAt);

/// <summary>An object as storage holds it.</summary>
public sealed record StoredObject(long SizeBytes, string? ContentType);

/// <summary>
/// Private S3-compatible storage (ADR-04, ADR-15): presigned uploads, then reads and deletes by the server. Nothing
/// is ever public from here; public media get their own CDN path (IMG, later stories).
/// </summary>
public interface IObjectStorage
{
    Task<SignedUpload> CreateSignedUploadAsync(string key, string contentType, TimeSpan validFor,
        CancellationToken ct);

    /// <summary>
    /// Copies an object inside storage, to a key no client was given a URL for, so what was checked can't be replaced.
    /// </summary>
    Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct);

    /// <summary>
    /// Writes bytes the server made to a key no client was given a URL for, replacing what is there (ST-052 slice 4:
    /// an evidence image without its metadata).
    /// </summary>
    Task PutAsync(string key, byte[] content, string contentType, CancellationToken ct);

    /// <summary>The object's size and type, or null when nothing is stored at the key.</summary>
    Task<StoredObject?> GetInfoAsync(string key, CancellationToken ct);

    /// <summary>The object's bytes. The caller disposes the stream.</summary>
    Task<Stream> OpenReadAsync(string key, CancellationToken ct);

    /// <summary>
    /// The object's bytes, or null when nothing is stored at the key, as when a deletion job removed it a moment
    /// ago (architect review ST-052 slice 1). The caller disposes the stream.
    /// </summary>
    Task<Stream?> TryOpenReadAsync(string key, CancellationToken ct);

    /// <summary>Deletes the object; nothing happens when there is none.</summary>
    Task DeleteAsync(string key, CancellationToken ct);
}

/// <summary>Clean, infected, or the scanner couldn't say (retry later; never treated as clean).</summary>
public enum ScanVerdict { Clean, Infected, Error }

/// <summary>Scans bytes for malware before anyone may use them (NFR-08, 05 §2 malicious uploads).</summary>
public interface IMalwareScanner
{
    Task<ScanVerdict> ScanAsync(Stream content, CancellationToken ct);
}

/// <summary>
/// Asks the web to refresh a branch's cached profile now instead of within 300 s (DEC-041, DEC-046; ST-051 design
/// §22). Worker only: the API never calls it.
/// </summary>
public interface IWebRevalidator
{
    /// <summary>Throws when the web didn't confirm the refresh; the web's cache then catches up by itself.</summary>
    Task RevalidateBranchAsync(Guid branchId, CancellationToken ct);
}

public static class AdapterRegistration
{
    /// <summary>
    /// The setting that lets a fake run outside Development, for a test host. Production refuses first, whatever
    /// this says.
    /// </summary>
    public const string AllowFakesSetting = "Adapters:AllowFakes";

    /// <summary>
    /// A fake runs in Development, and elsewhere only where <see cref="AllowFakesSetting"/> says so; never in
    /// Production (ARC-06.3). An environment is not safe for being named something else (security scan
    /// 2026-12-26): a host called "Staging" or "Prod" that forgot a provider would otherwise scan no file and keep
    /// uploads in memory, without a word.
    /// </summary>
    public static void EnsureFakeAllowed(string adapterName, IConfiguration configuration, IHostEnvironment env)
    {
        if (env.IsProduction())
            throw new InvalidOperationException(
                $"Fake adapter '{adapterName}' is not allowed in Production (ARC-06.3).");
        if (!env.IsDevelopment() && !configuration.GetValue(AllowFakesSetting, false))
            throw new InvalidOperationException(
                $"Fake adapter '{adapterName}' is not allowed in {env.EnvironmentName} unless {AllowFakesSetting} "
                + "is true (ARC-06.3).");
    }

    /// <summary>
    /// Selects implementations from "Adapters:{Name}:Provider". Fakes must never start in Production (ARC-06.3).
    /// </summary>
    public static IServiceCollection AddItsNearbyAdapters(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment env)
    {
        foreach (var name in AdapterNames)
        {
            var provider = ProviderOf(configuration, name);
            if (provider == "Fake") EnsureFakeAllowed(name, configuration, env);
            if (provider != "Fake" && !RealProviders.Contains((name, provider)))
                throw new NotSupportedException($"Adapter '{name}' provider '{provider}' is not implemented yet.");
        }

        services.AddSingleton<DevOtpInbox>();
        services.AddSingleton<IOtpSender, FakeOtpSender>();
        if (ProviderOf(configuration, "Push") == OffPushSender.ProviderName)
            services.AddSingleton<IPushSender, OffPushSender>();
        else
            services.AddSingleton<IPushSender, FakePushSender>();
        AddGeocoder(services, configuration);
        if (ProviderOf(configuration, "ObjectStorage") == S3StorageOptions.ProviderName)
            services.AddSingleton(S3StorageOptions.From(configuration)).AddSingleton<IObjectStorage, S3ObjectStorage>();
        else
            services.AddSingleton<FakeObjectStorage>()
                .AddSingleton<IObjectStorage>(provider => provider.GetRequiredService<FakeObjectStorage>());
        if (ProviderOf(configuration, "MalwareScanner") == ClamAvOptions.ProviderName)
            services.AddSingleton(ClamAvOptions.From(configuration)).AddSingleton<IMalwareScanner, ClamAvScanner>();
        else
            services.AddSingleton<IMalwareScanner, FakeMalwareScanner>();
        if (ProviderOf(configuration, "IpGeolocator") == DbIpOptions.ProviderName)
            services.AddSingleton(DbIpOptions.From(configuration)).AddSingleton<IIpGeolocator, DbIpGeolocator>();
        else
            services.AddSingleton<IIpGeolocator, FakeIpGeolocator>();
        return services;
    }

    /// <summary>
    /// Photon when configured (DEC-046, ST-084), else the fake. Both hosts register it, as the production check covers
    /// every adapter in both; only the API resolves it, so the worker never makes its client (ST-051 design §14).
    /// </summary>
    private static void AddGeocoder(IServiceCollection services, IConfiguration configuration)
    {
        if (ProviderOf(configuration, "Geocoder") != PhotonOptions.ProviderName)
        {
            services.AddSingleton<IGeocoder, FakeGeocoder>();
            return;
        }
        var photon = PhotonOptions.From(configuration);
        services.AddSingleton(photon).AddSingleton<IGeocoder, PhotonGeocoder>();
        services.AddHttpClient(PhotonOptions.HttpClientName, client =>
        {
            client.BaseAddress = photon.BaseUri;
            client.MaxResponseContentBufferSize = PhotonOptions.MaximumResponseBytes;
        });
    }

    private static readonly HashSet<(string Name, string Provider)> RealProviders =
    [
        ("Push", OffPushSender.ProviderName),
        ("Geocoder", PhotonOptions.ProviderName),
        ("IpGeolocator", DbIpOptions.ProviderName),
        ("ObjectStorage", S3StorageOptions.ProviderName),
        ("MalwareScanner", ClamAvOptions.ProviderName)
    ];

    private static readonly string[] AdapterNames =
        ["Otp", "Push", "Geocoder", "ObjectStorage", "MalwareScanner", "IpGeolocator"];

    private static string ProviderOf(IConfiguration configuration, string name) =>
        configuration[$"Adapters:{name}:Provider"] ?? "Fake";
}
