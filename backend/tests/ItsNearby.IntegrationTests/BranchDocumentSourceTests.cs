using System.Net;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;
using Npgsql;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 4b (DEC-018; design §17, §21): the BRANCH search documents, read from Provider's
/// <c>v_public_branches</c> by the indexer as the worker runs it. A document follows its branch's
/// <c>BranchUpdated</c> and its business's <c>ProviderVerified</c>; a branch the view no longer lists loses it; a
/// service area is generalised at 500 m and clipped to Bengaluru (07 SD-3, LOC-05.1).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchDocumentSourceTests(PostgresFixture database) : BranchPublicationTestBase(database)
{
    private readonly BranchDocumentSource source = new(new BranchPlaces(new SearchCoverageOptions()));

    [Fact]
    public async Task A_service_providers_document_names_its_business_and_holds_no_point_or_private_address()
    {
        // Search-relevance §18: the business's name and categories, verified; the version is the branch's and the
        // business's together (design §17.2). LOC-05.1/LOC-05.3: no point, no private address.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);

        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        var document = await DocumentAsync(published.BranchId);
        Assert.Equal((DocKinds.Branch, published.BranchId, published.BusinessId, "BLR", "SERVICE_AREA_ONLY"),
            (document.DocKind, document.BranchId, document.BusinessId, document.RegionCode, document.LocationType));
        Assert.Equal(("Meera Tailoring Works Ravi Plumbing", (string?)null), (document.Title, document.TitleKn));
        Assert.Equal([Guid.Parse(Plumbing)], document.CategoryIds);
        Assert.Equal(((double?)null, true, true, true),
            (document.Latitude, document.HasCoverage, document.IsVerifiedProvider, document.IsSearchable));
        var versions = await VersionsAsync(published.BranchId);
        Assert.Equal(versions.Branch + versions.Business, document.SourceVersion);
        Assert.Equal(document.SourceVersion, await IndexedVersionAsync(published.BranchId));
        Assert.DoesNotContain(new[] { "2nd", "cross", "block", "temple", "560034" },
            word => document.TrigramText.Contains(word, StringComparison.Ordinal)
                || document.TsvText.Contains(word, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_two_kilometre_radius_is_generalised_and_still_covers_its_area_and_nothing_past_it()
    {
        // 07 SD-3, design §18's measurements: simplified at 500 m in UTM 43N, the 12.6 km² circle keeps about
        // 11.3 km², covers 1.5 km out on every bearing, and nothing at 2.1 km.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        var centre = await RadiusCentreAsync(published.Branch);

        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        Assert.InRange((await DocumentAsync(published.BranchId)).CoverageAreaKm2!.Value, 11.0f, 12.0f);
        Assert.Equal(8, await CoveredBearingsAsync(published.BranchId, centre, 1500));
        Assert.Equal(0, await CoveredBearingsAsync(published.BranchId, centre, 2100));
    }

    [Fact]
    public async Task A_shop_that_also_visits_has_its_point_and_an_area_that_stays_inside_bengaluru()
    {
        // 07 SD-3: simplifying can move an edge outward, so the source clips after it; slice 3 trimmed the stored
        // area at the region's edge already.
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var published = await PublishedBranchAsync(host, businessId => Hybrid(businessId, Gps(AtTheShop)));
        await ExecuteAsync("""
            UPDATE provider.branches SET public_point = ST_SetSRID(ST_MakePoint(77.39, 12.955), 4326)::geography
            WHERE id = @id
            """, published.BranchId);
        await SetAsync(host, published.Owner.Token, await ReadAsync(host, published.Owner.Token, published.BranchId),
            Areas(Radius(3)));

        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        var document = await DocumentAsync(published.BranchId);
        Assert.Equal(("HYBRID", 12.955, 77.39, true), (document.LocationType, document.Latitude!.Value,
            document.Longitude!.Value, document.HasCoverage));
        Assert.InRange(await AreaOutsideTheRegionM2Async(published.BranchId), 0, 1);
    }

    [Fact]
    public async Task A_storefronts_document_has_its_point_and_a_branch_named_like_its_business_says_both()
    {
        // Search-relevance §18: a name holding the other as whole words; the Kannada title is the one name there.
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var published = await PublishedBranchAsync(host, businessId =>
            Storefront(businessId, Gps(AtTheShop), name: "Meera Tailoring Works Koramangala"));
        await ExecuteAsync("UPDATE provider.businesses SET display_name_kn = 'ಮೀರಾ ಟೈಲರಿಂಗ್' WHERE id = @id",
            published.BusinessId);

        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        var document = await DocumentAsync(published.BranchId);
        Assert.Equal(("STOREFRONT", AtTheShop.Lat, AtTheShop.Lon, false, (float?)null),
            (document.LocationType, document.Latitude!.Value, document.Longitude!.Value, document.HasCoverage,
                document.CoverageAreaKm2));
        Assert.Equal(("Meera Tailoring Works Koramangala", "ಮೀರಾ ಟೈಲರಿಂಗ್"), (document.Title, document.TitleKn));
    }

    [Fact]
    public async Task A_shops_quality_score_grows_with_what_its_owner_fills_in()
    {
        // 01 §3.6 f_quality, ST-119: a description, weekly hours and an exact place, a third each. A place found from
        // the typed address isn't exact (ADR-13).
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var published = await PublishedBranchAsync(host, businessId => Storefront(businessId, Gps(AtTheShop)));
        await ExecuteAsync("UPDATE provider.businesses SET description = ' ' WHERE id = @id", published.BusinessId);
        await ExecuteAsync("DELETE FROM provider.branch_hours WHERE branch_id = @id", published.BranchId);
        Assert.Equal(1 / 3f, await QualityScoreAsync(published.BranchId));

        await ExecuteAsync("UPDATE provider.businesses SET description = 'Blouses in two days' WHERE id = @id",
            published.BusinessId);
        Assert.Equal(2 / 3f, await QualityScoreAsync(published.BranchId));

        await ExecuteAsync("""
            INSERT INTO provider.branch_hours (id, branch_id, day_of_week, opens_at, closes_at)
            VALUES (gen_random_uuid(), @id, 1, '10:00', '20:00')
            """, published.BranchId);
        Assert.Equal(1f, await QualityScoreAsync(published.BranchId));

        await ExecuteAsync("UPDATE provider.branches SET location_source = 'GEOCODED_ADDRESS' WHERE id = @id",
            published.BranchId);
        Assert.Equal(2 / 3f, await QualityScoreAsync(published.BranchId));
    }

    [Fact]
    public async Task A_change_to_the_branch_rewrites_its_document_at_a_higher_version()
    {
        // 07 SD-7: the version grows with every write to the branch (design §17.2).
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);
        var before = await DocumentAsync(published.BranchId);

        await PatchedAsync(host, published.Owner.Token, published.Branch, new { name = "Ravi Home Plumbing" });
        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        var after = await DocumentAsync(published.BranchId);
        Assert.Equal("Meera Tailoring Works Ravi Home Plumbing", after.Title);
        Assert.True(after.SourceVersion > before.SourceVersion);
    }

    [Theory]
    [InlineData("unpublish", HttpStatusCode.OK)]
    [InlineData("archive", HttpStatusCode.NoContent)]
    public async Task A_branch_taken_off_the_public_list_loses_its_document(string action, HttpStatusCode answer)
    {
        // API-40.14: the view no longer lists it, so the indexer deletes the document (DEC-018).
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        var response = await ChangeAsync(host, published.Owner.Token, published.Branch, action, "OTHER");
        Assert.Equal(answer, response.StatusCode);
        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        Assert.Null(await TryReadDocumentAsync(published.BranchId));
    }

    [Theory]
    [InlineData("publication_status = 'HIDDEN'", null)]
    [InlineData("operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE'", null)]
    [InlineData("operational_status = 'TEMPORARILY_CLOSED'", "TEMPORARILY_CLOSED")]
    public async Task A_business_no_longer_public_takes_its_branchs_document_and_a_closed_one_keeps_it(
        string businessChange, string? operationalStatus)
    {
        // Design §17.2: the business's statuses reach the document through the view; ST-081 sends their events.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        await ExecuteAsync($"UPDATE provider.businesses SET {businessChange} WHERE id = @id", published.BusinessId);
        await DeliverAsync(ProviderEvents.BranchUpdated, published.BranchId);

        Assert.Equal(operationalStatus, (await TryReadDocumentAsync(published.BranchId))?.OperationalStatus);
    }

    [Fact]
    public async Task A_businesss_verification_rewrites_each_of_its_public_branchs_documents()
    {
        // EVT-07: ProviderVerified's aggregate is the business; a draft branch has no document to write.
        await using var host = Host();
        var first = await PublishedBranchAsync(host);
        var second = await SecondPublishedBranchAsync(host, first);
        var draft = await CreatedAsync(await host.PostAsync(Branches, first.Owner.Token,
            ServiceArea(first.BusinessId.ToString(), Home())));
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'PENDING' WHERE id = @id",
            first.BusinessId);
        await DeliverAsync(ProviderEvents.BranchUpdated, first.BranchId);
        await DeliverAsync(ProviderEvents.BranchUpdated, second);

        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @id",
            first.BusinessId);
        await DeliverAsync(ProviderEvents.ProviderVerified, first.BusinessId);

        Assert.True((await DocumentAsync(first.BranchId)).IsVerifiedProvider);
        Assert.True((await DocumentAsync(second)).IsVerifiedProvider);
        Assert.Null(await TryReadDocumentAsync(draft.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task A_businesss_operational_status_rewrites_each_of_its_public_branchs_documents()
    {
        // ST-053 slice a2 (design §14): EVT-13's aggregate is the business, fanned out as EVT-07's.
        await using var host = Host();
        var first = await PublishedBranchAsync(host);
        var second = await SecondPublishedBranchAsync(host, first);
        await DeliverAsync(ProviderEvents.BranchUpdated, first.BranchId);
        await DeliverAsync(ProviderEvents.BranchUpdated, second);

        await ExecuteAsync("UPDATE provider.businesses SET operational_status = 'TEMPORARILY_CLOSED' WHERE id = @id",
            first.BusinessId);
        await DeliverAsync(ProviderEvents.BusinessOperationalStatusChanged, first.BusinessId);

        Assert.Equal("TEMPORARILY_CLOSED", (await DocumentAsync(first.BranchId)).OperationalStatus);
        Assert.Equal("TEMPORARILY_CLOSED", (await DocumentAsync(second)).OperationalStatus);
    }

    [Fact]
    public async Task A_rebuild_lists_public_branches_in_id_order_after_its_cursor()
    {
        // ST-030 rebuild: pages through the view by branch id; a draft branch isn't listed.
        await using var host = Host();
        var first = await PublishedBranchAsync(host);
        var second = await SecondPublishedBranchAsync(host, first);
        var draft = await CreatedAsync(await host.PostAsync(Branches, first.Owner.Token,
            ServiceArea(first.BusinessId.ToString(), Home())));

        var everyPublicId = await ListIdsAsync(Guid.Empty, 10_000);
        var afterFirst = await ListIdsAsync(first.BranchId, 1);

        Assert.Equal(everyPublicId.OrderBy(id => id.ToString(), StringComparer.Ordinal), everyPublicId);
        Assert.Contains(first.BranchId, everyPublicId);
        Assert.Contains(second, everyPublicId);
        Assert.DoesNotContain(draft.GetProperty("id").GetGuid(), everyPublicId);
        Assert.Equal(everyPublicId[everyPublicId.IndexOf(first.BranchId) + 1], Assert.Single(afterFirst));
    }

    [Fact]
    public async Task A_region_without_a_boundary_fails_the_load_instead_of_dropping_the_area()
    {
        // Architect review §20: the region is left-joined, so a missing one is an error, not an empty coverage.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("UPDATE taxonomy.service_regions SET code = 'BLR-MOVED' WHERE code = 'BLR'",
            transaction: transaction);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Indexer().HandleAsync(Delivery(ProviderEvents.BranchUpdated, published.BranchId, connection, transaction),
                CancellationToken.None));

        Assert.Equal("The search region BLR has no boundary, so no coverage can be clipped to it.", refusal.Message);
    }

    /// <summary>Another published service-area branch of the same business, run by the same owner.</summary>
    private async Task<Guid> SecondPublishedBranchAsync(ProviderApiTestHost host, ReadyBranch first)
    {
        var created = await CreatedAsync(await host.PostAsync(Branches, first.Owner.Token,
            ServiceArea(first.BusinessId.ToString(), Home())));
        var branchId = created.GetProperty("id").GetGuid();
        await SetAsync(host, first.Owner.Token, await ReadAsync(host, first.Owner.Token, branchId), Areas(Radius(2)));
        await PutOkAsync(host, first.Owner.Token, await ReadAsync(host, first.Owner.Token, branchId), "contacts",
            PhoneContacts());
        var response = await PublishAsync(host, first.Owner.Token, await ReadAsync(host, first.Owner.Token, branchId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return branchId;
    }

    private SearchIndexer Indexer() => new(new SearchDocumentWriter([source]),
        new JobScheduler(new UuidV7Generator(), new TestClock()), new SearchIndexingOptions());

    private static EventDelivery Delivery(string eventType, Guid aggregateId, NpgsqlConnection connection,
        NpgsqlTransaction transaction) =>
        new(new IntegrationEvent(Guid.CreateVersion7(), eventType, 1, ProviderEvents.Module, aggregateId,
            DateTimeOffset.UtcNow, Guid.CreateVersion7(), CausationId: null, ActorUserId: null, "{}"), connection,
            transaction);

    /// <summary>Delivers the event to the indexer in a transaction of its own, as its delivery job does.</summary>
    private async Task DeliverAsync(string eventType, Guid aggregateId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await Indexer().HandleAsync(Delivery(eventType, aggregateId, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<List<Guid>> ListIdsAsync(Guid afterId, int limit)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        return (await source.ListIdsAsync(afterId, limit, new IndexingTransaction(connection, transaction),
            CancellationToken.None)).ToList();
    }

    /// <summary>The branch's score once an event has rewritten its document.</summary>
    private async Task<float> QualityScoreAsync(Guid branchId)
    {
        await DeliverAsync(ProviderEvents.BranchUpdated, branchId);
        return (await DocumentAsync(branchId)).QualityScore;
    }

    private async Task<BranchDocument> DocumentAsync(Guid id) =>
        await TryReadDocumentAsync(id) ?? throw new InvalidOperationException($"Document {id} isn't stored.");

    private async Task<BranchDocument?> TryReadDocumentAsync(Guid id)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleOrDefaultAsync<BranchDocument>("""
            SELECT doc_kind AS docKind, branch_id AS branchId, business_id AS businessId, category_ids AS categoryIds,
                   region_code AS regionCode, location_type AS locationType,
                   ST_Y(public_point::geometry) AS latitude, ST_X(public_point::geometry) AS longitude,
                   coverage IS NOT NULL AS hasCoverage, coverage_area_km2 AS coverageAreaKm2, title,
                   title_kn AS titleKn, trigram_text AS trigramText, tsv::text AS tsvText,
                   is_verified_provider AS isVerifiedProvider,
                   operational_status AS operationalStatus, quality_score AS qualityScore,
                   is_searchable AS isSearchable, source_version AS sourceVersion
            FROM search.search_documents WHERE id = @id
            """, new { id });
    }

    private async Task<(long Branch, long Business)> VersionsAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(long, long)>("""
            SELECT branch_version::bigint, business_version::bigint FROM provider.v_public_branches
            WHERE branch_id = @branchId
            """, new { branchId });
    }

    private Task<long> IndexedVersionAsync(Guid branchId) => ScalarAsync<long>(
        "SELECT source_version FROM search.search_index_state WHERE aggregate_type = 'BRANCH' AND aggregate_id = @id",
        branchId);

    /// <summary>How many of 8 points this far from the centre, one every 45°, the document's coverage covers.</summary>
    private async Task<int> CoveredBearingsAsync(Guid id, (double Lat, double Lon, int RadiusM) centre,
        int distanceM)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>("""
            SELECT count(*)::int FROM search.search_documents document, generate_series(0, 315, 45) AS bearing
            WHERE document.id = @id AND ST_Covers(document.coverage,
              ST_Project(ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography, @distanceM, radians(bearing)))
            """, new { id, lat = centre.Lat, lon = centre.Lon, distanceM });
    }

    private Task<double> AreaOutsideTheRegionM2Async(Guid id) => ScalarAsync<double>("""
        SELECT ST_Area(ST_Difference(document.coverage::geometry, region.boundary::geometry)::geography)
        FROM search.search_documents document, taxonomy.service_regions region
        WHERE document.id = @id AND region.code = 'BLR'
        """, id);

    private sealed record BranchDocument
    {
        public required string DocKind { get; init; }
        public Guid BranchId { get; init; }
        public Guid BusinessId { get; init; }
        public required Guid[] CategoryIds { get; init; }
        public required string RegionCode { get; init; }
        public required string LocationType { get; init; }
        public double? Latitude { get; init; }
        public double? Longitude { get; init; }
        public bool HasCoverage { get; init; }
        public float? CoverageAreaKm2 { get; init; }
        public required string Title { get; init; }
        public string? TitleKn { get; init; }
        public required string TrigramText { get; init; }
        public required string TsvText { get; init; }
        public bool IsVerifiedProvider { get; init; }
        public required string OperationalStatus { get; init; }
        public float QualityScore { get; init; }
        public bool IsSearchable { get; init; }
        public long SourceVersion { get; init; }
    }
}
