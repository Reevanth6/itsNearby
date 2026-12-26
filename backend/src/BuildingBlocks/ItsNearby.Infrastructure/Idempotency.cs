using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ItsNearby.Infrastructure;

/// <summary>
/// API-03 idempotency for endpoints marked "Idem" (03 §1.4 step 7, §4.4):
/// - Idempotency-Key is required (8–128 characters) and scoped per signed-in user (03 §3.12 scope = user id);
/// - the key is stored with the SHA-256 of method + path + raw body bytes; a replay within 24 h returns the stored
///   status and body with Idempotent-Replayed: true;
/// - the same key with a different request is 409 idempotency_key_reused; a duplicate while the first is still
///   running is 409 idempotency_in_progress.
/// Only successful (2xx) answers are stored; an error answer or an exception frees the key for a retry.
/// The hash covers the raw body, not a normalised one (API-03.2 says "normalized"; listed for ST-086): a retry
/// resends the same bytes, and a client that rebuilds its JSON differently gets 409 instead of a silent replay.
/// A signed-in caller's keys are scoped by their user id; a guest's by 'anon:' and their device key, or their IP key
/// when they send no device id (<see cref="GuestKeys"/>; API-70.12 grievances first, ST-080 design §10). A guest with
/// neither (no connection address, only in tests) is a wiring bug.
/// A replay carries the stored status and JSON value only: response headers (Location, ETag) are not replayed, and
/// a non-JSON body (Results.Text, a bare string) does not round-trip. An Idem endpoint that needs either extends
/// the stored entry first. An endpoint whose answer holds what must not sit in this table (a private address,
/// DB-00.9) names the shape stored for replays (<see cref="IdempotencyReplayShape"/>; ST-053 security S-53): the
/// first answer is sent whole, a replay gets the stored shape.
/// </summary>
public static class Idempotency
{
    public const string KeyHeader = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";
    public const int MinimumKeyLength = 8;
    public const int MaximumKeyLength = 128;
    public static readonly TimeSpan ReplayWindow = TimeSpan.FromHours(24);

    /// <summary>The stored scope of a signed-in user's keys (03 §3.12: the user id).</summary>
    internal static string UserScope(string userId) => userId;

    /// <summary>The stored scope of a guest's keys: never equal to a user id, which is a UUID.</summary>
    internal static string GuestScope(byte[] guestKey) => $"anon:{Convert.ToHexString(guestKey)}";

    /// <summary>
    /// Deletes every stored answer of a user, inside the caller's transaction (account deletion, DB-01.4). The
    /// scope format stays owned here.
    /// </summary>
    public static Task DeleteForUserAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("DELETE FROM platform.idempotency_keys WHERE scope = @scope",
            new { scope = UserScope(userId.ToString()) }, transaction, cancellationToken: ct));

    /// <summary>Marks an endpoint "Idem" (API-03.1).</summary>
    public static RouteHandlerBuilder RequireIdempotencyKey(this RouteHandlerBuilder endpoint) =>
        endpoint.WithMetadata(IdempotencyKeyRequired.Instance).AddEndpointFilter<IdempotencyFilter>();

    /// <summary>Marks an endpoint "Idem", storing <paramref name="storedShape"/> of its answer for replays.</summary>
    public static RouteHandlerBuilder RequireIdempotencyKey(this RouteHandlerBuilder endpoint,
        Func<object?, object?> storedShape) =>
        endpoint.WithMetadata(IdempotencyKeyRequired.Instance, new IdempotencyReplayShape(storedShape))
            .AddEndpointFilter<IdempotencyFilter>();

    /// <summary>Lets the filter read the body after model binding has read it (only when the header is sent).</summary>
    public static IApplicationBuilder UseIdempotencyBuffering(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.Request.Headers.ContainsKey(KeyHeader)) context.Request.EnableBuffering();
            await next(context);
        });
}

/// <summary>What an Idem endpoint stores of its answer for replays, when not the whole answer (S-53).</summary>
public sealed record IdempotencyReplayShape(Func<object?, object?> Of);

/// <summary>
/// Marks an endpoint "Idem" in its metadata, so a test can list every endpoint whose answers are stored and check
/// that one holding sealed data names its replay shape (architect review of ST-053 c1).
/// </summary>
public sealed class IdempotencyKeyRequired
{
    public static readonly IdempotencyKeyRequired Instance = new();

    private IdempotencyKeyRequired()
    {
    }
}

