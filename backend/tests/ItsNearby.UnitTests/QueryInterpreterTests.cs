using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// Query understanding (ST-031; 01 §3.2 steps 2–6 and 8; SRCH-02, SRCH-03) against a small in-memory vocabulary.
/// The integration tests (<c>QueryInterpreterSeedTests</c>) run the acceptance queries against the real seed.
/// </summary>
public sealed class QueryInterpreterTests
{
    [Theory]
    [InlineData("ನಲ್ಲಿ ರಿಪೇರಿ")]
    [InlineData("nalli repair")]
    [InlineData("tap repair")]
    [InlineData("NALLI  REPAIR!")]
    public void Tap_repair_in_kannada_transliterated_or_english_is_plumbing(string query) // TC-U-01, SRCH-02
    {
        Assert.Equal([Plumbing], CategoryIds(Interpret(query)));
    }

    [Fact]
    public void Kannada_tap_repair_finds_plumbing() // SRCH-02.1
    {
        var interpretation = Interpret("ನಲ್ಲಿ ರಿಪೇರಿ");

        var category = Assert.Single(interpretation.Categories);
        Assert.Equal(new InterpretedCategory(Plumbing, CategoryKinds.Service, "ನಲ್ಲಿ ರಿಪೇರಿ", 1), category);
        Assert.Equal(QueryIntent.Service, interpretation.Intent);
        Assert.Equal(1, interpretation.IntentConfidence);
        Assert.Equal("kn", interpretation.DetectedLocale);
        // Both forms are searched: each Kannada word carries its Latin spelling (01 §3.2 step 4).
        Assert.Equal(["ನಲ್ಲಿ | nalli", "ರಿಪೇರಿ | riperi"], Keywords(interpretation));
        Assert.Equal("ನಲ್ಲಿ ರಿಪೇರಿ", interpretation.Normalized);
        Assert.False(interpretation.IsUncertain);
    }

    [Fact]
    public void Transliterated_tap_repair_finds_plumbing() // SRCH-02.1
    {
        var interpretation = Interpret("Nalli Repair");

        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal(1, interpretation.Categories[0].Confidence);
        Assert.Equal("kn-Latn", interpretation.DetectedLocale);
        Assert.Equal("Nalli Repair", interpretation.Raw);
        Assert.Equal("nalli repair", interpretation.Normalized);
    }

    [Fact]
    public void Only_the_first_twenty_words_of_a_query_are_read()
    {
        // DEC-097: understanding a word costs about 2 ms, and 200 characters can hold 100 words.
        const string eighteen = "aa bb cc dd ee ff gg hh ii jj kk ll mm nn oo pp qq rr";

        var atTheLimit = Interpret($"{eighteen} in whitefield");
        var overIt = Interpret($"{eighteen} ss in whitefield");

        Assert.Equal(eighteen.Split(' '), atTheLimit.Keywords.Select(keyword => keyword.Text));
        Assert.Equal(Interpret("plumber in whitefield").Location!.LocalityId, atTheLimit.Location!.LocalityId);
        Assert.Null(overIt.Location);
        Assert.Equal($"{eighteen} ss in", overIt.Normalized);
        Assert.Equal($"{eighteen} ss in whitefield", overIt.Raw);
    }

    [Fact]
    public void A_spelling_variant_matches_by_sound_with_less_confidence()
    {
        var interpretation = Interpret("nali repair");

        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal(0.9, interpretation.Categories[0].Confidence);
    }

