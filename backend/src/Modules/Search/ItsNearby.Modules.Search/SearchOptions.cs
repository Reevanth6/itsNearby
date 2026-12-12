using ItsNearby.Infrastructure;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Retrieval and ranking settings (API appsettings.json "Search"; 07 §4.5, 01 §3.4/§3.6). Every value is a build
/// default (provisional, OD-08, A-09) that search-relevance tunes against the relevance corpus (ST-034). Lists default
/// to empty and fall back to 07's values, because configuration binding appends to a list that already has items.
/// </summary>
public sealed class SearchOptions
{
    public const string Section = "Search";

    /// <summary>07 §4.2: ranking scores at most this many candidates.</summary>
    public int RankCandidateLimit { get; set; } = 1000;

    /// <summary>
    /// DEC-025 item 2: how long a search waits for a database connection before it is refused (503). The API's
    /// connections are limited (<c>Database:MaxPoolSize</c>) and given out in the order they were asked for, so this
    /// also bounds how long other requests queue behind waiting searches. Keep it under the connection string's
    /// <c>Timeout</c> (15 s by default), which would end the wait first, and then as an error (500).
    /// </summary>
    public int ConnectionWaitMs { get; set; } = 1000;

    /// <summary>
    /// DEC-025 item 2: how long a search may then read, all its rings and counts together, before it is stopped and
    /// refused (503). Keep it under <c>Database:CommandTimeoutSeconds</c>, which would end a statement first, and then
    /// as an error (500).
    /// </summary>
    public int ReadTimeoutMs { get; set; } = 2000;

    /// <summary>How long a search refused for either reason asks its client to wait (<c>Retry-After</c>).</summary>
    public int BusyRetryAfterSeconds { get; set; } = 5;

    /// <summary>
    /// 07 SR-7: how long after it got its connection a search may still count rings. Past that it answers with the
    /// widest ring it has read, or at <see cref="SearchExpansion.ProbeFallbackKm"/> if that is wider (DEC-025).
    /// </summary>
    public int ProbeTimeoutMs { get; set; } = 200;

    /// <summary>03 API-20.1: q is 0–200 characters after trimming (01 §3.2 step 1 says 120; ST-086).</summary>
    public int MaxQueryLength { get; set; } = 200;

    /// <summary>
    /// How long the warm-up waits between tries at startup: a taxonomy that failed to load is read again; a failed
    /// preparation is only redone when the taxonomy reloads (<c>Taxonomy:CacheSeconds</c>).
    /// </summary>
    public int WarmupRetrySeconds { get; set; } = 5;

    /// <summary>
    /// ST-033, DEC-025 item 2: how long an answered search waits for a connection to record what it leaves behind
    /// (<see cref="BestEffortWriter"/>), and then for the write, before it answers without it. Best effort, never
    /// slowing the search much (NFR-01): by about twice this, or four times for a first page whose interpretation is
    /// sampled (<see cref="InterpretationSampleRate"/>), as the sample is written before the rest.
    /// </summary>
    public int RecordTimeoutMs { get; set; } = 100;

    /// <summary>03 §3.13: the share of searches whose interpretation is kept for tuning (≤ 5 %).</summary>
    public double InterpretationSampleRate { get; set; } = 0.05;

    /// <summary>
    /// HMAC key for <c>nextCursor</c> and <c>searchStateId</c> (API-01.4, SRCH-06.1): a client can't move its cursor
    /// past the guest cap (SRCH-X4) or change the radius it carries. A secret (ARC-08.2): at least 32 bytes.
    /// </summary>
    public string StateSigningKey { get; set; } = "";

    public SearchWeights Weights { get; set; } = new();

    public SearchExpansion Expansion { get; set; } = new();

    public CoverageSpecificity CoverageSpecificity { get; set; } = new();

    public SearchMatchScores Match { get; set; } = new();

    public SearchSignals Signals { get; set; } = new();

    public SearchPaging Paging { get; set; } = new();

    public SearchSuggestionOptions Suggestions { get; set; } = new();

    public SearchZeroResultOptions ZeroResults { get; set; } = new();

