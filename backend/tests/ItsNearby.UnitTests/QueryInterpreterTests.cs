using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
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
        Assert.Equal(new InterpretedCategory(Plumbing, CategoryKinds.Service, "nali repar", 0.55),
            interpretation.CategorySuggestion);
        Assert.True(interpretation.IsUncertain);
        Assert.Equal(QueryIntent.Mixed, interpretation.Intent);
        Assert.Equal(0.3, interpretation.IntentConfidence);
        Assert.Equal("kn-Latn", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_word_inside_a_matched_phrase_is_not_a_guess_at_another_category()
    {
        // "repair" alone is like "AC repair" (0.6), but it is part of "tap repair", which matched exactly.
        var lowThreshold = new SearchQueryOptions { MinConfidence = 0.5 };

        Assert.Equal([Plumbing], CategoryIds(Interpret("tap repair", lowThreshold)));
        Assert.Equal(AcRepair, Interpret("repair").CategorySuggestion?.Id);
    }

    [Fact]
    public void A_place_with_a_marker_is_the_origin_and_leaves_the_keywords() // SRCH-03.1
    {
        var interpretation = Interpret("tap repair near Whitefield");

        var location = interpretation.Location;
        Assert.NotNull(location);
        Assert.Equal((Whitefield, "Whitefield", 12.9698, 77.75, "whitefield", 1.0),
            (location.LocalityId, location.NameEn, location.Lat, location.Lon, location.MatchedText,
                location.Confidence));
        Assert.Null(interpretation.LocationSuggestion);
        Assert.Equal("tap repair", interpretation.Normalized);
        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal("en", interpretation.DetectedLocale);
    }

    [Theory]
    [InlineData("plumber Whitefield alli", "kn-Latn")] // a marker after, in Latin letters
    [InlineData("plumber in whitefield", "en")]
    [InlineData("plumber at whitefield", "en")]
    [InlineData("plumber around whitefield", "en")]
    [InlineData("plumber whitefield hatra", "kn-Latn")]
    public void Markers_before_and_after_a_place_are_taken_with_it(string query, string locale)
    {
        var interpretation = Interpret(query);

        Assert.Equal(Whitefield, interpretation.Location?.LocalityId);
        Assert.Equal(1, interpretation.Location?.Confidence);
        Assert.Equal("plumber", interpretation.Normalized);
        Assert.Equal(locale, interpretation.DetectedLocale);
    }

    [Fact]
    public void A_kannada_place_and_kannada_marker_are_found() // SRCH-03.1
    {
        // Typed with the zero-width non-joiner Kannada keyboards add.
        var interpretation = Interpret($"ವೈಟ್{(char)0x200C}ಫೀಲ್ಡ್ ಹತ್ತಿರ ಕೊಳಾಯಿ");

        Assert.Equal(Whitefield, interpretation.Location?.LocalityId);
        Assert.Equal("ಕೊಳಾಯಿ", interpretation.Normalized);
        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal("kn", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_kannada_locative_suffix_marks_a_place()
    {
        var interpretation = Interpret("ಕೋರಮಂಗಲದಲ್ಲಿ ಕೊಳಾಯಿ");

        Assert.Equal(Koramangala, interpretation.Location?.LocalityId);
        Assert.Equal("ಕೋರಮಂಗಲ", interpretation.Location?.MatchedText);
        Assert.Equal(1, interpretation.Location?.Confidence);
        Assert.Equal("ಕೊಳಾಯಿ", interpretation.Normalized);
    }

    [Fact]
    public void A_place_typed_in_latin_letters_matches_its_kannada_name()
    {
        var interpretation = Interpret("near chikkapete");

        Assert.Equal(Chickpet, interpretation.Location?.LocalityId);
        Assert.Equal(0.9, interpretation.Location?.Confidence);
        Assert.Equal("kn-Latn", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_place_without_a_marker_is_less_sure_but_still_applied()
    {
        var interpretation = Interpret("plumber whitefield");

        Assert.Equal(0.8, interpretation.Location?.Confidence);
        Assert.Equal("plumber", interpretation.Normalized);
    }

    [Fact]
    public void A_place_below_the_threshold_is_offered_and_its_words_stay_keywords() // SRCH-03.1, SRCH-03.2
    {
        var strict = new SearchQueryOptions { MinConfidence = 0.9, MinSuggestionConfidence = 0.5 };

        var interpretation = Interpret("plumber whitefield", strict);

        Assert.Null(interpretation.Location);
        Assert.Equal(Whitefield, interpretation.LocationSuggestion?.LocalityId);
        Assert.Equal(0.8, interpretation.LocationSuggestion?.Confidence);
        Assert.Equal("plumber whitefield", interpretation.Normalized);
        Assert.True(interpretation.IsUncertain);
    }

    [Fact]
    public void A_place_below_the_suggestion_threshold_is_neither_applied_nor_offered()
    {
        var strict = new SearchQueryOptions { MinConfidence = 0.9, MinSuggestionConfidence = 0.85 };

        var interpretation = Interpret("plumber whitefield", strict);

        Assert.Null(interpretation.Location);
        Assert.Null(interpretation.LocationSuggestion);
        Assert.Equal("plumber whitefield", interpretation.Normalized);
        Assert.Equal("en", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_misspelt_place_is_offered()
    {
        var interpretation = Interpret("near whitfield");

        Assert.Equal(Whitefield, interpretation.LocationSuggestion?.LocalityId);
        Assert.Equal(0.52, interpretation.LocationSuggestion?.Confidence); // 8/13 similar keys × 0.85
        Assert.Equal("near whitfield", interpretation.Normalized);
    }

    [Fact]
    public void A_place_whose_name_is_also_a_category_is_only_offered()
    {
        var interpretation = Interpret("sarees in chickpet");

        Assert.Null(interpretation.Location);
        Assert.Equal(Chickpet, interpretation.LocationSuggestion?.LocalityId);
        Assert.Equal(0.5, interpretation.LocationSuggestion?.Confidence);
        Assert.Equal([Sarees], CategoryIds(interpretation));
    }

    [Fact]
    public void The_longest_place_name_wins_a_tie()
    {
        var interpretation = Interpret("near hsr layout");

        Assert.Equal(HsrLayout, interpretation.Location?.LocalityId);
        Assert.Equal("hsr layout", interpretation.Location?.MatchedText);
        Assert.Empty(interpretation.Keywords);
        Assert.Equal("", interpretation.Normalized);
    }

    [Theory]
    [InlineData("near kannalli", "00000000-0000-0000-0000-0000000000a5")] // the same kind: the smaller id
    [InlineData("near indiranagar", "00000000-0000-0000-0000-0000000000a8")] // the priority neighbourhood
    [InlineData("near hebbal", "00000000-0000-0000-0000-0000000000aa")] // the broader kind
    [InlineData("near kr puram", "00000000-0000-0000-0000-0000000000b2")] // the English name
    public void A_name_several_places_share_picks_one_as_locality_search_does_and_is_less_sure(
        string query, string expectedId) // DEC-014
    {
        var interpretation = Interpret(query);

        Assert.Equal(Guid.Parse(expectedId), interpretation.Location?.LocalityId);
        Assert.Equal(0.9, interpretation.Location?.Confidence);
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
    public async Task The_vocabulary_is_prepared_once_per_taxonomy_snapshot()
    {
        var source = new SwitchingVocabularySource { Current = Source };
        var interpreter = new QueryInterpreter(source, new SearchQueryOptions());

        var first = await interpreter.InterpretAsync("tap repair", CancellationToken.None);
        var reused = await interpreter.InterpretAsync("tap repair", CancellationToken.None);
        source.Current = new SearchVocabulary([], [], []);
        var reloaded = await interpreter.InterpretAsync("tap repair", CancellationToken.None);

        Assert.Equal([Plumbing], CategoryIds(first));
        Assert.Equal([Plumbing], CategoryIds(reused));
        Assert.Empty(reloaded.Categories);
    }

    private static Guid[] CategoryIds(QueryInterpretation interpretation) =>
        [.. interpretation.Categories.Select(category => category.Id)];

    /// <summary>Each keyword as "text | alternative, alternative": records compare their lists by reference.</summary>
    private static string[] Keywords(QueryInterpretation interpretation) =>
        [.. interpretation.Keywords.Select(keyword => $"{keyword.Text} | {string.Join(", ", keyword.Alternatives)}")];

    private sealed class SwitchingVocabularySource : ISearchVocabularySource
    {
        public required SearchVocabulary Current { get; set; }

        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(Current);
    }
}
