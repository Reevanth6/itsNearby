using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// Ranking (ST-032; 07 §4.5, 01 §3.3/§3.6, D002, D010): tiers first, then the weighted score, then a deterministic
/// tiebreak; potential sellers only where nothing better from the same branch is listed.
/// </summary>
public sealed class SearchRankingTests
{
    private readonly SearchRanker ranker = new(Options());

    [Fact]
    public void Exact_offers_come_before_providers_and_potential_sellers_whatever_their_scores()
    {
        // SRCH-01.1, D002: a weak exact offer still ranks above a strong potential seller.
        var weakOffer = Offer(distanceKm: 4.9, matchScore: 0.4);
        var strongProvider = Branch(distanceKm: 0.1, matchScore: 1, matchesTitle: true);
        var strongPotentialSeller = Branch(distanceKm: 0.1, matchScore: 1);

        var ranked = ranker.Rank([strongPotentialSeller, strongProvider, weakOffer], Context());

        Assert.Equal([ResultKind.ExactOffer, ResultKind.Provider, ResultKind.PotentialSeller],
            ranked.Select(result => result.Kind));
    }

    [Fact]
    public void A_branch_matching_only_by_category_is_a_potential_seller_for_a_product_and_a_provider_for_a_service()
    {
        // 01 §3.3: it "may sell" a product; for a service, the category is what it does.
        var branch = Branch();

        Assert.Equal(ResultKind.PotentialSeller, SearchRanker.KindOf(branch, isProductSearch: true));
        Assert.Equal(ResultKind.Provider, SearchRanker.KindOf(branch, isProductSearch: false));
        Assert.Equal(ResultKind.Provider, SearchRanker.KindOf(Branch(matchesTitle: true), isProductSearch: true));
        Assert.Equal(ResultKind.ExactOffer, SearchRanker.KindOf(Offer(), isProductSearch: false));
    }

    [Fact]
    public void A_branch_with_a_matching_offer_is_not_also_listed_as_a_potential_seller()
    {
        var branchId = Guid.CreateVersion7();

        var ranked = ranker.Rank([Branch(branchId), Offer(branchId)], Context());

        Assert.Equal(ResultKind.ExactOffer, Assert.Single(ranked).Kind);
    }

    [Fact]
    public void A_provider_is_listed_with_its_offers()
    {
        // Only "may sell" is redundant next to a confirmed offer; a branch whose name matched stays.
        var branchId = Guid.CreateVersion7();

        var ranked = ranker.Rank([Branch(branchId, matchesTitle: true), Offer(branchId)], Context());

        Assert.Equal(2, ranked.Count);
    }

    [Fact]
    public void Result_kinds_filter_the_list()
    {
        var ranked = ranker.Rank([Offer(), Branch(), Branch(matchesTitle: true)],
            Context(resultKinds: [ResultKind.PotentialSeller, ResultKind.Provider]));

        Assert.DoesNotContain(ranked, result => result.Kind == ResultKind.ExactOffer);
        Assert.Equal(2, ranked.Count);
    }

    [Fact]
    public void The_score_weighs_the_five_features_by_the_configured_weights()
    {
        // 07 §4.5: 0.40 match + 0.20 geo + 0.15 freshness + 0.15 trust + 0.10 quality.
        var features = new RankingFeatures(Match: 1, Geo: 0.5, Freshness: 0, Trust: 1, Quality: 0.5);

        Assert.Equal(0.40 + 0.10 + 0 + 0.15 + 0.05, features.ScoreWith(new SearchWeights()), 9);
        Assert.Equal(1, features.ScoreWith(new SearchWeights
        {
            Match = 1,
            Geo = 0,
            Freshness = 0,
            Trust = 0,
            Quality = 0
        }), 9);
    }

    [Fact]
    public void Geo_falls_with_distance_within_the_radius_used()
    {
        // 07 §4.5 f_geo = 1 − d/usedRadius, so the same shop scores more geo in a wider ring.
        var shop = Offer(distanceKm: 2.5);

        Assert.Equal(0.5, Single(shop, Context(radiusKm: 5)).Features.Geo, 9);
        Assert.Equal(0.75, Single(shop, Context(radiusKm: 10)).Features.Geo, 9);
        Assert.Equal(0, Single(Offer(distanceKm: 6), Context(radiusKm: 5)).Features.Geo, 9);
    }

