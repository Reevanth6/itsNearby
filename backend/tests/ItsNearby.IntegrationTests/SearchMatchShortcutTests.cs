using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-034, DEC-025: a text or category match skips the scores that can't beat it, without changing any score
/// (07 §4.5), and the planner keeps few titles to compare a word with (migration 0027).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchMatchShortcutTests(PostgresFixture database) : SearchApiTestBase(database)
{
    [Fact]
    public async Task A_text_match_skips_the_other_scores_only_when_they_cannot_beat_it()
    {
        // 07 §4.5 f_match is the best of its parts (SearchMatchScores). With the defaults a text match (0.95 or 0.8)
        // beats any similar title or category (at most 0.8), so it skips them; with Text at 0.5 it doesn't, and the
        // category's 0.72 wins. A similar title alone scores its least word similarity × 0.8.
        var inTitle = OfferAt(1, "Havells ceiling fan", Kirana);
        var inDescription = OfferAt(2, "Orient Aeroquiet", Kirana) with { Description = "ceiling fan 1200 mm" };
        var misspelt = OfferAt(3, "Havells ceiling fann", Plumbing);
        var categoryOnly = OfferAt(4, "Orient blower", Kirana);
        await SeedAsync([inTitle, inDescription, misspelt, categoryOnly]);
        var similarity = await TitleSimilarityAsync(misspelt);
        var kirana = new PlannedCategory(Guid.Parse(Kirana), 0.9);

        var defaults = await MatchScoresAsync(new SearchMatchScores(), kirana);
        var lowText = await MatchScoresAsync(new SearchMatchScores { Text = 0.5 }, kirana);

        Assert.Equal(0.95, defaults[inTitle.Id], 6);
        Assert.Equal(0.8, defaults[inDescription.Id], 6);
        Assert.Equal(similarity * 0.8, defaults[misspelt.Id], 6);
        Assert.Equal(0.9 * 0.8, defaults[categoryOnly.Id], 6);
        Assert.Equal(0.95, lowText[inTitle.Id], 6);
        Assert.Equal(0.9 * 0.8, lowText[inDescription.Id], 6);
        Assert.Equal(similarity * 0.8, lowText[misspelt.Id], 6);
    }

    [Fact]
    public async Task A_category_match_skips_the_similar_title_only_when_that_cannot_beat_it()
    {
        // 07 §4.5 f_match, DEC-025: a similar title scores at most 0.8 (SimilarScale), which a document in a category
        // understood for sure already has. In a category understood at 0.5 (0.4), or in none of the query's, the
        // similar title still counts, also when the query names another category for sure.
        var misspelt = OfferAt(1, "Havells ceiling fann", Kirana);
        await SeedAsync([misspelt]);
        var similarity = await TitleSimilarityAsync(misspelt);
        var sureKirana = new PlannedCategory(Guid.Parse(Kirana), 1);
        var unsureKirana = sureKirana with { Confidence = 0.5 };
        var surePlumbing = new PlannedCategory(Guid.Parse(Plumbing), 1);

        var sure = await MatchScoresAsync(new SearchMatchScores(), sureKirana);
        var unsure = await MatchScoresAsync(new SearchMatchScores(), unsureKirana);
        var unsureBesideSure = await MatchScoresAsync(new SearchMatchScores(), surePlumbing, unsureKirana);
        var inAnother = await MatchScoresAsync(new SearchMatchScores(), surePlumbing);

        Assert.InRange(similarity, 0.6, 0.99);
        Assert.Equal(0.8, sure[misspelt.Id], 6);
        Assert.Equal(similarity * 0.8, unsure[misspelt.Id], 6);
        Assert.Equal(similarity * 0.8, unsureBesideSure[misspelt.Id], 6);
        Assert.Equal(similarity * 0.8, inAnother[misspelt.Id], 6);
    }

    [Fact]
    public async Task The_planner_keeps_few_titles_to_compare_a_word_with_but_enough_to_use_them()
    {
        // Migration 0027, DEC-025: each title kept in the statistics costs a word similarity whenever a search is
        // planned. A target of 10 keeps a histogram of 11: one of fewer than 10 values Postgres ignores, and guesses
        // how many titles resemble a word.
        var statisticsTargets = await QueryAsync<int>("""
            SELECT attstattarget::int FROM pg_attribute
            WHERE attrelid = 'search.search_documents'::regclass AND attname = 'trigram_text'
            """);

        Assert.Equal([10], statisticsTargets);
    }

    /// <summary>How much the document's title resembles the word of "ceiling fan" it resembles least.</summary>
    private async Task<double> TitleSimilarityAsync(SearchDocumentFacts document) =>
        (await QueryAsync<double>("""
            SELECT least(word_similarity('ceiling', trigram_text), word_similarity('fan', trigram_text))::float8
            FROM search.search_documents WHERE id = @id
            """, new { id = document.Id })).Single();

    /// <summary>The candidates' match scores at 5 km for "ceiling fan" with these categories understood.</summary>
    private async Task<Dictionary<Guid, double>> MatchScoresAsync(SearchMatchScores match,
        params PlannedCategory[] categories)
    {
        var plan = PlanOfOnlyAPlace() with
        {
            Keywords = [["ceiling"], ["fan"]],
            TypedKeywords = ["ceiling", "fan"],
            Categories = categories
        };
        await using var reader = await OpenReaderAsync(plan, new SearchOptions { Match = match });
        var candidates = await reader.FindCandidatesAsync(5, CancellationToken.None);
        return candidates.ToDictionary(candidate => candidate.Id, candidate => candidate.MatchScore);
    }
}
