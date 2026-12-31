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

    /// <summary>For a test that isn't about the time limits: a busy machine doesn't reach these.</summary>
    public static SearchOptions PatientOptions() => Options(options =>
        (options.ConnectionWaitMs, options.ProbeTimeoutMs, options.ReadTimeoutMs) = (60_000, 60_000, 60_001));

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
        new(radiusKm, Now, new ResultPlaces
        {
            HasWords = true,
            HasPotentialSellers = isProductSearch,
            ComparesPrices = sort == SearchSort.PriceLow
        }, resultKinds ?? [], sort, TestVocabulary.Prepared);

    /// <summary>The places of a search that asks for shops (DEC-110).</summary>
    public static ResultPlaces ShopPlaces { get; } = new() { HasWords = true, ListsShops = true };

    /// <summary>A search as JSON: records compare lists by reference, so searches read back compare this way.</summary>
    public static string Json(SearchQuery? query) => JsonSerializer.Serialize(query);

    /// <summary>For a search whose words have nothing better to search for.</summary>
    public static readonly SecondLooks NoSecondLook = SecondLooks.None;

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
