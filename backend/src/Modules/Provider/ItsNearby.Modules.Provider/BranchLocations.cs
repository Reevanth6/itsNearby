using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A locality as a branch's location needs it: its name for the geocoder and its centre.</summary>
public sealed record LocalityForAddress(Guid Id, string NameEn, double Lat, double Lon);

/// <summary>
/// The server's own geocode of a typed address (security review ST-051 S-2). <see cref="IsAvailable"/> is false when
/// the geocoder failed or the caller used up today's calls (<see cref="IsOverLimit"/>); <see cref="Point"/> is null
/// when it answered with nothing. <see cref="Confidence"/> is the geocoder's, for its best result (design §14).
/// <see cref="CallsLeft"/> is what the caller has left today after this call (ST-053 §33.8 Q1).
/// </summary>
public sealed record AddressGeocode(bool IsAvailable, GeoPoint? Point, bool IsOverLimit = false, double Confidence = 0,
    int CallsLeft = 0)
{
    public static readonly AddressGeocode Unavailable = new(false, null);
    public static readonly AddressGeocode OverLimit = new(false, null, IsOverLimit: true);
}

/// <summary>An address to geocode: who asks (for the daily limit), the text, its locality and pincode.</summary>
public sealed record AddressToGeocode(Guid Caller, string AddressText, LocalityForAddress Locality, string? Pincode);

/// <summary>
/// Geocodes an address before a write opens its transaction, holding no connection (architect review ST-051 §11: no
/// external call inside one). Each call counts toward the caller's daily limit first (01 §4.4). A geocoder that
/// fails is logged and reported as unavailable, never thrown at the owner: a GPS save then falls back to the
/// locality check, and an address-only save answers 503, or 429 over the limit (design §13).
/// </summary>
public sealed class AddressGeocoder(IGeocoder geocoder, IGeocodeQuota quota, ILogger<AddressGeocoder> logger)
{
    private const string City = "Bengaluru";

    public async Task<AddressGeocode> GeocodeAsync(AddressToGeocode address, CancellationToken ct)
    {
        var allowance = await quota.TryTakeAsync(address.Caller, ct);
        if (!allowance.IsWithinLimit) return AddressGeocode.OverLimit;
        return await LookUpAsync(address, ct) with { CallsLeft = allowance.CallsLeft };
    }

    private async Task<AddressGeocode> LookUpAsync(AddressToGeocode address, CancellationToken ct)
    {
        var locality = address.Locality;
        var text = string.Join(", ",
            new[] { address.AddressText, locality.NameEn, address.Pincode, City }.OfType<string>());
        try
        {
            var results = await geocoder.GeocodeAsync(text, "en", ct);
            if (results.Count == 0) return new AddressGeocode(true, null);
            var best = results[0];
            return new AddressGeocode(true, new GeoPoint(best.Lat, best.Lon), Confidence: best.Confidence);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // The address isn't logged: it may be a home's (ARC-09.1). Nor is the geocoder's error text, which can
            // quote the request URL holding it (ST-082, security review S-3): its status only.
            logger.LogWarning("The geocoder failed for locality {LocalityId}: {Failure}", locality.Id,
                VendorFailures.Describe(exception));
            return AddressGeocode.Unavailable;
        }
    }

    /// <summary>The locality a branch names, or null when there is no such locality.</summary>
    public static Task<LocalityForAddress?> LocalityAsync(NpgsqlConnection connection, Guid localityId,
        CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<LocalityForAddress>(new CommandDefinition("""
            SELECT locality_id AS id, name_en AS nameEn,
                   ST_Y(centroid::geometry) AS lat, ST_X(centroid::geometry) AS lon
            FROM taxonomy.v_public_localities WHERE locality_id = @localityId
            """, new { localityId }, cancellationToken: ct));
}

/// <summary>What the location checks need to know about a new point, read in the write's transaction.</summary>
public sealed record LocationFacts(bool IsInRegion, double? MetresFromAddress, bool IsInLocality,
    double? MetresMoved, int RecentChanges);

/// <summary>A point to check: where it is, the address's geocode, the branch it moves (if any), its locality.</summary>
public sealed record LocationQuestion(GeoPoint Point, GeoPoint? GeocodedAddress, Guid? BranchId, Guid LocalityId);

/// <summary>
/// The 01 §4.4 location checks (design §5, §13; security review ST-051 S-1, S-2). All are read in one query in the
/// write's transaction, after the branch row is locked, so two saves can't both pass the change limit.
/// </summary>
public static class LocationChecks
{
    /// <summary>The service region every point must fall in (DB-02.3).</summary>
    public const string ServiceRegion = ServiceRegions.Bengaluru;