    [Fact]
    public void A_service_area_covering_the_origin_scores_geo_by_its_coverage_size()
    {
        // 07 SQ-9: a local pro (30 km²) above a city-wide one (700 km²).
        var localPro = Branch(distanceKm: null) with { CoversOrigin = true, CoverageAreaKm2 = 30 };
        var cityWidePro = Branch(distanceKm: null) with { CoversOrigin = true, CoverageAreaKm2 = 700 };

        Assert.Equal(0.9, Single(localPro, Context()).Features.Geo, 9);
        Assert.Equal(0.8, Single(cityWidePro, Context()).Features.Geo, 9);
    }

    [Fact]
    public void A_hybrid_shop_serving_your_area_takes_the_better_of_its_distance_and_its_coverage()
    {
        // 07 §4.5 (architect review): 4.5 km into a 5 km radius is 0.1 as a storefront, but its area covers you.
        var edgeShop = Branch(distanceKm: 4.5) with { LocationType = "HYBRID", CoverageAreaKm2 = 30 };
        var nearShop = Branch(distanceKm: 0.25) with { LocationType = "HYBRID", CoverageAreaKm2 = 30 };
        var context = Context(radiusKm: 5);

        Assert.Equal(0.1, Single(edgeShop, context).Features.Geo, 9);
        Assert.Equal(0.9, Single(edgeShop with { CoversOrigin = true }, context).Features.Geo, 9);
        Assert.Equal(0.95, Single(nearShop with { CoversOrigin = true }, context).Features.Geo, 9);
    }

    [Fact]
    public void The_match_feature_is_kept_between_0_and_1()
    {
        Assert.Equal(1, Single(Offer(matchScore: 1.3), Context()).Features.Match);
        Assert.Equal(0, Single(Offer(matchScore: -0.1), Context()).Features.Match);
    }

    [Fact]
    public void Trust_is_highest_for_verified_providers_and_lowest_for_unmanaged_listings()
    {
        var verified = Offer() with { IsVerifiedProvider = true };
        var managed = Offer();
        var unmanaged = Offer() with { ManagementStatus = "UNMANAGED" };

        Assert.Equal([1.0, 0.5, 0.2], new[] { verified, managed, unmanaged }
            .Select(candidate => Single(candidate, Context()).Features.Trust));
    }

    [Fact]
    public void A_serious_report_on_a_shop_takes_it_and_its_items_from_verified_to_managed_and_no_further()
    {
        // DEC-104 item 2: a claim, not a fact, so nothing is hidden and nobody drops below an unverified shop.
        var shop = Branch(matchesTitle: true) with { IsVerifiedProvider = true };
        var item = Offer(shop.BranchId) with { IsVerifiedProvider = true };
        var managed = Offer();
        var unmanaged = Offer() with { ManagementStatus = "UNMANAGED" };
        var context = Context() with
        {
            SeriouslyReported = new HashSet<Guid> { shop.BranchId, managed.Id, unmanaged.Id }
        };

        Assert.Equal([0.5, 0.5, 0.5, 0.2], new[] { shop, item, managed, unmanaged }
            .Select(candidate => Single(candidate, context).Features.Trust));
    }

    [Fact]
    public void A_serious_report_on_an_item_leaves_its_shop_and_its_other_items_alone()
    {
        var shop = Branch(matchesTitle: true) with { IsVerifiedProvider = true };
        var reported = Offer(shop.BranchId) with { IsVerifiedProvider = true };
        var other = Offer(shop.BranchId) with { IsVerifiedProvider = true };
        var context = Context() with { SeriouslyReported = new HashSet<Guid> { reported.Id } };

        var ranked = ranker.Rank([shop, reported, other], context);

        Assert.Equal([other.Id, reported.Id, shop.Id], ranked.Select(result => result.Candidate.Id));
        Assert.Equal([1.0, 0.5, 1.0], ranked.Select(result => result.Features.Trust));
        // At the launch weights: 0.15 of the score is trust, and it loses half of it.
        Assert.Equal(0.075, ranked[0].Score - ranked[1].Score, 9);
    }

    [Fact]
    public void Freshness_averages_the_confirmed_facts_by_their_state()
    {
        // 01 §5.4: price confirmed 2 days ago (FRESH 1), stock 4 days ago (AGING, 72 h window: 0.5), service
        // details never (not a fact this offer has).
        var offer = Offer() with
        {
            PriceType = "FIXED",
            PriceAmount = 2400,
            PriceConfirmedAt = Now.AddDays(-2).UtcDateTime,
            StockStatus = "IN_STOCK",
            StockConfirmedAt = Now.AddDays(-4).UtcDateTime
        };

        Assert.Equal(0.75, Single(offer, Context()).Features.Freshness, 9);
    }

