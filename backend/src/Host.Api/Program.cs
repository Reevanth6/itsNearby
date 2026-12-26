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
// One database question a second for /health/ready, whatever the number of probes (security scan 2026-12-26). The
// question isn't any one probe's, so no probe's cancellation ends it: the command timeout does.
builder.Services.AddSingleton(services =>
{
    var dataSource = services.GetRequiredService<NpgsqlDataSource>();
    var logger = services.GetRequiredService<ILogger<DatabaseReadiness>>();
    return new DatabaseReadiness(async () =>
    {
        try
        {
            await using var connection = await dataSource.OpenConnectionAsync();
            return await connection.ExecuteScalarAsync<int>("SELECT count(*) FROM platform.schema_migrations");
        }
        // Whatever went wrong, every probe sharing this answer hears "unavailable" (503), never a 500.
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Readiness check failed");
            return null;
        }
    }, TimeProvider.System);
});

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

// 03 §4.3: a limit on every request, by the person on their own pages, else by address (BUG-030).
var requestLimits = RequestLimitOptions.From(config);
// NFR-08: no body longer than Http:MaxRequestBodyBytes, whoever sends it (security scan 2026-12-26).
var requestBodyLimit = RequestBodyLimitOptions.From(config);
builder.Services.AddInstrumentsAtStart<RequestLimitMetrics>();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = RequestLimits.CreateLimiter(requestLimits);
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.RequestServices.GetRequiredService<RequestLimitMetrics>().Record(ctx.HttpContext);
        ctx.HttpContext.Response.Headers.RetryAfter = RequestLimits.RetryAfterOf(ctx.Lease);
        await Problems.Write(ctx.HttpContext, new Error(ErrorCodes.RateLimited, "Too many requests.", 429));
    };
});

// 03 §4.3 writes per signed-in user (security review ST-060 S-5).
builder.Services.AddSignedInWriteLimit(config);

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
// After the handler that turns its refusal into a 413 problem, and before UseIdempotencyBuffering: the buffer
// then holds bytes already counted, so the Idempotency-Key hash's second read isn't counted again.
app.UseRequestBodyLimit(requestBodyLimit);
// 03 §1.4 step 5: JWT access tokens (ADR-08), registered by the Identity module. Before step 4, whose limit is the
// person's on their own pages; it reads no database (the live session is authorization's to check, after the limit).
app.UseAuthentication();
app.UseRateLimiter();
app.UseUserLogScope();   // ST-082: the caller's user id on every log record, hashed when it leaves the process
app.UseAuthorization();  // step 6
app.UseSignedInWriteLimit(); // step 4's bucket for a person's changes (ST-060 S-5)
app.UseIdempotencyBuffering(); // step 7: Idempotency-Key endpoints re-read the body (API-03)

app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymous();

// ARC-09.3 health endpoints
// Health and OpenAPI stay open (load balancer, client generation); every other endpoint opts in to guests.
// BUG-003: health is for the load balancer (ARC-09.3) and must never be rate-limited, or probes get 429 under
// load and healthy instances are taken out of rotation.
app.MapGet("/health/live", () => Results.Ok(new { status = "live" }))
    .ExcludeFromDescription().AllowAnonymous().DisableRateLimiting();
app.MapGet("/health/ready", async (DatabaseReadiness database, IEnumerable<IReadinessCheck> readinessChecks) =>
{
    // Not ready: the load balancer stops routing here until the database is reachable (ARC-09.3).
    if (await database.AppliedMigrationCountAsync() is not { } appliedMigrationCount)
        return Results.Json(new { status = "unavailable" }, statusCode: 503);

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
