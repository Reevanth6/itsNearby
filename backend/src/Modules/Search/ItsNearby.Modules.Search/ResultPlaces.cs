using ItsNearby.Modules.Search.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Where a result stands (DEC-114, ST-060 design §23.18): the places come in this order, and scores are compared only
/// inside one. A cursor holds a place, so a change of what one means raises the cursor's version
/// (<see cref="SearchTokens"/>).
/// </summary>
internal enum ResultPlace
{
    /// <summary>A shop within the radius, when shops are asked for (DEC-110).</summary>
    Shop,

    /// <summary>A business that only comes to you, when shops are asked for (DEC-110).</summary>
    VisitingBusiness,

    /// <summary>An offer that names what was asked for.</summary>
    NamedOffer,

    /// <summary>A business or service of the kind asked for.</summary>
    Business,

    /// <summary>
    /// An offer in a category the words name; when they name none, one with the words anywhere in its text.
    /// </summary>
    RelatedOffer,

    /// <summary>The other offers and businesses: in no category named, or only resembling the words.</summary>
    LooselyRelated,

    /// <summary>A business that may sell it, unconfirmed: always last (SRCH-01.1).</summary>
    MaySell
}

/// <summary>
/// Which kind and place each document of one search takes (01 §3.3, D002, DEC-110, DEC-114), from the text, the
/// categories and the document's kind alone. <see cref="SearchSql.CandidatesSql"/> orders its cut by the same places;
/// a test puts the same documents through both.
/// </summary>
internal sealed record ResultPlaces
{
    /// <summary>Something was typed. In a browse nothing was, and every offer is what was asked for.</summary>
    public bool HasWords { get; init; }

    /// <summary>The categories the words name, with those below them.</summary>
    public IReadOnlySet<Guid> NamedCategoryIds { get; init; } = new HashSet<Guid>();

    /// <summary>A business that matches only by its category may sell it, unconfirmed.</summary>
    public bool HasPotentialSellers { get; init; }

    /// <summary>Shops come first, then the businesses that only come to you, then offers (DEC-110).</summary>
    public bool ListsShops { get; init; }

    /// <summary>
    /// Sorted by the lowest price, offers keep one place, so that a quote never stands before a price (01 §3.5).
    /// </summary>
    public bool ComparesPrices { get; init; }

    public static ResultPlaces Of(SearchPlan plan) => new()
    {
        HasWords = plan.Keywords.Count > 0,
        NamedCategoryIds = plan.Categories.Select(category => category.Id).ToHashSet(),
        HasPotentialSellers = plan.HasPotentialSellers,
        ListsShops = plan.ListsShops,
        ComparesPrices = plan.ComparesPrices
    };

    /// <summary>
    /// 01 §3.3: an offer is an EXACT_OFFER. A branch is a POTENTIAL_SELLER when a product is searched and only its
    /// categories matched (it may sell it, unconfirmed); otherwise a PROVIDER (a service, or its name was searched).
    /// </summary>
    public ResultKind KindOf(SearchCandidate candidate)
    {
        if (candidate.DocKind == DocKinds.Offer) return ResultKind.ExactOffer;
        return HasPotentialSellers && !candidate.MatchesTitle ? ResultKind.PotentialSeller : ResultKind.Provider;
    }

    /// <summary>
    /// The same rule stands in SQL, for the cut: change <see cref="SearchSql.Place"/> with it.
    /// <c>ResultPlaceSearchTests</c> compares the two.
    /// </summary>
    public ResultPlace PlaceOf(SearchCandidate candidate) => KindOf(candidate) switch
    {
        ResultKind.ExactOffer => PlaceOfOffer(candidate),
        ResultKind.Provider => PlaceOfProvider(candidate),
        _ => ResultPlace.MaySell
    };

    /// <summary>
    /// The word that named a category the offer is in counts as being in its title: "havells fan" names a "Havells
    /// Festiva" filed under Fans. A category's word alone doesn't ("plumber" and a tap fitting).
    /// </summary>
    private ResultPlace PlaceOfOffer(SearchCandidate offer)
    {
        if (!HasWords || ComparesPrices || offer.MatchesTitle) return ResultPlace.NamedOffer;
        if (NamedCategoryIds.Count == 0)
            return offer.MatchesText ? ResultPlace.RelatedOffer : ResultPlace.LooselyRelated;
        if (!IsInNamedCategory(offer)) return ResultPlace.LooselyRelated;
        return offer.MatchesOtherWords ? ResultPlace.NamedOffer : ResultPlace.RelatedOffer;
    }

    /// <summary>
    /// A business searched for by its name is what was asked for, in whatever category, when a word of the name isn't
    /// just a category's: "Ravi Electricals", but not every shop called "… pipes" for "pipe".
    /// </summary>
    private ResultPlace PlaceOfProvider(SearchCandidate provider)
    {
        if (ListsShops) return provider.HasPremisesNearby ? ResultPlace.Shop : ResultPlace.VisitingBusiness;
        return NamedCategoryIds.Count == 0 || IsInNamedCategory(provider)
               || (provider.MatchesTitle && provider.MatchesOtherWords)
            ? ResultPlace.Business
            : ResultPlace.LooselyRelated;
    }

    private bool IsInNamedCategory(SearchCandidate candidate) => candidate.CategoryIds.Any(NamedCategoryIds.Contains);
}