    /// <summary>Fails at API start, not on the first search.</summary>
    public void EnsureValid()
    {
        SecretRules.EnsureStrong($"{Section}:{nameof(StateSigningKey)}", StateSigningKey);
        Require(RankCandidateLimit > 0, nameof(RankCandidateLimit), "must be greater than 0");
        Require(ConnectionWaitMs > 0, nameof(ConnectionWaitMs), "must be greater than 0");
        Require(ProbeTimeoutMs > 0, nameof(ProbeTimeoutMs), "must be greater than 0");
        Require(ReadTimeoutMs > ProbeTimeoutMs, nameof(ReadTimeoutMs), "must be greater than ProbeTimeoutMs");
        Require(BusyRetryAfterSeconds > 0, nameof(BusyRetryAfterSeconds), "must be greater than 0");
        Require(MaxQueryLength > 0, nameof(MaxQueryLength), "must be greater than 0");
        Require(WarmupRetrySeconds > 0, nameof(WarmupRetrySeconds), "must be greater than 0");
        Require(RecordTimeoutMs > 0, nameof(RecordTimeoutMs), "must be greater than 0");
        Require(InterpretationSampleRate is >= 0 and <= 1, nameof(InterpretationSampleRate), "must be from 0 to 1");
        Weights.EnsureValid();
        Expansion.EnsureValid();
        CoverageSpecificity.EnsureValid();
        Match.EnsureValid();
        Signals.EnsureValid();
        Paging.EnsureValid(RankCandidateLimit);
        Suggestions.EnsureValid();
        ZeroResults.EnsureValid();
    }

    internal static void Require(bool isValid, string setting, string rule)
    {
        if (!isValid) throw new InvalidOperationException($"{Section}:{setting} {rule}.");
    }

    internal static void RequireFractions(string group, params (string Name, double Value)[] settings)
    {
        foreach (var (name, value) in settings)
            Require(value is >= 0 and <= 1, $"{group}:{name}", "must be from 0 to 1");
    }
}

/// <summary>07 §4.5, 01 §3.6: score = Σ weight × feature. The weights add up to 1, so a score is from 0 to 1.</summary>
public sealed class SearchWeights
{
    public double Match { get; set; } = 0.40;
    public double Geo { get; set; } = 0.20;
    public double Freshness { get; set; } = 0.15;
    public double Trust { get; set; } = 0.15;
    public double Quality { get; set; } = 0.10;

    internal void EnsureValid()
    {
        SearchOptions.RequireFractions(nameof(SearchOptions.Weights), (nameof(Match), Match), (nameof(Geo), Geo),
            (nameof(Freshness), Freshness), (nameof(Trust), Trust), (nameof(Quality), Quality));
        SearchOptions.Require(Math.Abs(Match + Geo + Freshness + Trust + Quality - 1) < 1e-9,
            nameof(SearchOptions.Weights), "must add up to 1");
    }
}

/// <summary>The radius ladder and its stop rule (LOC-03, 01 §3.4, 07 SR-2).</summary>
public sealed class SearchExpansion
{
    public static readonly int[] DefaultRadiiKm = [5, 10, 20, 50];

    /// <summary>01 §3.4: a manual radius may be any of these (03 API-20.1 lists 5, 10, 20, 50; ST-086).</summary>
    public static readonly int[] DefaultManualRadiiKm = [1, 2, 5, 10, 20, 50];

    /// <summary>The automatic ladder, smallest first (D003). Empty means <see cref="DefaultRadiiKm"/>.</summary>
    public int[] RadiiKm { get; set; } = [];

    /// <summary>Empty means <see cref="DefaultManualRadiiKm"/>.</summary>
    public int[] ManualRadiiKm { get; set; } = [];

    /// <summary>Stop at the first ring with this many first-party results of <see cref="MinRelevance"/>+…</summary>
    public int MinCount { get; set; } = 10;

    /// <summary>…or this many exact offers at or above <see cref="MinRelevance"/>.</summary>
    public int MinExact { get; set; } = 3;

    public double MinRelevance { get; set; } = 0.5;

    /// <summary>07 SR-7: the radius searched, at least, when counting the rings takes too long.</summary>
    public int ProbeFallbackKm { get; set; } = 10;

    /// <summary>
    /// DEC-024: a ring up to this radius is read through its location cells (migration 0025), and without being counted
    /// first (DEC-025). Wider rings, whose cells reach most of the city, are read city-wide, after one count of them
    /// all.
    /// </summary>
    public int CellBoundMaxKm { get; set; } = 10;

    /// <summary>
    /// DEC-024: how many of the nearest documents with a storefront (each offer of a shop is one) the probe of a
    /// query of only a place looks through for <see cref="MinCount"/> that its filters pass, before it reads
    /// everything they pass.
    /// </summary>
    public int NearestLookLimit { get; set; } = 2000;

