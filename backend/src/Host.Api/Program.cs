using System.Threading.RateLimiting;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Api;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// --- Infrastructure ---------------------------------------------------------
var connectionString = config.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddSingleton<IDbConnectionFactory, NpgsqlConnectionFactory>();
builder.Services.AddSingleton<IIdGenerator, UuidV7Generator>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<IFeatureFlags, ConfigFeatureFlags>();
builder.Services.AddSingleton<OutboxWriter>();
builder.Services.AddSingleton<SqlMigrator>();
builder.Services.AddItsNearbyAdapters(config, builder.Environment);

builder.Services.AddExceptionHandler<ProblemExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi("v1");

// Guest rate limit: 60 req/min per IP (03 §4.3, build default). Moves to a Valkey token bucket in R0 hardening (ADR-08).
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetTokenBucketLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = 20, TokensPerPeriod = 60, ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                QueueLimit = 0, AutoReplenishment = true
            }));
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.Headers.RetryAfter = "60";
        await Problems.Write(ctx.HttpContext, new Error(ErrorCodes.RateLimited, "Too many requests.", 429));
    };
});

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
app.UseExceptionHandler();
app.UseRateLimiter();

app.MapOpenApi("/openapi/{documentName}.json");

// ARC-09.3 health endpoints
app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).ExcludeFromDescription();
app.MapGet("/health/ready", async (NpgsqlDataSource ds, CancellationToken ct) =>
{
    try
    {
        await using var conn = await ds.OpenConnectionAsync(ct);
        var migrations = await conn.ExecuteScalarAsync<int>("SELECT count(*) FROM platform.schema_migrations");
        return Results.Ok(new { status = "ready", migrations });
    }
    catch (Exception)
    {
        return Results.Json(new { status = "unavailable" }, statusCode: 503);
    }
}).ExcludeFromDescription();

// Development-only OTP inbox (03 §1.7). Never mapped outside Development.
if (app.Environment.IsDevelopment())
    app.MapGet("/dev/otp-inbox", (DevOtpInbox inbox) => Results.Ok(inbox.Snapshot())).ExcludeFromDescription();

foreach (var module in ModuleCatalog.All)
    module.MapEndpoints(app);

app.Run();

public partial class Program;