    [Fact]
    public void Freshness_counts_stale_facts_as_nothing_and_service_details_too()
    {
        var provider = Branch() with
        {
            ServiceConfirmedAt = Now.AddDays(-10).UtcDateTime,
            StockStatus = "IN_STOCK",
            StockConfirmedAt = Now.AddDays(-7).UtcDateTime
        };

        Assert.Equal(0.5, Single(provider, Context()).Features.Freshness, 9);
    }

    [Fact]
    public void A_document_with_nothing_to_confirm_scores_the_unconfirmed_freshness_and_unmanaged_none()
    {
        Assert.Equal(0.5, Single(Branch(), Context()).Features.Freshness, 9);
        Assert.Equal(0, Single(Branch() with { ManagementStatus = "UNMANAGED", ServiceConfirmedAt = Now.UtcDateTime },
            Context()).Features.Freshness, 9);
    }

    [Fact]
    public void Quality_blends_the_bayesian_rating_with_the_quality_score()
    {
        // 5 reviews of 4.5 with a prior of 5 reviews at 3.5: 4.0 stars, 0.8; quality score 0.6; half each.
        var rated = Offer() with { RatingAvg = 4.5m, ReviewCount = 5, QualityScore = 0.6 };

        Assert.Equal(0.7, Single(rated, Context()).Features.Quality, 9);
        Assert.Equal((0.5 * 0.7) + 0, Single(Offer(), Context()).Features.Quality, 9);
    }

    [Fact]
    public void A_complete_listing_comes_before_an_empty_equal_but_never_before_a_clearly_better_match()
    {
        // ST-119: at the launch weights completeness moves a listing by at most 0.05 of the score.
        var complete = Offer(Guid.CreateVersion7(), matchScore: 0.8) with { QualityScore = 1 };
        var empty = Offer(Guid.CreateVersion7(), matchScore: 0.8) with { QualityScore = 0 };
        var betterMatch = Offer(Guid.CreateVersion7(), matchScore: 1) with { QualityScore = 0 };

        var ranked = ranker.Rank([empty, complete, betterMatch], Context());

        Assert.Equal([betterMatch.Id, complete.Id, empty.Id], ranked.Select(result => result.Candidate.Id));
        Assert.Equal(0.05, ranked[1].Score - ranked[2].Score, 9);
    }

    [Fact]
    public void Without_a_prior_an_unrated_document_takes_the_prior_mean()
    {
        var noPrior = new SearchRanker(Options(change => change.Signals.RatingPriorCount = 0));

        var quality = noPrior.Rank([Offer()], Context()).Single().Features.Quality;

        Assert.Equal(0.5 * 0.7, quality, 9);
    }

    [Fact]
    public void Within_a_tier_a_higher_score_comes_first_and_a_tie_goes_to_the_lower_branch_id()
    {
        // 07 SR-5: the order is total, so a page boundary never falls between two equal results unpredictably.
        var best = Offer(distanceKm: 0.5, matchScore: 1);
        var higherBranch = Offer(Guid.Parse("00000000-0000-0000-0000-00000000000f"), distanceKm: 1, matchScore: 0.5);
        var lowerBranch = higherBranch with
        {
            Id = Guid.CreateVersion7(),
            BranchId = Guid.Parse("00000000-0000-0000-0000-000000000001")
        };

        var ranked = ranker.Rank([lowerBranch, higherBranch, best], Context());

        Assert.Equal([best.Id, lowerBranch.Id, higherBranch.Id], ranked.Select(result => result.Candidate.Id));
    }

    [Fact]
    public void Sorting_by_distance_puts_the_nearest_first_within_a_tier_and_a_covering_area_at_0_km()
    {
        var far = Offer(distanceKm: 4, matchScore: 1);
        var near = Offer(distanceKm: 1, matchScore: 0.2);
        var covering = Branch(distanceKm: null, matchesTitle: true) with { CoversOrigin = true };

        var ranked = ranker.Rank([far, near, covering], Context(sort: SearchSort.Distance));

        Assert.Equal([near.Id, far.Id, covering.Id], ranked.Select(result => result.Candidate.Id));
        Assert.Equal(0, ranked[2].Position.SortValue);
    }