    public IReadOnlyList<int> Ladder => RadiiKm.Length > 0 ? RadiiKm : DefaultRadiiKm;

    public IReadOnlyList<int> ManualRadii => ManualRadiiKm.Length > 0 ? ManualRadiiKm : DefaultManualRadiiKm;

    internal void EnsureValid()
    {
        const string group = nameof(SearchOptions.Expansion);
        SearchOptions.Require(IsAscendingAndPositive(Ladder), $"{group}:{nameof(RadiiKm)}",
            "must be positive and in ascending order");
        SearchOptions.Require(IsAscendingAndPositive(ManualRadii), $"{group}:{nameof(ManualRadiiKm)}",
            "must be positive and in ascending order");
        SearchOptions.Require(MinCount > 0 && MinExact > 0, group, "MinCount and MinExact must be greater than 0");
        SearchOptions.RequireFractions(group, (nameof(MinRelevance), MinRelevance));
        SearchOptions.Require(ProbeFallbackKm > 0, $"{group}:{nameof(ProbeFallbackKm)}", "must be greater than 0");
        SearchOptions.Require(CellBoundMaxKm > 0, $"{group}:{nameof(CellBoundMaxKm)}", "must be greater than 0");
        SearchOptions.Require(NearestLookLimit >= MinCount, $"{group}:{nameof(NearestLookLimit)}",
            "must be at least MinCount");
    }

    /// <summary>07 SR-2: a ring is enough when either count reaches its minimum.</summary>
    internal bool IsEnough(RingCount ring) => ring.FirstPartyCount >= MinCount || ring.ExactCount >= MinExact;

    private static bool IsAscendingAndPositive(IReadOnlyList<int> radiiKm) =>
        radiiKm[0] > 0 && radiiKm.Zip(radiiKm.Skip(1)).All(pair => pair.First < pair.Second);
}

/// <summary>
/// 07 §4.5, SQ-9: a service-area provider covering the origin scores <see cref="BaseServiceAreaGeo"/> plus the bonus of
/// the first tier its coverage fits in. The bonus depends only on coverage size, never on money (D010).
/// </summary>
public sealed class CoverageSpecificity
{
    public static readonly CoverageTier[] DefaultTiers = [new() { MaxAreaKm2 = 50, Bonus = 0.10 },
        new() { MaxAreaKm2 = 200, Bonus = 0.05 }];

    public double BaseServiceAreaGeo { get; set; } = 0.8;

    /// <summary>Smallest area first. Empty means <see cref="DefaultTiers"/>.</summary>
    public CoverageTier[] Tiers { get; set; } = [];

    public IReadOnlyList<CoverageTier> TiersOrDefault => Tiers.Length > 0 ? Tiers : DefaultTiers;

    /// <summary>The geo feature of a service area that covers the origin, given its generalised area.</summary>
    public double GeoOf(double? coverageAreaKm2) => BaseServiceAreaGeo
        + (TiersOrDefault.FirstOrDefault(tier => coverageAreaKm2 <= tier.MaxAreaKm2)?.Bonus ?? 0);

    internal void EnsureValid()
    {
        const string group = nameof(SearchOptions.CoverageSpecificity);
        SearchOptions.RequireFractions(group, (nameof(BaseServiceAreaGeo), BaseServiceAreaGeo));
        var tiers = TiersOrDefault;
        SearchOptions.Require(tiers.All(tier => tier.MaxAreaKm2 > 0 && BaseServiceAreaGeo + tier.Bonus <= 1
                && tier.Bonus >= 0),
            $"{group}:{nameof(Tiers)}", "must have positive areas and bonuses from 0 to 1 minus BaseServiceAreaGeo");
        SearchOptions.Require(tiers.Zip(tiers.Skip(1)).All(pair => pair.First.MaxAreaKm2 < pair.Second.MaxAreaKm2),
            $"{group}:{nameof(Tiers)}", "must be in ascending order of MaxAreaKm2");
    }
}

public sealed class CoverageTier
{
    public double MaxAreaKm2 { get; set; }
    public double Bonus { get; set; }
}

