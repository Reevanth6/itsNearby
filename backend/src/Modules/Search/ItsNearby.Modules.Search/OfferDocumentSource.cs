using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The OFFER documents (DEC-018; ST-060 design §13.2): one per offer in Catalog's <c>v_public_offers</c>, read in the
/// indexing transaction (ARC-02.3), so an offer the view no longer lists (paused, removed, expired, its branch or
/// business no longer public or archived, security C-12) loses its document. An offer has no place of its own: its
/// document takes its branch's from <see cref="BranchPlaces"/>, the rule the branch's own document follows
/// (LOC-05.1). A change to the branch reaches its offers through <see cref="BranchOfferReindexRequests"/>, never in the
/// delivery: a branch holds up to 1,000 offers. Stateless, so safe as a singleton.
/// </summary>
/// <remarks>
/// Two events move an offer's management status and its S-9 confirmation cut-off: <c>BusinessManagementChanged</c> when
/// the last owner leaves (BUG-032), and <c>ProviderVerified</c> on a reclaim.
/// </remarks>
public sealed class OfferDocumentSource(BranchPlaces places, BranchOfferReindexRequests reindexes)
    : ISearchDocumentSource
{
    /// <summary>
    /// The branch changes every offer document carries (A-6, B-5): its status (public or not), its point and its
    /// coverage. A name, locality, contacts or hours change none of them (hours reach documents through the
    /// availability writer).
    /// </summary>
    public static readonly IReadOnlySet<string> PlaceAndStatusFields = new HashSet<string>
    {
        BranchChangedFields.Status, BranchChangedFields.Location, BranchChangedFields.ServiceAreas
    };

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    private const string ListSql = """
        SELECT offer_id FROM catalog.v_public_offers WHERE offer_id > @afterId ORDER BY offer_id LIMIT @limit
        """;

    private const string ListBranchSql = """
        SELECT offer_id FROM catalog.v_public_offers
        WHERE branch_id = @branchId AND offer_id > @afterId ORDER BY offer_id LIMIT @limit
        """;

    // The business's public branches and the branches its offer documents are on: a SUSPENDED business has no public
    // branch, and its documents must still be reached to be deleted (security review C-13). At most
    // ShopLocation:MaxBranchesPerBusiness rows (SearchIndexingRegistrationTests), sorted for the generation rows' lock
    // order.
    private const string BusinessBranchesSql = """
        SELECT branch_id FROM provider.v_public_branches WHERE business_id = @businessId
        UNION
        SELECT branch_id FROM search.search_documents WHERE business_id = @businessId AND doc_kind = 'OFFER'
        ORDER BY branch_id
        """;

    /// <summary>
    /// The offers' facts. S-9: a confirmation counts only after the business's last management change (a reclaim), else
    /// it is left out (null), and the card shows it STALE. While nobody manages the business it stays, as the date of
    /// "Last confirmed price" (DEC-073 item 4), STALE by the management status. The attribute values (07 SD-5's C text)
    /// are the view's merged attributes, in key order; a rental's terms (ST-110) aren't searched, since every one says
    /// "day" and "true", and of a room (ST-114) only its sharing and who can stay are.
    /// </summary>
    private const string LoadSql = $"""
        SELECT offer.offer_id AS id, offer.branch_id AS branchId, offer.business_id AS businessId,
               offer.catalog_item_id AS catalogItemId, offer.category_id AS categoryId, offer.title,
               offer.title_kn AS titleKn, offer.brand, offer.model, offer.identity_key AS identityKey,
               concat_ws(' ', offer.description, offer.description_kn) AS description,
               (SELECT string_agg(attribute.value, ' ' ORDER BY attribute.key)
                FROM jsonb_each_text(offer.attributes) AS attribute
                WHERE NOT starts_with(attribute.key, 'rental_')
                  AND (NOT starts_with(attribute.key, 'stay_') OR attribute.key IN ('stay_for', 'stay_sharing'))
               ) AS attributesText,
               offer.price_type AS priceType, offer.price_amount AS priceAmount,
               offer.price_max_amount AS priceMaxAmount, offer.price_unit AS priceUnit,
               offer.price_unit_kn AS priceUnitKn, offer.price_min_hours AS priceMinHours,
               CASE WHEN offer.price_confirmed_at > cut.since THEN offer.price_confirmed_at END AS priceConfirmedAt,
               offer.stock_status AS stockStatus,
               CASE WHEN offer.stock_confirmed_at > cut.since THEN offer.stock_confirmed_at END AS stockConfirmedAt,
               CASE WHEN offer.service_details_confirmed_at > cut.since THEN offer.service_details_confirmed_at END
                 AS serviceConfirmedAt,
               offer.valid_until AS validUntil,
               offer.version::bigint + offer.branch_version + offer.business_version AS sourceVersion
        FROM catalog.v_public_offers offer
        CROSS JOIN LATERAL (
          SELECT CASE WHEN offer.management_status = '{ManagementStatuses.Unmanaged}' THEN '-infinity'::timestamptz
                      ELSE coalesce(offer.management_changed_at, '-infinity'::timestamptz) END AS since) AS cut
        WHERE offer.offer_id = ANY(@ids)
        """;

    public string DocKind => DocKinds.Offer;

    /// <summary>
    /// EVT-15 changes its offer. EVT-09 with a place or status change, EVT-07 (the verified badge), EVT-13 (the
    /// operational status, which also decides whether a document is searchable) and the loss of the last owner change
    /// every offer of the branch or of the business's public branches: they queue the branch reindex.
    /// </summary>
    public IReadOnlySet<string> EventTypes { get; } = new HashSet<string>
    {
        CatalogEvents.OfferingChanged, ProviderEvents.BranchUpdated, ProviderEvents.ProviderVerified,
        ProviderEvents.BusinessOperationalStatusChanged, ProviderEvents.BusinessManagementChanged
    };

    /// <summary>
    /// An <c>OfferingChanged</c>'s aggregate is the offer. A branch or business event changes none in its delivery: it
    /// queues the reindex (§13.2), and a place or status change also hides the branch's offer documents until then
    /// (§23.4.4).
    /// </summary>
    public async Task<IReadOnlyCollection<SearchDocumentKey>> DocumentsChangedByAsync(IntegrationEvent changeEvent,
        IndexingTransaction transaction, CancellationToken ct)
    {
        if (changeEvent.Type == CatalogEvents.OfferingChanged) return [new(DocKinds.Offer, changeEvent.AggregateId)];

        if (changeEvent.Type == ProviderEvents.BranchUpdated)
        {
            if (!ChangesPlaceOrStatus(changeEvent)) return [];
            await reindexes.RequestAsync([changeEvent.AggregateId], changeEvent.CorrelationId, transaction, ct);
            await reindexes.HideOffersAsync(changeEvent.AggregateId, transaction, ct);
            return [];
        }

        // A business event hides nothing: the badge and the operational status change no place. A SUSPENDED business's
        // offers stay matched until the chain deletes them (seconds), and their cards are dropped meanwhile, because
        // the branch profile no longer has the branch (security review C-13).
        var branchIds = await transaction.Connection.QueryAsync<Guid>(new CommandDefinition(BusinessBranchesSql,
            new { businessId = changeEvent.AggregateId }, transaction.Transaction, cancellationToken: ct));
        await reindexes.RequestAsync(branchIds.AsList(), changeEvent.CorrelationId, transaction, ct);
        return [];
    }

    public async Task<IReadOnlyList<SearchDocumentFacts>> LoadAsync(IReadOnlyCollection<Guid> documentIds,
        IndexingTransaction transaction, CancellationToken ct)
    {
        var offers = (await transaction.Connection.QueryAsync<OfferDocumentRow>(new CommandDefinition(LoadSql,
            new { ids = documentIds.ToArray() }, transaction.Transaction, cancellationToken: ct))).ToList();
        if (offers.Count == 0) return [];

        // One read and one generalisation a branch, however many of its offers the batch holds (§13.2).
        var placesById = (await places.ReadAsync(offers.Select(offer => offer.BranchId).Distinct().ToList(),
            transaction, ct)).ToDictionary(place => place.Id);
        // A branch that stopped being public between the two reads leaves its offers out: they are deleted.
        return offers.Where(offer => placesById.ContainsKey(offer.BranchId))
            .Select(offer => FactsOf(offer, placesById[offer.BranchId])).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListIdsAsync(Guid afterId, int limit, IndexingTransaction transaction,
        CancellationToken ct) =>
        (await transaction.Connection.QueryAsync<Guid>(new CommandDefinition(ListSql, new { afterId, limit },
            transaction.Transaction, cancellationToken: ct))).ToList();

    /// <summary>
    /// The branch's public offers after <paramref name="afterId"/>, in uuid order (the branch reindex).
    /// </summary>
    public async Task<IReadOnlyList<Guid>> ListBranchIdsAsync(Guid branchId, Guid afterId, int limit,
        IndexingTransaction transaction, CancellationToken ct) =>
        (await transaction.Connection.QueryAsync<Guid>(new CommandDefinition(ListBranchSql,
            new { branchId, afterId, limit }, transaction.Transaction, cancellationToken: ct))).ToList();

    /// <summary>A payload that can't be read fails the delivery: it is retried, never taken as "no change".</summary>
    private static bool ChangesPlaceOrStatus(IntegrationEvent changeEvent)
    {
        var payload = JsonSerializer.Deserialize<BranchUpdatedPayload>(changeEvent.PayloadJson, PayloadJson)
            ?? throw new InvalidOperationException($"Event {changeEvent.Id} has no BranchUpdated payload.");
        if (payload.ChangedFields is null)
            throw new InvalidOperationException($"Event {changeEvent.Id} names no changedFields.");
        return payload.ChangedFields.Any(PlaceAndStatusFields.Contains);
    }

    /// <summary>Npgsql reads timestamptz as a UTC <see cref="DateTime"/>.</summary>
    private static DateTimeOffset? AsUtc(DateTime? utc) =>
        utc is { } value ? new DateTimeOffset(value, TimeSpan.Zero) : null;

    /// <summary>
    /// The identity key only with both a brand and a model (§13.2, A-2): its <c>name:</c> form holds the item's
    /// canonical name, which a title override may hide (security C-9), and only the brand-and-model form serves the
    /// exact-model path (§13.5).
    /// </summary>
    private static SearchDocumentFacts FactsOf(OfferDocumentRow offer, BranchDocumentRow place) => new()
    {
        Id = offer.Id,
        BranchId = offer.BranchId,
        BusinessId = offer.BusinessId,
        CatalogItemId = offer.CatalogItemId,
        CategoryIds = [offer.CategoryId],
        RegionCode = ServiceRegions.Bengaluru,
        LocationType = place.LocationType,
        PublicPoint = place.Lat is { } lat ? new GeoPoint(lat, place.Lon!.Value) : null,
        CoverageGeoJson = place.CoverageGeoJson,
        Title = offer.Title,
        TitleKn = offer.TitleKn,
        Brand = offer.Brand,
        Model = offer.Model,
        IdentityKey = offer.Brand is not null && offer.Model is not null ? offer.IdentityKey : null,
        Description = offer.Description.Length == 0 ? null : offer.Description,
        AttributesText = offer.AttributesText,
        PriceType = offer.PriceType,
        PriceAmount = offer.PriceAmount,
        PriceMaxAmount = offer.PriceMaxAmount,
        PriceUnit = offer.PriceUnit,
        PriceUnitKn = offer.PriceUnitKn,
        PriceMinHours = offer.PriceMinHours,
        PriceConfirmedAt = AsUtc(offer.PriceConfirmedAt),
        StockStatus = offer.StockStatus,
        StockConfirmedAt = AsUtc(offer.StockConfirmedAt),
        ServiceConfirmedAt = AsUtc(offer.ServiceConfirmedAt),
        ValidUntil = AsUtc(offer.ValidUntil),
        IsVerifiedProvider = place.IsVerified,
        ManagementStatus = place.ManagementStatus,
        OperationalStatus = place.OperationalStatus,
        QualityScore = ListingCompleteness.OfOffer(hasDescription: !string.IsNullOrWhiteSpace(offer.Description),
            hasDetails: !string.IsNullOrWhiteSpace(string.Concat(offer.Brand, offer.Model, offer.AttributesText)),
            hasPrice: offer.PriceType != SearchDocumentValues.QuotePrice),
        IsPublished = true,
        SourceVersion = offer.SourceVersion
    };
}

/// <summary>
/// An offer as the offer source reads it. <see cref="SourceVersion"/> adds the offer's, its branch's and its business's
/// versions: each only grows, so the sum grows with every change to any of them (ST-051 design §17.2).
/// </summary>
internal sealed record OfferDocumentRow
{
    public Guid Id { get; init; }
    public Guid BranchId { get; init; }
    public Guid BusinessId { get; init; }
    public Guid CatalogItemId { get; init; }
    public Guid CategoryId { get; init; }
    public required string Title { get; init; }
    public string? TitleKn { get; init; }
    public string? Brand { get; init; }
    public string? Model { get; init; }
    public required string IdentityKey { get; init; }
    public required string Description { get; init; }
    public string? AttributesText { get; init; }
    public required string PriceType { get; init; }
    public decimal? PriceAmount { get; init; }
    public decimal? PriceMaxAmount { get; init; }
    public string? PriceUnit { get; init; }
    public string? PriceUnitKn { get; init; }
    public short? PriceMinHours { get; init; }
    public DateTime? PriceConfirmedAt { get; init; }
    public string? StockStatus { get; init; }
    public DateTime? StockConfirmedAt { get; init; }
    public DateTime? ServiceConfirmedAt { get; init; }
    public DateTime? ValidUntil { get; init; }
    public long SourceVersion { get; init; }
}
