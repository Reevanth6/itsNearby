using ItsNearby.Modules.Catalog;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>
/// The offer limits are checked when the host starts (B-9). ST-060 slice 5 (design §23.12 item 1): a copy names
/// 1 to <c>Catalog:MaxOffersPerCopy</c> offers, never more than a branch may hold.
/// </summary>
public sealed class CatalogOptionsTests
{
    [Fact]
    public void A_copy_names_fifty_offers_at_most_or_the_branch_limit_unless_set()
    {
        Assert.Equal(50, Options().MaxOffersPerCopy);
        Assert.Equal(7, Options(("MaxOffersPerBranch", "7"), ("MaxOffersPerCopy", "7")).MaxOffersPerCopy);
        // Unset under a smaller branch limit, it follows that limit, so the host still starts.
        Assert.Equal(7, Options(("MaxOffersPerBranch", "7")).MaxOffersPerCopy);
    }

    [Theory]
    [InlineData("0", "1000")]
    [InlineData("-1", "1000")]
    [InlineData("8", "7")]
    public void The_host_refuses_a_copy_size_below_one_or_above_the_branch_limit(string perCopy, string perBranch)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() =>
            Options(("MaxOffersPerBranch", perBranch), ("MaxOffersPerCopy", perCopy)));

        Assert.Equal("Catalog:MaxOffersPerCopy must be between 1 and MaxOffersPerBranch.", refusal.Message);
    }

    private static CatalogOptions Options(params (string Key, string Value)[] settings) =>
        CatalogOptions.From(new ConfigurationBuilder().AddInMemoryCollection(settings.Select(setting =>
            new KeyValuePair<string, string?>($"{CatalogOptions.Section}:{setting.Key}", setting.Value))).Build());
}