    [Fact]
    public void A_latin_spelling_of_a_kannada_name_is_kannada_in_latin_letters()
    {
        var interpretation = Interpret("kolaayi");

        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal("kn-Latn", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_misspelt_category_is_offered_not_applied() // SRCH-03.2
    {
        var interpretation = Interpret("nali repar");

        Assert.Empty(interpretation.Categories);
        var suggestion = interpretation.CategorySuggestion;
        Assert.NotNull(suggestion);
        Assert.Equal((Plumbing, CategoryKinds.Service, "nali repar"), (suggestion.Id, suggestion.Kind,
            suggestion.MatchedText));
        Assert.Equal(0.55, suggestion.Confidence, 2);
        Assert.True(interpretation.IsUncertain);
        Assert.Equal(QueryIntent.Mixed, interpretation.Intent);
        Assert.Equal(0.3, interpretation.IntentConfidence);
        Assert.Equal("kn-Latn", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_category_just_below_the_threshold_is_offered_not_applied() // SRCH-03.2
    {
        // Decided on the exact score: rounded to two places, 0.6999 would read as 0.70 and be applied.
        var options = new SearchQueryOptions { SoundMatchScore = 0.6999 };

        var interpretation = Interpret("nali repair", options);

        Assert.Empty(interpretation.Categories);
        var suggestion = interpretation.CategorySuggestion;
        Assert.NotNull(suggestion);
        Assert.Equal((Plumbing, 0.6999), (suggestion.Id, suggestion.Confidence));
    }

    [Fact]
    public void A_word_inside_a_matched_phrase_is_not_a_guess_at_another_category()
    {
        // "repair" alone is like "AC repair" (0.6), but it is part of "tap repair", which matched exactly.
        var lowThreshold = new SearchQueryOptions { MinConfidence = 0.5 };

        Assert.Equal([Plumbing], CategoryIds(Interpret("tap repair", lowThreshold)));
        Assert.Equal(AcRepair, Interpret("repair").CategorySuggestion?.Id);
    }

    [Theory]
    [InlineData("silk saree near by", "silk saree", "en")] // 01 §3.2 step 5a's example
    [InlineData("plumber nearby", "plumber", "en")]
    [InlineData("plumber near me", "plumber", "en")]
    [InlineData("plumber hatra", "plumber", "kn-Latn")]
    [InlineData("plumber hathira", "plumber", "kn-Latn")] // a spelling variant of hattira
    [InlineData("plumber pakka", "plumber", "kn-Latn")]
    [InlineData("ಕೊಳಾಯಿ ಪಕ್ಕ", "ಕೊಳಾಯಿ", "kn")] // pakka in Kannada letters
    [InlineData("ಕೊಳಾಯಿ ಹತ್ತಿರ", "ಕೊಳಾಯಿ", "kn")]
    public void Filler_phrases_are_removed_and_keep_the_current_origin(string query, string keywords, string locale)
    {
        var interpretation = Interpret(query);

        Assert.Equal(keywords, interpretation.Normalized);
        Assert.Null(interpretation.Location);
        Assert.Null(interpretation.LocationSuggestion);
        Assert.Equal(locale, interpretation.DetectedLocale);
    }

    [Fact]
    public void Split_words_carry_their_joined_form_and_find_the_category() // 01 §3.2 step 5b
    {
        var interpretation = Interpret("tooth brush");

        Assert.Equal(["tooth brush | toothbrush"], Keywords(interpretation));
        Assert.Equal(new InterpretedCategory(Toothbrushes, CategoryKinds.Product, "tooth brush", 0.9),
            Assert.Single(interpretation.Categories));
        Assert.Equal(QueryIntent.Product, interpretation.Intent);
    }

    [Fact]
    public void Joined_words_carry_their_split_form()
    {
        var interpretation = Interpret("toothbrush");

        Assert.Equal(["toothbrush | tooth brush"], Keywords(interpretation));
        Assert.Equal([Toothbrushes], CategoryIds(interpretation));
    }

    [Fact]
    public void A_transliteration_synonym_finds_the_category()
    {
        var interpretation = Interpret("seere");

        Assert.Equal(["seere | saree"], Keywords(interpretation));
        Assert.Equal([Sarees], CategoryIds(interpretation));
        Assert.Equal("kn-Latn", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_brand_synonym_names_the_brand_and_a_plural_category_matches_the_singular()
    {
        var interpretation = Interpret("havels fan");

        Assert.Equal(new InterpretedBrand("Havells", "havels", 1), interpretation.Brand);
        Assert.Equal(["havels | havells", "fan | "], Keywords(interpretation));
        Assert.Equal([Fans], CategoryIds(interpretation));
        Assert.Equal(QueryIntent.Product, interpretation.Intent);
        Assert.Equal(0.9, interpretation.IntentConfidence);
    }

    [Fact]
    public void A_brand_spelt_another_way_is_less_sure() // SRCH-03.3: a confidence per component
    {
        Assert.Equal(new InterpretedBrand("Havells", "havells", 0.9), Interpret("havells").Brand);
    }

    [Fact]
    public void A_brand_without_a_category_means_a_product()
    {
        var interpretation = Interpret("crompton");

        Assert.Equal(new InterpretedBrand("crompton", "crompton", 1), interpretation.Brand);
        Assert.Equal(QueryIntent.Product, interpretation.Intent);
        Assert.Equal(0.9, interpretation.IntentConfidence);
    }

    [Fact]
    public void A_model_number_or_measure_without_a_category_means_a_product()
    {
        var interpretation = Interpret("1200 mm");

        Assert.Equal(QueryIntent.Product, interpretation.Intent);
        Assert.Equal(0.8, interpretation.IntentConfidence);
        Assert.Equal("en", interpretation.DetectedLocale);
    }

    [Theory]
    [InlineData("plumber ceiling fan", QueryIntent.Mixed)] // a service and a product
    [InlineData("medical shop", QueryIntent.Mixed)] // a MIXED category
    [InlineData("ceiling fan", QueryIntent.Product)]
    [InlineData("plumber", QueryIntent.Service)]
    public void The_applied_categories_kinds_decide_the_intent(string query, QueryIntent intent)
    {
        var interpretation = Interpret(query);

        Assert.Equal(intent, interpretation.Intent);
        Assert.Equal(1, interpretation.IntentConfidence);
    }

    [Fact]
    public void Categories_come_most_confident_then_longest_first()
    {
        Assert.Equal([Fans, Plumbing], CategoryIds(Interpret("plumber ceiling fan")));
    }

    [Theory]
    [InlineData("24 7", null, 0.3)] // numbers only: no letters, no locale
    [InlineData("", null, 0.0)]
    [InlineData("!!!", null, 0.0)]
    [InlineData("good shop", "en", 0.3)]
    [InlineData("नल", null, 0.3)] // another script: a keyword, but neither English nor Kannada
    public void A_query_with_nothing_to_go_on_is_mixed(string query, string? locale, double confidence)
    {
        var interpretation = Interpret(query);

        Assert.Equal(QueryIntent.Mixed, interpretation.Intent);
        Assert.Equal(confidence, interpretation.IntentConfidence);
        Assert.Equal(locale, interpretation.DetectedLocale);
        Assert.Empty(interpretation.Categories);
        Assert.Null(interpretation.Brand);
    }

    [Theory]
    [InlineData("ನಲ್ಲಿ repair")]
    [InlineData("ನಲ್ಲಿx")]
    public void Kannada_and_latin_letters_together_are_mixed(string query)
    {
        Assert.Equal("mixed", Interpret(query).DetectedLocale);
    }

    [Fact]
    public void A_kannada_word_with_no_latin_spelling_has_no_alternative()
    {
        Assert.Equal(["ಽ | "], Keywords(Interpret("ಽ")));
    }

    [Fact]
    public async Task The_api_interprets_against_the_taxonomys_vocabulary()
    {
        var vocabularies =
            new QueryVocabularyCache(new FixedVocabularySource(), NullLogger<QueryVocabularyCache>.Instance);
        var interpreter = new QueryInterpreter(vocabularies, new SearchQueryOptions());

        var interpretation = await interpreter.InterpretAsync("tap repair", CancellationToken.None);

        Assert.Equal([Plumbing], CategoryIds(interpretation));
    }

    /// <summary>Each keyword as "text | alternative, alternative": records compare their lists by reference.</summary>
    private static string[] Keywords(QueryInterpretation interpretation) =>
        [.. interpretation.Keywords.Select(keyword => $"{keyword.Text} | {string.Join(", ", keyword.Alternatives)}")];

    private sealed class FixedVocabularySource : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(Source);
    }
}