    private const int ChangeWindowDays = 30;

    /// <summary>
    /// Whether <c>new_point.point</c> lies in locality <c>@localityId</c>: inside its boundary, or within
    /// <c>@reviewMetres</c> of its centre when it has none. False for a locality that isn't public.
    /// </summary>
    private const string InLocality = """
        coalesce((SELECT CASE WHEN locality.boundary IS NOT NULL
                                THEN ST_Covers(locality.boundary, new_point.point)
                              ELSE ST_DWithin(locality.centroid, new_point.point, @reviewMetres) END
                  FROM taxonomy.v_public_localities locality WHERE locality.locality_id = @localityId), false)
        """;

    /// <summary>Design §14: whether a geocoded preview lies in the chosen locality, as a save checks it.</summary>
    public static Task<bool> IsInLocalityAsync(NpgsqlConnection connection, GeoPoint point, Guid localityId,
        ShopLocationOptions options, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition($"""
            WITH new_point AS (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography AS point)
            SELECT {InLocality} FROM new_point
            """, new
        {
            lat = point.Lat,
            lon = point.Lon,
            localityId,
            reviewMetres = (double)options.AddressMismatchReviewMeters
        }, cancellationToken: ct));

    public static Task<LocationFacts> FactsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        LocationQuestion question, ShopLocationOptions options, CancellationToken ct) =>
        connection.QuerySingleAsync<LocationFacts>(new CommandDefinition($"""
            WITH new_point AS (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography AS point)
            SELECT
              EXISTS (SELECT 1 FROM taxonomy.v_public_service_regions region
                      WHERE region.code = @region AND ST_Covers(region.boundary, new_point.point)) AS isInRegion,
              CASE WHEN @addressLat IS NOT NULL THEN ST_Distance(new_point.point,
                     ST_SetSRID(ST_MakePoint(@addressLon, @addressLat), 4326)::geography) END AS metresFromAddress,
              {InLocality} AS isInLocality,
              (SELECT ST_Distance(branch.public_point, new_point.point)
               FROM provider.branches branch WHERE branch.id = @branchId) AS metresMoved,
              (SELECT count(*) FROM provider.branch_location_changes change
               WHERE change.branch_id = @branchId
                 AND change.occurred_at > now() - make_interval(days => @windowDays))::int AS recentChanges
            FROM new_point
            """, new
        {
            lat = question.Point.Lat,
            lon = question.Point.Lon,
            region = ServiceRegion,
            addressLat = question.GeocodedAddress?.Lat,
            addressLon = question.GeocodedAddress?.Lon,
            reviewMetres = (double)options.AddressMismatchReviewMeters,
            localityId = question.LocalityId,
            branchId = question.BranchId,
            windowDays = ChangeWindowDays
        }, transaction, cancellationToken: ct));

    /// <summary>
    /// Why staff must check this location first, or null. A point moved far comes first (S-1), for every status but
    /// DRAFT: a hidden or suspended shop is checked too, or unpublishing, moving and publishing again would skip the
    /// check (design §31, architect F1). Then a change past the monthly limit, then a GPS point that doesn't match
    /// its address (S-2).
    /// </summary>
    public static string? ReviewReasonOf(LocationFacts facts, string source, bool isDraft,
        ShopLocationOptions options)
    {
        if (!isDraft && facts.MetresMoved > options.AddressMismatchReviewMeters)
            return LocationReviewReasons.MovedFar;
        if (facts.RecentChanges >= options.BranchLocationChangesPer30Days) return LocationReviewReasons.ChangeLimit;
        if (source != LocationSources.OwnerGps) return null;
        if (facts.MetresFromAddress is { } metres)
            return metres > options.AddressMismatchReviewMeters ? LocationReviewReasons.GpsFarFromAddress : null;
        return facts.IsInLocality ? null : LocationReviewReasons.GpsUnchecked;
    }
}
