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

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environmentName);
        builder.UseSetting("ConnectionStrings:Postgres", UnreachableDatabase);
        builder.UseSetting("Database:MigrateOnStartup", "false");
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
            builder.UseSetting(key, value);

        // The in-memory test server has no client IP. Tests that need one (per-IP rate limits) set it here.
        if (clientIpAddress is not null)
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(new ClientIpStartupFilter(clientIpAddress)));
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
