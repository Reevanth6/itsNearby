using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// An offer in a stay category (ST-114, 08 §5 Q5): a kind of room in a PG, hostel, co-living or service apartment,
/// listed once, never one room. It is a rental too (<see cref="RentalRules"/>).
/// </summary>
public static class StayRules
{
    /// <summary>Who can stay (<see cref="Women"/>, MEN, ANYONE): PGs only (migration 0074).</summary>
    public const string ForKey = "stay_for";

    public const string Women = "WOMEN";

    /// <summary>The one location type whose address, point and distance are never public (LOC-05).</summary>
    private const string AreaOnly = "SERVICE_AREA_ONLY";

    private static readonly (string Key, string Code)[] Inclusions =
    [
        (StayCategories.MarkerKey, "FOOD"), ("stay_wifi", "WIFI"), ("stay_ac", "AC"),
        ("stay_attached_bathroom", "ATTACHED_BATHROOM"), ("stay_laundry", "LAUNDRY"),
        ("stay_housekeeping", "HOUSEKEEPING")
    ];

    public static bool IsStay([NotNullWhen(true)] CategoryRules? rules) =>
        rules is not null && rules.Attributes.Any(attribute => attribute.Key == StayCategories.MarkerKey);

    /// <summary>
    /// DEC-091 item 4: where women live is never public, so a room for them needs a branch that shows its area only. A
    /// branch's location type can't change (ST-051 design §13), so it can't show its address later either.
    /// </summary>
    public static void Check(JsonObject attributes, string branchLocationType, FieldCheck check)
    {
        if (attributes[ForKey]?.GetValue<string>() == Women && branchLocationType != AreaOnly)
            check.Fail($"attributes.{ForKey}", FieldCodes.NeedsAreaOnly);
    }

    /// <summary>
    /// What the cards and pages say of a room; null outside the stays. Read leniently, as stored data is
    /// (<see cref="RentalCards"/>): one odd row must not fail the page it is on.
    /// </summary>
    public static StayDto? Of(CategoryRules? rules, string attributes)
    {
        if (!IsStay(rules)) return null;
        using var document = JsonDocument.Parse(attributes);
        var facts = document.RootElement;
        return new StayDto(
            facts.TryGetProperty(ForKey, out var who) && who.ValueKind == JsonValueKind.String ? who.GetString() : null,
            Inclusions.Where(inclusion => facts.TryGetProperty(inclusion.Key, out var isIncluded)
                                          && isIncluded.ValueKind == JsonValueKind.True)
                .Select(inclusion => inclusion.Code).ToList());
    }
}
