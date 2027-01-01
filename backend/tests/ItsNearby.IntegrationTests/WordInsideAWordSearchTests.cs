using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-085 (07 SD-5): a similar title is a misspelt word, not a longer word that has the typed one inside it: "cement"
/// is in "replacement", and resembles it by 0.71.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class WordInsideAWordSearchTests(PostgresFixture database) : SearchApiTestBase(database)
{
    [Fact]
    public async Task A_word_inside_another_is_not_found_and_does_not_keep_the_search_near()
    {
        // Three offers end the search at their ring (SR-3), so the replacements nearby hid the cement 8 km away.
        var cement = OfferAt(8, "UltraTech cement, 50 kg bag", Kirana);
        await SeedAsync(
        [
            OfferAt(1, "Tap or washer replacement", Plumbing), OfferAt(2, "Laptop screen replacement", Fans),
            OfferAt(3, "Phone battery replacement", Fans), cement
        ]);
        await using var factory = Api();

        var page = await SearchAsync(factory.CreateClient(), Near("cement"));

        Assert.Equal([cement.Id], IdsOf(page));
    }

    [Theory]
    [InlineData("cemment", "UltraTech cement, 50 kg bag")] // misspelt
    [InlineData("cemen", "UltraTech cement, 50 kg bag")] // not typed to its end
    [InlineData("replacment", "Tap or washer replacement")]
    [InlineData("1200", "Havells HS1200")] // a part of a model number
    [InlineData("cement", "Pre-cement primer")] // a word after a hyphen is a word
    [InlineData("cement", "Tap replacement (cementing included)")] // inside one word, and the start of another
    public async Task A_misspelt_word_a_beginning_and_a_part_of_a_model_number_are_still_found(string typed, string title)
    {
        var offer = OfferAt(1, title, Kirana);
        await SeedAsync([offer]);

        Assert.True((await MatchScoresAsync([typed]))[offer.Id] > 0);
    }

    [Theory] // BUG-094: the vocabulary says which words belong together, since the title's letters no longer do
    [InlineData("lock", "Godrej Ultra 7-lever padlock")]
    [InlineData("godrej lock", "Godrej Ultra 7-lever padlock")]
    [InlineData("brush", "Colgate ZigZag toothbrush, pack of 4")]
    [InlineData("colgate brush", "Colgate ZigZag toothbrush, pack of 4")]
    [InlineData("oral b brush", "Oral-B toothbrush, pack of 2")]
    public async Task A_lock_finds_a_padlock_and_a_brush_a_toothbrush(string query, string title)
    {
        // In a category neither word names, so the title has to be what finds it.
        var offer = OfferAt(1, title, Kirana);
        await SeedAsync([offer, OfferAt(1, "Phone battery replacement", Fans)]);
        await using var factory = Api();

        var page = await SearchAsync(factory.CreateClient(), Near(query));

        Assert.Equal([offer.Id], IdsOf(page));
    }

    [Fact]
    public async Task A_title_with_one_typed_word_only_inside_another_scores_nothing_for_the_rest()
    {
        // The category finds the offer for "bag" and "cement"; its title resembles "bag" alone, which is not enough.
        var offer = OfferAt(1, "Bagg replacement", Kirana);
        await SeedAsync([offer]);

        var scores = await MatchScoresAsync(["bag", "cement"], new PlannedCategory(Guid.Parse(Kirana), 0.5));

        Assert.Equal(0.5 * new SearchMatchScores().CategoryScale, scores[offer.Id], 6);
    }

    /// <summary>The candidates' match scores at 5 km for these typed words, with these categories understood.</summary>
    private async Task<Dictionary<Guid, double>> MatchScoresAsync(string[] typed, params PlannedCategory[] categories)
    {
        var plan = PlanOfOnlyAPlace() with
        {
            Keywords = typed.Select(word => (IReadOnlyList<string>)[word]).ToList(),
            TypedKeywords = typed,
            Categories = categories
        };
        await using var reader = await OpenReaderAsync(plan, new SearchOptions());
        var candidates = await reader.FindCandidatesAsync(5, CancellationToken.None);
        return candidates.ToDictionary(candidate => candidate.Id, candidate => candidate.MatchScore);
    }
}
