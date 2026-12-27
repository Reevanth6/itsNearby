using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>Query understanding settings (ST-031, A-09): provisional, in config, checked when the API starts.</summary>
public sealed class SearchQueryOptionsTests
{
    [Fact]
    public void The_build_defaults_follow_srch_03_and_are_valid()
    {
        var options = new SearchQueryOptions();

        options.EnsureValid();

        Assert.Equal((0.7, 0.4, 0.5), (options.MinConfidence, options.MinSuggestionConfidence, options.MinSimilarity));
    }

    [Theory]
    [InlineData(nameof(SearchQueryOptions.MinConfidence), 0.0)]
    [InlineData(nameof(SearchQueryOptions.MinConfidence), 1.5)]
    [InlineData(nameof(SearchQueryOptions.MinSuggestionConfidence), -0.1)]
    [InlineData(nameof(SearchQueryOptions.MinSimilarity), 0.0)]
    [InlineData(nameof(SearchQueryOptions.SoundMatchScore), 2.0)]
    [InlineData(nameof(SearchQueryOptions.SimilarMatchScale), 0.0)]
    [InlineData(nameof(SearchQueryOptions.UnmarkedPlaceFactor), 0.0)]
    [InlineData(nameof(SearchQueryOptions.PlaceAlsoCategoryFactor), 1.01)]
    [InlineData(nameof(SearchQueryOptions.AmbiguousPlaceFactor), 0.0)]
    public void A_setting_outside_zero_to_one_stops_startup(string setting, double value)
    {
        var options = new SearchQueryOptions();
        typeof(SearchQueryOptions).GetProperty(setting)!.SetValue(options, value);

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Equal($"Search:Query:{setting} must be above 0 and at most 1.", error.Message);
    }

    [Fact]
    public void One_is_allowed()
    {
        new SearchQueryOptions { MinConfidence = 1, MinSuggestionConfidence = 1, SoundMatchScore = 1 }.EnsureValid();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(SearchQueryOptions.ModelKeysCeiling + 1)]
    public void Too_few_or_too_many_model_keys_stop_startup(int maxModelKeys)
    {
        // ST-060 design §23.14 item 4.
        var options = new SearchQueryOptions { MaxModelKeys = maxModelKeys };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Equal("Search:Query:MaxModelKeys must be from 1 to 10.", error.Message);
        new SearchQueryOptions { MaxModelKeys = 1 }.EnsureValid();
        new SearchQueryOptions { MaxModelKeys = SearchQueryOptions.ModelKeysCeiling }.EnsureValid();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(SearchQueryOptions.WordsCeiling + 1)]
    public void Too_few_or_too_many_words_stop_startup(int maxWords)
    {
        // DEC-097: without a limit, one search could hold a hundred words.
        var options = new SearchQueryOptions { MaxWords = maxWords };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Equal("Search:Query:MaxWords must be from 1 to 50.", error.Message);
        new SearchQueryOptions { MaxWords = 1 }.EnsureValid();
        new SearchQueryOptions { MaxWords = SearchQueryOptions.WordsCeiling }.EnsureValid();
    }

    [Fact]
    public void A_suggestion_threshold_above_the_apply_threshold_stops_startup()
    {
        var options = new SearchQueryOptions { MinConfidence = 0.6, MinSuggestionConfidence = 0.65 };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Equal("Search:Query:MinSuggestionConfidence must be at most MinConfidence.", error.Message);
    }

    [Theory]
    [InlineData(TermMatchStrength.Exact, 1.0, 1.0)]
    [InlineData(TermMatchStrength.Sound, 1.0, 0.9)]
    [InlineData(TermMatchStrength.Similar, 0.8, 0.68)]
    public void A_match_scores_by_how_it_matched(TermMatchStrength strength, double similarity, double score)
    {
        Assert.Equal(score, new SearchQueryOptions().MatchScore(strength, similarity), 10);
    }

    [Fact]
    public void The_api_binds_the_settings_and_serves_one_interpreter()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Search:Query:MinConfidence"] = "0.8",
                ["Search:StateSigningKey"] = SearchTestKit.TestStateKey
            })
            .Build();
        var services = new ServiceCollection().AddLogging()
            .AddSingleton<ISearchVocabularySource, EmptyVocabularySource>();

        new SearchModule().RegisterServices(services, configuration);
        using var provider = services.BuildServiceProvider();

        Assert.Equal(0.8, provider.GetRequiredService<SearchQueryOptions>().MinConfidence);
        Assert.Same(provider.GetRequiredService<QueryInterpreter>(), provider.GetRequiredService<QueryInterpreter>());
    }

    [Fact]
    public void The_api_refuses_unusable_settings_at_startup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Search:Query:MinSimilarity"] = "0" })
            .Build();

        Assert.Throws<InvalidOperationException>(
            () => new SearchModule().RegisterServices(new ServiceCollection(), configuration));
    }

    private sealed class EmptyVocabularySource : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) =>
            Task.FromResult(new SearchVocabulary([], [], [], TestVocabulary.DefaultFreshness));
    }
}
