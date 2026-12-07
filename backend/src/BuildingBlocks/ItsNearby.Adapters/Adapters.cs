using System.Net;
using ItsNearby.Adapters.DbIp;
using ItsNearby.Adapters.Fakes;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Adapters;

// Every external dependency sits behind an interface with a local fake (ARC-01.8, 03 §1.7, ADR-06/07).
// Vendors are still open (OD-04, OD-05, OD-10, V2-OI-03), so only fakes exist today, except IP geolocation:
// DB-IP Lite (DEC-013).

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

public sealed record SignedUpload(string ObjectKey, Uri UploadUrl, DateTimeOffset ExpiresAt);

public interface IObjectStorage
{
    Task<SignedUpload> CreateSignedUploadAsync(string key, string mime, long maxBytes, TimeSpan ttl, CancellationToken ct);
}

public enum ScanVerdict { Clean, Infected, Error }

public interface IMalwareScanner
{
    Task<ScanVerdict> ScanAsync(string objectKey, CancellationToken ct);
}

public static class AdapterRegistration
{
    /// <summary>
    /// Selects implementations from "Adapters:{Name}:Provider". Fakes must never start in Production (ARC-06.3).
    /// </summary>
    public static IServiceCollection AddItsNearbyAdapters(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment env)
    {
        foreach (var name in AdapterNames)
        {
            var provider = ProviderOf(configuration, name);
            if (provider == "Fake" && env.IsProduction())
                throw new InvalidOperationException($"Fake adapter '{name}' is not allowed in Production (ARC-06.3).");
            if (provider != "Fake" && !(name == "IpGeolocator" && provider == DbIpOptions.ProviderName))
                throw new NotSupportedException($"Adapter '{name}' provider '{provider}' is not implemented yet.");
        }

        services.AddSingleton<DevOtpInbox>();
        services.AddSingleton<IOtpSender, FakeOtpSender>();
        services.AddSingleton<IPushSender, FakePushSender>();
        services.AddSingleton<IGeocoder, FakeGeocoder>();
        services.AddSingleton<IObjectStorage, FakeObjectStorage>();
        services.AddSingleton<IMalwareScanner, FakeMalwareScanner>();
        if (ProviderOf(configuration, "IpGeolocator") == DbIpOptions.ProviderName)
            services.AddSingleton(DbIpOptions.From(configuration)).AddSingleton<IIpGeolocator, DbIpGeolocator>();
        else
            services.AddSingleton<IIpGeolocator, FakeIpGeolocator>();
        return services;
    }

    private static readonly string[] AdapterNames =
        ["Otp", "Push", "Geocoder", "ObjectStorage", "MalwareScanner", "IpGeolocator"];

    private static string ProviderOf(IConfiguration configuration, string name) =>
        configuration[$"Adapters:{name}:Provider"] ?? "Fake";
}