/// <summary>
/// The match feature (07 §4.5 f_match: "exact identifier/brand/model > name/attribute > category match"), from 0 to 1.
/// A document's match is the best of: every keyword in its title, brand or model (<see cref="Title"/>); every keyword
/// anywhere in its text (<see cref="Text"/>); its title resembling every keyword (the least trigram word similarity ×
/// <see cref="SimilarScale"/>); one of the query's categories (category confidence × <see cref="CategoryScale"/>).
/// A search with nothing to match (a category browse) gives every document <see cref="Browse"/>.
/// </summary>
public sealed class SearchMatchScores
{
    public double Title { get; set; } = 1.0;
    public double Text { get; set; } = 0.8;
    public double SimilarScale { get; set; } = 0.8;
    public double CategoryScale { get; set; } = 0.8;
    public double Browse { get; set; } = 1.0;

    internal void EnsureValid() => SearchOptions.RequireFractions(nameof(SearchOptions.Match),
        (nameof(Title), Title), (nameof(Text), Text), (nameof(SimilarScale), SimilarScale),
        (nameof(CategoryScale), CategoryScale), (nameof(Browse), Browse));
}

/// <summary>
/// How the trust, freshness and quality features are worked out (07 §4.5, 01 §3.6). Trust: a verified provider
/// <see cref="VerifiedTrust"/>, an unverified managed one <see cref="ManagedTrust"/>, an unmanaged listing
/// <see cref="UnmanagedTrust"/> (reports and account standing join with the Trust module). Freshness: each confirmed
/// fact FRESH 1, AGING <see cref="AgingFreshness"/>, STALE 0, averaged; a document with no facts to confirm
/// <see cref="UnconfirmedFreshness"/>; an unmanaged listing 0 (01 §5.4). Quality: the Bayesian platform rating
/// (<see cref="RatingPriorMean"/> stars weighted as <see cref="RatingPriorCount"/> reviews) and the document's quality
/// score (completeness, photos), <see cref="RatingShare"/> of it from the rating.
/// </summary>
public sealed class SearchSignals
{
    public const double MaxStars = 5;

    public double VerifiedTrust { get; set; } = 1.0;
    public double ManagedTrust { get; set; } = 0.5;
    public double UnmanagedTrust { get; set; } = 0.2;
    public double AgingFreshness { get; set; } = 0.5;
    public double UnconfirmedFreshness { get; set; } = 0.5;
    public double RatingPriorMean { get; set; } = 3.5;
    public double RatingPriorCount { get; set; } = 5;
    public double RatingShare { get; set; } = 0.5;

    internal void EnsureValid()
    {
        const string group = nameof(SearchOptions.Signals);
        SearchOptions.RequireFractions(group, (nameof(VerifiedTrust), VerifiedTrust),
            (nameof(ManagedTrust), ManagedTrust), (nameof(UnmanagedTrust), UnmanagedTrust),
            (nameof(AgingFreshness), AgingFreshness), (nameof(UnconfirmedFreshness), UnconfirmedFreshness),
            (nameof(RatingShare), RatingShare));
        SearchOptions.Require(RatingPriorMean is >= 0 and <= MaxStars, $"{group}:{nameof(RatingPriorMean)}",
            "must be from 0 to 5");
        SearchOptions.Require(RatingPriorCount >= 0, $"{group}:{nameof(RatingPriorCount)}", "must not be negative");
    }
}

/// <summary>
/// Pages (API-01.4, SRCH-X3, SRCH-X4): <see cref="DefaultLimit"/> results a page, at most <see cref="MaxLimit"/>;
/// guests see at most <see cref="GuestMaxResults"/> results (10 pages), signed-in users
/// <see cref="SignedInMaxResults"/>; a cursor and a search state last <see cref="StateLifetimeMinutes"/> (SRCH-06.1).
/// </summary>
public sealed class SearchPaging
{
    public int DefaultLimit { get; set; } = 20;
    public int MaxLimit { get; set; } = 50;
    public int GuestMaxResults { get; set; } = 200;
    public int SignedInMaxResults { get; set; } = 1000;
    public int StateLifetimeMinutes { get; set; } = 30;

    internal void EnsureValid(int rankCandidateLimit)
    {
        const string group = nameof(SearchOptions.Paging);
        SearchOptions.Require(DefaultLimit > 0 && DefaultLimit <= MaxLimit, group,
            "DefaultLimit must be from 1 to MaxLimit");
        SearchOptions.Require(GuestMaxResults > 0 && GuestMaxResults <= SignedInMaxResults, group,
            "GuestMaxResults must be from 1 to SignedInMaxResults");
        SearchOptions.Require(SignedInMaxResults <= rankCandidateLimit, group,
            "SignedInMaxResults must be at most RankCandidateLimit (07 §4.2)");
        SearchOptions.Require(StateLifetimeMinutes > 0, $"{group}:{nameof(StateLifetimeMinutes)}",
            "must be greater than 0");
    }
}

