using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// 05 §4 (data minimisation; security review ST-032-ST-033 S-2, S-3): what in a search names or reaches a person, for
/// the two logs that keep the words of searches.
/// </summary>
public sealed class PersonalDetailsTests
{
    [Theory]
    [InlineData("ramesh@example.com")]
    [InlineData("pay ramesh@okaxis now")]
    [InlineData("9845012345@ybl")]
    [InlineData("ramesh\uFF20okaxis")] // a full-width @
    [InlineData("ramesh\uFE6Bokaxis")] // a small @
    public void An_email_address_or_a_upi_id_is_an_address(string text) =>
        Assert.True(PersonalDetails.HasAddress(text));

    [Theory]
    [InlineData("plumber in jayanagar")]
    [InlineData("cake @ 500")]
    [InlineData("@home services")]
    [InlineData("")]
    public void Words_and_a_lone_at_sign_are_not(string text) => Assert.False(PersonalDetails.HasAddress(text));

    [Theory]
    [InlineData("plumber 9845012345", "plumber #")]
    [InlineData("98450 12345", "#")]
    [InlineData("call 080-2345-6789 now", "call # now")]
    [InlineData("+91 98450.12345", "+#")]
    [InlineData("98450  12345", "#")]
    [InlineData("98450 - 12345", "#")]
    [InlineData("(080) 2345 6789", "(#")]
    [InlineData("೯೮೪೫೦೧೨೩೪೫", "#")]
    [InlineData("flat 1234567", "flat #")] // 7, the fewest
    [InlineData("2 bhk 123456", "2 bhk 123456")]
    [InlineData("1.5 ton ac", "1.5 ton ac")]
    public void A_run_of_seven_or_more_digits_is_a_long_number_however_it_is_spaced(string text, string masked)
    {
        Assert.Equal(masked, PersonalDetails.WithoutLongNumbers(text));
        Assert.Equal(text != masked, PersonalDetails.HasLongNumber(text));
    }
}