internal sealed class IdempotencyFilter(IDbConnectionFactory database, IClock clock, IOptions<JsonOptions> json,
    IServiceProvider services) : IEndpointFilter
{
    private const string Completed = "COMPLETED";
    private const int HashBufferBytes = 16 * 1024;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var key = context.Request.Headers[Idempotency.KeyHeader].ToString();
        if (key.Length is < Idempotency.MinimumKeyLength or > Idempotency.MaximumKeyLength)
            return Problems.ToResult(context, new Error(ErrorCodes.ValidationFailed,
                $"{Idempotency.KeyHeader} is required ({Idempotency.MinimumKeyLength}–"
                + $"{Idempotency.MaximumKeyLength} characters).", 400));

        var scope = ScopeOf(context);
        var entry = new IdempotencyEntry(scope, key, context.Request.Method, context.Request.Path,
            await RequestHashAsync(context));
        var reservation = await ReserveKeyAsync(entry, context.RequestAborted);
        if (!reservation.IsNew) return Answer(context, entry, reservation);

        var isStored = false;
        try
        {
            var result = await next(invocation);
            var shape = context.GetEndpoint()?.Metadata.GetMetadata<IdempotencyReplayShape>();
            isStored = await TryStoreAsync(entry, result, shape);
            return result;
        }
        finally
        {
            // An error answer or an exception frees the key, so the client can retry with it.
            if (!isStored) await ReleaseAsync(entry);
        }
    }

    /// <summary>
    /// The caller's scope. <see cref="GuestKeys"/> is resolved only for a guest, so a host whose Idem endpoints are all
    /// signed-in needs no pepper for it.
    /// </summary>
    private string ScopeOf(HttpContext context)
    {
        if (context.User.FindFirst(SignedInUsers.UserIdClaim)?.Value is { } userId)
            return Idempotency.UserScope(userId);
        var guestKeys = services.GetRequiredService<GuestKeys>();
        return Idempotency.GuestScope(guestKeys.DeviceKeyOf(context) ?? guestKeys.IpKeyOf(context)
            ?? throw new InvalidOperationException("A guest Idem request has neither a device id nor an address."));
    }

    /// <summary>
    /// Stores the key as IN_PROGRESS, or returns the entry already stored under it, in one statement so a
    /// concurrent release can't slip in between. xmax = 0 only on a freshly inserted row (Postgres upsert idiom).
    /// </summary>
    private async Task<KeyReservation> ReserveKeyAsync(IdempotencyEntry entry, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var now = clock.UtcNow;
        // An expired entry no longer counts: the key may be used again (API-03.2: 24 h).
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM platform.idempotency_keys WHERE scope = @Scope AND key = @Key AND expires_at <= @now",
            new { entry.Scope, entry.Key, now }, cancellationToken: ct));
        return await connection.QuerySingleAsync<KeyReservation>(new CommandDefinition("""
            INSERT INTO platform.idempotency_keys
              (scope, key, method, path, request_hash, status, created_at, expires_at)
            VALUES (@Scope, @Key, @method, @path, @RequestHash, 'IN_PROGRESS', @now, @expiresAt)
            ON CONFLICT (scope, key) DO UPDATE SET scope = EXCLUDED.scope
            RETURNING xmax = 0 AS isNew, request_hash AS requestHash, status,
                      response_status::int AS responseStatus, response_body::text AS responseBody
            """, new
        {
            entry.Scope, entry.Key, entry.RequestHash, method = entry.Method, path = entry.Path, now,
            expiresAt = now + Idempotency.ReplayWindow
        }, cancellationToken: ct));
    }

    private static IResult Answer(HttpContext context, IdempotencyEntry entry, KeyReservation earlier)
    {
        if (!earlier.RequestHash.AsSpan().SequenceEqual(entry.RequestHash))
            return Problems.ToResult(context, new Error(ErrorCodes.IdempotencyKeyReused,
                "This Idempotency-Key was already used for a different request.", 409));
        if (earlier.Status != Completed)
            return Problems.ToResult(context, new Error(ErrorCodes.IdempotencyInProgress,
                "The first request with this Idempotency-Key is still running.", 409));
        context.Response.Headers[Idempotency.ReplayedHeader] = "true";
        // COMPLETED is only ever written by TryStoreAsync, in the same UPDATE that sets response_status, so a
        // completed entry always has a status (the body may be null, e.g. 204).
        return earlier.ResponseBody is null
            ? Results.StatusCode(earlier.ResponseStatus!.Value)
            : Results.Content(earlier.ResponseBody, "application/json", Encoding.UTF8, earlier.ResponseStatus);
    }

    /// <summary>
    /// Stores a 2xx answer for replays: its status code (200 when the result has none) and its JSON value (none for
    /// e.g. 204). A handler may also return a plain object, which ASP.NET sends as 200 JSON. Not cancellable: the
    /// action is done, and a client that hung up will retry with the same key and must get this answer.
    /// </summary>
    private async Task<bool> TryStoreAsync(IdempotencyEntry entry, object? result, IdempotencyReplayShape? shape)
    {
        var (status, hasBody, value) = result switch
        {
            IResult answer => ((answer as IStatusCodeHttpResult)?.StatusCode ?? StatusCodes.Status200OK,
                answer is IValueHttpResult, (answer as IValueHttpResult)?.Value),
            _ => (StatusCodes.Status200OK, true, result)
        };
        if (status / 100 != 2) return false;
        var stored = shape is null ? value : shape.Of(value);
        var body = hasBody ? JsonSerializer.Serialize(stored, json.Value.SerializerOptions) : null;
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
        // In pieces, so that the body is never held whole in memory a second time (security scan 2026-12-26).
        var buffer = ArrayPool<byte>.Shared.Rent(HashBufferBytes);
        try
        {
            int read;
            while ((read = await request.Body.ReadAsync(buffer, context.RequestAborted)) > 0)
                hash.AppendData(buffer.AsSpan(0, read));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        return hash.GetHashAndReset();
    }

    private sealed record IdempotencyEntry(string Scope, string Key, string Method, string Path, byte[] RequestHash);

    private sealed record KeyReservation(bool IsNew, byte[] RequestHash, string Status, int? ResponseStatus,
        string? ResponseBody);
}