/// <summary>
/// Typeahead (SRCH-01.2, API-20.2, DEC-020): at most <see cref="MaxItems"/> suggestions (API-20.2 allows 10), of which
/// at most <see cref="MaxRecent"/> are the user's own recent searches; nothing until the text has
/// <see cref="MinCharacters"/> characters, or <see cref="MinKannadaGraphemes"/> Kannada grapheme clusters; guest
/// answers cached for <see cref="CacheSeconds"/> by browsers and the CDN (07 §6: prefix + lang, 5 min).
/// </summary>
public sealed class SearchSuggestionOptions
{
    /// <summary>API-20.2: at most 10 items.</summary>
    public const int MaxItemsAllowed = 10;

    public int MaxItems { get; set; } = 8;
    public int MaxRecent { get; set; } = 3;
    public int MinCharacters { get; set; } = 2;
    public int MinKannadaGraphemes { get; set; } = 1;
    public int CacheSeconds { get; set; } = 300;

    /// <summary>
    /// How long a signed-in keystroke waits for the caller's policy check, and then for their recent searches, before
    /// it answers without them (NFR-13: suggestions p95 ≤ 150 ms).
    /// </summary>
    public int RecentsTimeoutMs { get; set; } = 50;

    internal void EnsureValid()
    {
        const string group = nameof(SearchOptions.Suggestions);
        SearchOptions.Require(MaxItems is > 0 and <= MaxItemsAllowed, $"{group}:{nameof(MaxItems)}",
            "must be from 1 to 10 (API-20.2)");
        SearchOptions.Require(MaxRecent >= 0 && MaxRecent <= MaxItems, $"{group}:{nameof(MaxRecent)}",
            "must be from 0 to MaxItems");
        SearchOptions.Require(MinCharacters > 0 && MinKannadaGraphemes > 0, group,
            "MinCharacters and MinKannadaGraphemes must be greater than 0");
        SearchOptions.Require(CacheSeconds >= 0, $"{group}:{nameof(CacheSeconds)}", "must not be negative");
        SearchOptions.Require(RecentsTimeoutMs > 0, $"{group}:{nameof(RecentsTimeoutMs)}", "must be greater than 0");
    }
}

/// <summary>
/// The zero-result log and its admin report (DEC-020 part 4; build defaults, provisional): a search from a device
/// origin is counted in the nearest locality within <see cref="MaxLocalityDistanceKm"/>; the report covers the last
/// <see cref="ReportDefaultDays"/> days unless asked, at most <see cref="ReportMaxDays"/> (the log keeps 90), and
/// lists <see cref="ReportDefaultLimit"/> queries unless asked, at most <see cref="ReportMaxLimit"/>.
/// </summary>
public sealed class SearchZeroResultOptions
{
    public double MaxLocalityDistanceKm { get; set; } = 5;
    public int ReportDefaultDays { get; set; } = 7;
    public int ReportMaxDays { get; set; } = 90;
    public int ReportDefaultLimit { get; set; } = 50;
    public int ReportMaxLimit { get; set; } = 200;

    internal void EnsureValid()
    {
        const string group = nameof(SearchOptions.ZeroResults);
        SearchOptions.Require(MaxLocalityDistanceKm > 0, $"{group}:{nameof(MaxLocalityDistanceKm)}",
            "must be greater than 0");
        SearchOptions.Require(ReportDefaultDays > 0 && ReportDefaultDays <= ReportMaxDays,
            $"{group}:{nameof(ReportDefaultDays)}", "must be from 1 to ReportMaxDays");
        SearchOptions.Require(ReportDefaultLimit > 0 && ReportDefaultLimit <= ReportMaxLimit,
            $"{group}:{nameof(ReportDefaultLimit)}", "must be from 1 to ReportMaxLimit");
    }
}

/// <summary>Stops startup when the local development signing key reaches any other environment (ARC-08.2).</summary>
internal sealed class SearchSecretsGuard(IHostEnvironment environment, SearchOptions options) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        SecretRules.EnsureNotLocalDevelopment(environment, options.StateSigningKey);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
