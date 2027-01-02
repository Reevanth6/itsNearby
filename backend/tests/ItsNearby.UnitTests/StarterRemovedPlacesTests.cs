using ItsNearby.Modules.Provider;
using Microsoft.Extensions.Configuration;
using static ItsNearby.UnitTests.StarterTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-083 design §9.4, rule 8 (security review S-3, N-2): a removed shop is recognised by keyed hashes alone, and a
/// missing key stops the read instead of letting the shop back in.
/// </summary>
public sealed class StarterRemovedPlacesTests
{
    private const double Metre = 1 / 111_320.0;

    [Fact]
    public void A_removed_shop_is_known_by_its_id_and_by_each_of_its_names_near_its_place()
    {
        var removed = new StarterRemovedPlaces([Removal(Node(1), Listing(nameKn: "ಆಶಾ ಬೇಕರಿ"))], Keys(1));

        Assert.True(removed.Has(Node(1)));
        Assert.False(removed.Has(Node(2)));
        Assert.False(removed.Has(new MapPlaceId("way", 1)));
        Assert.True(removed.Has(Listing()));
        Assert.True(removed.Has(Listing("ಆಶಾ ಬೇಕರಿ")));
        Assert.False(removed.Has(Listing("Usha Bakery")));
        Assert.False(removed.Has(Listing(lat: Lat + 0.002)));
    }

    [Fact]
    public void The_stored_hashes_stay_what_they_are()
    {
        // A stored hash can't be made again: a name's key or a square that comes out differently would let removed
        // shops back in, unnoticed. When this fails, keep reading the old way for the removals of its version.
        Assert.Equal("cafeashasonsಆಶಾ", StarterNames.KeyOf("Caf\u00E9 \uFF21sha & Sons (ಆಶಾ)"));
        Assert.Equal("0485898332dbf576295034dfc438a162947b4836ba8e533f4c4fb9bf3d1c0e77",
            Convert.ToHexStringLower(StarterRemovedPlaces.HashOf(Key(1), Node(1))));
        Assert.Equal("319ca4ac1302284dd7fc204bca0ad2994c7d8a830e24a938b50591ade11df147",
            Convert.ToHexStringLower(StarterRemovedPlaces.HashOf(Key(1), "cafeashasonsಆಶಾ", Lat, Lon)));
    }

    [Fact]
    public void A_shop_drawn_again_within_60_metres_is_known_wherever_its_rough_square_ends()
    {
        // Starting points all over a square and steps in eight directions: some cross a side, some a corner.
        for (var start = 0; start < 20; start++)
        {
            var (lat, lon) = (Lat + (start * 3.1 * Metre), Lon + (start * 7.3 * Metre));
            var removed = new StarterRemovedPlaces([Removal(Node(1), Listing(lat: lat, lon: lon))], Keys(1));
            for (var turn = 0; turn < 8; turn++)
            {
                var north = 60 * Metre * Math.Sin(turn * Math.PI / 4);
                var east = 60 * Metre * Math.Cos(turn * Math.PI / 4) / Math.Cos(Lat * Math.PI / 180);
                Assert.True(removed.Has(Listing(lat: lat + north, lon: lon + east)));
            }
        }
    }

    [Fact]
    public void Each_removal_is_read_with_the_key_of_its_version()
    {
        var removed = new StarterRemovedPlaces(
            [Removal(Node(1), Listing()), Removal(Node(2), Listing("Usha Bakery"), version: 2)], Keys(1, 2));

        Assert.True(removed.Has(Node(1)) && removed.Has(Node(2)));
        Assert.True(removed.Has(Listing()) && removed.Has(Listing("Usha Bakery")));
    }

    [Fact]
    public void A_removal_whose_key_is_missing_stops_the_read()
    {
        var refused = Assert.Throws<StarterMapRefusedException>(
            () => new StarterRemovedPlaces([Removal(Node(1), Listing(), version: 2)], Keys(1)));

        Assert.Equal("Provider:StarterListings:RemovalKeys:2 is missing, so removed shops can't be recognised.",
            refused.Message);
        Assert.False(new StarterRemovedPlaces([], Keys()).Has(Node(1))); // no removal yet needs no key
    }

    [Fact]
    public void The_keys_come_from_their_own_section()
    {
        var keys = StarterRemovalKeys.From(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Provider:StarterListings:RemovalKeys:3"] = Convert.ToBase64String(Key(3))
            }).Build());

        Assert.Equal(Key(3), keys.Find(3));
        Assert.Null(keys.Find(1));
    }

    [Theory]
    [InlineData("0", "")]
    [InlineData("one", "")]
    [InlineData("1", "not base64")]
    [InlineData("1", "AAAA")] // three bytes
    [InlineData("1", null)]
    public void A_bad_key_stops_the_start_and_is_named_without_its_value(string version, string? value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"Provider:StarterListings:RemovalKeys:{version}"] = value?.Length == 0
                ? Convert.ToBase64String(Key(1))
                : value
        }).Build();

        var refused = Assert.Throws<InvalidOperationException>(() => StarterRemovalKeys.From(configuration));

        Assert.Equal($"Provider:StarterListings:RemovalKeys:{version} must be a positive version with a base64 "
                     + "32-byte key.", refused.Message);
    }
}
