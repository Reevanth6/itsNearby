using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>A storefront's point in degrees.</summary>
public sealed record StorefrontPoint(double LatitudeDegrees, double LongitudeDegrees);

/// <summary>
/// The storefront points of a business's branches, for Media's geotag band (ST-052 slice 4, design §19): the
/// `public_point` of each STOREFRONT or HYBRID branch not archived, a draft's included. A service-area branch has
/// none, and its private location is never read. It reads on the caller's connection and transaction (CS-45).
/// </summary>
public interface IStorefrontPoints
{
    Task<IReadOnlyList<StorefrontPoint>> ForBusinessAsync(DbConnection connection, DbTransaction transaction,
        Guid businessId, CancellationToken ct);
}
