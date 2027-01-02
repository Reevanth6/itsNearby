using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.ApiTests;

/// <summary>
/// Boots the real API pipeline in memory. By default it points at a closed local port, so tests that need
/// no database run anywhere. Database behaviour is covered by ItsNearby.IntegrationTests (Testcontainers).
/// </summary>
internal sealed class ApiFactory(
    string environmentName = "Staging",
    IDictionary<string, string?>? settings = null,
    IPAddress? clientIpAddress = null) : WebApplicationFactory<Program>
{
    public const string UnreachableDatabase = "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2";

    // Test-only secrets (ARC-08.2: real values come from the secret store, never from the repo).
    public const string TestOtpPepper = "api-test-otp-pepper-not-a-secret-0123456789abcdef";
    public const string TestSigningKey = "api-test-jwt-signing-key-not-a-secret-0123456789ab";
    public const string TestSearchStateKey = "api-test-search-state-key-not-a-secret-0123456789";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environmentName);
        builder.UseSetting("ConnectionStrings:Postgres", UnreachableDatabase);
        builder.UseSetting("Database:MigrateOnStartup", "false");
        builder.UseSetting("Security:OtpPepper", TestOtpPepper);
        builder.UseSetting("Identity:Sessions:SigningKey", TestSigningKey);
        builder.UseSetting("Security:FieldEncryption:CurrentKeyVersion", "1");
        builder.UseSetting("Security:FieldEncryption:Keys:1", "YXBpLXRlc3QtZmllbGQta2V5LW5vdC1hLXNlY3JldCE=");
        builder.UseSetting("Search:StateSigningKey", TestSearchStateKey);
        // A test host runs the fakes by saying so (ARC-06.3); Production refuses them whatever this says.
        builder.UseSetting("Adapters:AllowFakes", "true");
        // And with the placeholders for who runs the service (BUG-098).
        builder.UseSetting("Legal:AllowPlaceholders", "true");
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
            builder.UseSetting(key, value);

        // The in-memory test server has no client IP. Tests that need one (per-IP rate limits) set it here.
        if (clientIpAddress is not null)
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(new ClientIpStartupFilter(clientIpAddress)));
        // BUG-018: by type, so the host's services make it and dispose it with themselves.
        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, RateLimiterDisposal>());
    }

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
