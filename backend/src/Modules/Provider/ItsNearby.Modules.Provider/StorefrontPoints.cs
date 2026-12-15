using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>Provider's answer to <see cref="IStorefrontPoints"/>, from its branches.</summary>
public sealed class StorefrontPoints : IStorefrontPoints
{
    public async Task<IReadOnlyList<StorefrontPoint>> ForBusinessAsync(DbConnection connection,
        DbTransaction transaction, Guid businessId, CancellationToken ct) =>
        (await connection.QueryAsync<StorefrontPoint>(new CommandDefinition("""
            SELECT ST_Y(public_point::geometry) AS LatitudeDegrees, ST_X(public_point::geometry) AS LongitudeDegrees
            FROM provider.branches
            WHERE business_id = @businessId AND public_point IS NOT NULL AND status <> 'ARCHIVED'
            """, new { businessId }, transaction, cancellationToken: ct))).ToList();
}
