using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>What the ST-032 search unit tests share: options, a settable clock, candidates and pages of them.</summary>
internal static class SearchTestKit
{
    public const string TestStateKey = "unit-test-search-state-key-not-a-secret-0123456789";

    /// <summary>Koramangala, inside the Bengaluru box.</summary>
    public static readonly SearchPoint Origin = new(12.93521, 77.62448);

    public static readonly DateTimeOffset Now = new(2026, 12, 8, 6, 0, 0, TimeSpan.Zero);

    public static SearchOptions Options(Action<SearchOptions>? change = null)
    {
        var options = new SearchOptions { StateSigningKey = TestStateKey };
        change?.Invoke(options);
        return options;
    }

    public static SearchCandidate Offer(Guid? branchId = null, double? distanceKm = 1, double matchScore = 1) => new()
    {
        Id = Guid.CreateVersion7(),
        DocKind = DocKinds.Offer,
        BranchId = branchId ?? Guid.CreateVersion7(),
        BusinessId = Guid.CreateVersion7(),
        LocationType = "STOREFRONT",
        DistanceKm = distanceKm,
        Title = "Havells ceiling fan",
        ManagementStatus = SearchDocumentValues.Managed,
        MatchScore = matchScore,
        MatchesTitle = true
    };

    /// <summary>A branch document: its id is the branch's.</summary>
    public static SearchCandidate Branch(Guid? branchId = null, double? distanceKm = 1, double matchScore = 0.8,
        bool matchesTitle = false)
    {
        var id = branchId ?? Guid.CreateVersion7();
        return new SearchCandidate
        {
            Id = id,
            DocKind = DocKinds.Branch,
            BranchId = id,
            BusinessId = Guid.CreateVersion7(),
            LocationType = "STOREFRONT",
            DistanceKm = distanceKm,
            Title = "Ravi Electricals",
            ManagementStatus = SearchDocumentValues.Managed,
            MatchScore = matchScore,
            MatchesTitle = matchesTitle
        };
    }

    public static RankingContext Context(int radiusKm = 5, bool isProductSearch = true,
        IReadOnlyList<ResultKind>? resultKinds = null, SearchSort sort = SearchSort.Relevance) =>
        new(radiusKm, Now, isProductSearch, resultKinds ?? [], sort, TestVocabulary.Prepared);

    /// <summary>A search as JSON: records compare lists by reference, so searches read back compare this way.</summary>
    public static string Json(SearchQuery? query) => JsonSerializer.Serialize(query);

    public static SearchTokens Tokens(SettableClock? clock = null, SearchOptions? options = null) =>
        new(options ?? Options(), clock ?? new SettableClock());
}

/// <summary>Starts at <see cref="SearchTestKit.Now"/> and moves only when a test says so.</summary>
internal sealed class SettableClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = SearchTestKit.Now;
}

/// <summary>Feature flags a test sets.</summary>
internal sealed class TestFlags(params string[] enabled) : IFeatureFlags
{
    public bool IsEnabled(string key) => enabled.Contains(key);
}
