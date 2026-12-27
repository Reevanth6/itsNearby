using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>API-40.6a (security review ST-051 S-7): what an address to look up may hold.</summary>
public sealed class AddressLookupRulesTests
{
    private static readonly GeocodeAddressRequest Valid = new(
        " 12, 80 Feet Road ", " Near the bus stop ", Guid.Parse("0193a000-0000-7000-8000-000000000002"), "560034");

    [Fact]
    public void A_good_address_is_trimmed_and_read_as_one_text()
    {
        var query = AddressLookupRules.Check(Valid).Value!;

        Assert.Equal("12, 80 Feet Road, Near the bus stop", query.AddressText);
    }

    [Theory]
    [InlineData("12, 80 Feet Road\nNear the bus stop")]
    [InlineData("12, 80 Feet Road\u202E")]
    [InlineData("12, 80\u200B Feet Road")]
    public void A_line_break_or_a_hidden_character_is_refused_in_each_line(string text)
    {
        Assert.Contains("one line", AddressLookupRules.Check(Valid with { Line1 = text }).Error!.Message,
            StringComparison.Ordinal);
        Assert.Contains("one line", AddressLookupRules.Check(Valid with { Landmark = text }).Error!.Message,
            StringComparison.Ordinal);
    }
}
