namespace ItsNearby.Modules.Search.Contracts;

/// <summary>
/// Search engine abstraction (ADR-05). PostgresSearchProvider ships in R0; OpenSearchProvider comes later.
/// The "search.engine" flag selects postgres | shadow | opensearch.
/// Ranking MUST NOT take plan, payment or entitlement inputs (D010, SRCH-04.1).
/// </summary>
public interface ISearchService
{
    Task<SearchResult> SearchAsync(SearchQuery query, CancellationToken ct);
}

public enum ResultKind { ExactOffer, Provider, PotentialSeller }

public sealed record SearchQuery(
    string? Q, double Lat, double Lon, int? RadiusKm, bool AutoExpand, string Lang, string? Cursor, int Limit = 20);

public sealed record SearchResult(int RadiusKm, int? RadiusExpandedFromKm, IReadOnlyList<ResultCard> Results, string? NextCursor);

/// <summary>
/// Minimal result card. POTENTIAL_SELLER cards never carry price, stock or model (SRCH-05.1).
/// SERVICE_AREA_ONLY cards never carry distance or coordinates (LOC-05.1).
/// </summary>
public sealed record ResultCard(ResultKind ResultKind, Guid BranchId, string Name, string LocationType,
    double? DistanceKm, bool? CoversYourArea, bool IsVerifiedProvider);
