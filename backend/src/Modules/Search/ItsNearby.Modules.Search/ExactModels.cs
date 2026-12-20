namespace ItsNearby.Modules.Search;

/// <summary>
/// 07 SR-4, ST-060 design §23.14 items 5–7: the offers of the query's brand and model, read once a search at its widest
/// radius, nearest first (<see cref="SearchSql.ExactModelSql"/>). Each ring takes those within it, a leading run of
/// the list, with its distance worked out as <see cref="SearchSql.CandidatesSql"/> does for that ring: the
/// storefront's when it is within the ring, else none (a HYBRID offer whose area covers the origin and whose
/// storefront is 30 km away has none in a 5 km ring).
/// </summary>
internal sealed class ExactModels(IReadOnlyList<SearchCandidate> offers, SearchOptions options)
{
    private const double MetersPerKm = 1000.0;

    public static ExactModels None(SearchOptions options) => new([], options);

    /// <summary>
    /// The offers within the ring, as its candidates: they score <see cref="SearchMatchScores.Identity"/>.
    /// </summary>
    public IReadOnlyList<SearchCandidate> Within(int radiusKm)
    {
        var radiusMeters = radiusKm * MetersPerKm;
        return offers
            .Where(offer => offer.CoversOrigin || offer.StorefrontMeters <= radiusMeters)
            .Select(offer => offer with
            {
                DistanceKm = offer.StorefrontMeters <= radiusMeters ? offer.StorefrontMeters / MetersPerKm : null,
                MatchScore = options.Match.Identity,
                MatchesTitle = true
            })
            .ToList();
    }

    /// <summary>
    /// The ring's candidates: its exact-model offers first, then the text's that aren't among them (a document matched
    /// both ways keeps its exact-model row). Up to <see cref="SearchOptions.RankCandidateLimit"/> plus
    /// <see cref="SearchOptions.ModelCandidateLimit"/>.
    /// </summary>
    public SearchRing RingOf(int radiusKm, IReadOnlyList<SearchCandidate> textCandidates)
    {
        var models = Within(radiusKm);
        var modelIds = models.Select(model => model.Id).ToHashSet();
        var candidates = models.Concat(textCandidates.Where(candidate => !modelIds.Contains(candidate.Id))).ToList();
        return new SearchRing(radiusKm, candidates)
        {
            IsTextCut = textCandidates.Count >= options.RankCandidateLimit,
            ExactModelCount = models.Count
        };
    }

    /// <summary>
    /// A ring counted by the probe (07 SR-2), its counts raised to at least its exact-model offers: a lower bound of
    /// the union of the two, never an overcount, so a model only this path finds 3 km away stops the climb at 5 km.
    /// </summary>
    public RingCount Raise(RingCount count)
    {
        var expansion = options.Expansion;
        var models = options.Match.Identity >= expansion.MinRelevance ? Within(count.RadiusKm).Count : 0;
        return count with
        {
            FirstPartyCount = Math.Max(count.FirstPartyCount, Math.Min(models, expansion.MinCount)),
            ExactCount = Math.Max(count.ExactCount, Math.Min(models, expansion.MinExact))
        };
    }
}
