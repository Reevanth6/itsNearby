using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// 01 §3.6 f_quality (ST-119): how much of a listing its owner has filled in, each part an equal share.
/// </summary>
public sealed class ListingCompletenessTests
{
    [Theory]
    [InlineData(false, false, false, 0f)]
    [InlineData(true, false, false, 1 / 3f)]
    [InlineData(false, true, false, 1 / 3f)]
    [InlineData(false, false, true, 1 / 3f)]
    [InlineData(true, true, false, 2 / 3f)]
    [InlineData(true, true, true, 1f)]
    public void Each_part_counts_alike_for_a_shop_and_for_an_item(bool first, bool second, bool third, float expected)
    {
        Assert.Equal(expected, ListingCompleteness.OfBranch(first, second, third));
        Assert.Equal(expected, ListingCompleteness.OfOffer(first, second, third));
    }
}
