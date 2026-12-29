using ItsNearby.Modules.Search;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// The search's settings (ST-032; "Search" in appsettings): provisional build defaults (07 §4, 01 §3.4–§3.7) that
/// stop the API at startup when they are unusable.
/// </summary>
public sealed class SearchOptionsTests
{
    private const string TierRule =
        "Search:CoverageSpecificity:Tiers must have positive areas and bonuses from 0 to 1 minus BaseServiceAreaGeo.";

    [Fact]
    public void The_build_defaults_follow_07_and_are_valid()
    {
        var options = Options();

        options.EnsureValid();

        Assert.Equal([5, 10, 20, 50], options.Expansion.Ladder);
        Assert.Equal([1, 2, 5, 10, 20, 50], options.Expansion.ManualRadii);
        Assert.Equal((10, 3, 0.5, 10), (options.Expansion.MinCount, options.Expansion.MinExact,
            options.Expansion.MinRelevance, options.Expansion.ProbeFallbackKm));
        Assert.Equal((10, 2000), (options.Expansion.CellBoundMaxKm, options.Expansion.NearestLookLimit)); // DEC-024
        Assert.Equal((20, 50, 200, 1000), (options.Paging.DefaultLimit, options.Paging.MaxLimit,
            options.Paging.GuestMaxResults, options.Paging.SignedInMaxResults));
        Assert.Equal((1000, 200, 0.05, 100), (options.RankCandidateLimit, options.ProbeTimeoutMs,
            options.InterpretationSampleRate, options.RecordTimeoutMs));
        // DEC-025 item 2: a search waits up to 1 s for a connection, then reads for up to 2 s, or is refused.
        Assert.Equal((1000, 2000, 5), (options.ConnectionWaitMs, options.ReadTimeoutMs,
            options.BusyRetryAfterSeconds));
        // SRCH-01.2, 07 §6, DEC-020: 8 suggestions, 3 of them recent searches, from 2 characters or 1 Kannada
        // grapheme cluster, guest answers cached 5 minutes; recents wait at most 50 ms (NFR-13).
        Assert.Equal((8, 3, 2, 1, 300, 50), (options.Suggestions.MaxItems, options.Suggestions.MaxRecent,
            options.Suggestions.MinCharacters, options.Suggestions.MinKannadaGraphemes,
            options.Suggestions.CacheSeconds, options.Suggestions.RecentsTimeoutMs));
        // DEC-104 item 4: the home shows at most 10 verified businesses, within 10 km.
        Assert.Equal((10, 10), (options.Nearby.MaxItems, options.Nearby.RadiusKm));
        // DEC-020 part 4: a device origin counts in a locality within 5 km; the report shows 7 days and 50 queries
        // unless asked, at most 90 days (the log's retention) and 200 queries.
        Assert.Equal((5.0, 7, 90, 50, 200), (options.ZeroResults.MaxLocalityDistanceKm,
            options.ZeroResults.ReportDefaultDays, options.ZeroResults.ReportMaxDays,
            options.ZeroResults.ReportDefaultLimit, options.ZeroResults.ReportMaxLimit));
    }

