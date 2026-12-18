using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// What publishing an offer reads (design §8): the offer as it is or will be stored, its category's rules now (null
/// once the category isn't visible), whether the caller is a draft's creator (S-2), and the moment.
/// <see cref="ExpiredAt"/> is set only for an offer that is EXPIRED now: once republished, its old expiry says
/// nothing about a later pause and publish.
/// </summary>
public sealed record PublishFacts(
    string ItemKind,
    CategoryRules? Rules,
    string PriceType,
    string? StockStatus,
    DateTimeOffset? ValidUntil,
    DateTimeOffset? PriceConfirmedAt,
    DateTimeOffset? ExpiredAt,
    bool IsDraftCreator,
    DateTimeOffset Now);

/// <summary>
/// API-50.8's publish checks (design §8, §23.5; S-2, A-11): every check that fails, so the provider fixes them all at
/// once, as field codes in <c>errors[]</c> of <c>422 invalid_state_transition</c>, as API-40.13 does. The price's
/// own semantics are the table's CHECKs and the field rules, so they can't be broken by then.
/// </summary>
public static class PublishChecks
{
    public const string StockMissing = "stock_missing";
    public const string CategoryNotAvailable = "category_not_available";
    public const string ValidUntilPassed = "valid_until_passed";
    public const string PriceNotRecentlyConfirmed = "price_not_recently_confirmed";
    public const string OwnerRequired = "owner_required";

    public static IReadOnlyList<FieldError> ErrorsOf(PublishFacts facts)
    {
        var errors = new List<FieldError>();
        // S-2: a draft's creator prepares offers; only the business's OWNER or its staff put them in front of people.
        if (facts.IsDraftCreator)
            errors.Add(new FieldError("status", OwnerRequired, "Only the business's owner or staff can publish."));
        if (OfferRules.CategoryRefusal(facts.Rules) is not null)
            errors.Add(new FieldError("categoryId", CategoryNotAvailable, "This category doesn't take offers now."));
        else if (!OfferRules.IsPriceTypeAllowed(facts.PriceType, facts.ItemKind, facts.Rules!))
            errors.Add(new FieldError("priceType", CatalogErrors.PriceTypeNotAllowed,
                "This price type isn't allowed for this category any more."));
        if (IsStockMissing(facts))
            errors.Add(new FieldError("stockStatus", StockMissing, "Say whether it is in stock (Unknown is allowed)."));
        if (facts.ValidUntil is { } validUntil && validUntil <= facts.Now)
            errors.Add(new FieldError("validUntil", ValidUntilPassed, "The end date has passed. Set a new one."));
        if (facts.ExpiredAt is { } expiredAt && !(facts.PriceConfirmedAt > expiredAt))
            errors.Add(new FieldError("price", PriceNotRecentlyConfirmed,
                "Confirm the price again before publishing an expired offer."));
        return errors;
    }

    /// <summary>
    /// Owner Q8: a product of a stock-tracked category needs a stock status (UNKNOWN is an answer). A category that
    /// is no longer visible is refused above, so its stock rule isn't asked.
    /// </summary>
    public static bool IsStockMissing(PublishFacts facts) =>
        facts.ItemKind == ItemKinds.Product && facts.Rules?.IsStockTracked == true && facts.StockStatus is null;
}
