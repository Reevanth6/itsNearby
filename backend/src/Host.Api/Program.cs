using System.Threading.RateLimiting;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Api;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.SharedKernel;
using Microsoft.Net.Http.Headers;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
// ST-082: JSON logs outside Development and, once Telemetry:OtlpEndpoint is set, OTLP export (required in Production).
builder.AddItsNearbyTelemetry(TelemetryHost.Api);

// --- Infrastructure ---------------------------------------------------------
var connectionString = config.GetConnectionString("Postgres");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
builder.Services.AddNpgsqlDataSource(ApiDatabaseLimits.Apply(connectionString, config));
builder.Services.AddSingleton<IDbConnectionFactory, NpgsqlConnectionFactory>();
builder.Services.AddSingleton<IIdGenerator, UuidV7Generator>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();
builder.Services.AddSingleton<OutboxWriter>();
builder.Services.AddSingleton<JobScheduler>();
builder.Services.AddSingleton<SqlMigrator>();
builder.Services.AddItsNearbyAdapters(config, builder.Environment);
// ST-082 slice 2: a replica stuck at /health/ready "starting" shows in its metrics.
builder.Services.AddInstrumentsAtStart<ReadinessMetrics>();

builder.Services.AddExceptionHandler<ProblemExceptionHandler>();
// 03 §4.2: a value that doesn't bind (a non-GUID id, `shortcuts=yes`) is a 400 validation_failed problem in every
// environment. Without this, Production answers a bare 400 with no body and Development a 500.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
// DEC-009, 05 §2: browsers on the allowed web origins may call the API with credentials (the refresh cookie).
var webClients = WebClientOptions.From(config);
webClients.EnsureValid(builder.Environment);
builder.Services.AddSingleton(webClients);
builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy => policy.WithOrigins(webClients.AllowedOrigins)
    .AllowCredentials().WithHeaders(WebClientOptions.RequestHeaders)
    .WithMethods(HttpMethods.Get, HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete)
    .WithExposedHeaders(HeaderNames.RetryAfter, CorrelationMiddleware.Header, Idempotency.ReplayedHeader)
    .SetPreflightMaxAge(TimeSpan.FromSeconds(webClients.PreflightMaxAgeSeconds))));
// 03 §1.4 step 1: forwarded client IPs only from configured proxy CIDRs ("Network:TrustedProxies").
var trustedProxies = TrustedProxyOptions.From(config);
builder.Services.Configure<ForwardedHeadersOptions>(trustedProxies.ApplyTo);
// DB-00.2: timestamps go out in UTC with a "Z" suffix.
builder.Services.ConfigureHttpJsonOptions(json =>
    json.SerializerOptions.Converters.Add(new UtcDateTimeOffsetConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi("v1");

// Guest rate limit per IP (03 §4.3). Values are provisional and therefore configurable ("RateLimiting:Guest").
// Moves to a Valkey token bucket in R0 hardening (ADR-08).
var guestRateLimit = new GuestRateLimitOptions();
config.GetSection("RateLimiting:Guest").Bind(guestRateLimit);
guestRateLimit.EnsureValid();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetTokenBucketLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = guestRateLimit.BurstRequests,
                TokensPerPeriod = guestRateLimit.RequestsPerMinute,
                ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.Headers.RetryAfter = "60";
        await Problems.Write(ctx.HttpContext, new Error(ErrorCodes.RateLimited, "Too many requests.", 429));
    };
});

// 03 §4.3 writes per signed-in user (security review ST-060 S-5).
builder.Services.AddProviderWriteLimit(config);

foreach (var module in ModuleCatalog.All)
    module.RegisterServices(builder.Services, config);

var app = builder.Build();

// --- Database migrations (local/dev convenience; CI/CD runs them as a deploy step) ---
if (config.GetValue("Database:MigrateOnStartup", false))
{
    var path = config["Database:MigrationsPath"] ?? Path.Combine(AppContext.BaseDirectory, "migrations");
    await app.Services.GetRequiredService<SqlMigrator>().MigrateAsync(path);
}

