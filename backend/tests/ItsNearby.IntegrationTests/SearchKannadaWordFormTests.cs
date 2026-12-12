namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-010 (NFR-05, SRCH-02): a Kannada word finds its plural and case forms, and they find it, through the stem
/// prefix of migration 0033 (SearchSql.Keywords). Documents of a category no query here names, so only the words
/// match.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchKannadaWordFormTests(PostgresFixture database) : SearchApiTestBase(database)
{
    // The report's own examples (the first three) are regression rows only: since ST-034 a similar title finds those
    // (word similarity). The rows from "ನೀರಿನ" on are the ones only the stem prefix finds: each fails without it.
    [Theory]
    [InlineData("ವೈರ್", "ವೈರ್‌ಗಳು")] // wire → wires (written with a zero-width non-joiner)
    [InlineData("ಹಣ್ಣಿನ", "ಹಣ್ಣು")] // of fruit → fruit
    [InlineData("ಟ್ಯಾಂಕ್", "ನೀರಿನ ಟ್ಯಾಂಕ್ಗಳು")] // tank → water tanks
    [InlineData("ನೀರಿನ", "ನೀರು ಶುದ್ಧೀಕರಣ")] // of water → water purification
    [InlineData("ಹಾಲಿನ", "ಹಾಲು")] // of milk → milk
    [InlineData("ಹೂವಿನ", "ಹೂವು")] // of flower → flower
    [InlineData("ಟ್ಯಾಂಕ್ಗಳನ್ನು", "ಟ್ಯಾಂಕ್ ಸ್ವಚ್ಛತೆ")] // tanks (object) → tank cleaning
    [InlineData("ಹೂವು‌ಗಳನ್ನು", "ಹೂವಿನ ಅಂಗಡಿ")] // flowers (object, with a zero-width non-joiner) → flower shop
    // (the tokenizer keeps the joiner, so this row fails unless the stem rule accepts and drops it)
    public async Task A_kannada_word_finds_its_other_forms(string query, string title)
    {
        var match = OfferAt(1, title, Kirana);
        var other = OfferAt(1, "ಬ್ಯಾಟರಿ ಚಾರ್ಜರ್", Kirana); // battery charger: shares no stem with any query
        await SeedAsync([match, other]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near(query));

        Assert.Equal([match.Id], IdsOf(response));
    }

    [Fact]
    public async Task A_stem_under_three_letters_matches_only_the_word_itself()
    {
        // "ಮನೆ" (home) would be the prefix "ಮನ", which starts too many words.
        var home = OfferAt(1, "ಮನೆ ಸ್ವಚ್ಛತೆ", Kirana);
        var mind = OfferAt(1, "ಮನಸ್ಸು ಪುಸ್ತಕ", Kirana);
        await SeedAsync([home, mind]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ಮನೆ"));

        Assert.Equal([home.Id], IdsOf(response));
    }
}
