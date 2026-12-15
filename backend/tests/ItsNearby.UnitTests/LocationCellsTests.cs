using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// DEC-024, DEC-025: the location cells a search sends. The expected geohashes are PostGIS's (<c>ST_GeoHash</c>);
/// SearchLocationCellTests compares rings from all over Bengaluru with the database's own.
/// </summary>
public sealed class LocationCellsTests
{
    private const string FirstCharactersNorthOf45Degrees = "bcfguvyz";

    [Theory]
    [InlineData(12.9716, 77.5946, "tdr1v")]
    [InlineData(40.7128, -74.006, "dr5re")]  // west of Greenwich
    [InlineData(-33.8688, 151.2093, "r3gx2")]  // south of the equator
    [InlineData(90, 0, "upbpb")]
    [InlineData(-90, 0, "h0000")]
    public void The_service_areas_covering_an_origin_are_in_its_cell_under_their_kind(double lat, double lon,
        string geohash)
    {
        Assert.Equal("co" + geohash, LocationCells.Covering(lat, lon, DocKinds.Offer));
        Assert.Equal("cb" + geohash, LocationCells.Covering(lat, lon, DocKinds.Branch));
    }

    [Fact]
    public void A_ring_has_every_storefront_cell_it_can_reach_and_the_origins_own_for_service_areas()
    {
        Assert.Equal(["ptdr1t", "ptdr1v", "cotdr1v", "cbtdr1v"], LocationCells.OfRing(12.9716, 77.5946, 1000));
        Assert.Equal(["ptdr1s", "ptdr1u", "ptdr4h", "ptdr1t", "ptdr1v", "ptdr4j", "ptdr1w", "ptdr1y", "ptdr4n",
            "cotdr1v", "cbtdr1v"], LocationCells.OfRing(12.9716, 77.5946, 5000));
    }

    [Theory]
    [InlineData(179.99)]
    [InlineData(-179.99)]
    public void A_ring_across_the_180_degree_line_goes_on_from_the_other_side(double lon)
    {
        // BUG-013. These two cells meet at the line.
        var cells = LocationCells.OfRing(12.97, lon, 5000);

        Assert.Contains("pxfrcz", cells);
        Assert.Contains("p8421b", cells);
    }

    [Fact]
    public void A_ring_over_a_pole_has_no_cells_beyond_it()
    {
        // BUG-013. A row beyond the north pole would have the name of one at the south pole.
        var cells = LocationCells.OfRing(90, 0, 10_000);

        Assert.All(cells.Where(cell => cell.StartsWith('p')),
            cell => Assert.Contains(cell[1], FirstCharactersNorthOf45Degrees));
    }
}
