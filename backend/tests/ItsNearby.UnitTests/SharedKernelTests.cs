using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

public class SharedKernelTests
{
    [Fact]
    public void Ids_are_uuid_v7_and_time_ordered()
    {
        var gen = new UuidV7Generator();
        var a = gen.NewId();
        Thread.Sleep(2);
        var b = gen.NewId();
        Assert.Equal(7, a.Version);
        Assert.True(string.CompareOrdinal(a.ToString(), b.ToString()) < 0);
    }

    [Fact]
    public void Radius_ladder_is_5_10_20_50_km() => Assert.Equal(new[] { 5, 10, 20, 50 }, SearchRadius.LadderKm);

    [Theory]
    [InlineData(12.9716, 77.5946, true)]   // MG Road
    [InlineData(19.0760, 72.8777, false)]  // Mumbai
    public void Bengaluru_box(double lat, double lon, bool inside) =>
        Assert.Equal(inside, new GeoPoint(lat, lon).IsInBengaluruBox);

    [Fact]
    public async Task Fake_scanner_flags_eicar()
    {
        var scanner = new FakeMalwareScanner();
        Assert.Equal(ScanVerdict.Infected, await scanner.ScanAsync("uploads/eicar.txt", default));
        Assert.Equal(ScanVerdict.Clean, await scanner.ScanAsync("uploads/fan.jpg", default));
    }
}