    [Fact]
    public void Configured_ladders_replace_the_defaults()
    {
        var options = Options(change => change.Expansion = new SearchExpansion
        {
            RadiiKm = [3, 8],
            ManualRadiiKm = [8]
        });

        options.EnsureValid();

        Assert.Equal([3, 8], options.Expansion.Ladder);
        Assert.Equal([8], options.Expansion.ManualRadii);
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short")]
    [InlineData("change-me-to-at-least-32-random-bytes")]
    public void A_weak_state_signing_key_stops_startup(string key)
    {
        // ARC-08.2: cursors and search states are signed (07 SR-5); a guessable key would let clients forge them.
        var options = Options(change => change.StateSigningKey = key);

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.StartsWith("Search:StateSigningKey", error.Message);
    }

    public static TheoryData<Action<SearchOptions>, string> UnusableSettings => new()
    {
        { options => options.RankCandidateLimit = 0, "Search:RankCandidateLimit must be greater than 0." },
        { options => options.ConnectionWaitMs = 0, "Search:ConnectionWaitMs must be greater than 0." },
        { options => options.ProbeTimeoutMs = 0, "Search:ProbeTimeoutMs must be greater than 0." },
        { options => options.ReadTimeoutMs = 200, "Search:ReadTimeoutMs must be greater than ProbeTimeoutMs." },
        { options => options.BusyRetryAfterSeconds = 0, "Search:BusyRetryAfterSeconds must be greater than 0." },
        { options => options.MaxQueryLength = 0, "Search:MaxQueryLength must be greater than 0." },
        { options => options.WarmupRetrySeconds = 0, "Search:WarmupRetrySeconds must be greater than 0." },
        { options => options.RecordTimeoutMs = 0, "Search:RecordTimeoutMs must be greater than 0." },
        { options => options.InterpretationSampleRate = 1.1, "Search:InterpretationSampleRate must be from 0 to 1." },
        { options => options.InterpretationSampleRate = -0.1, "Search:InterpretationSampleRate must be from 0 to 1." },
        { options => options.Weights.Match = 1.2, "Search:Weights:Match must be from 0 to 1." },
        { options => options.Weights.Quality = -0.1, "Search:Weights:Quality must be from 0 to 1." },
        { options => options.Weights.Geo = 0.3, "Search:Weights must add up to 1." },
        {
            options => options.Expansion.RadiiKm = [10, 5],
            "Search:Expansion:RadiiKm must be positive and in ascending order."
        },
        {
            options => options.Expansion.RadiiKm = [0, 5],
            "Search:Expansion:RadiiKm must be positive and in ascending order."
        },
        {
            options => options.Expansion.ManualRadiiKm = [5, 5],
            "Search:Expansion:ManualRadiiKm must be positive and in ascending order."
        },
        {
            options => options.Expansion.MinCount = 0,
            "Search:Expansion MinCount and MinExact must be greater than 0."
        },
        {
            options => options.Expansion.MinExact = 0,
            "Search:Expansion MinCount and MinExact must be greater than 0."
        },
        { options => options.Expansion.MinRelevance = 2, "Search:Expansion:MinRelevance must be from 0 to 1." },
        {
            options => options.Expansion.ProbeFallbackKm = 0,
            "Search:Expansion:ProbeFallbackKm must be greater than 0."
        },
        {
            options => options.Expansion.CellBoundMaxKm = 0,
            "Search:Expansion:CellBoundMaxKm must be greater than 0."
        },
        {
            options => options.Expansion.NearestLookLimit = options.Expansion.MinCount - 1,
            "Search:Expansion:NearestLookLimit must be at least MinCount."
        },
        {
            options => options.CoverageSpecificity.BaseServiceAreaGeo = 1.5,
            "Search:CoverageSpecificity:BaseServiceAreaGeo must be from 0 to 1."
        },
        {
            options => options.CoverageSpecificity.Tiers = [new CoverageTier { MaxAreaKm2 = 0, Bonus = 0.1 }],
            TierRule
        },
        {
            options => options.CoverageSpecificity.Tiers = [new CoverageTier { MaxAreaKm2 = 10, Bonus = 0.3 }],
            TierRule
        },
        {
            options => options.CoverageSpecificity.Tiers = [new CoverageTier { MaxAreaKm2 = 10, Bonus = -0.1 }],
            TierRule
        },
        {
            options => options.CoverageSpecificity.Tiers =
            [
                new CoverageTier { MaxAreaKm2 = 200, Bonus = 0.05 }, new CoverageTier { MaxAreaKm2 = 50, Bonus = 0.1 }
            ],
            "Search:CoverageSpecificity:Tiers must be in ascending order of MaxAreaKm2."
        },
        { options => options.Match.Title = 1.1, "Search:Match:Title must be from 0 to 1." },
        { options => options.Match.Identity = 1.1, "Search:Match:Identity must be from 0 to 1." },
        { options => options.Match.Identity = 0.95, "Search:Match:Identity must be greater than Title." },
        {
            options => options.MaxModelCandidates = 0, "Search:MaxModelCandidates must be from 1 to RankCandidateLimit."
        },
        {
            options => options.MaxModelCandidates = options.RankCandidateLimit + 1,
            "Search:MaxModelCandidates must be from 1 to RankCandidateLimit."
        },
        { options => options.Match.Browse = -1, "Search:Match:Browse must be from 0 to 1." },
        { options => options.Signals.VerifiedTrust = 2, "Search:Signals:VerifiedTrust must be from 0 to 1." },
        { options => options.Signals.RatingShare = -0.5, "Search:Signals:RatingShare must be from 0 to 1." },
        { options => options.Signals.RatingPriorMean = 6, "Search:Signals:RatingPriorMean must be from 0 to 5." },
        { options => options.Signals.RatingPriorMean = -1, "Search:Signals:RatingPriorMean must be from 0 to 5." },
        { options => options.Signals.RatingPriorCount = -1, "Search:Signals:RatingPriorCount must not be negative." },
        { options => options.Paging.DefaultLimit = 0, "Search:Paging DefaultLimit must be from 1 to MaxLimit." },
        { options => options.Paging.DefaultLimit = 60, "Search:Paging DefaultLimit must be from 1 to MaxLimit." },
        {
            options => options.Paging.GuestMaxResults = 0,
            "Search:Paging GuestMaxResults must be from 1 to SignedInMaxResults."
        },
        {
            options => options.Paging.GuestMaxResults = 1001,
            "Search:Paging GuestMaxResults must be from 1 to SignedInMaxResults."
        },
        {
            options => options.RankCandidateLimit = 500,
            "Search:Paging SignedInMaxResults must be at most RankCandidateLimit (07 §4.2)."
        },
        {
            options => options.Paging.StateLifetimeMinutes = 0,
            "Search:Paging:StateLifetimeMinutes must be greater than 0."
        },
        { options => options.Suggestions.MaxItems = 0, "Search:Suggestions:MaxItems must be from 1 to 10 (API-20.2)." },
        {
            options => options.Suggestions.MaxItems = 11, "Search:Suggestions:MaxItems must be from 1 to 10 (API-20.2)."
        },
        { options => options.Suggestions.MaxRecent = -1, "Search:Suggestions:MaxRecent must be from 0 to MaxItems." },
        { options => options.Suggestions.MaxRecent = 9, "Search:Suggestions:MaxRecent must be from 0 to MaxItems." },
        {
            options => options.Suggestions.MinCharacters = 0,
            "Search:Suggestions MinCharacters and MinKannadaGraphemes must be greater than 0."
        },
        {
            options => options.Suggestions.MinKannadaGraphemes = 0,
            "Search:Suggestions MinCharacters and MinKannadaGraphemes must be greater than 0."
        },
        { options => options.Suggestions.CacheSeconds = -1, "Search:Suggestions:CacheSeconds must not be negative." },
        {
            options => options.Suggestions.RecentsTimeoutMs = 0,
            "Search:Suggestions:RecentsTimeoutMs must be greater than 0."
        },
        { options => options.Nearby.MaxItems = 0, "Search:Nearby:MaxItems must be from 1 to 20." },
        { options => options.Nearby.MaxItems = 21, "Search:Nearby:MaxItems must be from 1 to 20." },
        { options => options.Nearby.RadiusKm = 0, "Search:Nearby:RadiusKm must be greater than 0." },
        {
            options => options.ZeroResults.MaxLocalityDistanceKm = 0,
            "Search:ZeroResults:MaxLocalityDistanceKm must be greater than 0."
        },
        {
            options => options.ZeroResults.ReportDefaultDays = 0,
            "Search:ZeroResults:ReportDefaultDays must be from 1 to ReportMaxDays."
        },
        {
            options => options.ZeroResults.ReportMaxDays = 6,
            "Search:ZeroResults:ReportDefaultDays must be from 1 to ReportMaxDays."
        },
        {
            options => options.ZeroResults.ReportDefaultLimit = 0,
            "Search:ZeroResults:ReportDefaultLimit must be from 1 to ReportMaxLimit."
        },
        {
            options => options.ZeroResults.ReportMaxLimit = 49,
            "Search:ZeroResults:ReportDefaultLimit must be from 1 to ReportMaxLimit."
        },
        {
            options => options.ZeroResults.ReportMinimumCount = 0,
            "Search:ZeroResults:ReportMinimumCount must be greater than 0."
        },
        {
            options => options.ZeroResults.ReportMinimumDaysForLocalities = 0,
            "Search:ZeroResults:ReportMinimumDaysForLocalities must be from 1 to ReportMaxDays."
        },
        {
            options => options.ZeroResults.ReportMinimumDaysForLocalities = 91,
            "Search:ZeroResults:ReportMinimumDaysForLocalities must be from 1 to ReportMaxDays."
        },
        {
            options => options.SearchedNames.MaxAddressesPerDay = 0,
            "Search:SearchedNames:MaxAddressesPerDay must be greater than 0."
        }
    };

    [Theory]
    [MemberData(nameof(UnusableSettings))]
    public void An_unusable_setting_stops_startup_naming_it(Action<SearchOptions> change, string expectedMessage)
    {
        var options = Options(change);

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Equal(expectedMessage, error.Message);
    }

    [Theory]
    [InlineData(30.0, 0.9)]   // ≤ 50 km²: +0.10
    [InlineData(50.0, 0.9)]
    [InlineData(120.0, 0.85)] // ≤ 200 km²: +0.05
    [InlineData(800.0, 0.8)]  // city-wide: no bonus
    [InlineData(null, 0.8)]   // area unknown: no bonus
    public void A_covering_service_area_scores_more_geo_the_smaller_its_coverage(double? areaKm2, double expectedGeo)
    {
        // 07 SQ-9: a local pro covering the origin ranks above a city-wide one, on coverage size alone (D010).
        var coverage = new CoverageSpecificity();

        Assert.Equal(expectedGeo, coverage.GeoOf(areaKm2), 6);
    }

    [Fact]
    public void Configured_coverage_tiers_replace_the_defaults()
    {
        var coverage = new CoverageSpecificity
        {
            BaseServiceAreaGeo = 0.7,
            Tiers = [new CoverageTier { MaxAreaKm2 = 20, Bonus = 0.2 }]
        };

        Assert.Equal(0.9, coverage.GeoOf(20), 6);
        Assert.Equal(0.7, coverage.GeoOf(30), 6);
    }

    [Theory]
    [InlineData(200, null, 50)]
    [InlineData(20, null, 20)]
    [InlineData(20, 5, 5)]
    public void The_exact_model_limit_unset_follows_the_rank_limit(int rankLimit, int? configured, int expected)
    {
        // ST-060 design §23.14 item 5: a lower RankCandidateLimit must not leave an unset model limit above it.
        var options = Options(change =>
        {
            (change.RankCandidateLimit, change.MaxModelCandidates) = (rankLimit, configured);
            (change.Paging.SignedInMaxResults, change.Paging.GuestMaxResults) = (rankLimit, rankLimit);
        });

        options.EnsureValid();
        Assert.Equal(expected, options.ModelCandidateLimit);
    }

    [Fact]
    public void Search_retention_defaults_to_30_and_90_days_and_must_be_positive()
    {
        // 03 §3.13: query interpretation samples are kept 30 days; DEC-020 part 4: zero-result counts 90; ST-037:
        // searched-name counts 90.
        new SearchRetentionOptions().EnsureValid();
        Assert.Equal((30, 90, 90), (new SearchRetentionOptions().QueryInterpretationDays,
            new SearchRetentionOptions().ZeroResultDays, new SearchRetentionOptions().SearchedNameDays));

        var interpretations = Assert.Throws<InvalidOperationException>(
            new SearchRetentionOptions { QueryInterpretationDays = 0 }.EnsureValid);
        var zeroResults = Assert.Throws<InvalidOperationException>(
            new SearchRetentionOptions { ZeroResultDays = 0 }.EnsureValid);
        var searchedNames = Assert.Throws<InvalidOperationException>(
            new SearchRetentionOptions { SearchedNameDays = 0 }.EnsureValid);

        Assert.Equal("Search:Retention:QueryInterpretationDays must be greater than 0.", interpretations.Message);
        Assert.Equal("Search:Retention:ZeroResultDays must be greater than 0.", zeroResults.Message);
        Assert.Equal("Search:Retention:SearchedNameDays must be greater than 0.", searchedNames.Message);
    }
}