// --- Request pipeline (03 §1.4) -------------------------------------------
app.UseForwardedHeaders();
app.UseMiddleware<CorrelationMiddleware>();
app.UseCors(); // before the rate limiter: a CORS preflight is answered here and never costs a token
app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication(); // 03 §1.4 step 5: JWT access tokens (ADR-08), registered by the Identity module
app.UseUserLogScope();   // ST-082: the caller's user id on every log record, hashed when it leaves the process
app.UseAuthorization();  // step 6
app.UseProviderWriteLimit(); // step 4's per-user bucket, once the user is known (ST-060 S-5)
app.UseIdempotencyBuffering(); // step 7: Idempotency-Key endpoints re-read the body (API-03)

app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymous();

// ARC-09.3 health endpoints
// Health and OpenAPI stay open (load balancer, client generation); every other endpoint opts in to guests.
// BUG-003: health is for the load balancer (ARC-09.3) and must never be rate-limited, or probes get 429 under
// load and healthy instances are taken out of rotation.
app.MapGet("/health/live", () => Results.Ok(new { status = "live" }))
    .ExcludeFromDescription().AllowAnonymous().DisableRateLimiting();
app.MapGet("/health/ready", async (NpgsqlDataSource dataSource, IEnumerable<IReadinessCheck> readinessChecks,
    ILogger<Program> logger, CancellationToken ct) =>
{
    int appliedMigrationCount;
    try
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        appliedMigrationCount =
            await connection.ExecuteScalarAsync<int>("SELECT count(*) FROM platform.schema_migrations");
    }
    catch (NpgsqlException exception)
    {
        // Not ready: the load balancer stops routing here until the database is reachable (ARC-09.3).
        logger.LogWarning(exception, "Readiness check failed");
        return Results.Json(new { status = "unavailable" }, statusCode: 503);
    }

    // Nor while a module is still preparing what its requests need (ST-032: the search vocabulary).
    var preparing = readinessChecks.Where(check => !check.IsReady).Select(check => check.Name).ToList();
    return preparing.Count == 0
        ? Results.Ok(new { status = "ready", migrations = appliedMigrationCount })
        : Results.Json(new { status = "starting", preparing }, statusCode: 503);
}).ExcludeFromDescription().AllowAnonymous().DisableRateLimiting();

// Development-only OTP inbox (03 §1.7). Never mapped outside Development.
if (app.Environment.IsDevelopment())
    app.MapGet("/dev/otp-inbox", (DevOtpInbox inbox) => Results.Ok(inbox.Snapshot()))
        .ExcludeFromDescription().AllowAnonymous();

foreach (var module in ModuleCatalog.All)
    module.MapEndpoints(app);

// Unknown paths are 404 not_found for everyone. Without this, the signed-in fallback policy would answer 401 to
// guests for paths that don't exist. Accepted trade-off: a known path with the wrong method (POST /v1/categories)
// or a non-JSON body on a JSON endpoint is also 404, not 405/415; neither reveals anything.
app.MapFallback((HttpContext context) =>
        Problems.ToResult(context, new Error(ErrorCodes.NotFound, "Not found.", StatusCodes.Status404NotFound)))
    .ExcludeFromDescription().AllowAnonymous();

app.Run();

public partial class Program;

/// <summary>Guest token bucket per IP (03 §4.3, provisional build default: burst 20, 60 per minute).</summary>
internal sealed class GuestRateLimitOptions
{
    public int BurstRequests { get; set; } = 20;
    public int RequestsPerMinute { get; set; } = 60;

    /// <summary>Fails at startup, not on the first request, when the configured limits are unusable.</summary>
    public void EnsureValid()
    {
        if (BurstRequests <= 0)
            throw new InvalidOperationException("RateLimiting:Guest:BurstRequests must be greater than 0.");
        if (RequestsPerMinute <= 0)
            throw new InvalidOperationException("RateLimiting:Guest:RequestsPerMinute must be greater than 0.");
    }
}