    [Fact]
    public void Sorting_by_price_puts_comparable_prices_cheapest_first_and_the_rest_after()
    {
        // 01 §3.5: only FIXED and STARTING_AT compare; HOURLY, QUOTE and no price go last.
        var cheap = Offer() with { PriceType = "STARTING_AT", PriceAmount = 300 };
        var dear = Offer() with { PriceType = "FIXED", PriceAmount = 900 };
        var quote = Offer() with { PriceType = "QUOTE" };
        var hourly = Offer() with { PriceType = "HOURLY", PriceAmount = 100 };
        var fixedWithoutAmount = Offer() with { PriceType = "FIXED" };

        var ranked = ranker.Rank([quote, dear, hourly, cheap, fixedWithoutAmount], Context(sort: SearchSort.PriceLow));

        Assert.Equal([cheap.Id, dear.Id], ranked.Take(2).Select(result => result.Candidate.Id));
        Assert.All(ranked.Skip(2), result => Assert.Equal(double.MaxValue, result.Position.SortValue));
    }

    [Fact]
    public void A_document_takes_the_strictest_window_of_its_categories_and_the_default_for_unknown_ones()
    {
        // 01 §5.4: medicines' 24 h stock window wins over the default 72 h when a document is filed under both.
        var strict = new CategoryFreshness(TimeSpan.FromDays(7), TimeSpan.FromHours(24), TimeSpan.FromDays(30));
        var pharmacy = Guid.CreateVersion7();
        var vocabulary = new QueryVocabulary(TestVocabulary.Source with
        {
            Categories = [.. TestVocabulary.Source.Categories,
                new VocabularyCategory(pharmacy, CategoryKinds.Product, "Medicines", null, [], null, strict)]
        });
        var offer = Offer() with { CategoryIds = [TestVocabulary.Fans, pharmacy] };

        var windows = SearchRanker.FreshnessWindowsOf(offer, vocabulary);

        Assert.Equal(new CategoryFreshness(TimeSpan.FromDays(7), TimeSpan.FromHours(24), TimeSpan.FromDays(30)),
            windows);
        Assert.Equal(TestVocabulary.DefaultFreshness,
            SearchRanker.FreshnessWindowsOf(Offer() with { CategoryIds = [Guid.CreateVersion7()] }, vocabulary));
        Assert.Equal(TestVocabulary.DefaultFreshness, SearchRanker.FreshnessWindowsOf(Offer(), vocabulary));
    }

    [Theory]
    [InlineData("IN_STOCK", OfferFreshnessState.Fresh, true)]
    [InlineData("LOW_STOCK", OfferFreshnessState.Fresh, true)]
    [InlineData("OUT_OF_STOCK", OfferFreshnessState.Fresh, false)]
    [InlineData("IN_STOCK", OfferFreshnessState.Aging, false)]
    [InlineData(null, OfferFreshnessState.Fresh, false)]
    public void Availability_is_confirmed_only_by_fresh_stock_that_is_in(string? stockStatus, OfferFreshnessState state,
        bool isConfirmed)
    {
        // 03 §4.7 availabilityConfirmed.
        Assert.Equal(isConfirmed,
            SearchRanker.IsAvailabilityConfirmed(Offer() with { StockStatus = stockStatus }, state));
    }

    [Theory]
    [InlineData(1, true, OfferFreshnessState.Fresh)]     // a day old, 3-day window
    [InlineData(72, true, OfferFreshnessState.Fresh)]    // exactly the window
    [InlineData(100, true, OfferFreshnessState.Aging)]   // up to twice the window
    [InlineData(144, true, OfferFreshnessState.Aging)]
    [InlineData(145, true, OfferFreshnessState.Stale)]
    [InlineData(1, false, OfferFreshnessState.Stale)]    // an unmanaged listing is never current
    public void A_fact_is_fresh_within_its_window_aging_up_to_twice_it_then_stale(int ageHours, bool isManaged,
        OfferFreshnessState expected)
    {
        // 01 §5.4.
        var state = FreshnessLabels.StateOf(Now.AddHours(-ageHours).UtcDateTime, TimeSpan.FromHours(72), Now,
            isManaged);

        Assert.Equal(expected, state);
    }

    [Fact]
    public void A_fact_never_confirmed_is_stale_and_each_state_has_its_label()
    {
        Assert.Equal(OfferFreshnessState.Stale, FreshnessLabels.StateOf(null, TimeSpan.FromHours(72), Now, true));
        Assert.Equal(["FRESH", "AGING", "STALE"],
            new[] { OfferFreshnessState.Fresh, OfferFreshnessState.Aging, OfferFreshnessState.Stale }
                .Select(FreshnessLabels.Of));
    }

    private RankedResult Single(SearchCandidate candidate, RankingContext context) =>
        ranker.Rank([candidate], context).Single();
}
