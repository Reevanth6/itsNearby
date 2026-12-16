using ItsNearby.Modules.Media.Contracts;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Media;

/// <summary>
/// How far a storefront photo was taken from the business's storefront, as a band (ST-052 slice 4, design §19;
/// security review Q3, S-8). The point is measured in memory and never kept. The band is what the photo records,
/// which its uploader can edit: a signal for staff, never proof.
/// </summary>
public static class GeotagBands
{
    private const double EarthRadiusMetres = 6_371_000;

    /// <summary>The band of a photo's point against the storefronts; the thresholds are MediaOptions'.</summary>
    public static string Of(GpsPoint? photoPoint, IReadOnlyList<StorefrontPoint> storefronts, MediaOptions options)
    {
        if (photoPoint is not { } point) return GeotagBandCodes.NoGps;
        if (storefronts.Count == 0) return GeotagBandCodes.NoStorefront;
        var nearestMetres = storefronts.Min(storefront => DistanceMetres(point, storefront));
        if (nearestMetres <= options.GeotagNearMetres) return GeotagBandCodes.WithinNear;
        return nearestMetres <= options.GeotagFarMetres ? GeotagBandCodes.WithinFar : GeotagBandCodes.BeyondFar;
    }

    /// <summary>Great-circle distance (haversine), computed here so the point is never a SQL parameter (§20).</summary>
    public static double DistanceMetres(GpsPoint point, StorefrontPoint storefront)
    {
        var latitude1 = DegreesToRadians(point.LatitudeDegrees);
        var latitude2 = DegreesToRadians(storefront.LatitudeDegrees);
        var latitudeDelta = latitude2 - latitude1;
        var longitudeDelta = DegreesToRadians(storefront.LongitudeDegrees - point.LongitudeDegrees);
        var haversine = Math.Pow(Math.Sin(latitudeDelta / 2), 2)
            + Math.Cos(latitude1) * Math.Cos(latitude2) * Math.Pow(Math.Sin(longitudeDelta / 2), 2);
        return 2 * EarthRadiusMetres * Math.Asin(Math.Min(1, Math.Sqrt(haversine)));
    }

    private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180;
}
