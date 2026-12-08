using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// SRCH-01.2, SRCH-02.1 (ST-033): what typed text completes to in the vocabulary, and in which order: by how it
/// matched (text before sound, a name's start before a later word), a name before an alias, the shorter name,
/// categories before brands before localities, prominence, then the English name and id.
/// </summary>
public sealed class SuggestionIndexTests
{
    private static readonly SuggestionIndex Index = Prepared.Suggestions;

    [Fact]
    public void A_name_starting_with_the_text_completes_it()
    {
        var candidate = Assert.Single(Index.Find("plum"));

        Assert.Equal((Plumbing, SuggestionMatch.TextStart, true), (candidate.Target.Id, candidate.Match,
            candidate.IsName));
    }

    [Fact]
    public void A_later_word_matches_after_a_start_and_a_name_before_an_alias()
    {
        // "AC repair" by its name's second word; Plumbing by its aliases "tap repair" and "nalli repair".
        var candidates = Index.Find("rep");

        Assert.Equal([AcRepair, Plumbing], candidates.Select(candidate => candidate.Target.Id));
        Assert.All(candidates, candidate => Assert.Equal(SuggestionMatch.TextWord, candidate.Match));
        Assert.Equal([true, false], candidates.Select(candidate => candidate.IsName));
    }

    [Fact]
    public void Sound_keys_complete_other_spellings_and_each_target_appears_once_with_its_best_match()
    {
        // SRCH-02.1: "chikpe" isn't how Chickpet is written, but it sounds the same; the Sarees alias "chickpet"
        // matches the same way, and a name comes before an alias.
        var candidates = Index.Find("chikpe");

        Assert.Equal([Chickpet, Sarees], candidates.Select(candidate => candidate.Target.Id));
        Assert.All(candidates, candidate => Assert.Equal(SuggestionMatch.SoundStart, candidate.Match));
        Assert.Equal(SuggestionMatch.SoundWord, Assert.Single(Index.Find("purram"),
            candidate => candidate.Target.Id == Krishnarajapuram).Match);
    }

    [Fact]
    public void Kannada_script_completes_a_Kannada_name()
    {
        // SRCH-02.1: the zero-width non-joiner in the seeded name is not needed.
        Assert.Equal(Plumbing, Assert.Single(Index.Find("ಕೊಳಾ")).Target.Id);
        Assert.Equal(Whitefield, Assert.Single(Index.Find("ವೈಟ್ಫೀ")).Target.Id);
    }

    [Fact]
    public void A_name_beats_an_alias_of_the_same_target_whichever_is_found_first()
    {
        // The alias "hsr" sorts before the name "hsr layout", so the name replaces it.
        var candidate = Assert.Single(Index.Find("hsr"));

        Assert.Equal((HsrLayout, true, "hsr layout".Length), (candidate.Target.Id, candidate.IsName,
            candidate.TermLength));
    }

    [Fact]
    public void Brands_are_named_by_the_form_their_synonym_expands_to()
    {
        var havells = Assert.Single(Index.Find("havel"));
        var crompton = Assert.Single(Index.Find("cromp"));

        Assert.Equal((SuggestionKinds.Brand, "Havells", true), (havells.Target.Kind, havells.Target.NameEn,
            havells.IsName));
        Assert.Equal((SuggestionKinds.Brand, "crompton", (Guid?)null), (crompton.Target.Kind, crompton.Target.NameEn,
            crompton.Target.Id));
    }

    [Fact]
    public void A_priority_neighbourhood_and_then_the_broader_place_come_first()
    {
        Assert.Equal([Indiranagar, IndiranagarVillage], Index.Find("indira").Select(candidate => candidate.Target.Id));
        Assert.Equal([Hebbal, HebbalKempapura], Index.Find("hebbal").Select(candidate => candidate.Target.Id));
        // Equal in everything else, the id keeps the order stable.
        Assert.Equal([KannalliNorth, KannalliSouth], Index.Find("kannalli").Select(candidate => candidate.Target.Id));
    }

    [Fact]
    public void Text_that_completes_nothing_finds_nothing()
    {
        Assert.Empty(Index.Find("xqzv"));
        // Devanagari has no sound key here, so only its text is looked up.
        Assert.Empty(Index.Find("हिंदी"));
    }

    [Fact]
    public void Equal_matches_order_by_length_then_kind_then_prominence_then_English_name_then_id()
    {
        var shortName = Target(SuggestionKinds.Locality, "Ab", 9, 9);
        var category = Target(SuggestionKinds.Category, "Abcd", 9, 9);
        var brand = Target(SuggestionKinds.Brand, "Abcd", 0, 9);
        var prominent = Target(SuggestionKinds.Locality, "Abcd", 0, 9);
        var laterName = Target(SuggestionKinds.Locality, "Abce", 1, 2);
        var lowerId = Target(SuggestionKinds.Locality, "Abcd", 1, 1);
        var higherId = Target(SuggestionKinds.Locality, "Abcd", 1, 2);
        var index = new SuggestionIndex(new[] { higherId, laterName, lowerId, prominent, brand, category, shortName }
            .Select(target => (target, target.NameEn, true)));

        Assert.Equal([shortName, category, brand, prominent, lowerId, higherId, laterName],
            index.Find("ab").Select(candidate => candidate.Target));
    }

    [Fact]
    public void Names_without_text_or_sound_are_left_out_and_unnamed_brands_keep_their_term()
    {
        var parent = Guid.Parse("00000000-0000-0000-0000-000000000901");
        var child = Guid.Parse("00000000-0000-0000-0000-000000000902");
        var freshness = DefaultFreshness;
        var source = new SearchVocabulary(
            [
                new VocabularyCategory(child, CategoryKinds.Service, "Tap fixing", null, [new("en", "!!")], parent,
                    freshness),
                new VocabularyCategory(parent, CategoryKinds.Service, "Tap repair", null, [new("hi", "नल")], null,
                    freshness)
            ],
            [],
            [
                new VocabularySynonym("en", "tapco", ["!!"], SynonymKinds.Brand),
                new VocabularySynonym("en", "tapko", ["tapco"], SynonymKinds.Brand),
                new VocabularySynonym("en", "tap", ["faucet"], SynonymKinds.Synonym)
            ],
            freshness);

        var candidates = SuggestionIndex.Of(source).Find("tap");

        // One brand for both rows, named by its shorter name; then the top-level category before its sub-category,
        // their names as long; no synonym that isn't a brand.
        Assert.Equal([(SuggestionKinds.Brand, "tapco", 0), (SuggestionKinds.Category, "Tap repair", 0),
                (SuggestionKinds.Category, "Tap fixing", 1)],
            candidates.Select(candidate => (candidate.Target.Kind, candidate.Target.NameEn,
                candidate.Target.Prominence)));
        Assert.Equal("Tap repair", Assert.Single(SuggestionIndex.Of(source).Find("नल")).Target.NameEn);
    }

    private static SuggestionTarget Target(string kind, string name, int prominence, int id) =>
        new(kind, Guid.Parse($"00000000-0000-0000-0000-{id:D12}"), name, null, prominence);
}
