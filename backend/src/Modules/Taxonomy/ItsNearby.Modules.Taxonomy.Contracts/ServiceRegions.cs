namespace ItsNearby.Modules.Taxonomy.Contracts;

/// <summary>
/// The search regions (DEC-017, ADR-14): where data is placed, and the boundary every public point and service area is
/// clipped to (DB-02.3). Bengaluru is the only one until the product grows past it (OD-02).
/// </summary>
public static class ServiceRegions
{
    /// <summary>
    /// Bengaluru's <c>taxonomy.service_regions.code</c>, and every search document's <c>region_code</c>.
    /// </summary>
    public const string Bengaluru = "BLR";
}
