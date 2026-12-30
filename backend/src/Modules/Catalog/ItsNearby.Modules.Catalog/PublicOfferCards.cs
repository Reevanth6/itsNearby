using System.Text.Json;
using System.Text.Json.Serialization;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// <c>OfferDetailDto</c> (API-21.3; design §12): the card, the texts in both languages, the attributes, the class
/// batches, the MRP of a product (owner Q17), when a service's details were confirmed, and the branch block (S-8). An
/// allowlist with a contract test listing its fields (ARC-02.5); no price history (P1).
/// </summary>
public sealed record OfferDetailDto(
    Guid Id,
    string Title,
    Guid CategoryId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Brand,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Model,
    OfferDetailPrice Price,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OfferCardStock? Stock,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ValidUntil,
    IReadOnlyList<object> Images,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DescriptionKn,
    IReadOnlyDictionary<string, JsonElement> Attributes,
    IReadOnlyList<OfferBatchDto> Batches,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OfferServiceDetails? ServiceDetails,
    OfferBranchSummary Branch)
{
    /// <summary>
    /// The words of its page's address (<see cref="OfferSlug"/>), the same in both languages; absent when the English
    /// title gives none, and the address is then the id alone.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Slug { get; init; }

    /// <summary>Whether a rental can be had now (ST-111); absent outside the rental categories.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RentalAvailabilityDto? Availability { get; init; }

    /// <summary>Who can stay and what is included, of a room (ST-114); absent outside the stays.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StayDto? Stay { get; init; }
}

/// <summary>The card's price with a product's MRP (owner Q17: on the detail only).</summary>
public sealed record OfferDetailPrice(
    string Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? MaxAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Unit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MinHours,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Mrp,
    string Currency,
    DateTimeOffset? ConfirmedAt,
    string Freshness);

/// <summary>When a service's details were last confirmed, in the public vocabulary.</summary>
public sealed record OfferServiceDetails(DateTimeOffset? ConfirmedAt, string Freshness);

/// <summary>
/// The offer's branch (S-8): its public names, slug, location type and the profile's locality, never an address, a
/// point or a distance (LOC-05). API-21.2 and API-21.3 take no <c>lat</c>/<c>lon</c>.
/// </summary>
public sealed record OfferBranchSummary(
    Guid Id,
    string Name,
    string Slug,
    string LocationType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LocalityName,
    bool IsVerifiedProvider);

