using ItsNearby.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Search;

/// <summary>The kinds of search document (03 §3.13 <c>doc_kind</c>).</summary>
public static class DocKinds
{
    public const string Offer = "OFFER";
    public const string Branch = "BRANCH";
}

/// <summary>
/// The <c>search_documents</c> values the search compares against (03 §3.13 CHECK constraints), in C# and in its SQL.
/// </summary>
public static class SearchDocumentValues
{
    public const string ServiceAreaOnly = "SERVICE_AREA_ONLY";
    public const string Managed = "MANAGED";
    public const string FixedPrice = "FIXED";
    public const string StartingAtPrice = "STARTING_AT";
    public const string HourlyPrice = "HOURLY";
    public const string QuotePrice = "QUOTE";
    public const string InStock = "IN_STOCK";
    public const string LowStock = "LOW_STOCK";

    public static readonly IReadOnlyList<string> PriceTypes = [FixedPrice, StartingAtPrice, HourlyPrice, QuotePrice];

    /// <summary>Price types with an amount to compare: the price filter and the PRICE_LOW sort (01 §3.5).</summary>
    public static readonly IReadOnlyList<string> ComparablePriceTypes = [FixedPrice, StartingAtPrice];

    /// <summary>Stock that counts as available when fresh (03 §4.7 <c>availabilityConfirmed</c>).</summary>
    public static readonly IReadOnlyList<string> AvailableStockStatuses = [InStock, LowStock];
}

/// <summary>One search document: its kind and id (the offer's or the branch's id).</summary>
public readonly record struct SearchDocumentKey(string DocKind, Guid Id);

/// <summary>The transaction the indexer reads and writes in: a delivery's or a job's (ARC-04.4, ARC-04.6).</summary>
public sealed record IndexingTransaction(NpgsqlConnection Connection, NpgsqlTransaction Transaction);

/// <summary>
/// Where one kind of search document comes from (DEC-018): ST-051 adds the branch source and ST-060 the offer source.
/// A source reads its module's data through its <c>v_public_*</c> views (ARC-02.3), in the indexing transaction, and
/// returns facts; the indexer builds the search columns from them (07 SD-1..7). Sources are singletons, so they must
/// be thread-safe.
/// </summary>
public interface ISearchDocumentSource
{
    /// <summary><see cref="DocKinds.Offer"/> or <see cref="DocKinds.Branch"/>; one source per kind.</summary>
    string DocKind { get; }

    /// <summary>The outbox events that change this source's documents (for example <c>OfferingChanged</c>).</summary>
    IReadOnlySet<string> EventTypes { get; }

    /// <summary>
    /// The documents, of any kind, that an event changes: a branch's update also changes its offers' documents. The
    /// delivery rewrites them all in one transaction, so at most
    /// <see cref="SearchIndexingOptions.MaxDocumentsPerEvent"/> across all sources (CS-42, CS-45); above that the
    /// delivery fails. A source whose events can change more (a business with many offers) returns none for that
    /// event and queues batched jobs instead, as <see cref="CategoryReindexJob"/> does.
    /// </summary>
    Task<IReadOnlyCollection<SearchDocumentKey>> DocumentsChangedByAsync(IntegrationEvent changeEvent,
        IndexingTransaction transaction, CancellationToken ct);

    /// <summary>
    /// The current facts of these documents. A document that no longer exists is left out, and the indexer deletes
    /// it. Only the ids asked for.
    /// </summary>
    Task<IReadOnlyList<SearchDocumentFacts>> LoadAsync(IReadOnlyCollection<Guid> documentIds,
        IndexingTransaction transaction, CancellationToken ct);

    /// <summary>
    /// For a rebuild: up to <paramref name="limit"/> document ids after <paramref name="afterId"/>, in Postgres uuid
    /// order (<c>ORDER BY id</c>; <see cref="UuidOrder"/> in memory).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListIdsAsync(Guid afterId, int limit, IndexingTransaction transaction,
        CancellationToken ct);
}

/// <summary>
/// What a source knows about one document (03 §3.13 with the 07 §3.8 delta). The indexer derives the rest: the text
/// columns (tsv, trigram_text), the geohash cells, the coverage area and is_searchable.
/// </summary>
public sealed record SearchDocumentFacts
{
    public required Guid Id { get; init; }
    public required Guid BranchId { get; init; }
    public required Guid BusinessId { get; init; }
    public Guid? CatalogItemId { get; init; }

    /// <summary>Their names and aliases are the document's B-weight text (07 SD-5).</summary>
    public required IReadOnlyList<Guid> CategoryIds { get; init; }

    public required string RegionCode { get; init; }
    public required string LocationType { get; init; }

    /// <summary>
    /// The storefront point (07 SD-2): STOREFRONT and HYBRID only. Never a service-area provider's base (LOC-05.1):
    /// the table refuses a point on a SERVICE_AREA_ONLY document.
    /// </summary>
    public GeoPoint? PublicPoint { get; init; }

    /// <summary>
    /// The service area as a GeoJSON Polygon or MultiPolygon, already generalised and clipped to the region by the
    /// source (07 SD-3, LOC-05.1).
    /// </summary>
    public string? CoverageGeoJson { get; init; }

    public required string Title { get; init; }
    public string? TitleKn { get; init; }

    /// <summary>
    /// DB-00.13, 07 SD-5: the Kannada title in Latin letters ("ನಲ್ಲಿ ರಿಪೇರಿ" is "nalli ripeeri"), so a query typed in
    /// Latin letters finds a title written in Kannada. Derived by the indexer, not loaded.
    /// </summary>
    public string? TitleTransliterated => TitleKn is null ? null : KannadaTransliterator.ToLatin(TitleKn);

    public string? Brand { get; init; }
    public string? Model { get; init; }
    public string? IdentityKey { get; init; }

    /// <summary>C-weight text (07 SD-5): searched, not stored.</summary>
    public string? Description { get; init; }

    /// <summary>C-weight text (07 SD-5): the attribute values, space-separated; searched, not stored.</summary>
    public string? AttributesText { get; init; }

    public string? PriceType { get; init; }
    public decimal? PriceAmount { get; init; }

    /// <summary>
    /// A STARTING_AT range's upper end ("₹299–₹999", 01 §5.2): card only, never filtered or sorted on.
    /// </summary>
    public decimal? PriceMaxAmount { get; init; }

    /// <summary>The provider's free-text unit ("month", 08 G-1) and its Kannada: card only.</summary>
    public string? PriceUnit { get; init; }

    public string? PriceUnitKn { get; init; }

    /// <summary>An HOURLY price's minimum hours (01 §5.2, A-12): card only.</summary>
    public short? PriceMinHours { get; init; }

    public DateTimeOffset? PriceConfirmedAt { get; init; }
    public string? StockStatus { get; init; }
    public DateTimeOffset? StockConfirmedAt { get; init; }
    public DateTimeOffset? ServiceConfirmedAt { get; init; }
    public DateTimeOffset? ValidUntil { get; init; }
    public required bool IsVerifiedProvider { get; init; }
    public decimal? RatingAvg { get; init; }
    public int ReviewCount { get; init; }
    public required string ManagementStatus { get; init; }
    public required string OperationalStatus { get; init; }
    public float QualityScore { get; init; }

    /// <summary>
    /// 03 §3.13: the offer (for an OFFER document), its branch and its business are all PUBLISHED. The indexer adds
    /// the operational status and expiry.
    /// </summary>
    public required bool IsPublished { get; init; }

    /// <summary>Increases with every change to the source data (07 SD-7).</summary>
    public required long SourceVersion { get; init; }
}
