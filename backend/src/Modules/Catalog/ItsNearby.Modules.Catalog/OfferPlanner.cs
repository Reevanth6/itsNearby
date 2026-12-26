using System.Text.Json;
using System.Text.Json.Nodes;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// What one create or PATCH asks, after its fields passed on their own (<see cref="OfferFieldRules"/>).
/// </summary>
/// <param name="Input">The body, texts as stored.</param>
/// <param name="Batches">The batches sent, read; null when the body has none.</param>
/// <param name="Current">The offer as it is, locked; null for a create.</param>
public sealed record OfferRequest(OfferInput Input, IReadOnlyList<OfferBatchDto>? Batches, OfferRow? Current)
{
    /// <summary>
    /// The item <c>catalogItemId</c> names, already read and locked by a copy with all its items in one statement
    /// (design §23.12, no N+1 under two branch locks), so it is the item used; null to read it here.
    /// </summary>
    public ItemRow? LockedItem { get; init; }
}

/// <summary>
/// The item an offer will point at (design §9.1, §9.4): one that exists, or one to find or create by its identity
/// key, with the name the offer keeps as its title override when the found item's name differs.
/// </summary>
public sealed record ItemChoice(ItemRow? Existing, NewItem? ToFindOrCreate, string? Name, string? NameKn);

/// <summary>What a write will store: the item, the offer's values, and which facts it states.</summary>
public sealed record OfferPlan(ItemChoice Item, OfferValues Values, Confirmations Confirmations);

