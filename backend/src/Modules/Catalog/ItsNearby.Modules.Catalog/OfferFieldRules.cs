using System.Text.RegularExpressions;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>Where a field check reports, and the moment and limits it checks against.</summary>
public sealed class FieldCheck(CatalogOptions options, DateTimeOffset now)
{
    public List<FieldError> Errors { get; } = [];
    public CatalogOptions Options => options;
    public DateTimeOffset Now => now;

    public void Fail(string field, string code) => Errors.Add(new FieldError(field, code, MessageOf(code)));

    /// <summary>A text field's value as stored, or the value unchanged when it fails (its error is recorded).</summary>
    public Field<string?> Text(Field<string?> field, TextRule rule)
    {
        if (field is not { IsSet: true, Value: { } text }) return field;
        var normalised = OfferTexts.Normalised(text);
        if (OfferTexts.CodeOf(normalised, rule) is { } code) Fail(rule.Field, code);
        return Field<string?>.Sent(normalised);
    }

    // Messages say what is wrong with the field, never what was sent (S-11).
    private static string MessageOf(string code) => code switch
    {
        FieldCodes.Required => "This field is required.",
        FieldCodes.TooShort => "This text is too short.",
        FieldCodes.TooLong => "This text is too long.",
        FieldCodes.ContactDetailsNotAllowed => "Phone numbers and email addresses can't be shown here.",
        FieldCodes.LinkNotAllowed => "Links can't be shown here.",
        _ => $"Not valid here ({code})."
    };
}

/// <summary>
/// The checks each field of an <c>OfferUpsert</c> gets on its own (design §4–§6, §9.1; S-3, S-11), before anything
/// is read from the database. A PATCH checks only the fields it sends; the stored ones passed when they were written.
/// Returns the input with its texts as stored (NFKC, trimmed).
/// </summary>
public static partial class OfferFieldRules
{
    /// <summary>01 §5.2: amounts up to 1 crore (stricter than 03's CHECK, design §2).</summary>
    public const decimal MaxAmount = 10_000_000.00m;

    /// <summary>01 §5.3: the provider's own stock note (PROVISIONAL semantics, OD-07).</summary>
    public const int MaxStockQuantity = 1_000_000;

    /// <summary>01 §5.2: HOURLY's minimum hours.</summary>
    public const int MaxMinHours = 24;

    public static readonly TextRule TitleOverride = new("titleOverride", 2, 150);
    public static readonly TextRule TitleOverrideKn = new("titleOverrideKn", 2, 150);
    public static readonly TextRule Description =
        new("description", 1, 2000, LinkRule.NoChatLinks, AllowsLineBreaks: true);
    public static readonly TextRule DescriptionKn =
        new("descriptionKn", 1, 2000, LinkRule.NoChatLinks, AllowsLineBreaks: true);
    public static readonly TextRule PriceUnit = new("priceUnit", 1, 20);
    public static readonly TextRule PriceUnitKn = new("priceUnitKn", 1, 20);
    public static readonly TextRule ItemName = new("newItem.name", 2, 150);
    public static readonly TextRule ItemNameKn = new("newItem.nameKn", 2, 150);
    public static readonly TextRule Brand = new("newItem.brand", 1, 60);
    public static readonly TextRule Model = new("newItem.model", 1, 80);

    public static Result<OfferInput> Check(OfferInput input, FieldCheck check)
    {
        var checkedInput = input with
        {
            TitleOverride = check.Text(input.TitleOverride, TitleOverride),
            TitleOverrideKn = check.Text(input.TitleOverrideKn, TitleOverrideKn),
            Description = check.Text(input.Description, Description),
            DescriptionKn = check.Text(input.DescriptionKn, DescriptionKn),
            Sku = Sku(input.Sku, check),
            PriceType = OneOf(input.PriceType, "priceType", PriceTypes.All, check),
            PriceUnit = Unit(input.PriceUnit, PriceUnit, check),
            PriceUnitKn = Unit(input.PriceUnitKn, PriceUnitKn, check),
            StockStatus = OneOf(input.StockStatus, "stockStatus", StockStatuses.All, check),
            NewItem = input.NewItem is { } item ? NewItem(item, check) : null
        };
        Amount(input.PriceAmount, "priceAmount", check);
        Amount(input.PriceMaxAmount, "priceMaxAmount", check);
        Amount(input.MrpAmount, "mrpAmount", check);
        InRange(input.PriceMinHours, "priceMinHours", 1, MaxMinHours, check);
        InRange(input.StockQuantity, "stockQuantity", 0, MaxStockQuantity, check);
        ValidUntil(input.ValidUntil, check);
        return check.Errors.Count == 0
            ? Result<OfferInput>.Ok(checkedInput)
            : Result<OfferInput>.Fail(CatalogErrors.Invalid(check.Errors));
    }

