using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>ST-114 (DEC-091): how a place to stay is known, and what its public profile says of where it is.</summary>
public sealed class StayPlacesTests
{
    private static readonly VocabularyCategory Stay = TestVocabulary.Source.Categories[0] with
    {
        Id = Guid.CreateVersion7(),
        IsStay = true
    };

    private static readonly SearchVocabulary Vocabulary = TestVocabulary.Source with
    {
        Categories = [.. TestVocabulary.Source.Categories, Stay]
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stay_that_shows_only_its_area_names_its_own_locality_and_nothing_it_is_found_in(bool isStayFirst)
    {
        // People live there; the areas it chose, and the radius around it, are only where a search finds it.
        var branch = ProfileBuilderTests.Branch("SERVICE_AREA_ONLY") with
        {
            LocalityId = TestVocabulary.Koramangala,
            Lat = 12.97,
            Lon = 77.64,
            PublicAddressText = "4, 2nd Cross"
        };
        var rows = ProfileBuilderTests.Rows(branch) with
        {
            ServiceAreas = [new() { Kind = "RADIUS", RadiusM = 8000, LocalityIds = [TestVocabulary.HsrLayout] }],
            Categories =
            [
                new() { CategoryId = Stay.Id, IsPrimary = isStayFirst },
                new() { CategoryId = TestVocabulary.Fans, IsPrimary = !isStayFirst }
            ]
        };

        var profile = ProfileBuilder.Branch(rows, Vocabulary, "en", Now, []);

        Assert.Equal(isStayFirst, profile.IsStay);
        Assert.Null(profile.PublicLocation);
        Assert.False(profile.DirectionsAvailable);
        Assert.Equal([isStayFirst ? "Koramangala" : "HSR Layout"], profile.ServiceArea!.LocalityNames);
        Assert.Equal(isStayFirst, profile.ServiceArea.ApproxRadiusKm is null);
    }

    [Fact]
    public void A_card_says_it_is_a_stay_by_its_first_category_only()
    {
        // A PG that also cooks is a stay; a caterer that also lets rooms isn't.
        var context = new CardContext("en", new QueryVocabulary(Vocabulary), Now);
        bool? IsStay(params Guid[] categories)
        {
            var ranked = new SearchRanker(Options()).Rank([Offer() with { CategoryIds = categories }], Context());
            return SearchCards.CardOf(ranked.Single(), context).IsStay;
        }

        Assert.True(IsStay(Stay.Id, TestVocabulary.Fans));
        Assert.Null(IsStay(TestVocabulary.Fans, Stay.Id));
        Assert.Null(IsStay(Guid.CreateVersion7()));
        Assert.Null(IsStay());
    }
}
