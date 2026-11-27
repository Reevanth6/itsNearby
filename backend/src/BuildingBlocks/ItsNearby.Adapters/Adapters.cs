using ItsNearby.Adapters.Fakes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Adapters;

// Every external dependency sits behind an interface with a local fake (ARC-01.8, 03 §1.7, ADR-06/07).
// Vendors are still open (OD-04, OD-05, OD-10, V2-OI-03), so only fakes exist today.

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
        foreach (var name in new[] { "Otp", "Push", "Geocoder", "ObjectStorage", "MalwareScanner" })
        {
            var provider = configuration[$"Adapters:{name}:Provider"] ?? "Fake";
            if (provider == "Fake" && env.IsProduction())
                throw new InvalidOperationException($"Fake adapter '{name}' is not allowed in Production (ARC-06.3).");
            if (provider != "Fake")
                throw new NotSupportedException($"Adapter '{name}' provider '{provider}' is not implemented yet.");
        }

        services.AddSingleton<DevOtpInbox>();
        services.AddSingleton<IOtpSender, FakeOtpSender>();
        services.AddSingleton<IPushSender, FakePushSender>();
        services.AddSingleton<IGeocoder, FakeGeocoder>();
        services.AddSingleton<IObjectStorage, FakeObjectStorage>();
        services.AddSingleton<IMalwareScanner, FakeMalwareScanner>();
        return services;
    }
}
