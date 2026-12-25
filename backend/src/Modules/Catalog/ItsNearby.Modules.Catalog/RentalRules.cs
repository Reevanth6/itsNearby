using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// An offer in a rental category (ST-110, RENT-02): its rent is per hour, day, week or month, and a shortest rental is
/// a whole number with its period. The deposit and what to bring are texts and flags that <see cref="AttributeRules"/>
/// checks; no deposit is ever taken here (INV-01).
/// </summary>
public static class RentalRules
{
    /// <summary>The attribute that makes a category a rental (migration 0070).</summary>
    public const string MinimumPeriodKey = "rental_min_period";

    /// <summary>The shortest rental, counted in its period.</summary>
    public const string MinimumKey = "rental_min";

    /// <summary>The web checks the same limit (<c>MAX_SHORTEST_RENTAL</c>).</summary>
    public const int MaxMinimum = 999;

    /// <summary>The price unit of a rent, in English; the Kannada one is the provider's page's word for it.</summary>
    public static readonly IReadOnlyList<string> Periods = ["hour", "day", "week", "month"];

    /// <summary>
    /// Whether the category takes rentals; false without rules, as for a category hidden since the offer was made.
    /// </summary>
    public static bool IsRental([NotNullWhen(true)] CategoryRules? rules) =>
        rules is not null && rules.Attributes.Any(attribute => attribute.Key == MinimumPeriodKey);

    /// <summary>
    /// The rent's units: those of <see cref="Periods"/> the category counts a shortest rental in. A PG has no rent by
    /// the hour (ST-114).
    /// </summary>
    private static IEnumerable<string> PeriodsOf(CategoryRules rules)
    {
        var codes = rules.Attributes.First(attribute => attribute.Key == MinimumPeriodKey).EnumValues ?? [];
        return Periods.Where(period => codes.Contains(period.ToUpperInvariant(), StringComparer.Ordinal));
    }

    /// <summary>
    /// The attributes are as <see cref="AttributeRules.Check"/> returned them, so a shortest rental among them is a
    /// number.
    /// </summary>
    public static void Check(OfferPrice price, JsonObject attributes, CategoryRules rules, FieldCheck check)
    {
        if (!IsRental(rules)) return;
        // A type without a unit is refused by the category's price types, in its own words.
        if (price.Type is PriceTypes.Fixed or PriceTypes.StartingAt)
        {
            if (price.Unit is null) Fail("priceUnit", FieldCodes.Required);
            else if (!PeriodsOf(rules).Contains(price.Unit, StringComparer.Ordinal))
                Fail("priceUnit", FieldCodes.Invalid);
        }
        var minimum = attributes[MinimumKey]?.GetValue<decimal>();
        var hasPeriod = attributes.ContainsKey(MinimumPeriodKey);
        if (minimum is { } count && (count != decimal.Truncate(count) || count is < 1 or > MaxMinimum))
            Fail($"attributes.{MinimumKey}", FieldCodes.OutOfRange);
        if (minimum is null && hasPeriod) Fail($"attributes.{MinimumKey}", FieldCodes.Required);
        if (minimum is not null && !hasPeriod) Fail($"attributes.{MinimumPeriodKey}", FieldCodes.Required);

        // One problem a field: what the field's own check said comes first.
        void Fail(string field, string code)
        {
            if (check.Errors.All(error => error.Field != field)) check.Fail(field, code);
        }
    }
}
