using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// A public offer as <c>catalog.v_public_offers</c> lists it (design §12): published, current, of a public branch
/// under its own business. The view has no SKU, quantity, actor or location, so neither has this row.
/// </summary>
public sealed record PublicOfferRow
{
    public Guid Id { get; init; }
    public Guid BranchId { get; init; }
    public Guid CategoryId { get; init; }
    public required string Kind { get; init; }
    public string? Brand { get; init; }
    public string? Model { get; init; }
    public required string Title { get; init; }
    public string? TitleKn { get; init; }
    public required string Attributes { get; init; }
    public string? Description { get; init; }
    public string? DescriptionKn { get; init; }
    public required string PriceType { get; init; }
    public decimal? PriceAmount { get; init; }
    public decimal? PriceMaxAmount { get; init; }
    public required string Currency { get; init; }
    public string? PriceUnit { get; init; }
    public string? PriceUnitKn { get; init; }
    public short? PriceMinHours { get; init; }
    public decimal? MrpAmount { get; init; }
    public DateTime? PriceConfirmedAt { get; init; }
    public string? StockStatus { get; init; }
    public DateTime? StockConfirmedAt { get; init; }
    public DateTime? ServiceDetailsConfirmedAt { get; init; }
    public string? RentalStatus { get; init; }
    public DateOnly? RentalAvailableFrom { get; init; }
    public DateTime? RentalConfirmedAt { get; init; }
    public DateTime? ValidUntil { get; init; }
    public required string Batches { get; init; }
    public required string ManagementStatus { get; init; }
    public DateTime? ManagementChangedAt { get; init; }

    /// <summary>Read by a page only: its position's title (<see cref="PublicOfferStore.MaxSortTitleChars"/>).</summary>
    public string? SortTitle { get; init; }
}

/// <summary>
/// An offer detail's branch block (S-8): from <c>provider.v_public_branches</c>, never a private address.
/// </summary>
public sealed record PublicOfferBranchRow
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public string? NameKn { get; init; }
    public required string BusinessName { get; init; }
    public string? BusinessNameKn { get; init; }
    public required string Slug { get; init; }
    public required string LocationType { get; init; }
    public Guid? LocalityId { get; init; }
    public required string VerificationStatus { get; init; }
}

/// <summary>A page's position (API-21.2): the title in the request's language, then the id.</summary>
public sealed record PublicOfferPosition(string Title, Guid Id);

/// <summary>
/// The reads of the public offer answers (API-21.1's preview, API-21.2, API-21.3), each one statement on one pooled
/// connection, through the public views only (ARC-02.3).
/// </summary>
public sealed class PublicOfferStore(IDbConnectionFactory database)
{
    private const string Columns = """
        offer.offer_id AS id, offer.branch_id AS branchId, offer.category_id AS categoryId, offer.kind, offer.brand,
        offer.model, offer.title, offer.title_kn AS titleKn, offer.attributes::text AS attributes, offer.description,
        offer.description_kn AS descriptionKn, offer.price_type AS priceType, offer.price_amount AS priceAmount,
        offer.price_max_amount AS priceMaxAmount, offer.currency, offer.price_unit AS priceUnit,
        offer.price_unit_kn AS priceUnitKn, offer.price_min_hours AS priceMinHours, offer.mrp_amount AS mrpAmount,
        offer.price_confirmed_at AS priceConfirmedAt, offer.stock_status AS stockStatus,
        offer.stock_confirmed_at AS stockConfirmedAt, offer.service_details_confirmed_at AS serviceDetailsConfirmedAt,
        offer.valid_until AS validUntil, offer.batches::text AS batches, offer.management_status AS managementStatus,
        offer.management_changed_at AS managementChangedAt, offer.rental_status AS rentalStatus,
        offer.rental_available_from AS rentalAvailableFrom, offer.rental_confirmed_at AS rentalConfirmedAt
        """;

    /// <summary>
    /// A page is ordered by the title's first characters only, so a cursor stays bounded: nothing in the database
    /// bounds a platform item's Kannada name (0056 bounds the others to 200).
    /// </summary>
    public const int MaxSortTitleChars = 200;

    // A-21: the title shown in the request's language, compared byte by byte (COLLATE "C"), so every replica and the
    // cursor agree on the order whatever the database's locale. left() counts characters, as the constant does.
    private const string SortTitle = """
        left(CASE WHEN @isKannada THEN coalesce(offer.title_kn, offer.title) ELSE offer.title END,
          @maxSortTitleChars)
          COLLATE "C"
        """;