    private static NewItemInput NewItem(NewItemInput item, FieldCheck check)
    {
        if (item.Gtin is { IsSet: true, Value: { } gtin } && !GtinRegex().IsMatch(gtin))
            check.Fail("newItem.gtin", FieldCodes.Invalid);
        return item with
        {
            Kind = OneOf(item.Kind, "newItem.kind", [ItemKinds.Product, ItemKinds.Service], check),
            Name = check.Text(item.Name, ItemName),
            NameKn = check.Text(item.NameKn, ItemNameKn),
            Brand = check.Text(item.Brand, Brand),
            Model = check.Text(item.Model, Model)
        };
    }

    private static Field<string?> Sku(Field<string?> sku, FieldCheck check)
    {
        if (sku is not { IsSet: true, Value: { } text }) return sku;
        var trimmed = text.Trim();
        if (!SkuRegex().IsMatch(trimmed)) check.Fail("sku", FieldCodes.Invalid);
        return Field<string?>.Sent(trimmed);
    }

    private static Field<string?> OneOf(Field<string?> field, string name, IReadOnlyList<string> allowed,
        FieldCheck check)
    {
        if (field is { IsSet: true, Value: { } value } && !allowed.Contains(value, StringComparer.Ordinal))
            check.Fail(name, FieldCodes.Invalid);
        return field;
    }

    /// <summary>
    /// 08 G-1: 1–20 characters of letters (any script), digits, spaces, <c>. / - ²</c> and the Kannada joiners;
    /// not digits only; and the text rules (no phone, email or link).
    /// </summary>
    private static Field<string?> Unit(Field<string?> unit, TextRule rule, FieldCheck check)
    {
        var errorsBefore = check.Errors.Count;
        var normalised = check.Text(unit, rule);
        if (check.Errors.Count == errorsBefore && normalised is { IsSet: true, Value: { } text }
            && (!UnitRegex().IsMatch(text) || text.All(character => char.IsDigit(character) || character == ' ')))
            check.Fail(rule.Field, FieldCodes.Invalid);
        return normalised;
    }

    /// <summary>0 &lt; amount ≤ 1 crore with at most two decimals: a third is refused, never rounded (§4).</summary>
    private static void Amount(Field<decimal?> amount, string name, FieldCheck check)
    {
        if (amount is not { IsSet: true, Value: { } value }) return;
        if (value <= 0 || value > MaxAmount) check.Fail(name, FieldCodes.OutOfRange);
        else if (decimal.Round(value, 2) != value) check.Fail(name, FieldCodes.Invalid);
    }

    private static void InRange(Field<int?> number, string name, int minimum, int maximum, FieldCheck check)
    {
        if (number is { IsSet: true, Value: { } value } && (value < minimum || value > maximum))
            check.Fail(name, FieldCodes.OutOfRange);
    }

    /// <summary>S-11: in the future and at most <c>Catalog:MaxValidityDays</c> ahead.</summary>
    private static void ValidUntil(Field<DateTimeOffset?> validUntil, FieldCheck check)
    {
        if (validUntil is { IsSet: true, Value: { } until }
            && (until <= check.Now || until > check.Now.AddDays(check.Options.MaxValidityDays)))
            check.Fail("validUntil", FieldCodes.OutOfRange);
    }

    [GeneratedRegex(@"^[A-Za-z0-9._/-]{1,64}\z")]
    private static partial Regex SkuRegex();

    [GeneratedRegex(@"^[0-9]{8,14}\z")]
    private static partial Regex GtinRegex();

    [GeneratedRegex(@"^(?=.*[\p{L}\p{Nd}])[\p{L}\p{M}\p{Nd} ./²\u200C\u200D-]+\z")]
    private static partial Regex UnitRegex();
}
