extern alias api;
using System.Net;
using ItsNearby.Adapters;
using ItsNearby.ApiTests;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ApiEntryPoint = api::Program;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Test seams for the API host: a controllable clock, replacement OTP sender, IP geolocator and geocoder, a client
/// IP, and any other change to the host's services (applied last).
/// </summary>
internal sealed record TestHostOverrides(TestClock? Clock = null, IOtpSender? OtpSender = null,
    IPAddress? ClientIpAddress = null, IIpGeolocator? IpGeolocator = null, IGeocoder? Geocoder = null,
    Action<IServiceCollection>? Services = null);

/// <summary>Boots the real API against the test container. Disposed by each test (no leaked parent factory).</summary>
internal sealed class DatabaseApiFactory(
    string connectionString, IDictionary<string, string?>? settings = null, TestHostOverrides? overrides = null)
    : WebApplicationFactory<ApiEntryPoint>
{
    // Test-only secrets (ARC-08.2: real values come from the secret store, never from the repo).
    public const string TestOtpPepper = "integration-test-otp-pepper-not-a-secret-0123456789";
    public const string TestSigningKey = "integration-test-jwt-signing-key-not-a-secret-0123456789";
    public const string TestSearchStateKey = "integration-test-search-state-key-not-a-secret-01234567";
    /// <summary>"integration-test-field-key-nots!" in base64: 32 bytes for AES-256.</summary>
    public const string TestFieldKey = "aW50ZWdyYXRpb24tdGVzdC1maWVsZC1rZXktbm90cyE=";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Staging");
        builder.UseSetting("ConnectionStrings:Postgres", connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "false");
        // Long enough for a slow CI machine, and for statements that wait for a lock a test holds.
        builder.UseSetting("Database:CommandTimeoutSeconds", "30");
        builder.UseSetting("Security:OtpPepper", TestOtpPepper);
        // Every test's sign-ins share one database, and so one day's count (ST-094).
        builder.UseSetting("Identity:Otp:SendsPerDay", "1000000");
        builder.UseSetting("Identity:Sessions:SigningKey", TestSigningKey);
        builder.UseSetting("Search:StateSigningKey", TestSearchStateKey);
        // A test host runs the fakes by saying so (ARC-06.3).
        builder.UseSetting("Adapters:AllowFakes", "true");
        // And with the placeholders for who runs the service (BUG-098).
        builder.UseSetting("Legal:AllowPlaceholders", "true");
        builder.UseSetting("Security:FieldEncryption:CurrentKeyVersion", "1");
        builder.UseSetting("Security:FieldEncryption:Keys:1", TestFieldKey);
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
            builder.UseSetting(key, value);

        builder.ConfigureTestServices(services =>
        {
            if (overrides?.Clock is { } clock) services.AddSingleton<IClock>(clock);
            if (overrides?.OtpSender is { } otpSender) services.AddSingleton(otpSender);
            if (overrides?.IpGeolocator is { } ipGeolocator) services.AddSingleton(ipGeolocator);
            if (overrides?.Geocoder is { } geocoder) services.AddSingleton(geocoder);
            if (overrides?.ClientIpAddress is { } clientIpAddress)
                services.AddSingleton<IStartupFilter>(new ClientIpStartupFilter(clientIpAddress));
            // BUG-018: by type, so the host's services make it and dispose it with themselves.
            services.AddSingleton<IStartupFilter, RateLimiterDisposal>();
            overrides?.Services?.Invoke(services);
        });
    }

    /// <summary>The in-memory test server has no client IP; per-IP limits need one.</summary>
    private sealed class ClientIpStartupFilter(IPAddress clientIpAddress) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = clientIpAddress;
                await nextMiddleware(context);
            });
            next(app);
        };
    }
}

/// <summary>Starts at the real time (JWT validation uses the real clock) and moves only when a test says so.</summary>
internal sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = DateTimeOffset.UtcNow;

    public void Advance(TimeSpan duration) => UtcNow += duration;
}