    private const string IsPublicBranchSql = """
        SELECT EXISTS (SELECT 1 FROM provider.v_public_branches WHERE branch_id = @branchId)
        """;

    private const string PageSql = $"""
        SELECT {Columns}, {SortTitle} AS sortTitle
        FROM catalog.v_public_offers offer
        WHERE offer.branch_id = @branchId
          AND (@afterId::uuid IS NULL
               OR ({SortTitle}, offer.offer_id) > (@afterTitle::text COLLATE "C", @afterId::uuid))
        ORDER BY {SortTitle}, offer.offer_id
        LIMIT @take
        """;

    // An UNMANAGED listing's confirmations are its history (DEC-073 item 4): they count, and order it.
    private const string ManagedSince = $"""
        CASE WHEN offer.management_status = '{BusinessStates.Unmanaged}' THEN '-infinity'
             ELSE coalesce(offer.management_changed_at, '-infinity') END
        """;

    // §12: newest confirmation first; an offer never confirmed comes last. S-9 (security code review C-19): only
    // confirmations after the last management change count, so the previous management's don't order the profile.
    private const string PreviewSql = $"""
        SELECT {Columns}
        FROM catalog.v_public_offers offer
        WHERE offer.branch_id = @branchId
        ORDER BY greatest(
            CASE WHEN offer.price_confirmed_at > {ManagedSince} THEN offer.price_confirmed_at END,
            CASE WHEN offer.stock_confirmed_at > {ManagedSince} THEN offer.stock_confirmed_at END,
            CASE WHEN offer.service_details_confirmed_at > {ManagedSince} THEN offer.service_details_confirmed_at END)
          DESC NULLS LAST, offer.offer_id
        LIMIT @take
        """;

    private const string OfferSql = $"""
        SELECT {Columns} FROM catalog.v_public_offers offer WHERE offer.offer_id = @offerId
        """;

    private const string OffersSql = $"""
        SELECT {Columns} FROM catalog.v_public_offers offer WHERE offer.offer_id = ANY(@offerIds)
        """;

    private const string BranchSql = """
        SELECT branch_id AS id, name, name_kn AS nameKn, business_name AS businessName,
               business_name_kn AS businessNameKn, slug, location_type AS locationType, locality_id AS localityId,
               verification_status AS verificationStatus
        FROM provider.v_public_branches WHERE branch_id = @branchId
        """;

    public async Task<bool> IsPublicBranchAsync(Guid branchId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(IsPublicBranchSql, new { branchId },
            cancellationToken: ct));
    }

    /// <summary>
    /// Up to <paramref name="take"/> offers after <paramref name="after"/>, in the order of their
    /// <see cref="PublicOfferRow.SortTitle"/> and then id.
    /// </summary>
    public async Task<IReadOnlyList<PublicOfferRow>> PageAsync(Guid branchId, bool isKannada,
        PublicOfferPosition? after, int take, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return (await connection.QueryAsync<PublicOfferRow>(new CommandDefinition(PageSql,
            new
            {
                branchId, isKannada, afterTitle = after?.Title, afterId = after?.Id, take,
                maxSortTitleChars = MaxSortTitleChars
            },
            cancellationToken: ct))).ToList();
    }

    public async Task<IReadOnlyList<PublicOfferRow>> PreviewAsync(Guid branchId, int take, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return (await connection.QueryAsync<PublicOfferRow>(new CommandDefinition(PreviewSql,
            new { branchId, take }, cancellationToken: ct))).ToList();
    }

    /// <summary>Those of the offers that are public now (ST-112: a search page's rentals).</summary>
    public async Task<IReadOnlyList<PublicOfferRow>> OffersAsync(IReadOnlyCollection<Guid> offerIds,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return (await connection.QueryAsync<PublicOfferRow>(new CommandDefinition(OffersSql,
            new { offerIds = offerIds.ToArray() }, cancellationToken: ct))).ToList();
    }

    /// <summary>The offer and its branch, read in one snapshot so the two agree.</summary>
    public async Task<(PublicOfferRow Offer, PublicOfferBranchRow Branch)?> OfferAsync(Guid offerId,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var snapshot = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead,
            ct);
        var offer = await connection.QuerySingleOrDefaultAsync<PublicOfferRow>(new CommandDefinition(OfferSql,
            new { offerId }, snapshot, cancellationToken: ct));
        if (offer is null) return null;
        var branch = await connection.QuerySingleAsync<PublicOfferBranchRow>(new CommandDefinition(BranchSql,
            new { branchId = offer.BranchId }, snapshot, cancellationToken: ct));
        await snapshot.CommitAsync(ct);
        return (offer, branch);
    }
}
