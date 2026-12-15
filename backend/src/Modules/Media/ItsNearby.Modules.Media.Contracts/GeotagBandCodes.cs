namespace ItsNearby.Modules.Media.Contracts;

/// <summary>
/// The geotag bands of a storefront photo (ST-052 slice 4, design §19; migration 0048's CHECKs), for Media, which
/// measures them, and Provider, which copies and reads them. Staff-only; what the photo records, never proof (S-8).
/// </summary>
public static class GeotagBandCodes
{
    public const string WithinNear = "WITHIN_100_M";
    public const string WithinFar = "WITHIN_1_KM";
    public const string BeyondFar = "OVER_1_KM";
    public const string NoGps = "NO_GPS";
    public const string NoStorefront = "NO_STOREFRONT";
    public const string NotMeasured = "NOT_MEASURED";
}