/// <summary>
/// The public offer answers (design §12): API-21.1's preview (<see cref="IOfferCardSource"/>), API-21.2's page and
/// API-21.3's detail, built from the public views with the category's freshness windows. Freshness is search's rule
/// (INV-06, <see cref="OfferFreshness.PublicStateOf"/>): a business that isn't MANAGED reads STALE, and a confirmation
/// made before its last management change counts as none (S-9). Stateless, so a singleton.
/// </summary>
public sealed class PublicOfferCards(PublicOfferStore store, ICategoryRuleSource rules,
    ISearchVocabularySource vocabulary, IClock clock) : IOfferCardSource
{
    public const string Kannada = "kn";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<OfferCard>> PreviewAsync(Guid branchId, string locale, CancellationToken ct)
    {
        var rows = await store.PreviewAsync(branchId, IOfferCardSource.PreviewSize, ct);
        if (rows.Count == 0) return [];
        var reading = new Reading(await rules.GetAsync(ct), clock.UtcNow, locale);
        return rows.Select(reading.CardOf).ToList();
    }

    public async Task<OfferCard?> CardAsync(Guid offerId, string locale, CancellationToken ct) =>
        await store.OfferAsync(offerId, ct) is var (offer, _)
            ? new Reading(await rules.GetAsync(ct), clock.UtcNow, locale).CardOf(offer)
            : null;

    /// <summary>API-21.2's page: <paramref name="take"/> cards and the next page's position, if there is one.</summary>
    public async Task<(IReadOnlyList<OfferCard> Cards, PublicOfferPosition? Next)> PageAsync(Guid branchId,
        string locale, PublicOfferPosition? after, int take, CancellationToken ct)
    {
        var rows = await store.PageAsync(branchId, locale == Kannada, after, take + 1, ct);
        var page = rows.Take(take).ToList();
        var reading = new Reading(await rules.GetAsync(ct), clock.UtcNow, locale);
        var next = rows.Count > take ? new PublicOfferPosition(page[^1].SortTitle!, page[^1].Id) : null;
        return (page.Select(reading.CardOf).ToList(), next);
    }

    /// <summary>API-21.3: null for an offer <c>v_public_offers</c> doesn't list.</summary>
    public async Task<OfferDetailDto?> DetailAsync(Guid offerId, string locale, CancellationToken ct)
    {
        if (await store.OfferAsync(offerId, ct) is not var (offer, branch)) return null;
        var reading = new Reading(await rules.GetAsync(ct), clock.UtcNow, locale);
        var card = reading.CardOf(offer);
        var isProduct = offer.Kind == ItemKinds.Product;
        return new OfferDetailDto(card.Id, card.Title, card.CategoryId, card.Brand, card.Model,
            new OfferDetailPrice(card.Price.Type, card.Price.Amount, card.Price.MaxAmount, card.Price.Unit,
                card.Price.MinHours, isProduct ? offer.MrpAmount : null, card.Price.Currency, card.Price.ConfirmedAt,
                card.Price.Freshness),
            card.Stock, card.ValidUntil, card.Images, offer.Description, offer.DescriptionKn,
            AttributesOf(offer.Attributes), JsonSerializer.Deserialize<List<OfferBatchDto>>(offer.Batches, Json)!,
            offer.Kind == ItemKinds.Service ? reading.ServiceDetailsOf(offer) : null,
            await BranchOf(branch, locale, ct))
        {
            Slug = card.Slug,
            Availability = card.Availability,
            Stay = card.Stay
        };
    }

    /// <summary>The title shown in the request's language (A-21), which a page is ordered by.</summary>
    public static string TitleOf(PublicOfferRow offer, string locale) =>
        locale == Kannada ? offer.TitleKn ?? offer.Title : offer.Title;

    private async Task<OfferBranchSummary> BranchOf(PublicOfferBranchRow branch, string locale, CancellationToken ct)
    {
        var name = BranchNames.Combine(branch.BusinessName, branch.Name, BranchNames.CardJoiner);
        if (locale == Kannada)
            name = BranchNames.CombineAny(branch.BusinessNameKn, branch.NameKn, BranchNames.CardJoiner) ?? name;
        return new OfferBranchSummary(branch.Id, name, branch.Slug, branch.LocationType,
            LocalityNameOf(branch.LocalityId, await vocabulary.GetAsync(ct), locale),
            branch.VerificationStatus == BusinessStates.Verified);
    }

    internal static string? LocalityNameOf(Guid? localityId, SearchVocabulary vocabulary, string locale)
    {
        var locality = vocabulary.Localities.FirstOrDefault(candidate => candidate.Id == localityId);
        if (locality is null) return null;
        return locale == Kannada ? locality.NameKn ?? locality.NameEn : locality.NameEn;
    }

    private static IReadOnlyDictionary<string, JsonElement> AttributesOf(string attributes)
    {
        using var document = JsonDocument.Parse(attributes);
        return document.RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.Clone(), StringComparer.Ordinal);
    }

    /// <summary>One answer's rules, moment and language; internal for its unit tests.</summary>
    internal sealed record Reading(CategoryRuleBook Rules, DateTimeOffset Now, string Locale)
    {
        public OfferCard CardOf(PublicOfferRow offer)
        {
            var windows = WindowsOf(offer);
            var unit = Locale == Kannada ? offer.PriceUnitKn ?? offer.PriceUnit : offer.PriceUnit;
            // AC-CAT-02: a QUOTE has no amount, range, unit or minimum hours; 0056's ck_price_semantics,
            // ck_unit_needs_amount and ck_min_hours_hourly hold that for every row, so the card copies them.
            var price = new OfferCardPrice(offer.PriceType, offer.PriceAmount, offer.PriceMaxAmount, unit,
                offer.PriceMinHours, offer.Currency, Counted(offer, offer.PriceConfirmedAt),
                FreshnessOf(offer, offer.PriceConfirmedAt, windows.PriceFreshFor));
            return new OfferCard(offer.Id, TitleOf(offer, Locale), offer.CategoryId, offer.Brand, offer.Model,
                price, StockOf(offer, windows), Utc(offer.ValidUntil), [])
            {
                Slug = OfferSlug.Of(offer.Title),
                Availability = AvailabilityOf(offer),
                Stay = StayOf(offer)
            };
        }

        public OfferServiceDetails ServiceDetailsOf(PublicOfferRow offer) =>
            new(Counted(offer, offer.ServiceDetailsConfirmedAt),
                FreshnessOf(offer, offer.ServiceDetailsConfirmedAt, WindowsOf(offer).ServiceDetailsFreshFor));

        /// <summary>
        /// DEC-086: a rental's availability; one of a business that isn't MANAGED, or said before its current
        /// management, reads as not confirmed (S-9).
        /// </summary>
        public RentalAvailabilityDto? AvailabilityOf(PublicOfferRow offer)
        {
            var rules = Rules.Find(offer.CategoryId);
            if (!RentalRules.IsRental(rules)) return null;
            var confirmedAt = IsManaged(offer) ? Counted(offer, offer.RentalConfirmedAt) : null;
            var fact = new RentalFact(offer.RentalStatus, offer.RentalAvailableFrom, confirmedAt);
            return RentalAvailability.StateOf(fact, rules.Freshness.AvailabilityFreshFor, Now);
        }

        public StayDto? StayOf(PublicOfferRow offer) => StayRules.Of(Rules.Find(offer.CategoryId), offer.Attributes);

        // V2-LIF-03.1, S-9: no stock for a business that isn't MANAGED, nor for a service.
        private OfferCardStock? StockOf(PublicOfferRow offer, CategoryFreshness windows) =>
            offer.Kind == ItemKinds.Product && offer.StockStatus is { } status && IsManaged(offer)
                ? new OfferCardStock(status, Counted(offer, offer.StockConfirmedAt),
                    FreshnessOf(offer, offer.StockConfirmedAt, windows.StockFreshFor))
                : null;

        private CategoryFreshness WindowsOf(PublicOfferRow offer) =>
            Rules.Find(offer.CategoryId)?.Freshness ?? Rules.DefaultFreshness;

        // The counted confirmation, so a confirmation made at the management change itself reads as none here, as in
        // the search documents (ST-060 slice 3's offer source).
        private string FreshnessOf(PublicOfferRow offer, DateTime? confirmedAt, TimeSpan window) =>
            OfferFreshness.LabelOf(OfferFreshness.PublicStateOf(new FreshnessFact(Counted(offer, confirmedAt), window,
                IsManaged(offer), Utc(offer.ManagementChangedAt), Utc(offer.ValidUntil)), Now));

        private static bool IsManaged(PublicOfferRow offer) => offer.ManagementStatus == BusinessStates.Managed;

        // S-9: a confirmation at or before the last management change isn't the current management's word. While
        // nobody manages the business it is history, always STALE: "Last confirmed price ({date})" (DEC-073 item 4).
        private static DateTimeOffset? Counted(PublicOfferRow offer, DateTime? confirmedAt) =>
            confirmedAt is { } at && (offer.ManagementStatus == BusinessStates.Unmanaged
                                      || offer.ManagementChangedAt is not { } since || at > since) ? Utc(at) : null;
    }

    private static DateTimeOffset? Utc(DateTime? timestamp) => timestamp is { } value
        ? new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc), TimeSpan.Zero)
        : null;
}
