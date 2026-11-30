using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace ItsNearby.Infrastructure;

/// <summary>
/// API-03 idempotency for endpoints marked "Idem" (03 §1.4 step 7, §4.4):
/// - Idempotency-Key is required (8–128 characters) and scoped per signed-in user;
/// - the key is stored with the SHA-256 of method + path + body; a replay within 24 h returns the stored response
///   with Idempotent-Replayed: true;
/// - the same key with a different request is 409 idempotency_key_reused; a duplicate while the first is still
///   running is 409 idempotency_in_progress.
/// Only successful (2xx) responses are stored; an error response or an exception frees the key for a retry.
/// Contract for an Idem endpoint: signed-in only for now, and its results carry a status code and a JSON value
/// (Results.Json, Problems.ToResult). The guest scope of API-03.2 (an anonymous fingerprint) arrives with the
/// first guest Idem endpoint (API-70.7 reports, API-70.12 grievances).
/// </summary>
public static class Idempotency
{
    public const string KeyHeader = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";
    public const int MinimumKeyLength = 8;
    public const int MaximumKeyLength = 128;
    public static readonly TimeSpan ReplayWindow = TimeSpan.FromHours(24);

    /// <summary>Marks an endpoint "Idem" (API-03.1).</summary>
    public static RouteHandlerBuilder RequireIdempotencyKey(this RouteHandlerBuilder endpoint) =>
        endpoint.AddEndpointFilter<IdempotencyFilter>();

    /// <summary>Lets the filter read the body after model binding has read it (only when the header is sent).</summary>
    public static IApplicationBuilder UseIdempotencyBuffering(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.Request.Headers.ContainsKey(KeyHeader)) context.Request.EnableBuffering();
            await next(context);
        });
}

internal sealed class IdempotencyFilter(IDbConnectionFactory database, IClock clock, IOptions<JsonOptions> json)
    : IEndpointFilter
{
    // The access token's user id claim (IdentityClaims.UserId; Infrastructure can't reference the module).
    private const string UserClaim = "sub";
    private const string Completed = "COMPLETED";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var key = context.Request.Headers[Idempotency.KeyHeader].ToString();
        if (key.Length is < Idempotency.MinimumKeyLength or > Idempotency.MaximumKeyLength)
            return Problems.ToResult(context, new Error(ErrorCodes.ValidationFailed,
                $"{Idempotency.KeyHeader} is required ({Idempotency.MinimumKeyLength}–"
                + $"{Idempotency.MaximumKeyLength} characters).", 400));

        var entry = new IdempotencyEntry($"user:{context.User.FindFirst(UserClaim)!.Value}", key,
            context.Request.Method, context.Request.Path, await RequestHashAsync(context));
        var claim = await ClaimAsync(entry, context.RequestAborted);
        if (!claim.IsClaimed) return Answer(context, entry, claim);

        var isStored = false;
        try
        {
            var result = await next(invocation);
            isStored = await TryStoreAsync(entry, result);
            return result;
        }
        finally
        {
            // An error response or an exception frees the key, so the client can retry with it.
            if (!isStored) await ReleaseAsync(entry);
        }
    }

    /// <summary>
    /// Stores the key as IN_PROGRESS, or returns the entry already stored under it, in one statement so a
    /// concurrent release can't slip in between. xmax = 0 only on a freshly inserted row (Postgres upsert idiom).
    /// </summary>
    private async Task<Claim> ClaimAsync(IdempotencyEntry entry, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var now = clock.UtcNow;
        // An expired entry no longer counts: the key may be used again (API-03.2: 24 h).
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM platform.idempotency_keys WHERE scope = @Scope AND key = @Key AND expires_at <= @now",
            new { entry.Scope, entry.Key, now }, cancellationToken: ct));
        return await connection.QuerySingleAsync<Claim>(new CommandDefinition("""
            INSERT INTO platform.idempotency_keys (scope, key, method, path, request_hash, status, created_at, expires_at)
            VALUES (@Scope, @Key, @method, @path, @RequestHash, 'IN_PROGRESS', @now, @expiresAt)
            ON CONFLICT (scope, key) DO UPDATE SET scope = EXCLUDED.scope
            RETURNING xmax = 0 AS isClaimed, request_hash AS requestHash, status,
                      response_status::int AS responseStatus, response_body::text AS responseBody
            """, new
        {
            entry.Scope, entry.Key, entry.RequestHash, method = entry.Method, path = entry.Path, now,
            expiresAt = now + Idempotency.ReplayWindow
        }, cancellationToken: ct));
    }

    private static IResult Answer(HttpContext context, IdempotencyEntry entry, Claim earlier)
    {
        if (!earlier.RequestHash.AsSpan().SequenceEqual(entry.RequestHash))
            return Problems.ToResult(context, new Error(ErrorCodes.IdempotencyKeyReused,
                "This Idempotency-Key was already used for a different request.", 409));
        if (earlier.Status != Completed)
            return Problems.ToResult(context, new Error(ErrorCodes.IdempotencyInProgress,
                "The first request with this Idempotency-Key is still running.", 409));
        context.Response.Headers[Idempotency.ReplayedHeader] = "true";
        return Results.Content(earlier.ResponseBody, "application/json", Encoding.UTF8, earlier.ResponseStatus);
    }

    /// <summary>
    /// Stores a 2xx response for replays. Not cancellable: the action is done, and a client that hung up will
    /// retry with the same key and must get this answer, not a second action.
    /// </summary>
    private async Task<bool> TryStoreAsync(IdempotencyEntry entry, object? result)
    {
        var status = ((IStatusCodeHttpResult)result!).StatusCode.GetValueOrDefault(StatusCodes.Status200OK);
        if (status / 100 != 2) return false;
        var body = JsonSerializer.Serialize(((IValueHttpResult)result).Value, json.Value.SerializerOptions);
        await using var connection = await database.OpenAsync(CancellationToken.None);
        await connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE platform.idempotency_keys
            SET status = '{Completed}', response_status = @status, response_body = @body::jsonb
            WHERE scope = @Scope AND key = @Key
            """, new { entry.Scope, entry.Key, status = (short)status, body }));
        return true;
    }

    private async Task ReleaseAsync(IdempotencyEntry entry)
    {
        await using var connection = await database.OpenAsync(CancellationToken.None);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM platform.idempotency_keys WHERE scope = @Scope AND key = @Key AND status = 'IN_PROGRESS'",
            new { entry.Scope, entry.Key }));
    }

    private static async Task<byte[]> RequestHashAsync(HttpContext context)
    {
        var request = context.Request;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"{request.Method} {request.Path}\n"));
        // Buffered by UseIdempotencyBuffering; without it this throws, which is better than hashing no body.
        request.Body.Position = 0;
        using var body = new MemoryStream();
        await request.Body.CopyToAsync(body, context.RequestAborted);
        hash.AppendData(body.ToArray());
        return hash.GetHashAndReset();
    }

    private sealed record IdempotencyEntry(string Scope, string Key, string Method, string Path, byte[] RequestHash);

    private sealed record Claim(bool IsClaimed, byte[] RequestHash, string Status, int? ResponseStatus,
        string? ResponseBody);
}
