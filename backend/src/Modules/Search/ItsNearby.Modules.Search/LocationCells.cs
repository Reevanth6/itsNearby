namespace ItsNearby.Modules.Search;

/// <summary>
/// The names of the location cells a search reads documents by (DEC-024), as migration 0025 writes them into
/// <c>search_documents.location_cells</c>: what is there ('p' a storefront, 'co' or 'cb' the service area of an offer
/// or a branch), then the geohash5 of a cell about 4.8 km square. Worked out here and sent as values: Postgres would
/// run its own <c>search.ring_cells</c> each time it plans a search statement, which took 2 ms (DEC-025).
/// </summary>
internal static class LocationCells
{
    private const string StorefrontPrefix = "p";
    private const string OfferAreaPrefix = "co";
    private const string BranchAreaPrefix = "cb";

    /// <summary>
    /// A geohash5 has 13 bits of longitude and 12 of latitude, so a cell is as many degrees wide as it is high.
    /// </summary>
    private const int ColumnBits = 13;
    private const int ColumnCount = 1 << ColumnBits;
    private const int RowCount = ColumnCount / 2;
    private const double CellDegrees = 360.0 / ColumnCount;

    private const int GeohashLength = 5;
    private const int BitsPerCharacter = 5;
    private const string GeohashCharacters = "0123456789bcdefghjkmnpqrstuvwxyz";

    /// <summary>The sphere PostGIS measures the search's distances on (07 SQ-2).</summary>
    private const double EarthRadiusMeters = 6371008.7714;

    /// <summary>Makes a ring's box 0.1 % wider, so rounding never leaves out a storefront at its edge.</summary>
    private const double RoundingMargin = 1.001;

    /// <summary>
    /// Nearer to a pole a ring's box would go round the Earth. No city is there: the box only has to stay small.
    /// </summary>
    private const double MaxPolewardLat = 89;

    /// <summary>
    /// The cells a ring can reach: every cell within the radius, for storefronts, and the origin's own for each kind's
    /// service areas (<see cref="Covering"/>). A document in none of them can't be in the ring, except beyond
    /// <see cref="MaxPolewardLat"/>. The first are the cells of the circle's bounding box: the radius north and south,
    /// and east and west that over the cosine at the box's edge nearer the pole, which is at least the circle's widest.
    /// </summary>
    public static string[] OfRing(double originLat, double originLon, double radiusMeters)
    {
        var reachLat = double.RadiansToDegrees(radiusMeters / EarthRadiusMeters) * RoundingMargin;
        var polewardLat = Math.Min(Math.Abs(originLat) + reachLat, MaxPolewardLat);
        var reachLon = reachLat / Math.Cos(double.DegreesToRadians(polewardLat));
        return
        [
            .. from column in FromTo(ColumnOf(originLon - reachLon), ColumnOf(originLon + reachLon))
               from row in FromTo(RowOf(originLat - reachLat), RowOf(originLat + reachLat))
               select StorefrontPrefix + GeohashOf(column, row),
            Covering(originLat, originLon, DocKinds.Offer),
            Covering(originLat, originLon, DocKinds.Branch)
        ];
    }

    /// <summary>
    /// The origin's cell among the service areas of one kind of document: each area that covers the origin is in it.
    /// </summary>
    public static string Covering(double originLat, double originLon, string docKind) =>
        (docKind == DocKinds.Offer ? OfferAreaPrefix : BranchAreaPrefix)
        + GeohashOf(ColumnOf(originLon), RowOf(originLat));

    private static IEnumerable<int> FromTo(int first, int last) => Enumerable.Range(first, last - first + 1);

    /// <summary>Below 0 or above the last column beyond the 180° line (<see cref="GeohashOf"/>).</summary>
    private static int ColumnOf(double lon) => (int)Math.Floor(lon / CellDegrees) + ColumnCount / 2;

    /// <summary>There is no row beyond a pole.</summary>
    private static int RowOf(double lat) =>
        Math.Clamp((int)Math.Floor(lat / CellDegrees) + RowCount / 2, 0, RowCount - 1);

    /// <summary>
    /// A cell's geohash5: the bits of its column and row in turn, highest first, five to a character. It reads only a
    /// column's 13 lowest bits, so one beyond the 180° line is the one that goes on from the other side.
    /// </summary>
    private static string GeohashOf(int column, int row)
    {
        var bits = 0;
        for (var bit = ColumnBits - 1; bit >= 0; bit--)
        {
            bits = (bits << 1) | ((column >> bit) & 1);
            if (bit > 0) bits = (bits << 1) | ((row >> (bit - 1)) & 1);
        }

        return string.Create(GeohashLength, bits, static (geohash, allBits) =>
        {
            for (var position = 0; position < GeohashLength; position++)
            {
                var bitsAfter = (GeohashLength - 1 - position) * BitsPerCharacter;
                geohash[position] = GeohashCharacters[(allBits >> bitsAfter) & (GeohashCharacters.Length - 1)];
            }
        });
    }
}
