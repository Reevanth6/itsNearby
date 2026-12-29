using ItsNearby.Modules.Provider;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>ST-051: the "ShopLocation" limits (01 §4.4, OD-12), provisional and set in configuration.</summary>
public sealed class ShopLocationOptionsTests
{
    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(value =>
            new KeyValuePair<string, string?>($"{ShopLocationOptions.Section}:{value.Key}", value.Value))).Build();

    [Fact]
    public void Without_a_section_the_01_section_4_4_defaults_apply()
    {
        var options = ShopLocationOptions.From(Configuration());

        Assert.Equal(100, options.MaxGpsAccuracyMeters);
        Assert.Equal(300, options.AddressMismatchReviewMeters);
        Assert.Equal(3, options.BranchLocationChangesPer30Days);
        Assert.Equal(20, options.GeocodeRequestsPerUserPerDay);
        Assert.Equal(5, options.MaxBranchesPerBusiness); // DEC-072 item 2 (BUG-041)
        Assert.Equal(0.3, options.OutsideLocalityConfidence);
    }

    [Fact]
    public void The_section_sets_each_limit()
    {
        var options = ShopLocationOptions.From(Configuration(("MaxGpsAccuracyMeters", "50"),
            ("AddressMismatchReviewMeters", "250"), ("BranchLocationChangesPer30Days", "2"),
            ("GeocodeRequestsPerUserPerDay", "10"), ("MaxBranchesPerBusiness", "7")));

        Assert.Equal((50, 250, 2, 10, 7), (options.MaxGpsAccuracyMeters, options.AddressMismatchReviewMeters,
            options.BranchLocationChangesPer30Days, options.GeocodeRequestsPerUserPerDay,
            options.MaxBranchesPerBusiness));
    }

    [Theory]
    [InlineData("MaxGpsAccuracyMeters")]
    [InlineData("AddressMismatchReviewMeters")]
    [InlineData("BranchLocationChangesPer30Days")]
    [InlineData("GeocodeRequestsPerUserPerDay")]
    [InlineData("MaxBranchesPerBusiness")]
    public void A_limit_of_zero_stops_the_start(string key)
    {
        Assert.Throws<InvalidOperationException>(() => ShopLocationOptions.From(Configuration((key, "0"))));
    }

    [Theory]
    [InlineData("-0.1")]
    [InlineData("1.1")]
    public void A_confidence_outside_0_to_1_stops_the_start(string value)
    {
        // Design §14: the cap on a preview outside its locality.
        Assert.Throws<InvalidOperationException>(() =>
            ShopLocationOptions.From(Configuration(("OutsideLocalityConfidence", value))));
        Assert.Equal(0.5, ShopLocationOptions.From(Configuration(("OutsideLocalityConfidence", "0.5")))
            .OutsideLocalityConfidence);
    }
}
