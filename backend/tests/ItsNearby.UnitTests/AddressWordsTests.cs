using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// PROV-01.1 "address token similarity" (ST-119 design §2.4): the same place, however its owner and whoever listed it
/// wrote the address, and never the shop next door.
/// </summary>
public sealed class AddressWordsTests
{
    private static readonly string[] Koramangala = ["Koramangala 5th Block", "ಕೋರಮಂಗಲ 5ನೇ ಬ್ಲಾಕ್"];

    [Theory]
    [InlineData("12, 80 Feet Road", "12, 80 Feet Road")]
    [InlineData("No. 12, 80 ft rd, Koramangala, Bengaluru 560034", "Shop no 12, 80 Feet Road")]
    [InlineData("12, 6TH CROSS, 2nd main", "12 6 Cross 2 Main Rd")]
    [InlineData("12/3, 6th Cross, 2nd Main", "12, 6th Cross, 2nd Main")]            // one has a number more
    [InlineData("12, 6th Cross, near Forum Mall", "12, 6th Cross, Forum Mall")]
    [InlineData("12, 6ನೇ ಅಡ್ಡ ರಸ್ತೆ", "12, 6ನೇ ಅಡ್ಡ ರಸ್ತೆ, Bangalore")]
    [InlineData("１２, 80 Feet Road", "12, 80 Feet Road")]                          // full-width digits
    [InlineData("12, 5th Cross, 1st Main, Koramangala 5th Block", "12, 5 Cross, 1 Main")] // a cross and a block of 5
    public void The_same_place_written_two_ways_is_alike(string first, string second)
    {
        Assert.True(AddressWords.AreAlike(first, second, Koramangala));
        Assert.True(AddressWords.AreAlike(second, first, Koramangala));
    }

    [Theory]
    [InlineData("12, 6th Cross, 2nd Main", "45, 6th Cross, 2nd Main")]              // two doors of one street
    [InlineData("12, 6th Cross, 2nd Main", "12, 7th Cross, 2nd Main")]
    [InlineData("12, 5th Cross, 1st Main", "12, 6th Cross, 1st Main")]              // the 5 isn't the locality's
    [InlineData("12, 5th Cross, 1st Main, 5th Block", "12, 6th Cross, 1st Main, 5th Block")]
    [InlineData("Main Road, 5th Block", "Main Road, 5th Block")]
    [InlineData("Main Road, Koramangala 5", "Main Road, Koramangala 5")]
    [InlineData("Main Road", "Main Road")]                                          // too little to tell
    [InlineData("Main Road, Koramangala 5th Block", "Main Road, Koramangala 5 Block 560034")] // only the locality
    [InlineData("Shop no. 4, Main Road", "Shop no. 4, Temple Road")]                // "shop" and "no" say nothing
    [InlineData("Main Road, 560034", "Main Road, 560034")]                          // nor does the pincode
    [InlineData("12, 80 Feet Road", "Forum Mall, second floor")]
    [InlineData("12, 80 Feet Road", "12, 80 Feet Road, above the State Bank, near Forum Mall")] // 4 of 10 words
    [InlineData("12, 80 Feet Road", "")]
    [InlineData("", "")]
    public void Another_place_or_too_few_words_is_not_alike(string first, string second)
    {
        Assert.False(AddressWords.AreAlike(first, second, Koramangala));
        Assert.False(AddressWords.AreAlike(second, first, Koramangala));
    }

    [Fact]
    public void Three_shared_words_of_five_are_enough_and_of_six_are_not()
    {
        Assert.True(AddressWords.AreAlike("12 Temple Street", "12 Temple Street Upstairs Corner", []));
        Assert.False(AddressWords.AreAlike("12 Temple Street", "12 Temple Street Upstairs Corner Left", []));
    }
}
