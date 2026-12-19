using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// <c>Search:Coverage</c> (07 SD-3, LOC-05.1; ST-051 design §17.3): how a service area is generalised before it
/// reaches a search document. Provisional values (worker appsettings.json).
/// </summary>
public sealed class SearchCoverageOptions
{
    public const string Section = "Search:Coverage";

    /// <summary>07 SD-3: a service area is generalised to at least 500 m before search stores it (LOC-05.1).</summary>
    public const int MinSimplifyMetres = 500;

    /// <summary>The generalisation's tolerance, in metres.</summary>
    public int SimplifyMetres { get; set; } = MinSimplifyMetres;

    /// <summary>
    /// The projection the tolerance is measured in: UTM 43N, which covers Bengaluru (architect review §11).
    /// </summary>
    public int MetricSrid { get; set; } = 32643;

    /// <summary>Fails at worker start, not on the first document.</summary>
    public void EnsureValid()
    {
        if (SimplifyMetres < MinSimplifyMetres)
            throw new InvalidOperationException(
                $"{Section}:SimplifyMetres must be at least {MinSimplifyMetres} (07 SD-3).");
        if (MetricSrid <= 0)
            throw new InvalidOperationException($"{Section}:MetricSrid must be greater than 0.");
    }
}

/// <summary>
/// The BRANCH documents (DEC-018; ST-051 design §17, §21): one per public branch, read from Provider's
/// <c>v_public_branches</c> in the indexing transaction (ARC-02.3), so a branch the view no longer lists loses its
/// document. Its title names the business with the branch (<see cref="BranchNames"/>); its categories are the
/// business's; its coverage is generalised and clipped here (07 SD-3). Stateless, so safe as a singleton.
/// </summary>
public sealed class BranchDocumentSource(SearchCoverageOptions coverage) : ISearchDocumentSource
{
    /// <summary>
    /// 01 §3.6 f_quality: no completeness or photo signal exists yet, so every real document carries the same score
    /// and quality reorders none of them (search-relevance review §18).
    /// </summary>
    public const float NoQualitySignal = 0;

    /// <summary>03 §3.2 <c>businesses.verification_status</c> of an ownership-verified provider.</summary>
    private const string Verified = "VERIFIED";

    private const string ListSql = """
        SELECT branch_id FROM provider.v_public_branches WHERE branch_id > @afterId ORDER BY branch_id LIMIT @limit
        """;

    // At most ShopLocation:MaxBranchesPerBusiness rows, which SearchIndexingRegistrationTests keeps under the
    // worker's Search:Indexing:MaxDocumentsPerEvent (design §20).
    private const string BusinessBranchesSql = """
        SELECT branch_id FROM provider.v_public_branches WHERE business_id = @businessId
        """;

    /// <summary>
    /// 07 SD-3: the union of the branch's areas, simplified in metres, back in degrees, then clipped to the region
    /// (simplifying can move an edge outward, so it comes first). An empty result is no coverage. The region is
    /// joined, not inner-joined: a missing one must fail the load, not empty it (architect review §20).
    /// </summary>
    private const string LoadSql = """
        SELECT branch.branch_id AS id, branch.business_id AS businessId, branch.category_ids AS categoryIds,
               branch.location_type AS locationType,
               ST_Y(branch.public_point::geometry) AS lat, ST_X(branch.public_point::geometry) AS lon,
               CASE WHEN NOT ST_IsEmpty(generalised.shape) THEN ST_AsGeoJSON(generalised.shape) END
                 AS coverageGeoJson,
               branch.name, branch.name_kn AS nameKn, branch.business_name AS businessName,
               branch.business_name_kn AS businessNameKn, branch.description,
               branch.verification_status AS verificationStatus, branch.management_status AS managementStatus,
               branch.operational_status AS operationalStatus,
               branch.branch_version::bigint + branch.business_version AS sourceVersion,
               region.boundary IS NULL AS isRegionMissing
        FROM provider.v_public_branches branch
        LEFT JOIN taxonomy.v_public_service_regions region ON region.code = @region
        CROSS JOIN LATERAL (SELECT ST_Multi(ST_CollectionExtract(ST_Intersection(
            ST_Transform(ST_SimplifyPreserveTopology(ST_Transform(branch.coverage::geometry, @metricSrid),
              @simplifyMetres), 4326),
            region.boundary::geometry), 3)) AS shape) AS generalised
        WHERE branch.branch_id = ANY(@ids)
        """;

    public string DocKind => DocKinds.Branch;

