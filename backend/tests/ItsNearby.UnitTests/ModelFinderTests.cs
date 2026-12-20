using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>
/// 07 SR-4, ST-060 design §23.14 item 4 (with search-relevance): the brand and model keys of a query's exact-model
/// path, against the test vocabulary with a few more brands and a place whose name is two ordinary words.
/// </summary>
public sealed class ModelFinderTests
{
    private static readonly Guid HsrSectorTwo = Guid.Parse("00000000-0000-0000-0000-0000000000c1");

    private static readonly QueryVocabulary Vocabulary = new(TestVocabulary.Source with
    {
        Localities =
        [
            .. TestVocabulary.Source.Localities,
            new VocabularyLocality(HsrSectorTwo, "HSR Layout Sector 2", null, ["sector 2"], 12.91, 77.64, false, 0)
        ],
        Synonyms =
        [
            .. TestVocabulary.Source.Synonyms,
            new VocabularySynonym("en", "havells", ["Havells"], SynonymKinds.Brand),
            new VocabularySynonym("en", "philips", ["Philips"], SynonymKinds.Brand),
            new VocabularySynonym("en", "lg", ["LG"], SynonymKinds.Brand),
            new VocabularySynonym("en", "nokia", ["Nokia"], SynonymKinds.Brand),
            new VocabularySynonym("en", "exide", ["Exide"], SynonymKinds.Brand),
            new VocabularySynonym("en", "asian paints", ["Asian Paints"], SynonymKinds.Brand)
        ]
    });

    private static IReadOnlyList<string> KeysOf(string raw, SearchQueryOptions? options = null) =>
        QueryInterpreter.Interpret(raw, Vocabulary, options ?? new SearchQueryOptions()).ModelKeys;

    [Theory]
    [InlineData("havells hs 1200 fan", "havells|hs1200|")]
    [InlineData("havells hs-1200", "havells|hs1200|")]
    [InlineData("HAVELLS HS1200 fan", "havells|hs1200|")]
    // The second key is noise, and intended: the three-word window "blade hs 1200" comes after "hs 1200".
    [InlineData("havells 3 blade hs 1200", "havells|hs1200|", "havells|bladehs1200|")]
    [InlineData("hs1200 havells", "havells|hs1200|")]
    [InlineData("havells ceiling fan hs1200", "havells|hs1200|")]
    [InlineData("havells hs ೧೨೦೦", "havells|hs1200|")]
    [InlineData("nokia 105", "nokia|105|")]
    [InlineData("exide 150ah", "exide|150ah|")]
    [InlineData("havells note 13", "havells|note13|")]
    [InlineData("asian paints ap1200", "asianpaints|ap1200|")]
    public void A_brand_and_a_model_number_make_its_keys(string raw, params string[] keys)
    {
        Assert.Equal(keys, KeysOf(raw));
    }

    [Theory]
    [InlineData("havells 2 fans")]           // a count, not a model
    [InlineData("philips 9w bulb")]          // measures, typed joined or apart
    [InlineData("havells 1200mm fan")]
    [InlineData("havells 1200 mm fan")]
    [InlineData("lg 1.5 ton ac")]
    [InlineData("havells fan hsr sector 2")] // a place
    [InlineData("hs1200")]                   // no brand
    [InlineData("havells fan")]              // no model number
    [InlineData("havells hs")]
    public void Without_a_brand_and_a_model_number_there_is_no_key(string raw)
    {
        Assert.Empty(KeysOf(raw));
    }

    [Fact]
    public void A_place_neither_applied_nor_offered_still_is_no_model_number()
    {
        // R2-1: "sector 2" is a locality term, though neither of its words is one.
        var unsure = new SearchQueryOptions { MinConfidence = 0.99, MinSuggestionConfidence = 0.99 };

        var interpretation = QueryInterpreter.Interpret("havells fan sector 2", Vocabulary, unsure);

        Assert.Null(interpretation.Location);
        Assert.Null(interpretation.LocationSuggestion);
        Assert.Empty(interpretation.ModelKeys);
    }

    [Fact]
    public void A_misspelt_brand_is_also_looked_up_as_typed()
    {
        // AR-8, SR-6: a provider may have typed the brand as the visitor did. Brand-major order.
        Assert.Equal(["havells|hs1200|", "havels|hs1200|"], KeysOf("havels hs1200"));
        Assert.Equal(["havells|hs1200|", "havels|hs1200|"], KeysOf("havels hs 1200"));
    }

    [Fact]
    public void A_bare_number_is_a_key_only_when_its_run_has_no_better_window()
    {
        // R2-3: "1200" alone would score as an exact model.
        Assert.Equal(["havells|1200|"], KeysOf("havells 1200"));
        Assert.Equal(["havells|hs1200|"], KeysOf("havells hs 1200"));
    }

    [Fact]
    public void A_run_gives_windows_of_at_most_three_words_up_to_the_most_keys()
    {
        var many = new SearchQueryOptions { MaxModelKeys = SearchQueryOptions.ModelKeysCeiling };

        Assert.Equal(["havells|a1|", "havells|b2|", "havells|c3|"], KeysOf("havells a1 b2 c3 d4"));
        Assert.Equal(
        [
            "havells|a1|", "havells|b2|", "havells|c3|", "havells|d4|", "havells|a1b2c3|", "havells|b2c3d4|"
        ], KeysOf("havells a1 b2 c3 d4", many));
    }

    [Fact]
    public void A_number_and_the_word_after_it_come_before_the_number_alone()
    {
        Assert.Equal(["havells|1200xl|", "havells|1200|"], KeysOf("havells 1200 xl"));
    }

    [Fact]
    public void A_kannada_word_ends_a_run_and_is_never_part_of_a_model()
    {
        // SR-12.
        Assert.Equal(["havells|hs1200|"], KeysOf("havells ಫ್ಯಾನ್ hs1200"));
        Assert.Empty(KeysOf("havells hs ಫ್ಯಾನ್ 12"));
    }

    [Fact]
    public void The_words_of_a_place_only_offered_are_no_model_number()
    {
        // SR-8: "koramangla" only resembles Koramangala, which is offered ("Did you mean"); with "12" it would make
        // koramangla12.
        var interpretation = QueryInterpreter.Interpret("havells koramangla 12", Vocabulary, new SearchQueryOptions());

        Assert.Equal(TestVocabulary.Koramangala, interpretation.LocationSuggestion?.LocalityId);
        Assert.Empty(interpretation.ModelKeys);
    }

    [Fact]
    public void A_brand_only_resembling_a_brand_names_none()
    {
        // SR-9: a similar match never names a brand, so there is no key.
        var interpretation = QueryInterpreter.Interpret("crumptan hs1200", Vocabulary, new SearchQueryOptions());

        Assert.Null(interpretation.Brand);
        Assert.Empty(interpretation.ModelKeys);
    }
}