/// <summary>
/// Merges a create or a PATCH onto the offer as it is and checks the whole against its category (design §4–§6, §9,
/// §11), in the write's transaction, so it decides on the locked rows. The item is chosen here but found or created
/// by the caller, after the limits.
/// </summary>
public sealed class OfferPlanner(CatalogOptions options, IIdGenerator ids)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>For the offer's branch, locked: a copy's is the one it goes to.</summary>
    public async Task<Result<OfferPlan>> PlanAsync(OfferWrite write, CatalogBranch branch, OfferRequest request,
        CategoryRuleBook book, CancellationToken ct)
    {
        var businessId = branch.BusinessId;
        var check = new FieldCheck(options, write.Now);
        var target = await ItemTargetAsync(write, businessId, request, check, ct);
        if (!target.IsSuccess) return Result<OfferPlan>.Fail(target.Error);
        var rules = book.Find(target.Value.CategoryId);
        if (OfferRules.CategoryRefusal(rules) is { } refusal) return Result<OfferPlan>.Fail(refusal);
        var (choice, identityAttributes) = ChooseItem(target.Value, rules!, businessId, check);
        var offerAttributes = AttributeRules.Check(request.Input.Attributes.Or(AttributesOf(request.Current)),
            AttributeOwner.Offer, rules!, check);
        AttributeRules.CheckRequired(identityAttributes, offerAttributes, rules!, check);
        var price = PriceOf(request);
        var facts = new OfferFacts(target.Value.Kind, price, request.Input.StockStatus.Or(request.Current?.StockStatus),
            request.Input.StockQuantity.Or(request.Current?.StockQuantity), BatchesOf(request));
        OfferRules.Check(facts, rules!, check);
        RentalRules.Check(price, offerAttributes, rules!, check);
        StayRules.Check(offerAttributes, branch.LocationType, check);
        if (check.Errors.Count > 0) return Result<OfferPlan>.Fail(CatalogErrors.Invalid(check.Errors));
        if (!OfferRules.IsPriceTypeAllowed(price.Type!, target.Value.Kind, rules!))
            return Result<OfferPlan>.Fail(CatalogErrors.PriceTypeRefused);
        var values = ValuesOf(request, facts, offerAttributes, choice);
        return Result<OfferPlan>.Ok(new OfferPlan(choice, values, ConfirmationsOf(request, facts)));
    }

    /// <summary>An item, before its rules are known: an existing one, or the identity a new one would have.</summary>
    private sealed record ItemTarget(ItemRow? Existing, Guid CategoryId, string Kind, NewItemInput? Draft = null,
        JsonElement? DraftAttributes = null);

    private static async Task<Result<ItemTarget>> ItemTargetAsync(OfferWrite write, Guid businessId,
        OfferRequest request, FieldCheck check, CancellationToken ct)
    {
        var input = request.Input;
        var current = request.Current?.Item;
        if (input.CatalogItemId is { IsSet: true, Value: { } itemId })
            return request.LockedItem is { } locked
                ? Result<ItemTarget>.Ok(new ItemTarget(locked, locked.CategoryId, locked.Kind))
                : await UsableItemAsync(write, businessId, itemId, current, check, ct);
        if (input.NewItem is { } draft) return DraftTarget(draft, current, check);
        return Result<ItemTarget>.Ok(new ItemTarget(current, current!.CategoryId, current.Kind));
    }

    /// <summary>
    /// An item named by id: this business's own or a platform item, else the same 404 as a missing one (S-1), checked
    /// before any 409 can name it. A PATCH can't change the offer's kind (§9.4).
    /// </summary>
    private static async Task<Result<ItemTarget>> UsableItemAsync(OfferWrite write, Guid businessId, Guid itemId,
        ItemRow? current, FieldCheck check, CancellationToken ct)
    {
        var item = await OfferRows.UsableItemAsync(write.Connection, write.Transaction, itemId, businessId, ct);
        if (item is null) return Result<ItemTarget>.Fail(CatalogErrors.NotFound);
        if (current is not null && item.Kind != current.Kind) check.Fail("catalogItemId", FieldCodes.KindNotAllowed);
        return Result<ItemTarget>.Ok(new ItemTarget(item, item.CategoryId, item.Kind));
    }

    /// <summary>
    /// A new item's identity: what was sent, over the current item's in a PATCH (§9.4). The GTIN is never carried
    /// over: a barcode names one product, so an item with another identity has none unless one is sent; the same
    /// identity finds the current item, barcode and all (security ST-053 S-115).
    /// </summary>
    private static Result<ItemTarget> DraftTarget(NewItemInput draft, ItemRow? current, FieldCheck check)
    {
        if (current is not null && draft.Kind is { IsSet: true } kind && kind.Value != current.Kind)
            check.Fail("newItem.kind", FieldCodes.ReadOnly);
        var categoryId = draft.CategoryId.Or(current?.CategoryId);
        var itemKind = current?.Kind ?? draft.Kind.Value;
        var name = draft.Name.Or(current?.CanonicalName);
        if (categoryId is null) check.Fail("newItem.categoryId", FieldCodes.Required);
        if (itemKind is null) check.Fail("newItem.kind", FieldCodes.Required);
        if (name is null) check.Fail("newItem.name", FieldCodes.Required);
        if (categoryId is null || itemKind is null || name is null)
            return Result<ItemTarget>.Fail(CatalogErrors.Invalid(check.Errors));
        var merged = draft with
        {
            Name = Field<string?>.Sent(name),
            NameKn = draft.NameKn.IsSet ? draft.NameKn : Field<string?>.Sent(current?.CanonicalNameKn),
            Brand = draft.Brand.IsSet ? draft.Brand : Field<string?>.Sent(current?.Brand),
            Model = draft.Model.IsSet ? draft.Model : Field<string?>.Sent(current?.Model)
        };
        var attributes = draft.Attributes.IsSet ? draft.Attributes.Value : ParsedElement(current?.Attributes);
        return Result<ItemTarget>.Ok(new ItemTarget(null, categoryId.Value, itemKind, merged, attributes));
    }

    /// <summary>
    /// The item to point at, with its identity attributes (checked against the category for a new one).
    /// </summary>
    private (ItemChoice Choice, JsonObject IdentityAttributes) ChooseItem(ItemTarget target, CategoryRules rules,
        Guid businessId, FieldCheck check)
    {
        if (target.Draft is not { } draft)
            return (new ItemChoice(target.Existing, null, null, null), ParsedObject(target.Existing!.Attributes));
        if (rules.Kind != CategoryKinds.Mixed && rules.Kind != target.Kind)
            check.Fail("newItem.kind", FieldCodes.KindNotAllowed);
        var identity = AttributeRules.Check(target.DraftAttributes, AttributeOwner.Item, rules, check);
        var parts = new ItemIdentityParts(target.CategoryId, target.Kind, draft.Name.Value!, draft.Brand.Value,
            draft.Model.Value, identity.ToDictionary(pair => pair.Key, pair => pair.Value!.ToString()));
        var item = new NewItem(ids.NewId(), businessId, parts, draft.NameKn.Value, draft.Gtin.Value,
            identity.ToJsonString(), ItemIdentity.KeyOf(parts));
        return (new ItemChoice(null, item, draft.Name.Value, draft.NameKn.Value), identity);
    }

    private static OfferPrice PriceOf(OfferRequest request)
    {
        var input = request.Input;
        var current = request.Current?.Price;
        return new OfferPrice(input.PriceType.Or(current?.Type), input.PriceAmount.Or(current?.Amount),
            input.PriceMaxAmount.Or(current?.MaxAmount), input.PriceUnit.Or(current?.Unit),
            input.PriceUnitKn.Or(current?.UnitKn), input.PriceMinHours.Or(current?.MinHours),
            input.MrpAmount.Or(current?.Mrp));
    }

    private static IReadOnlyList<OfferBatchDto> BatchesOf(OfferRequest request) =>
        request.Input.Batches.IsSet
            ? request.Batches ?? []
            : request.Current is { } current ? JsonSerializer.Deserialize<List<OfferBatchDto>>(current.Batches, Json)!
            : [];

    private static OfferValues ValuesOf(OfferRequest request, OfferFacts facts, JsonObject offerAttributes,
        ItemChoice choice)
    {
        var input = request.Input;
        var current = request.Current;
        return new OfferValues(choice.Existing?.Id ?? Guid.Empty, input.TitleOverride.Or(current?.TitleOverride),
            input.TitleOverrideKn.Or(current?.TitleOverrideKn), input.Description.Or(current?.Description),
            input.DescriptionKn.Or(current?.DescriptionKn), input.Sku.Or(current?.Sku), facts.Price,
            facts.StockStatus, facts.StockQuantity, offerAttributes.ToJsonString(),
            JsonSerializer.Serialize(facts.Batches, Json), input.ValidUntil.Or(ValidUntilOf(current)));
    }

    /// <summary>
    /// Design §4, §5, §7: a write that states a fact sets its confirmation; the price's history says SET on a create,
    /// CHANGED when a value differs, RECONFIRMED when none does.
    /// </summary>
    private static Confirmations ConfirmationsOf(OfferRequest request, OfferFacts facts)
    {
        var input = request.Input;
        var priceChange = request.Current is not { } current ? OfferWrites.PriceSet
            : !input.StatesPrice ? null
            : current.Price == facts.Price ? OfferWrites.PriceReconfirmed
            : OfferWrites.PriceChanged;
        return new Confirmations(priceChange, input.StatesStock && facts.StockStatus is not null,
            input.StatesServiceDetails && facts.ItemKind == ItemKinds.Service);
    }

    private static JsonElement? AttributesOf(OfferRow? current) => ParsedElement(current?.Attributes);

    private static JsonElement? ParsedElement(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<JsonElement>(json);

    private static JsonObject ParsedObject(string json) => JsonNode.Parse(json)!.AsObject();

    private static DateTimeOffset? ValidUntilOf(OfferRow? current) => current?.ValidUntil is { } until
        ? new DateTimeOffset(DateTime.SpecifyKind(until, DateTimeKind.Utc), TimeSpan.Zero)
        : null;
}