    /// <summary>
    /// EVT-09 changes the branch; EVT-07 (verification) and EVT-13 (operational status, ST-053 slice a2) the business's
    /// public branches. A live status (EVT-11) is not in a document: the availability row holds it. 03 §2's
    /// <c>ReviewPublished</c> and <c>BusinessManagementChanged</c> come with their stories.
    /// </summary>
    public IReadOnlySet<string> EventTypes { get; } = new HashSet<string>
    {
        ProviderEvents.BranchUpdated, ProviderEvents.ProviderVerified, ProviderEvents.BusinessOperationalStatusChanged
    };

    /// <summary>
    /// A <c>BranchUpdated</c>'s aggregate is the branch; a <c>ProviderVerified</c>'s and a
    /// <c>BusinessOperationalStatusChanged</c>'s, the business.
    /// </summary>
    public async Task<IReadOnlyCollection<SearchDocumentKey>> DocumentsChangedByAsync(IntegrationEvent changeEvent,
        IndexingTransaction transaction, CancellationToken ct)
    {
        if (changeEvent.Type == ProviderEvents.BranchUpdated) return [new(DocKinds.Branch, changeEvent.AggregateId)];

        var branchIds = await transaction.Connection.QueryAsync<Guid>(new CommandDefinition(BusinessBranchesSql,
            new { businessId = changeEvent.AggregateId }, transaction.Transaction, cancellationToken: ct));
        return branchIds.Select(branchId => new SearchDocumentKey(DocKinds.Branch, branchId)).ToList();
    }

    public async Task<IReadOnlyList<SearchDocumentFacts>> LoadAsync(IReadOnlyCollection<Guid> documentIds,
        IndexingTransaction transaction, CancellationToken ct)
    {
        var rows = (await transaction.Connection.QueryAsync<BranchDocumentRow>(new CommandDefinition(LoadSql, new
        {
            ids = documentIds.ToArray(),
            region = ServiceRegions.Bengaluru,
            metricSrid = coverage.MetricSrid,
            simplifyMetres = coverage.SimplifyMetres
        }, transaction.Transaction, cancellationToken: ct))).ToList();
        if (rows.Any(row => row.IsRegionMissing))
            throw new InvalidOperationException(
                $"The search region {ServiceRegions.Bengaluru} has no boundary, so no coverage can be clipped to it.");
        return rows.Select(FactsOf).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListIdsAsync(Guid afterId, int limit, IndexingTransaction transaction,
        CancellationToken ct) =>
        (await transaction.Connection.QueryAsync<Guid>(new CommandDefinition(ListSql, new { afterId, limit },
            transaction.Transaction, cancellationToken: ct))).ToList();

    private static SearchDocumentFacts FactsOf(BranchDocumentRow row) => new()
    {
        Id = row.Id,
        BranchId = row.Id,
        BusinessId = row.BusinessId,
        CategoryIds = row.CategoryIds,
        RegionCode = ServiceRegions.Bengaluru,
        LocationType = row.LocationType,
        // A point has both coordinates or neither; the view has none for SERVICE_AREA_ONLY (LOC-05.1).
        PublicPoint = row.Lat is { } lat ? new GeoPoint(lat, row.Lon!.Value) : null,
        CoverageGeoJson = row.CoverageGeoJson,
        Title = BranchNames.Combine(row.BusinessName, row.Name, BranchNames.TitleJoiner),
        TitleKn = BranchNames.CombineAny(row.BusinessNameKn, row.NameKn, BranchNames.TitleJoiner),
        Description = row.Description,
        IsVerifiedProvider = row.VerificationStatus == Verified,
        ManagementStatus = row.ManagementStatus,
        OperationalStatus = row.OperationalStatus,
        QualityScore = NoQualitySignal,
        IsPublished = true,
        SourceVersion = row.SourceVersion
    };
}

/// <summary>
/// A public branch as the branch source reads it. <see cref="SourceVersion"/> is the branch's and the business's
/// versions added: each only grows, so the sum grows with every change to either (design §17.2).
/// </summary>
internal sealed record BranchDocumentRow
{
    public Guid Id { get; init; }
    public Guid BusinessId { get; init; }
    public required Guid[] CategoryIds { get; init; }
    public required string LocationType { get; init; }
    public double? Lat { get; init; }
    public double? Lon { get; init; }
    public string? CoverageGeoJson { get; init; }
    public required string Name { get; init; }
    public string? NameKn { get; init; }
    public required string BusinessName { get; init; }
    public string? BusinessNameKn { get; init; }
    public string? Description { get; init; }
    public required string VerificationStatus { get; init; }
    public required string ManagementStatus { get; init; }
    public required string OperationalStatus { get; init; }
    public long SourceVersion { get; init; }
    public bool IsRegionMissing { get; init; }
}
