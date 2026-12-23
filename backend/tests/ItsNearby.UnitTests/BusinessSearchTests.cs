using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>ST-081 slice 2 (design §3): what staff may type to find a business.</summary>
public sealed class BusinessSearchTests
{
    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void The_text_is_3_to_100_characters(int length, bool isAccepted) =>
        Assert.Equal(isAccepted, BusinessSearch.ProblemOf(new string('a', length)) is null);

    [Theory]
    [InlineData("Studio 11", true)]
    [InlineData("98765 43210", false)]
    [InlineData("shop@example.in", false)]
    public void A_number_in_a_name_passes_and_a_contact_detail_does_not(string text, bool isAccepted) =>
        Assert.Equal(isAccepted, BusinessSearch.ProblemOf(text) is null);
}
