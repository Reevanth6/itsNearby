using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>Whether the call counted is within today's limit, and how many calls are left after it.</summary>
public sealed record GeocodeAllowance(bool IsWithinLimit, int CallsLeft);

/// <summary>Whether a user may make one more call to the geocoder today (01 §4.4, ARC-06).</summary>
public interface IGeocodeQuota
{
    /// <summary>Counts the call; says whether it is within today's limit, and what is left (§33.8 Q1).</summary>
    Task<GeocodeAllowance> TryTakeAsync(Guid userId, CancellationToken ct);
}

/// <summary>
/// <c>ShopLocation:GeocodeRequestsPerUserPerDay</c> per user and India day, counted in the database so every API
/// replica shares it (architect review ST-051 §11, CS-46). One upsert counts the call atomically, and deletes the
/// user's earlier days, so each user has at most one row and no purge job is needed.
/// </summary>
public sealed class GeocodeQuota(IDbConnectionFactory database, IClock clock, ShopLocationOptions options)
    : IGeocodeQuota
{
    public async Task<GeocodeAllowance> TryTakeAsync(Guid userId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var requests = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            WITH earlier_days AS (
              DELETE FROM provider.geocode_request_counts WHERE user_id = @userId AND day < @day::date)
            INSERT INTO provider.geocode_request_counts AS counted (user_id, day, requests)
            VALUES (@userId, @day::date, 1)
            ON CONFLICT (user_id, day) DO UPDATE SET requests = counted.requests + 1
            RETURNING requests
            """, new { userId, day = OpeningHours.LocalDate(clock.UtcNow).ToDateTime(TimeOnly.MinValue) },
            cancellationToken: ct));
        var limit = options.GeocodeRequestsPerUserPerDay;
        return new GeocodeAllowance(requests <= limit, Math.Max(0, limit - requests));
    }
}
